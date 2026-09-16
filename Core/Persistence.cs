using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace desq.Core;

public sealed class Persistence
{
    public const int SchemaVersion = 2;

    private readonly string _dbPath;

    public string DbPath => _dbPath;

    public Persistence(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _dbPath = Path.Combine(dataDir, "desq.db");
        Initialize();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection($"Data Source={_dbPath};Pooling=False");
        conn.Open();
        return conn;
    }

    private void Initialize()
    {
        using var conn = Open();
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS schema_version(version INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS kv(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS dialogue_log(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                ts TEXT NOT NULL,
                role TEXT NOT NULL,
                content TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS inventory(
                item TEXT PRIMARY KEY,
                count INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS push_log(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                ts TEXT NOT NULL,
                text TEXT NOT NULL,
                emotion TEXT,
                tts INTEGER NOT NULL DEFAULT 0);
            """);
        using var check = new SqliteCommand("SELECT COUNT(*) FROM schema_version", conn);
        if ((long)(check.ExecuteScalar() ?? 0L) == 0)
            Exec(conn, $"INSERT INTO schema_version(version) VALUES ({SchemaVersion})");
    }

    public void SaveState(Stats stats, IReadOnlyDictionary<string, bool> flags,
        IReadOnlyDictionary<string, string> store)
    {
        using var conn = Open();
        SetKv(conn, "stats", JsonSerializer.Serialize(stats.SnapshotRaw()));
        SetKv(conn, "flags", JsonSerializer.Serialize(flags));
        SetKv(conn, "lua_store", JsonSerializer.Serialize(store));
    }

    public bool LoadState(Stats stats, IDictionary<string, bool> flags,
        IDictionary<string, string> store)
    {
        using var conn = Open();
        var statsJson = GetKv(conn, "stats");
        if (statsJson == null) return false;

        var s = JsonSerializer.Deserialize<Dictionary<string, double>>(statsJson);
        if (s != null)
        {
            if (s.TryGetValue("energy", out var e)) stats.Energy = e;
            if (s.TryGetValue("hunger", out var h)) stats.Hunger = h;
            if (s.TryGetValue("thirst", out var t)) stats.Thirst = t;
            if (s.TryGetValue("mood", out var m)) stats.Mood = m;
            if (s.TryGetValue("favorability", out var f)) stats.Favorability = f;
            // level must be restored before exp: the Exp setter has a level-up loop that would fire wrongly while level is still the default 1
            if (s.TryGetValue("level", out var lv)) stats.Level = (int)lv;
            if (s.TryGetValue("exp", out var exp)) stats.Exp = (int)exp;
            if (s.TryGetValue("money", out var money)) stats.Money = (int)money;
        }

        var flagsJson = GetKv(conn, "flags");
        if (flagsJson != null)
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, bool>>(flagsJson);
            if (loaded != null)
            {
                flags.Clear();
                foreach (var (k, v) in loaded) flags[k] = v;
            }
        }

        var storeJson = GetKv(conn, "lua_store");
        if (storeJson != null)
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(storeJson);
            if (loaded != null)
            {
                store.Clear();
                foreach (var (k, v) in loaded) store[k] = v;
            }
        }
        return true;
    }

    public Dictionary<string, int> LoadInventory()
    {
        using var conn = Open();
        using var cmd = new SqliteCommand("SELECT item, count FROM inventory", conn);
        using var reader = cmd.ExecuteReader();
        var items = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
            items[reader.GetString(0)] = reader.GetInt32(1);
        return items;
    }

    public void SaveInventory(IReadOnlyDictionary<string, int> items)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using (var del = new SqliteCommand("DELETE FROM inventory", conn, tx))
            del.ExecuteNonQuery();
        foreach (var (item, count) in items)
        {
            if (count <= 0) continue;
            using var cmd = new SqliteCommand(
                "INSERT INTO inventory(item, count) VALUES ($i, $c)", conn, tx);
            cmd.Parameters.AddWithValue("$i", item);
            cmd.Parameters.AddWithValue("$c", count);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    /// <summary>Hard cap (chars) for dialogue log entries; the bubble display cap (max_bubble_chars) does not affect the full log text</summary>
    public const int DialogueMaxChars = 65535;

    /// <summary>Raised after a dialogue log entry is appended (at the end of AppendDialogue)</summary>
    public event Action? DialogueAppended;

    /// <summary>Raised after a push log entry is appended (at the end of AppendPushLog/ClearPushLog)</summary>
    public event Action? PushLogAppended;

    public void AppendDialogue(string role, string content)
    {
        if (content.Length > DialogueMaxChars)
            content = content[..DialogueMaxChars];
        using var conn = Open();
        using var cmd = new SqliteCommand(
            "INSERT INTO dialogue_log(ts, role, content) VALUES ($ts, $role, $content)", conn);
        cmd.Parameters.AddWithValue("$ts", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.Parameters.AddWithValue("$role", role);
        cmd.Parameters.AddWithValue("$content", content);
        cmd.ExecuteNonQuery();
        DialogueAppended?.Invoke();
    }

    public void ClearDialogueLog()
    {
        using var conn = Open();
        Exec(conn, "DELETE FROM dialogue_log");
        DialogueAppended?.Invoke();
    }

    /// <summary>Reads the dialogue log: the latest limit entries (or an earlier page when beforeId is set), returned in ascending id order</summary>
    public List<Dictionary<string, object>> ReadDialogue(int limit = 50, long? beforeId = null)
    {
        using var conn = Open();
        using var cmd = new SqliteCommand(
            """
            SELECT id, ts, role, content FROM dialogue_log
            WHERE ($before IS NULL OR id < $before)
            ORDER BY id DESC LIMIT $n
            """, conn);
        cmd.Parameters.AddWithValue("$n", Math.Clamp(limit, 1, 500));
        cmd.Parameters.AddWithValue("$before",
            beforeId.HasValue ? beforeId.Value : DBNull.Value);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object>>();
        while (reader.Read())
        {
            rows.Add(new Dictionary<string, object>
            {
                ["id"] = reader.GetInt64(0),
                ["ts"] = reader.GetString(1),
                ["role"] = reader.GetString(2),
                ["content"] = reader.GetString(3)
            });
        }
        rows.Reverse();
        return rows;
    }

    /// <summary>Records one hermes push (text is subject to the DialogueMaxChars hard cap)</summary>
    public void AppendPushLog(string text, string? emotion, bool tts)
    {
        if (text.Length > DialogueMaxChars)
            text = text[..DialogueMaxChars];
        using var conn = Open();
        using var cmd = new SqliteCommand(
            "INSERT INTO push_log(ts, text, emotion, tts) VALUES ($ts, $text, $emotion, $tts)", conn);
        cmd.Parameters.AddWithValue("$ts", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.Parameters.AddWithValue("$text", text);
        cmd.Parameters.AddWithValue("$emotion",
            string.IsNullOrEmpty(emotion) ? DBNull.Value : emotion);
        cmd.Parameters.AddWithValue("$tts", tts ? 1 : 0);
        cmd.ExecuteNonQuery();
        PushLogAppended?.Invoke();
    }

    public void ClearPushLog()
    {
        using var conn = Open();
        Exec(conn, "DELETE FROM push_log");
        PushLogAppended?.Invoke();
    }

    /// <summary>Reads the push log: the latest limit entries (or an earlier page when beforeId is set), returned in ascending id order</summary>
    public List<Dictionary<string, object>> ReadPushLog(int limit = 50, long? beforeId = null)
    {
        using var conn = Open();
        using var cmd = new SqliteCommand(
            """
            SELECT id, ts, text, emotion, tts FROM push_log
            WHERE ($before IS NULL OR id < $before)
            ORDER BY id DESC LIMIT $n
            """, conn);
        cmd.Parameters.AddWithValue("$n", Math.Clamp(limit, 1, 500));
        cmd.Parameters.AddWithValue("$before",
            beforeId.HasValue ? beforeId.Value : DBNull.Value);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object>>();
        while (reader.Read())
        {
            rows.Add(new Dictionary<string, object>
            {
                ["id"] = reader.GetInt64(0),
                ["ts"] = reader.GetString(1),
                ["text"] = reader.GetString(2),
                ["emotion"] = reader.IsDBNull(3) ? "" : reader.GetString(3),
                ["tts"] = reader.GetInt32(4) != 0
            });
        }
        rows.Reverse();
        return rows;
    }

    public void ExportZip(string zipPath)
    {
        var snapshot = Path.Combine(Path.GetTempPath(), $"desq-export-{Guid.NewGuid():N}.db");
        try
        {
            using (var conn = Open())
            using (var cmd = new SqliteCommand($"VACUUM INTO '{snapshot.Replace("'", "''")}'", conn))
                cmd.ExecuteNonQuery();

            if (File.Exists(zipPath)) File.Delete(zipPath);
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            zip.CreateEntryFromFile(snapshot, "desq.db");
            var manifest = zip.CreateEntry("manifest.json");
            using (var writer = new StreamWriter(manifest.Open()))
                writer.Write(JsonSerializer.Serialize(new
                {
                    schema_version = SchemaVersion,
                    exported_at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                }));
        }
        finally
        {
            if (File.Exists(snapshot)) File.Delete(snapshot);
        }
    }

    public bool ImportZip(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var dbEntry = zip.GetEntry("desq.db");
        if (dbEntry == null) return false;

        var manifestEntry = zip.GetEntry("manifest.json");
        if (manifestEntry != null)
        {
            using var reader = new StreamReader(manifestEntry.Open());
            var doc = JsonDocument.Parse(reader.ReadToEnd());
            if (doc.RootElement.TryGetProperty("schema_version", out var v) &&
                v.GetInt32() > SchemaVersion)
                return false;
        }

        dbEntry.ExtractToFile(_dbPath, overwrite: true);
        return true;
    }

    private static void SetKv(SqliteConnection conn, string key, string value)
    {
        using var cmd = new SqliteCommand(
            "INSERT INTO kv(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = $v", conn);
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    private static string? GetKv(SqliteConnection conn, string key)
    {
        using var cmd = new SqliteCommand("SELECT value FROM kv WHERE key = $k", conn);
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    private static void Exec(SqliteConnection conn, string sql)
    {
        using var cmd = new SqliteCommand(sql, conn);
        cmd.ExecuteNonQuery();
    }
}

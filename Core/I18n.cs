using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace desq.Core;

/// <summary>
/// Lightweight i18n: flat dot-hierarchy keys → texts (string or string[]).
/// Three sources layered by priority (for the same language and key, a higher layer overrides a lower one):
///   patch packs (lang/&lt;code&gt;.json in the output directory, for third-party additions/overrides)
///   &gt; plugin directories (assets/**/lang/&lt;code&gt;.json, merged by LuaHost under the convention prefix when loading plugins)
///   &gt; embedded resources (lang/zh-cn.json, lang/en.json; C# UI/prompt/log + core script texts).
/// Lookup chain: current language → en → zh-cn; if all miss, record a missing-key (auditable via /api/i18n) and return the key itself.
/// Language is decided by config ui_language (null = follow OS: zh→zh-cn, otherwise en); takes effect after restart.
/// </summary>
public static class I18n
{
    public const string SourceLang = "zh-cn";
    public const string FallbackLang = "en";

    private static readonly Dictionary<string, Dictionary<string, object>> _embedded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Dictionary<string, object>> _plugin = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Dictionary<string, object>> _patch = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte> _missing = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _loadLock = new();
    private static bool _initialized;

    public static string Lang { get; private set; } = SourceLang;
    public static CultureInfo Culture { get; private set; } = new("zh-CN");

    /// <summary>Audit: keys that missed the entire lookup chain (Warn log recorded on first miss)</summary>
    public static IReadOnlyCollection<string> MissingKeys => _missing.Keys.ToArray();

    /// <summary>List of loaded languages (union of the three sources)</summary>
    public static IReadOnlyList<string> AvailableLanguages
    {
        get
        {
            lock (_loadLock)
                return _embedded.Keys.Concat(_plugin.Keys).Concat(_patch.Keys)
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(l => l).ToArray();
        }
    }

    /// <summary>Normalize a language code: null/empty/auto → follow OS (Chinese→zh-cn, others→en)</summary>
    public static string Normalize(string? configured)
    {
        var v = configured?.Trim();
        if (string.IsNullOrEmpty(v) || v.Equals("auto", StringComparison.OrdinalIgnoreCase))
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
                .Equals("zh", StringComparison.OrdinalIgnoreCase) ? SourceLang : FallbackLang;
        return v.ToLowerInvariant();
    }

    /// <summary>Startup initialization: set the language, load embedded resources and the patch pack directory. Idempotent (repeat calls ignored)</summary>
    public static void Init(string? configuredLang, string baseDir)
    {
        lock (_loadLock)
        {
            if (_initialized) return;
            _initialized = true;
            Lang = Normalize(configuredLang);
            Culture = Lang == SourceLang ? new CultureInfo("zh-CN") : new CultureInfo(Lang);
            LoadEmbedded(SourceLang);
            LoadEmbedded(FallbackLang);
            LoadPatchDir(Path.Combine(baseDir, "lang"));
            DebugLog.Info("i18n", $"lang [{Lang}], patch dir {Path.Combine(baseDir, "lang")}");
        }
    }

    /// <summary>Merge plugin texts: bare keys are prefixed with the convention prefix into the plugin layer (e.g. prefix=item.food.bubbletea.)</summary>
    public static void AddPluginStrings(string prefix, string lang, Dictionary<string, object> bare)
    {
        lock (_loadLock)
        {
            if (!_plugin.TryGetValue(lang, out var dict))
                _plugin[lang] = dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in bare)
                dict[prefix + k] = v;
        }
    }

    /// <summary>Fetch a text; on miss, record a missing-key and return the key itself</summary>
    public static string T(string key)
    {
        if (TryGet(key, out var value))
            return value is string s ? s : ((List<string>)value!)[0];
        Miss(key);
        return key;
    }

    /// <summary>Fetch a text and format it ({0}-style placeholders, formatted with the current language's culture)</summary>
    public static string T(string key, params object?[] args) =>
        string.Format(Culture, T(key), args);

    /// <summary>Fetch a text, returning fallback on miss (no missing-key recorded; for "use original name when untranslated" scenarios)</summary>
    public static string TextOr(string key, string fallback) =>
        TryGet(key, out var value) ? (value is string s ? s : ((List<string>)value!)[0]) : fallback;

    /// <summary>Fetch a text, returning null on miss (no missing-key recorded; for optional-field fallback chains)</summary>
    public static string? TextOrDefault(string key) =>
        TryGet(key, out var value) ? (value is string s ? s : ((List<string>)value!)[0]) : null;

    /// <summary>Non-audited value fetch: returns true if present</summary>
    public static bool TryText(string key, out string value)
    {
        if (TryGet(key, out var v)) { value = v is string s ? s : ((List<string>)v!)[0]; return true; }
        value = "";
        return false;
    }

    /// <summary>Non-audited list fetch: a single string value is treated as a single-element list</summary>
    public static bool TryList(string key, out List<string> value)
    {
        if (TryGet(key, out var v))
        {
            value = v is string s ? new List<string> { s } : new List<string>((List<string>)v!);
            return true;
        }
        value = new List<string>();
        return false;
    }

    /// <summary>Fetch a text; on miss, record a missing-key and return null (for nullable semantics of registration fields)</summary>
    public static string? TextOrNull(string key) =>
        TryGet(key, out var value) ? (value is string s ? s : ((List<string>)value!)[0]) : Miss(key);

    /// <summary>Fetch a random line list; a single string value is treated as a single-element list; on miss, record a missing-key and return null</summary>
    public static List<string>? TList(string key)
    {
        if (!TryGet(key, out var value)) { Miss(key); return null; }
        return value is string s ? new List<string> { s } : new List<string>((List<string>)value!);
    }

    private static string? Miss(string key)
    {
        if (_missing.TryAdd(key, 0))
            DebugLog.Warn("i18n", $"missing translation key [{key}] (lang {Lang})");
        return null;
    }

    private static bool TryGet(string key, out object? value)
    {
        // Language first, layers inside: patch pack ja should beat plugin layer zh-cn
        foreach (var lang in Chain())
        {
            if (TryLayer(_patch, lang, key, out value)) return true;
            if (TryLayer(_plugin, lang, key, out value)) return true;
            if (TryLayer(_embedded, lang, key, out value)) return true;
        }
        value = null;
        return false;
    }

    private static bool TryLayer(Dictionary<string, Dictionary<string, object>> layer,
        string lang, string key, out object? value)
    {
        value = null;
        return layer.TryGetValue(lang, out var dict) && dict.TryGetValue(key, out value);
    }

    private static IEnumerable<string> Chain()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in new[] { Lang, FallbackLang, SourceLang })
            if (seen.Add(l)) yield return l;
    }

    private static void LoadEmbedded(string lang)
    {
        var asm = typeof(I18n).Assembly;
        var resourceName = $"desq.lang.{lang}.json";
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            DebugLog.Error("i18n", $"embedded lang resource missing: {resourceName}");
            return;
        }
        MergeInto(_embedded, lang, Parse(stream));
    }

    /// <summary>Patch pack directory: each *.json file name (without extension) is a language code; higher layers override lower ones</summary>
    private static void LoadPatchDir(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(f => f))
        {
            var lang = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            try
            {
                using var stream = File.OpenRead(file);
                MergeInto(_patch, lang, Parse(stream));
                DebugLog.Info("i18n", $"patch lang pack loaded [{lang}]: {Path.GetFileName(file)}");
            }
            catch (Exception ex)
            {
                DebugLog.Error("i18n", $"patch lang pack load failed {Path.GetFileName(file)}: {ex.Message}");
            }
        }
    }

    private static void MergeInto(Dictionary<string, Dictionary<string, object>> layer,
        string lang, Dictionary<string, object> entries)
    {
        if (!layer.TryGetValue(lang, out var dict))
            layer[lang] = dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in entries)
            dict[k] = v;
    }

    /// <summary>Parse a language JSON: values are string or string[]</summary>
    public static Dictionary<string, object> Parse(Stream stream)
    {
        var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(stream);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            switch (prop.Value.ValueKind)
            {
                case JsonValueKind.String:
                    result[prop.Name] = prop.Value.GetString()!;
                    break;
                case JsonValueKind.Array:
                    result[prop.Name] = prop.Value.EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String)
                        .Select(e => e.GetString()!).ToList();
                    break;
            }
        }
        return result;
    }
}

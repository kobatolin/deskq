namespace desq.Ui;

public sealed class Theme : IDisposable
{
    private readonly Dictionary<string, Dictionary<string, string>> _rules;
    private readonly string _dir;
    private readonly Dictionary<string, Bitmap> _images = new(StringComparer.OrdinalIgnoreCase);

    public string Name { get; }

    internal Theme(string name, string dir, Dictionary<string, Dictionary<string, string>> rules)
    {
        Name = name;
        _dir = dir;
        _rules = rules;
    }

    public string? Get(string selector, string property) =>
        _rules.TryGetValue(selector, out var rule) &&
        rule.TryGetValue(property, out var value)
            ? value
            : null;

    public int GetInt(string selector, string property, int fallback) =>
        int.TryParse(Get(selector, property), out var v) ? v : fallback;

    public float GetFloat(string selector, string property, float fallback) =>
        float.TryParse(Get(selector, property), out var v) ? v : fallback;

    public Color GetColor(string selector, string property, Color fallback)
    {
        var raw = Get(selector, property);
        if (raw == null) return fallback;
        try
        {
            var hex = raw.TrimStart('#');
            return hex.Length switch
            {
                3 => Color.FromArgb(255,
                    Convert.ToInt32(new string(hex[0], 2), 16),
                    Convert.ToInt32(new string(hex[1], 2), 16),
                    Convert.ToInt32(new string(hex[2], 2), 16)),
                6 => Color.FromArgb(255,
                    Convert.ToInt32(hex[..2], 16),
                    Convert.ToInt32(hex[2..4], 16),
                    Convert.ToInt32(hex[4..6], 16)),
                8 => Color.FromArgb(
                    Convert.ToInt32(hex[..2], 16),
                    Convert.ToInt32(hex[2..4], 16),
                    Convert.ToInt32(hex[4..6], 16),
                    Convert.ToInt32(hex[6..8], 16)),
                _ => fallback
            };
        }
        catch (FormatException)
        {
            return fallback;
        }
    }

    public Padding GetPadding(string selector)
    {
        var raw = Get(selector, "padding");
        if (raw == null) return Padding.Empty;
        var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        try
        {
            return parts.Length switch
            {
                1 => new Padding(int.Parse(parts[0])),
                4 => new Padding(int.Parse(parts[3]), int.Parse(parts[0]),
                    int.Parse(parts[1]), int.Parse(parts[2])),
                _ => Padding.Empty
            };
        }
        catch (FormatException)
        {
            return Padding.Empty;
        }
    }

    public Bitmap? GetImage(string selector, string property)
    {
        var file = Get(selector, property);
        if (string.IsNullOrWhiteSpace(file)) return null;
        if (_images.TryGetValue(file, out var cached)) return cached;
        var path = Path.Combine(_dir, file.Trim().Trim('"', '\''));
        if (!File.Exists(path))
        {
            Core.DebugLog.Error("theme", Core.I18n.T("log.theme.asset_missing", Name, file));
            return null;
        }
        try
        {
            var bmp = new Bitmap(path);
            _images[file] = bmp;
            return bmp;
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("theme", Core.I18n.T("log.theme.asset_failed", Name, file, ex.Message));
            return null;
        }
    }

    public Font CreateFont(string selector, float fallbackSize)
    {
        var family = Get("card", "font-family") ?? "Microsoft YaHei UI";
        return new Font(family.Trim('"', '\''), GetFloat(selector, "font-size", fallbackSize));
    }

    public void Dispose()
    {
        foreach (var bmp in _images.Values) bmp.Dispose();
        _images.Clear();
    }
}

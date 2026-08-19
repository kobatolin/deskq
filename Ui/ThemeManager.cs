namespace desq.Ui;

public sealed class ThemeManager
{
    private readonly string _root;

    public ThemeManager(string root) => _root = root;

    public IReadOnlyList<string> AvailableThemes =>
        Directory.Exists(_root)
            ? Directory.GetDirectories(_root)
                .Select(Path.GetFileName)
                .Where(n => n != null && !n.Equals("src", StringComparison.OrdinalIgnoreCase))
                .Cast<string>()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : Array.Empty<string>();

    public bool Exists(string name) =>
        Directory.Exists(Path.Combine(_root, name));

    public Theme Load(string name)
    {
        if (!Exists(name))
        {
            Core.DebugLog.Error("theme", $"主题 [{name}] 不存在，回落 default");
            name = "default";
        }
        return CssThemeLoader.Load(Path.Combine(_root, name), name);
    }
}

using System.Text.RegularExpressions;

namespace desq.Ui;

public static class CssThemeLoader
{
    private static readonly Regex BlockRegex = new(
        @"([^{}]+)\{([^}]*)\}",
        RegexOptions.Compiled | RegexOptions.Singleline);

    public static Theme Load(string dir, string name)
    {
        var rules = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var cssPath = Path.Combine(dir, "theme.css");
        if (File.Exists(cssPath))
        {
            var css = File.ReadAllText(cssPath);
            css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
            foreach (Match block in BlockRegex.Matches(css))
            {
                var selector = block.Groups[1].Value.Trim();
                if (selector.Length == 0) continue;
                if (!rules.TryGetValue(selector, out var rule))
                    rules[selector] = rule = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var decl in block.Groups[2].Value.Split(';'))
                {
                    var colon = decl.IndexOf(':');
                    if (colon <= 0) continue;
                    var prop = decl[..colon].Trim();
                    var value = decl[(colon + 1)..].Trim();
                    if (prop.Length > 0 && value.Length > 0) rule[prop] = value;
                }
            }
        }
        else
        {
            Core.DebugLog.Error("theme", Core.I18n.T("log.theme.css_missing", cssPath));
        }
        return new Theme(name, dir, rules);
    }
}

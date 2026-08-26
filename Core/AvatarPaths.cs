namespace desq.Core;

/// <summary>
/// Avatar asset root resolution. Pack mode (avatar_pack non-empty) uses assets/avatar/&lt;pack&gt;,
/// falling back to the legacy root (assets/avatar, old Default/IDEL/MOVE convention) when the directory does not exist.
/// </summary>
public static class AvatarPaths
{
    public static string BaseRoot =>
        Path.Combine(AppContext.BaseDirectory, "assets", "avatar");

    public static (string Root, bool IsPack) Resolve(string? pack)
    {
        if (!string.IsNullOrWhiteSpace(pack))
        {
            var candidate = Path.Combine(BaseRoot, pack.Trim());
            if (Directory.Exists(candidate)) return (candidate, true);
            DebugLog.Warn("avatar", I18n.T("log.avatar.pack_missing", pack));
        }
        return (BaseRoot, false);
    }
}

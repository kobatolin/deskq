namespace desq.Core;

/// <summary>
/// Avatar asset root resolution. Pack mode (avatar_pack non-empty) uses assets/avatar/&lt;pack&gt;;
/// if the configured pack is missing, falls back to the first existing pack directory.
/// Legacy root (assets/avatar without a pack subfolder) is no longer supported.
/// </summary>
public static class AvatarPaths
{
    public static string BaseRoot =>
        Path.Combine(AppContext.BaseDirectory, "assets", "avatar");

    public static string Resolve(string? pack)
    {
        var baseRoot = BaseRoot;
        if (!string.IsNullOrWhiteSpace(pack))
        {
            var candidate = Path.Combine(baseRoot, pack.Trim());
            if (Directory.Exists(candidate)) return candidate;
            DebugLog.Warn("avatar", I18n.T("log.avatar.pack_missing", pack));
        }

        var first = Directory.GetDirectories(baseRoot)
            .OrderBy(d => d)
            .FirstOrDefault();
        if (first != null)
        {
            DebugLog.Info("avatar", I18n.T("log.avatar.pack_fallback", first));
            return first;
        }

        var err = I18n.T("log.avatar.no_pack", baseRoot);
        DebugLog.Error("avatar", err);
        throw new DirectoryNotFoundException(err);
    }
}

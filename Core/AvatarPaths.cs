namespace desq.Core;

/// <summary>
/// 头像资源根目录解析。pack 模式（avatar_pack 非空）使用 assets/avatar/&lt;pack&gt;，
/// 目录不存在时回落 legacy 根（assets/avatar，Default/IDEL/MOVE 旧约定）。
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
            DebugLog.Warn("avatar", $"avatar_pack [{pack}] 目录不存在，回落 legacy 根");
        }
        return (BaseRoot, false);
    }
}

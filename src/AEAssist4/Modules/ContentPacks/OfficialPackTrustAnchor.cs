using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 官方内容包 <c>_official</c> 信任锚策略：
/// 仅信任随插件安装的只读内置目录（或明确处于 <c>Output/&lt;Debug|Release&gt;/Packs/_official</c> 的开发布局），
/// 绝不信任用户可写目录中的 <c>Packs/_official</c> 或任何自报 <c>origin="official"</c> / <c>packId="_official"</c> 的第三方包。
/// </summary>
public static class OfficialPackTrustAnchor
{
    /// <summary>官方内容包保留 id。</summary>
    public const string OfficialPackId = "_official";

    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>
    /// 按运行时路径布局解析受信任的官方包目录；不存在、未通过信任锚检查或存在符号链接/重解析点时返回 <c>null</c>。
    /// </summary>
    public static string? ResolveTrustedOfficialPackDirectory(RuntimePathLayout? layout)
    {
        if (layout is null)
            return null;

        if (!string.IsNullOrWhiteSpace(layout.BundledOfficialPackDirectory))
        {
            var bundled = Normalize(layout.BundledOfficialPackDirectory);
            return HasRegularPackManifest(bundled) ? bundled : null;
        }

        if (IsDevLayout(layout))
        {
            var devOfficial = Normalize(layout.UserOfficialPackDirectory);
            return HasRegularPackManifest(devOfficial) ? devOfficial : null;
        }

        return null;
    }

    /// <summary>判断给定目录是否为运行时布局允许的受信任官方包目录。</summary>
    public static bool IsTrustedOfficialPackDirectory(RuntimePathLayout? layout, string? candidateDirectory)
    {
        if (string.IsNullOrWhiteSpace(candidateDirectory))
            return false;

        var trusted = ResolveTrustedOfficialPackDirectory(layout);
        if (trusted is null)
            return false;

        return PathsEqual(candidateDirectory, trusted) && HasRegularPackManifest(trusted);
    }

    /// <summary>
    /// 校验生命周期服务传入的官方包目录是否可信：
    /// 若提供了 <paramref name="packsRoot"/> 且候选目录位于其内部，则除非显式声明 <paramref name="allowDevLayoutInsidePacksRoot"/>，
    /// 一律拒绝（防止用户可写 <c>Packs/_official</c> 伪装成官方信任锚）。
    /// </summary>
    public static bool IsTrustedForLifecycle(
        string packsRoot,
        string? officialPackDirectory,
        bool allowDevLayoutInsidePacksRoot = false)
    {
        if (string.IsNullOrWhiteSpace(officialPackDirectory))
            return false;

        var normalizedOfficial = Normalize(officialPackDirectory);
        var normalizedPacksRoot = Normalize(packsRoot);
        if (!HasRegularPackManifest(normalizedOfficial))
            return false;

        if (!allowDevLayoutInsidePacksRoot && IsSameOrSubPath(normalizedOfficial, normalizedPacksRoot))
            return false;

        return true;
    }

    /// <summary>判断声明的包 id 或 origin 是否冒用官方身份。</summary>
    public static bool ClaimsOfficialIdentity(string? packId, string? origin)
        => string.Equals(packId, OfficialPackId, StringComparison.OrdinalIgnoreCase)
           || string.Equals(origin, "official", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断目录是否位于未受信任的伪造官方包位置。</summary>
    public static bool IsSameOrSubPath(string candidate, string root)
    {
        var fullCandidate = Normalize(candidate);
        var fullRoot = Normalize(root);
        if (string.Equals(fullCandidate, fullRoot, PathComparison))
            return true;

        var prefix = fullRoot + Path.DirectorySeparatorChar;
        return fullCandidate.StartsWith(prefix, PathComparison);
    }

    /// <summary>判断路径是否为符号链接或重解析点（包含其存在的文件/目录属性）。</summary>
    public static bool IsReparsePoint(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                return true;

            if (Directory.Exists(path))
                return new DirectoryInfo(path).LinkTarget is not null;

            if (File.Exists(path))
                return new FileInfo(path).LinkTarget is not null;

            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            BoundaryDiagnostics.Record(ex);
            return true;
        }
    }

    private static bool IsDevLayout(RuntimePathLayout layout)
    {
        var parent = Directory.GetParent(layout.RuntimeRoot);
        if (parent is null || parent.Name is not ("Debug" or "Release"))
            return false;

        var expectedDevPacks = Normalize(Path.Combine(parent.FullName, "Packs"));
        return PathsEqual(layout.PacksDirectory, expectedDevPacks);
    }

    private static bool HasRegularPackManifest(string packDirectory)
    {
        if (!Directory.Exists(packDirectory) || IsReparsePoint(packDirectory))
            return false;

        var manifest = Path.Combine(packDirectory, "pack.json");
        if (!File.Exists(manifest) || IsReparsePoint(manifest))
            return false;

        return true;
    }

    private static bool PathsEqual(string left, string right)
        => string.Equals(Normalize(left), Normalize(right), PathComparison);

    private static string Normalize(string path)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}

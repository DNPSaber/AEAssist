namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包受限根映射（Pack v2）：唯一允许的根别名是 <c>bundle</c>，语义为该包自身的物理根目录
/// （官方源码 <c>data/packs/_official</c>，运行时 <c>Packs/_official</c>；用户/受管包=其包目录）。
/// 包清单中的所有路径均相对包根，例如 <c>global/duties/manifest.json</c> 或 <c>duties/m10s/timeline/encounter.json</c>。
/// 旧的 <c>duties</c>/<c>timeline</c> 旧根别名与旧根回退已移除。
/// </summary>
public sealed record ContentPackRoots(string BundleRoot)
{
    /// <summary>允许出现在包条目中的根别名集合（仅 bundle）。</summary>
    public const string BundleRootAlias = "bundle";
    public static IReadOnlyList<string> AllowedAliases { get; } = [BundleRootAlias];

    /// <summary>包内索引树物理目录（<c>&lt;BundleRoot&gt;/index</c>）。</summary>
    public string IndexRoot => Path.Combine(BundleRoot, "index");

    /// <summary>包内全局静态表与野外数据物理目录（<c>&lt;BundleRoot&gt;/global</c>）。</summary>
    public string GlobalRoot => Path.Combine(BundleRoot, "global");

    /// <summary>包内副本正文物理目录（<c>&lt;BundleRoot&gt;/duties</c>）；这是物理子目录，不是条目根别名。</summary>
    public string DutiesRoot => Path.Combine(BundleRoot, "duties");

    /// <summary>包内非索引野外注册表物理路径（<c>&lt;BundleRoot&gt;/global/overworld/overworld.json</c>）。</summary>
    public string OverworldRegistryPath => Path.Combine(BundleRoot, "global", "overworld", "overworld.json");

    /// <summary>从仓库根构造官方包根（源码布局 <c>data/packs/_official</c>）。</summary>
    public static ContentPackRoots FromRepository(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        return new ContentPackRoots(Path.Combine(Path.GetFullPath(repositoryRoot), "data", "packs", "_official"));
    }

    /// <summary>判断根别名是否在允许集合内（仅 <c>bundle</c>，大小写敏感）。</summary>
    public static bool IsAllowedAlias(string? alias) => alias == BundleRootAlias;

    /// <summary>按受限根别名取得根目录（仅 <c>bundle</c> 命中；旧 duties/timeline 别名不再接受）。</summary>
    public bool TryGetRoot(string? alias, out string rootDirectory)
    {
        if (alias == BundleRootAlias && !string.IsNullOrWhiteSpace(BundleRoot))
        {
            rootDirectory = BundleRoot;
            return true;
        }

        rootDirectory = string.Empty;
        return false;
    }
}

/// <summary>一个待加载的内容包来源：包目录（同时是 bundle 物理根）、可选期望 sourceId 与展示优先级。</summary>
public sealed record ContentPackSource(
    string PackDirectory,
    string? ExpectedSourceId = null,
    int Priority = 0);

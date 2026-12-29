namespace AEAssist4.Studio;

/// <summary>
/// Studio 嵌入式回环 HTTP 服务运行配置。
/// </summary>
public sealed class StudioOptions
{
    /// <summary>默认 CLI 监听端口（设为 0 时自动分配临时回环端口，供测试隔离使用）。</summary>
    public const int DefaultCliPort = 39480;

    /// <summary>监听端口（0 表示自动分配本地回环临时端口）。</summary>
    public int Port { get; init; } = DefaultCliPort;

    /// <summary>用户可写 <c>Packs/</c> 根目录（留空时自动探测仓库开发布局 <c>Output/&lt;Cfg&gt;/Packs</c> 或 <c>data/packs</c>）；内容包位于 <c>&lt;packsDir&gt;/&lt;packId&gt;/{pack.json,index,global,duties}</c>。</summary>
    public string? PacksDirectory { get; init; }

    /// <summary>可选只读内置 <c>Packs/</c> 根目录（生产环境为安装目录下 <c>Packs/</c>）；保存的流程只写入用户 <c>Packs</c> 下的用户包。</summary>
    public string? BundledPacksDirectory { get; init; }

    /// <summary>保存流程/覆写写入的用户包 id（默认 <c>local</c>；<c>_official</c> 只读不可写）。</summary>
    public string PackId { get; init; } = "local";

    /// <summary>用户脚本/配置覆写根目录（默认落在用户包根目录下 <c>overrides/</c>）。</summary>
    public string? OverridesDirectory { get; init; }

    /// <summary>Roslyn 可选脚本编译磁盘缓存目录（留空时自动落在临时目录）。</summary>
    public string? CacheDirectory { get; init; }

    /// <summary>可选本地战斗日志允许读取目录（用于日志与回放文件白名单校验）。</summary>
    public string? CombatLogsDirectory { get; init; }

    /// <summary>核心宿主程序集所在目录（留空时默认使用当前进程基目录）。</summary>
    public string? CoreAssemblyDirectory { get; init; }

    /// <summary>服务端允许加载的 ACR 目录白名单（key -> 绝对路径；严禁前端透传任意路径）。</summary>
    public IReadOnlyDictionary<string, string>? AllowedAcrDirectories { get; init; }

    /// <summary>默认 ACR 目录（仅在服务端启动配置中指定，绝不接受请求体任意路径）。</summary>
    public string? DefaultAcrDirectory { get; init; }

    /// <summary>可选的用户可写外部 ACR 目录（与 <see cref="DefaultAcrDirectory"/> 叠加加载，用户同名包优先）。</summary>
    public string? UserAcrDirectory { get; init; }

    /// <summary>默认界面语言（<c>zh-CN</c> / <c>en</c> / <c>auto</c>）。</summary>
    public string Lang { get; init; } = "auto";

    /// <summary>启动打开浏览器时默认跳转的副本流程键名或 TerritoryId。</summary>
    public string? OpenDuty { get; init; }

    /// <summary>CLI 启动完成后是否自动打开系统默认浏览器。</summary>
    public bool OpenBrowser { get; init; } = true;
}

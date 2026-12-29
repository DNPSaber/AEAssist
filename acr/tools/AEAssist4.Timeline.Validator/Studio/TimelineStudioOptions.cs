namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// 本地时间轴可视化编辑器（Timeline Studio）启动选项：
/// 控制初始加载的副本轴/职业轴、部署根目录、ACR 与能力清单目录、监听端口以及是否自动打开浏览器。
/// </summary>
public sealed record TimelineStudioOptions
{
    /// <summary>初始加载的副本轴文件路径（<c>encounter.json</c> 或 <c>*.encounter.json</c>）。</summary>
    public string? EncounterPath { get; init; }

    /// <summary>初始加载的职业轴文件路径（<c>.job.json</c>）。</summary>
    public string? JobPath { get; init; }

    /// <summary>AEAssist4 内容包 <c>Packs/</c> 根目录（包含只读 <c>_official</c>、已安装受管包与 <c>local/&lt;draftId&gt;</c> 本地稿）。</summary>
    public string? PacksDir { get; init; }

    /// <summary>可选的只读内置 <c>Packs/</c> 根目录（生产环境为安装目录下的 <c>Packs/</c>；仅可读、禁止原位覆盖保存）。</summary>
    public string? BundledPacksDir { get; init; }

    /// <summary>Studio 可写工作区根目录（WIP 保存与 <c>.bak.*</c> 备份落盘处；默认取 <c>runtime-paths.json</c> 或 <c>{DataRoot}/StudioWorkspace</c>）。</summary>
    public string? WorkspaceDir { get; init; }

    /// <summary>ACR 包用户目录（用于能力清单解析与 L5 离线仿真）。</summary>
    public string? AcrDir { get; init; }

    /// <summary>可选的只读内置 ACR 根目录（当 <see cref="AcrDir"/> 缺失或未包含目标包时兜底）。</summary>
    public string? BundledAcrDir { get; init; }

    /// <summary>已导出的 ACR 能力清单目录（<c>capabilities/</c>）。</summary>
    public string? CapabilitiesDir { get; init; }

    /// <summary>职业档案目录（<c>job-profiles/</c>）。</summary>
    public string? JobProfilesDir { get; init; }

    /// <summary>本地回环监听端口（默认 <c>0</c>，通过 <c>TcpListener(IPAddress.Loopback, 0)</c> 动态分配空闲端口）。</summary>
    public int Port { get; init; }

    /// <summary>是否在启动后自动使用默认浏览器打开 Studio 页面（默认 <c>true</c>）。</summary>
    public bool OpenBrowser { get; init; } = true;

    /// <summary>可选 CLI 配置文件路径（缺省读取默认用户配置，便于测试隔离）。</summary>
    public string? CliConfigPath { get; init; }

    /// <summary>可选初始界面语言（<c>auto</c> / <c>zh-CN</c> / <c>en</c>；缺省或 <c>auto</c> 跟随系统 UI 文化）。</summary>
    public string? Lang { get; init; }
}

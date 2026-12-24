using System.Text.Json.Serialization;

namespace AEAssist4.Framework.Services;

/// <summary>独立编辑器工具包（<c>AEAssist4-Tools.zip</c>）安装与同步状态。</summary>
public enum StudioToolsState
{
    /// <summary>开发布局下由仓库构建输出直接管理，无需下载。</summary>
    DevManaged,
    /// <summary>尚未下载安装到持久化工具目录。</summary>
    NotInstalled,
    /// <summary>正在后台下载并解压工具包。</summary>
    Downloading,
    /// <summary>已安装且与当前插件版本一致。</summary>
    Installed,
    /// <summary>已安装但版本落后于当前插件版本。</summary>
    UpdateAvailable,
    /// <summary>最近一次下载或安装失败。</summary>
    Failed,
}

/// <summary>工具包清单（<c>tools-manifest.json</c>）。</summary>
public sealed record StudioToolsManifest
{
    /// <summary>清单结构版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>工具包对应的 <c>major.minor.patch</c> 版本号。</summary>
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    /// <summary>Timeline Studio 托管入口相对路径。</summary>
    [JsonPropertyName("timelineStudioEntry")]
    public string TimelineStudioEntry { get; init; } = "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll";

    /// <summary>AEAssist4.Studio（流程/机制编辑器）托管入口相对路径。</summary>
    [JsonPropertyName("dutyFlowStudioEntry")]
    public string DutyFlowStudioEntry { get; init; } = "Studio/AEAssist4.Studio.dll";
}

/// <summary>供 UI 线程无锁读取的不可变工具包状态快照。</summary>
public sealed record StudioToolsSnapshot(
    StudioToolsState State,
    string ToolsDirectory,
    string TargetVersion,
    string? InstalledVersion,
    float Progress01,
    string? Error)
{
    /// <summary>空初始快照。</summary>
    public static readonly StudioToolsSnapshot Empty = new(
        StudioToolsState.NotInstalled,
        string.Empty,
        string.Empty,
        null,
        0f,
        null);
}

/// <summary>
/// 写入 <c>{DataRoot}/Tools/runtime-paths.json</c> 的宿主路径指针，
/// 供离线双击启动的独立编辑器（Timeline Studio / AEAssist4.Studio）自动发现当前版本只读内置目录。
/// </summary>
public sealed record StudioRuntimePathsPointer
{
    /// <summary>结构版本号。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>插件当前版本安装根目录。</summary>
    [JsonPropertyName("installDir")]
    public string InstallDir { get; init; } = string.Empty;

    /// <summary>当前生效的用户数据根目录。</summary>
    [JsonPropertyName("dataRootDir")]
    public string DataRootDir { get; init; } = string.Empty;

    /// <summary>插件内置只读时间轴目录。</summary>
    [JsonPropertyName("bundledTimelinesDir")]
    public string? BundledTimelinesDir { get; init; }

    /// <summary>插件内置只读 ACR 目录。</summary>
    [JsonPropertyName("bundledAcrDir")]
    public string? BundledAcrDir { get; init; }

    /// <summary>插件内置只读副本流程/机制目录。</summary>
    [JsonPropertyName("bundledDutiesDir")]
    public string? BundledDutiesDir { get; init; }

    /// <summary>用户可写时间轴根目录。</summary>
    [JsonPropertyName("timelinesDir")]
    public string TimelinesDir { get; init; } = string.Empty;

    /// <summary>用户可写外部 ACR 根目录。</summary>
    [JsonPropertyName("acrDir")]
    public string AcrDir { get; init; } = string.Empty;

    /// <summary>用户可写副本流程/机制目录。</summary>
    [JsonPropertyName("dutiesDir")]
    public string DutiesDir { get; init; } = string.Empty;

    /// <summary>日志目录。</summary>
    [JsonPropertyName("logDir")]
    public string LogDir { get; init; } = string.Empty;
}

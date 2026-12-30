namespace AEAssist4.DutyFlow.Repository;

/// <summary>第三方亲信/副本流程配置仓库源探查状态。</summary>
public enum DutyFlowSourceProbeState : byte
{
    /// <summary>尚未探查。</summary>
    Idle,

    /// <summary>正在请求仓库清单。</summary>
    Probing,

    /// <summary>清单获取并校验成功。</summary>
    Ready,

    /// <summary>清单获取或校验失败。</summary>
    Failed,
}

/// <summary>单个第三方配置包的操作状态。</summary>
public enum DutyFlowPackageOperationState : byte
{
    /// <summary>空闲。</summary>
    Idle,

    /// <summary>正在下载包资产。</summary>
    Downloading,

    /// <summary>正在校验流程与脚本安全。</summary>
    Validating,

    /// <summary>正在原子落盘安装。</summary>
    Installing,

    /// <summary>正在卸载。</summary>
    Uninstalling,

    /// <summary>操作完成。</summary>
    Succeeded,

    /// <summary>操作失败。</summary>
    Failed,
}

/// <summary>已安装包内单份流程文件的索引条目（持久化在 <c>.trust-source.json</c> 供运行期 O(1) 定位）。</summary>
public sealed record DutyFlowInstalledFlowEntry(
    uint TerritoryId,
    string DutyKey,
    uint ConditionId,
    string RelativePath,
    string? DisplayName = null);

/// <summary>已安装包内单份流程脚本文件的索引条目。</summary>
public sealed record DutyFlowInstalledScriptEntry(
    string ScriptKey,
    string? DutyKey,
    string RelativePath);

/// <summary>随安装落盘在 <c>DutyFlowRepos/&lt;packageId&gt;/.trust-source.json</c> 的包来源与索引元数据。</summary>
public sealed record DutyFlowInstalledMetadata(
    string PackageId,
    string? DisplayName,
    string? Version,
    string? SourceUrl,
    string? Sha256,
    bool ContainsScripts,
    DateTimeOffset InstalledAtUtc,
    IReadOnlyList<DutyFlowInstalledFlowEntry> Flows,
    IReadOnlyList<DutyFlowInstalledScriptEntry> Scripts,
    IReadOnlyList<string> ScriptKeys);

/// <summary>本地已安装的第三方亲信/副本流程配置包只读摘要。</summary>
public sealed record DutyFlowInstalledPackageInfo(
    string PackageId,
    string DisplayName,
    string? Version,
    string? SourceUrl,
    string? Sha256,
    bool Enabled,
    bool ManagedByRepository,
    bool ContainsScripts,
    DateTimeOffset? InstalledAtUtc,
    string PackageDirectory,
    IReadOnlyList<DutyFlowInstalledFlowEntry> Flows,
    IReadOnlyList<DutyFlowInstalledScriptEntry> Scripts,
    IReadOnlyList<string> ScriptKeys);

/// <summary>单个第三方配置仓库源的只读状态快照。</summary>
public sealed record DutyFlowSourceSnapshot(
    string Url,
    string Label,
    bool Enabled,
    DutyFlowSourceProbeState State,
    DutyFlowRepositoryManifest? Manifest,
    Uri? ResolvedManifestUri,
    string? Error,
    DateTimeOffset? LastProbedAtUtc,
    DutyFlowSourceAuthSnapshot? Auth = null);

/// <summary>单个配置包当前或最近一次操作的状态快照。</summary>
public sealed record DutyFlowPackageOperationStatus(
    DutyFlowPackageOperationState State,
    string? Error,
    DateTimeOffset? UpdatedAtUtc);

/// <summary>第三方亲信/副本流程配置仓库服务发布给 UI 与加载器的整体不可变快照。</summary>
public sealed record DutyFlowRepositorySnapshot(
    IReadOnlyList<DutyFlowSourceSnapshot> Sources,
    IReadOnlyDictionary<string, DutyFlowInstalledPackageInfo> InstalledByPackageId,
    IReadOnlyDictionary<string, DutyFlowPackageOperationStatus> OperationsByPackageId)
{
    /// <summary>空快照。</summary>
    public static readonly DutyFlowRepositorySnapshot Empty = new(
        [],
        new Dictionary<string, DutyFlowInstalledPackageInfo>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, DutyFlowPackageOperationStatus>(StringComparer.OrdinalIgnoreCase));
}

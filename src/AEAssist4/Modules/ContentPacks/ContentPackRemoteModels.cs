namespace AEAssist4.ContentPacks;

/// <summary>远程内容包索引文档（<c>aeassist4-pack-index-v1</c>）。</summary>
public sealed record ContentPackRemoteIndex(
    string Schema,
    int SchemaVersion,
    string SourceId,
    string DisplayName,
    IReadOnlyList<ContentPackRemoteEntry> Packs)
{
    /// <summary>远程索引 schema 标识。</summary>
    public const string ExpectedSchema = "aeassist4-pack-index-v1";

    /// <summary>远程索引 schema 版本号。</summary>
    public const int ExpectedSchemaVersion = 1;
}

/// <summary>远程内容包索引中的单个可安装包条目。</summary>
public sealed record ContentPackRemoteEntry(
    string PackId,
    string Version,
    string ArchiveUrl,
    string ArchiveSha256,
    string? PackManifestSha256 = null,
    string? MinHostVersion = null,
    string? UpdatedAt = null);

/// <summary>
/// 远程来源追踪记录（独立持久化于 <c>&lt;packsRoot&gt;/sources.json</c>，绝不修改包内 <c>pack.json</c>）。
/// </summary>
public sealed record ContentPackSourceTracking(
    string PackId,
    string? IndexUrl,
    string ArchiveUrl,
    string ExpectedSourceId,
    string InstalledVersion,
    string? Etag = null,
    string? LastCheckedUtc = null);

/// <summary>远端可用更新条目。</summary>
public sealed record ContentPackUpdateInfo(
    string PackId,
    string InstalledVersion,
    string AvailableVersion,
    string ArchiveUrl,
    string ArchiveSha256,
    string? PackManifestSha256,
    string ExpectedSourceId,
    string? IndexUrl,
    string? MinHostVersion,
    string? UpdatedAt);

/// <summary>后台安装/更新任务状态。</summary>
public enum ContentPackInstallJobState : byte
{
    /// <summary>空闲。</summary>
    Idle = 0,
    /// <summary>执行中。</summary>
    Running = 1,
    /// <summary>成功。</summary>
    Succeeded = 2,
    /// <summary>失败。</summary>
    Failed = 3,
}

/// <summary>不可变的后台安装/更新任务快照（供 UI 零分配 <c>Volatile.Read</c> 读取）。</summary>
public sealed record ContentPackInstallJobSnapshot(
    ContentPackInstallJobState State,
    string Operation,
    string? Target,
    float Progress,
    string? Message,
    bool IsError)
{
    /// <summary>空闲快照单例。</summary>
    public static ContentPackInstallJobSnapshot Idle { get; } =
        new(ContentPackInstallJobState.Idle, string.Empty, null, 0f, null, false);
}

/// <summary>拉取远程内容包索引的结果。</summary>
public sealed record ContentPackIndexFetchResult(
    bool Succeeded,
    ContentPackRemoteIndex? Index,
    string? Etag,
    bool NotModified,
    string? Error);

/// <summary>批量检查远端内容包更新的结果。</summary>
public sealed record ContentPackUpdateCheckResult(
    bool Succeeded,
    IReadOnlyList<ContentPackUpdateInfo> Updates,
    IReadOnlyList<string> Errors);

/// <summary>第三方配置仓库源探查状态。</summary>
public enum ContentPackRepoProbeState : byte
{
    /// <summary>尚未探查。</summary>
    Idle = 0,

    /// <summary>正在请求远程索引清单。</summary>
    Probing = 1,

    /// <summary>索引清单获取并校验成功。</summary>
    Ready = 2,

    /// <summary>索引清单获取或校验失败。</summary>
    Failed = 3,
}

/// <summary>持久化在 <c>&lt;packsRoot&gt;/repositories.json</c> 的配置仓库源条目。</summary>
public sealed record ContentPackRepositorySourceConfig(
    string Url,
    string Label);

/// <summary>单个配置仓库源的不可变运行时状态快照（供 UI 零分配读取）。</summary>
public sealed record ContentPackRepositorySourceSnapshot(
    string Url,
    string Label,
    ContentPackRepoProbeState State,
    ContentPackRemoteIndex? Index,
    string? Error,
    string? Etag = null,
    string? LastProbedUtc = null)
{
    public bool IsTrustRepository { get; init; }
}

namespace AEAssist4.ContentPacks;

/// <summary>内容包安装/更新结果。</summary>
public sealed record ContentPackInstallResult(
    bool Succeeded,
    string PackId,
    string? Version,
    string? ContentHash,
    string? Error,
    bool WasUpdate);

/// <summary>内容包显式授权记录：绑定 packId + 版本 + 内容哈希 + 允许角色集合；内容变更后不自动延续。</summary>
public sealed record ContentPackAuthorizationRecord(
    string PackId,
    string Version,
    string ContentHash,
    IReadOnlyList<string> Roles);

/// <summary>本地稿中的单个被编辑文件（根别名 + 根内相对路径 + 内容哈希）。</summary>
public sealed record ContentPackDraftFile(string Root, string Path, string Sha256);

/// <summary>本地稿持久化元数据：独立目录保存，绑定基包 id/version/hash，不原地改写基包。</summary>
public sealed record ContentPackDraftRecord(
    string DraftId,
    string BasePackId,
    string BaseVersion,
    string BaseHash,
    IReadOnlyList<ContentPackDraftFile> Files);

/// <summary>本地稿状态：基包仍在且版本/哈希一致才 Active；升级或卸载后 Disabled（文件保留）。</summary>
public enum ContentPackDraftStatus : byte
{
    /// <summary>基包版本/哈希匹配，可显式启用。</summary>
    Active = 0,
    /// <summary>基包已更新、被卸载或缺失；保留磁盘文件但禁用，不得自动重绑。</summary>
    Disabled = 1,
    /// <summary>本地稿元数据缺失或无效。</summary>
    Invalid = 2,
}

/// <summary>本地稿状态快照（含禁用原因）。</summary>
public sealed record ContentPackDraftState(
    string DraftId,
    string BasePackId,
    string BaseVersion,
    string BaseHash,
    ContentPackDraftStatus Status,
    string? Reason,
    IReadOnlyList<ContentPackDraftFile> Files);

/// <summary>生命周期解析结果（仅已安装且已授权的受管包/临时回放覆写/本地稿）。</summary>
public sealed record ContentPackLifecycleResolution(
    bool Resolved,
    string DutyKey,
    string Role,
    string? Variant,
    string? PackId,
    string? SourceId,
    string? RootAlias,
    string? RelativePath,
    string? AbsolutePath,
    string? Reason);

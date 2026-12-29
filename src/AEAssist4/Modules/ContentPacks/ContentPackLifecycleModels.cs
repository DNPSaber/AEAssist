namespace AEAssist4.ContentPacks;

/// <summary>内容包附加授权作用域常量（与 <see cref="ContentPackRoles"/> 区分，避免把数据角色授权隐式扩张为脚本编译权限）。</summary>
public static class ContentPackAuthorizationScopes
{
    /// <summary>允许编译非官方包 <c>jobAxis.files[]</c> 中折叠的阶段 C# 脚本（仅授权 <c>jobAxis</c> JSON 时不放行脚本编译）。</summary>
    public const string JobAxisScripts = "jobAxisScripts";
}

/// <summary>内容包安装/更新结果。</summary>
public sealed record ContentPackInstallResult(
    bool Succeeded,
    string PackId,
    string? Version,
    string? ContentHash,
    string? Error,
    bool WasUpdate);

/// <summary>内容包显式授权记录（schemaVersion=2）：绑定角色 ContentId + packId/draftId + 版本 + 内容哈希 + 允许角色集合；内容变更或换角后不自动延续。</summary>
public sealed record ContentPackAuthorizationRecord(
    string PackId,
    string Version,
    string ContentHash,
    IReadOnlyList<string> Roles,
    ulong CharacterContentId = 0UL);

/// <summary>会话内临时回放覆写条目。</summary>
public sealed record ContentPackTemporaryOverride(
    string DutyKey,
    string Role,
    string? Variant,
    string RootAlias,
    string RelativePath,
    string AbsolutePath);

/// <summary>内容包运行时快照来源分类。</summary>
public enum ContentPackOriginKind : byte
{
    /// <summary>官方只读内容包 <c>_official</c>。</summary>
    Official = 0,
    /// <summary>已授权的第三方受管包。</summary>
    Managed = 1,
    /// <summary>已授权且 Active 的本地草稿。</summary>
    Draft = 2,
    /// <summary>仅本会话有效的临时回放覆写。</summary>
    ReplayOverride = 3,
}

/// <summary>内容包运行时快照变更原因。</summary>
public enum ContentPackChangeReason : byte
{
    /// <summary>首次按需构建快照。</summary>
    InitialLoad = 0,
    /// <summary>登录角色 ContentId 变化或登出。</summary>
    CharacterChanged = 1,
    /// <summary>受管包安装、更新或卸载。</summary>
    PackChanged = 2,
    /// <summary>角色授权或撤权。</summary>
    AuthorizationChanged = 3,
    /// <summary>本地稿保存、重新绑定（rebase）或状态变化。</summary>
    DraftChanged = 4,
    /// <summary>会话临时回放覆写设置或清理。</summary>
    ReplayOverrideChanged = 5,
    /// <summary>调用方显式请求刷新。</summary>
    ManualRefresh = 6,
}

/// <summary>多源歧义冲突记录（≥2 个已授权来源竞争同一键且未显式指定 sourceId）。</summary>
public sealed record ContentPackConflict(
    string DutyKey,
    string Role,
    string Variant,
    IReadOnlyList<string> CandidateSourceIds,
    string FallbackReason);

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

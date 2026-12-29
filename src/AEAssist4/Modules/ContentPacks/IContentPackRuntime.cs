namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包运行时统一门面：
/// 严格懒加载构建不可变 <see cref="ContentPackRuntimeSnapshot"/>（启动期零读盘、零线程）；
/// 热路径零分配 O(1) 查询；按角色隔离授权，并在包/授权/草稿/回放/角色变更时触发 <see cref="SnapshotChanged"/>。
/// </summary>
public interface IContentPackRuntime
{
    /// <summary>当前生效的不可变快照（首次访问时按需构建）。</summary>
    ContentPackRuntimeSnapshot Current { get; }

    /// <summary>当前快照是否已完成初次构建（供冷启动懒加载测试断言）。</summary>
    bool IsInitialized { get; }

    /// <summary>当前会话底层生命周期与授权服务。</summary>
    ContentPackLifecycleService Lifecycle { get; }

    /// <summary>快照变更事件（参数：新快照、变更原因）。</summary>
    event Action<ContentPackRuntimeSnapshot, ContentPackChangeReason>? SnapshotChanged;

    /// <summary>零分配按 <c>(dutyKey, role, variant, sourceId?)</c> 解析条目。</summary>
    bool TryResolve(
        string dutyKey,
        string role,
        string? variant,
        string? sourceId,
        out ResolvedPackEntry? entry,
        out string? reason);

    /// <summary>零分配按 <c>encounterId</c> 解析副本轴条目。</summary>
    bool TryResolveEncounterAxis(string encounterId, out ResolvedPackEntry? entry);

    /// <summary>零分配按 <c>(encounterId, acrId)</c> 解析职业轴条目。</summary>
    bool TryResolveJobAxis(string encounterId, string acrId, out ResolvedPackEntry? entry);

    /// <summary>零分配按 <c>scriptKey</c> 解析流程脚本条目。</summary>
    bool TryResolveFlowScript(string scriptKey, out ResolvedPackEntry? entry);

    /// <summary>零分配按 <c>static</c> 条目变体解析静态表。</summary>
    bool TryResolveStatic(string variant, out ResolvedPackEntry? entry);

    /// <summary>显式设置某个 <c>(dutyKey, role, variant)</c> 的首选来源 id（用于解决多源歧义）。</summary>
    void SelectSource(string dutyKey, string role, string variant, string? sourceId);

    /// <summary>重建不可变快照并通知订阅者。</summary>
    ContentPackRuntimeSnapshot Refresh(ContentPackChangeReason reason = ContentPackChangeReason.ManualRefresh);
}

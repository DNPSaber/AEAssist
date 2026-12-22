namespace AEAssist4.Framework.Log;

// CombatLogSession 的 Trust 专用低频边沿写入辅助方法分段（非活跃战斗时 0 B 堆分配）。
public sealed partial class CombatLogSession
{
    /// <summary>记录 Trust 剧本/模块加载事件（<c>trust.load</c>）。</summary>
    public void WriteTrustLoad(
        string packOrModuleId,
        uint territoryId,
        bool ok,
        double elapsedMs = 0.0,
        string? kind = null,
        string? error = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            ok ? CombatLogLevel.Info : CombatLogLevel.Warning,
            CombatLogCategory.Trust,
            "trust.load",
            src ?? "Trust",
            error,
            CombatLogField.Str("packId", packOrModuleId),
            CombatLogField.Int("territoryId", territoryId),
            CombatLogField.Bool("ok", ok),
            CombatLogField.Float("elapsedMs", elapsedMs),
            kind is null ? CombatLogField.Null("kind") : CombatLogField.Str("kind", kind),
            error is null ? CombatLogField.Null("error") : CombatLogField.Str("error", error));
    }

    /// <summary>记录 Trust 脚本/策略编译事件（<c>trust.compile</c>）。</summary>
    public void WriteTrustCompile(
        string targetId,
        bool ok,
        double elapsedMs,
        int diagnosticCount = 0,
        string? error = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            ok ? CombatLogLevel.Info : CombatLogLevel.Error,
            CombatLogCategory.Trust,
            "trust.compile",
            src ?? "Trust",
            error,
            CombatLogField.Str("targetId", targetId),
            CombatLogField.Bool("ok", ok),
            CombatLogField.Float("elapsedMs", elapsedMs),
            CombatLogField.Int("diagnostics", diagnosticCount),
            error is null ? CombatLogField.Null("error") : CombatLogField.Str("error", error));
    }

    /// <summary>记录 Trust 流式副本节点推进事件（<c>trust.flow.node</c>）。</summary>
    public void WriteTrustFlowNode(
        string nodeId,
        string nodeKind,
        string status,
        string? nextNodeId = null,
        string? reason = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.flow.node",
            src ?? "TrustFlow",
            reason,
            CombatLogField.Str("nodeId", nodeId),
            CombatLogField.Str("nodeKind", nodeKind),
            CombatLogField.Str("status", status),
            nextNodeId is null ? CombatLogField.Null("nextNodeId") : CombatLogField.Str("nextNodeId", nextNodeId),
            reason is null ? CombatLogField.Null("reason") : CombatLogField.Str("reason", reason));
    }

    /// <summary>记录 Trust 内部副本阶段迁移事件（<c>trust.phase</c>）。</summary>
    public void WriteTrustPhase(
        string? fromPhase,
        string toPhase,
        string? trigger = null,
        long? phaseElapsedMs = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.phase",
            src ?? "Trust",
            null,
            fromPhase is null ? CombatLogField.Null("fromPhase") : CombatLogField.Str("fromPhase", fromPhase),
            CombatLogField.Str("toPhase", toPhase),
            trigger is null ? CombatLogField.Null("trigger") : CombatLogField.Str("trigger", trigger),
            phaseElapsedMs.HasValue ? CombatLogField.Int("phaseElapsedMs", phaseElapsedMs.Value) : CombatLogField.Null("phaseElapsedMs"));
    }

    /// <summary>记录机制站位槽分配事件（<c>trust.slot.assign</c>）。</summary>
    public void WriteTrustSlotAssign(
        string mechanicKey,
        int playerSlot,
        string? roleOrSpot = null,
        ulong partyMaskBits = 0,
        string? reason = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.slot.assign",
            src ?? "Trust",
            reason,
            CombatLogField.Str("mechanic", mechanicKey),
            CombatLogField.Int("slot", playerSlot),
            roleOrSpot is null ? CombatLogField.Null("spot") : CombatLogField.Str("spot", roleOrSpot),
            CombatLogField.UInt("partyMask", partyMaskBits),
            reason is null ? CombatLogField.Null("reason") : CombatLogField.Str("reason", reason));
    }

    /// <summary>记录 Trust 机制站位槽动态重绑定事件（<c>trust.slot.rebind</c>）。</summary>
    public void WriteTrustSlotRebind(
        string mechanicKey,
        int oldSlot,
        int newSlot,
        string reason,
        string? roleOrSpot = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Warning,
            CombatLogCategory.Trust,
            "trust.slot.rebind",
            src ?? "Trust",
            reason,
            CombatLogField.Str("mechanic", mechanicKey),
            CombatLogField.Int("oldSlot", oldSlot),
            CombatLogField.Int("newSlot", newSlot),
            CombatLogField.Str("reason", reason),
            roleOrSpot is null ? CombatLogField.Null("spot") : CombatLogField.Str("spot", roleOrSpot));
    }

    /// <summary>记录 Trust 走位计划边沿变更事件（<c>trust.move.plan</c>）。</summary>
    public void WriteTrustMovePlan(
        string planKind,
        float targetX,
        float targetZ,
        float distanceYalms,
        double urgency = 0.0,
        string? reason = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.move.plan",
            src ?? "Trust",
            reason,
            CombatLogField.Str("kind", planKind),
            CombatLogField.Float("x", targetX),
            CombatLogField.Float("z", targetZ),
            CombatLogField.Float("dist", distanceYalms),
            CombatLogField.Float("urgency", urgency),
            reason is null ? CombatLogField.Null("reason") : CombatLogField.Str("reason", reason));
    }

    /// <summary>记录 Trust 主线程实时护栏熔断回退事件（<c>trust.guard.fallback</c>）。</summary>
    public void WriteTrustGuardFallback(
        string reason,
        double elapsedMs,
        double budgetMs,
        int consecutiveBreaches = 1,
        string? fallbackLevel = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Warning,
            CombatLogCategory.Trust,
            "trust.guard.fallback",
            src ?? "SyncRealtimeGuard",
            reason,
            CombatLogField.Str("reason", reason),
            CombatLogField.Float("elapsedMs", elapsedMs),
            CombatLogField.Float("budgetMs", budgetMs),
            CombatLogField.Int("breaches", consecutiveBreaches),
            fallbackLevel is null ? CombatLogField.Null("fallbackLevel") : CombatLogField.Str("fallbackLevel", fallbackLevel));
    }

    /// <summary>记录 Trust 疾跑调度计划事件（<c>trust.sprint.plan</c>）。</summary>
    public void WriteTrustSprintPlan(
        string decision,
        float distanceYalms,
        double timeToImpactSec,
        bool hasSprintReady,
        string? reason = null,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.sprint.plan",
            src ?? "Trust",
            reason,
            CombatLogField.Str("decision", decision),
            CombatLogField.Float("dist", distanceYalms),
            CombatLogField.Float("ttiSec", timeToImpactSec),
            CombatLogField.Bool("sprintReady", hasSprintReady),
            reason is null ? CombatLogField.Null("reason") : CombatLogField.Str("reason", reason));
    }

    /// <summary>记录 Trust 未规划受击保底事件（<c>trust.hit.unplanned</c>），用于战后自动归类与补洞。</summary>
    public void WriteTrustHitUnplanned(
        uint actionId,
        string? actionName,
        ulong sourceEntityId,
        uint sourceDataId,
        long damage,
        string? mechanicHint = null,
        float playerX = 0f,
        float playerZ = 0f,
        string? src = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Warning,
            CombatLogCategory.Trust,
            "trust.hit.unplanned",
            src ?? "Trust",
            mechanicHint,
            CombatLogField.Int("actionId", actionId),
            actionName is null ? CombatLogField.Null("actionName") : CombatLogField.Str("actionName", actionName),
            CombatLogField.UInt("sourceEntityId", sourceEntityId),
            CombatLogField.Int("sourceDataId", sourceDataId),
            CombatLogField.Int("damage", damage),
            mechanicHint is null ? CombatLogField.Null("mechanicHint") : CombatLogField.Str("mechanicHint", mechanicHint),
            CombatLogField.Float("playerX", playerX),
            CombatLogField.Float("playerZ", playerZ));
    }
}

namespace AEAssist4.Framework.Log;

// CombatLog 静态门面的 Trust 低频边沿写入辅助分段（非活跃战斗时零分配拦截）。
public static partial class CombatLog
{
    /// <summary>记录 Trust 剧本/模块加载事件（<c>trust.load</c>）。</summary>
    public static void TrustLoad(
        string packOrModuleId,
        uint territoryId,
        bool ok,
        double elapsedMs = 0.0,
        string? kind = null,
        string? error = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustLoad(packOrModuleId, territoryId, ok, elapsedMs, kind, error, src);
    }

    /// <summary>记录 Trust 脚本/策略编译事件（<c>trust.compile</c>）。</summary>
    public static void TrustCompile(
        string targetId,
        bool ok,
        double elapsedMs,
        int diagnosticCount = 0,
        string? error = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustCompile(targetId, ok, elapsedMs, diagnosticCount, error, src);
    }

    /// <summary>记录 Trust 流式副本节点推进事件（<c>trust.flow.node</c>）。</summary>
    public static void TrustFlowNode(
        string nodeId,
        string nodeKind,
        string status,
        string? nextNodeId = null,
        string? reason = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustFlowNode(nodeId, nodeKind, status, nextNodeId, reason, src);
    }

    /// <summary>记录 Trust 内部副本阶段迁移事件（<c>trust.phase</c>）。</summary>
    public static void TrustPhase(
        string? fromPhase,
        string toPhase,
        string? trigger = null,
        long? phaseElapsedMs = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustPhase(fromPhase, toPhase, trigger, phaseElapsedMs, src);
    }

    /// <summary>记录机制站位槽分配事件（<c>trust.slot.assign</c>）。</summary>
    public static void TrustSlotAssign(
        string mechanicKey,
        int playerSlot,
        string? roleOrSpot = null,
        ulong partyMaskBits = 0,
        string? reason = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustSlotAssign(mechanicKey, playerSlot, roleOrSpot, partyMaskBits, reason, src);
    }

    /// <summary>记录 Trust 机制站位槽动态重绑定事件（<c>trust.slot.rebind</c>）。</summary>
    public static void TrustSlotRebind(
        string mechanicKey,
        int oldSlot,
        int newSlot,
        string reason,
        string? roleOrSpot = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustSlotRebind(mechanicKey, oldSlot, newSlot, reason, roleOrSpot, src);
    }

    /// <summary>记录机制避险运行上下文边沿变更事件（<c>trust.context</c>）。</summary>
    public static void TrustContext(
        string? dutyKey,
        string scriptState,
        string? activeModule,
        string? stageId,
        bool controlMovement,
        bool bossEngaged,
        bool arenaGateAllows,
        IReadOnlyList<CombatLogField>? arenaFields = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustContext(
            dutyKey,
            scriptState,
            activeModule,
            stageId,
            controlMovement,
            bossEngaged,
            arenaGateAllows,
            arenaFields,
            src);
    }

    /// <summary>记录 Trust 走位计划边沿变更事件（<c>trust.move.plan</c>）。</summary>
    public static void TrustMovePlan(
        string planKind,
        float targetX,
        float targetZ,
        float distanceYalms,
        double urgency = 0.0,
        string? reason = null,
        string? src = null,
        float? playerX = null,
        float? playerZ = null,
        int? activeHazardCount = null,
        uint? topHazardActionId = null,
        string? takeoverReason = null,
        string? movementOwner = null,
        bool stillnessEnforced = false)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustMovePlan(
            planKind,
            targetX,
            targetZ,
            distanceYalms,
            urgency,
            reason,
            src,
            playerX,
            playerZ,
            activeHazardCount,
            topHazardActionId,
            takeoverReason,
            movementOwner,
            stillnessEnforced);
    }

    /// <summary>记录 Trust 主线程实时护栏熔断回退事件（<c>trust.guard.fallback</c>）。</summary>
    public static void TrustGuardFallback(
        string reason,
        double elapsedMs,
        double budgetMs,
        int consecutiveBreaches = 1,
        string? fallbackLevel = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustGuardFallback(reason, elapsedMs, budgetMs, consecutiveBreaches, fallbackLevel, src);
    }

    /// <summary>记录 Trust 疾跑调度计划事件（<c>trust.sprint.plan</c>）。</summary>
    public static void TrustSprintPlan(
        string decision,
        float distanceYalms,
        double timeToImpactSec,
        bool hasSprintReady,
        string? reason = null,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustSprintPlan(decision, distanceYalms, timeToImpactSec, hasSprintReady, reason, src);
    }

    /// <summary>记录近战身位与全局真北协同边沿决策事件（<c>trust.positional.plan</c>）。</summary>
    public static void TrustPositionalPlan(
        byte effectiveDesiredSide,
        byte recommendedSide,
        byte horizonRecommendedSide,
        string directive,
        string lockReason,
        int timeToReachRequiredMs,
        bool canReorderSafely,
        bool trueNorthCommitted,
        bool isCalmSteer,
        byte safeSectorsNowMask,
        byte safeSectorsHorizonMask,
        byte stepSafeMask,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustPositionalPlan(
            effectiveDesiredSide,
            recommendedSide,
            horizonRecommendedSide,
            directive,
            lockReason,
            timeToReachRequiredMs,
            canReorderSafely,
            trueNorthCommitted,
            isCalmSteer,
            safeSectorsNowMask,
            safeSectorsHorizonMask,
            stepSafeMask,
            src);
    }

    /// <summary>记录 Trust 未规划受击保底事件（<c>trust.hit.unplanned</c>）。</summary>
    public static void TrustHitUnplanned(
        uint actionId,
        string? actionName,
        ulong sourceEntityId,
        uint sourceDataId,
        long damage,
        string? mechanicHint = null,
        float playerX = 0f,
        float playerZ = 0f,
        string? src = null,
        IReadOnlyList<CombatLogField>? extraFields = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustHitUnplanned(
            actionId,
            actionName,
            sourceEntityId,
            sourceDataId,
            damage,
            mechanicHint,
            playerX,
            playerZ,
            src,
            extraFields);
    }

    /// <summary>记录动态地形网格变化与连通性差分事件（<c>trust.terrain.diff</c>）。</summary>
    public static void TrustTerrainDiff(
        string? dutyKey,
        string? stageId,
        ReadOnlySpan<TerrainMapEffectEntry> mapEffects,
        int disappearedCells,
        bool hasDisappearedAabb,
        float disMinX,
        float disMinZ,
        float disMaxX,
        float disMaxZ,
        int restoredCells,
        bool hasRestoredAabb,
        float resMinX,
        float resMinZ,
        float resMaxX,
        float resMaxZ,
        int reachableCells,
        int disconnectedCells,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustTerrainDiff(
            dutyKey,
            stageId,
            mapEffects,
            disappearedCells,
            hasDisappearedAabb,
            disMinX,
            disMinZ,
            disMaxX,
            disMaxZ,
            restoredCells,
            hasRestoredAabb,
            resMinX,
            resMinZ,
            resMaxX,
            resMaxZ,
            reachableCells,
            disconnectedCells,
            src);
    }

    /// <summary>记录脚本声明场地边界与实时物理地面/玩家落点不一致告警（<c>trust.arena_mismatch</c>）。</summary>
    public static void TrustArenaMismatch(
        string kind,
        string? dutyKey,
        string? stageId,
        float durationSec,
        float playerX,
        float playerZ,
        float signedDistanceInside,
        int insideBlockedCells,
        string arenaKind,
        string? src = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;
        session.WriteTrustArenaMismatch(
            kind,
            dutyKey,
            stageId,
            durationSec,
            playerX,
            playerZ,
            signedDistanceInside,
            insideBlockedCells,
            arenaKind,
            src);
    }
}

/// <summary>触发动态地形变化的单条地图机关事件摘要（值类型，零装箱）。</summary>
public readonly record struct TerrainMapEffectEntry(uint Index, uint State, ushort S1, ushort S2);

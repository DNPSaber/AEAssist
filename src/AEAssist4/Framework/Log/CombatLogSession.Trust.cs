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

    /// <summary>记录机制避险运行上下文边沿变更事件（<c>trust.context</c>）。</summary>
    public void WriteTrustContext(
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
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        if (arenaFields is { Count: > 0 })
        {
            Write(
                CombatLogLevel.Info,
                CombatLogCategory.Trust,
                "trust.context",
                src ?? "Trust",
                null,
                string.IsNullOrEmpty(dutyKey) ? CombatLogField.Null("dutyKey") : CombatLogField.Str("dutyKey", dutyKey),
                CombatLogField.Str("scriptState", scriptState),
                string.IsNullOrEmpty(activeModule) ? CombatLogField.Null("activeModule") : CombatLogField.Str("activeModule", activeModule),
                string.IsNullOrEmpty(stageId) ? CombatLogField.Null("stageId") : CombatLogField.Str("stageId", stageId),
                CombatLogField.Bool("controlMovement", controlMovement),
                CombatLogField.Bool("bossEngaged", bossEngaged),
                CombatLogField.Bool("arenaGateAllows", arenaGateAllows),
                CombatLogField.Obj("arena", arenaFields));
            return;
        }

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.context",
            src ?? "Trust",
            null,
            string.IsNullOrEmpty(dutyKey) ? CombatLogField.Null("dutyKey") : CombatLogField.Str("dutyKey", dutyKey),
            CombatLogField.Str("scriptState", scriptState),
            string.IsNullOrEmpty(activeModule) ? CombatLogField.Null("activeModule") : CombatLogField.Str("activeModule", activeModule),
            string.IsNullOrEmpty(stageId) ? CombatLogField.Null("stageId") : CombatLogField.Str("stageId", stageId),
            CombatLogField.Bool("controlMovement", controlMovement),
            CombatLogField.Bool("bossEngaged", bossEngaged),
            CombatLogField.Bool("arenaGateAllows", arenaGateAllows));
    }

    /// <summary>记录 Trust 走位计划边沿变更事件（<c>trust.move.plan</c>）。</summary>
    public void WriteTrustMovePlan(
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
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        if (!playerX.HasValue
            && !playerZ.HasValue
            && !activeHazardCount.HasValue
            && !topHazardActionId.HasValue
            && takeoverReason is null
            && movementOwner is null
            && !stillnessEnforced)
        {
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
            return;
        }

        var fields = new List<CombatLogField>(13)
        {
            CombatLogField.Str("kind", planKind),
            CombatLogField.Float("x", targetX),
            CombatLogField.Float("z", targetZ),
            CombatLogField.Float("dist", distanceYalms),
            CombatLogField.Float("urgency", urgency),
            reason is null ? CombatLogField.Null("reason") : CombatLogField.Str("reason", reason),
        };
        if (playerX is { } px && float.IsFinite(px))
            fields.Add(CombatLogField.Float("px", Math.Round(px, 3)));
        if (playerZ is { } pz && float.IsFinite(pz))
            fields.Add(CombatLogField.Float("pz", Math.Round(pz, 3)));
        if (activeHazardCount.HasValue)
            fields.Add(CombatLogField.Int("hazards", activeHazardCount.Value));
        if (topHazardActionId is > 0u and var topAid)
            fields.Add(CombatLogField.Int("topHazardActionId", topAid));
        if (!string.IsNullOrEmpty(takeoverReason))
            fields.Add(CombatLogField.Str("takeover", takeoverReason));
        if (!string.IsNullOrEmpty(movementOwner))
            fields.Add(CombatLogField.Str("owner", movementOwner));
        if (stillnessEnforced)
            fields.Add(CombatLogField.Bool("stillness", true));

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.move.plan",
            src ?? "Trust",
            reason,
            fields.ToArray());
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

    /// <summary>记录近战身位与全局真北协同边沿决策事件（<c>trust.positional.plan</c>）。</summary>
    public void WriteTrustPositionalPlan(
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
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.positional.plan",
            src ?? "Trust",
            directive,
            CombatLogField.Int("side", effectiveDesiredSide),
            CombatLogField.Int("recSide", recommendedSide),
            CombatLogField.Int("horizonSide", horizonRecommendedSide),
            CombatLogField.Str("tnDir", directive),
            CombatLogField.Str("lock", lockReason),
            CombatLogField.Int("reachMs", timeToReachRequiredMs),
            CombatLogField.Bool("reorder", canReorderSafely),
            CombatLogField.Bool("tnCommitted", trueNorthCommitted),
            CombatLogField.Bool("calmSteer", isCalmSteer),
            CombatLogField.Int("safeNow", safeSectorsNowMask),
            CombatLogField.Int("safeHorizon", safeSectorsHorizonMask),
            CombatLogField.Int("stepMask", stepSafeMask));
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
        string? src = null,
        IReadOnlyList<CombatLogField>? extraFields = null)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        if (extraFields is not { Count: > 0 })
        {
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
            return;
        }

        var fields = new List<CombatLogField>(8 + extraFields.Count)
        {
            CombatLogField.Int("actionId", actionId),
            actionName is null ? CombatLogField.Null("actionName") : CombatLogField.Str("actionName", actionName),
            CombatLogField.UInt("sourceEntityId", sourceEntityId),
            CombatLogField.Int("sourceDataId", sourceDataId),
            CombatLogField.Int("damage", damage),
            mechanicHint is null ? CombatLogField.Null("mechanicHint") : CombatLogField.Str("mechanicHint", mechanicHint),
            CombatLogField.Float("playerX", playerX),
            CombatLogField.Float("playerZ", playerZ),
        };
        for (var i = 0; i < extraFields.Count; i++)
            fields.Add(extraFields[i]);

        Write(
            CombatLogLevel.Warning,
            CombatLogCategory.Trust,
            "trust.hit.unplanned",
            src ?? "Trust",
            mechanicHint,
            fields.ToArray());
    }

    /// <summary>记录动态地形网格变化与连通性差分事件（<c>trust.terrain.diff</c>）。</summary>
    public void WriteTrustTerrainDiff(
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
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        CombatLogField mapEffectsField;
        if (mapEffects.IsEmpty)
        {
            mapEffectsField = CombatLogField.Null("mapEffects");
        }
        else
        {
            var items = new CombatLogField[mapEffects.Length];
            for (var i = 0; i < mapEffects.Length; i++)
            {
                ref readonly var me = ref mapEffects[i];
                items[i] = CombatLogField.ItemObj(
                    CombatLogField.Int("index", me.Index),
                    CombatLogField.UInt("state", me.State),
                    CombatLogField.Int("s1", me.S1),
                    CombatLogField.Int("s2", me.S2));
            }
            mapEffectsField = CombatLogField.Arr("mapEffects", items);
        }

        var disappearedAabbField = hasDisappearedAabb
            ? CombatLogField.Obj(
                "disappearedAabb",
                CombatLogField.Float("minX", Math.Round(disMinX, 3)),
                CombatLogField.Float("minZ", Math.Round(disMinZ, 3)),
                CombatLogField.Float("maxX", Math.Round(disMaxX, 3)),
                CombatLogField.Float("maxZ", Math.Round(disMaxZ, 3)))
            : CombatLogField.Null("disappearedAabb");

        var restoredAabbField = hasRestoredAabb
            ? CombatLogField.Obj(
                "restoredAabb",
                CombatLogField.Float("minX", Math.Round(resMinX, 3)),
                CombatLogField.Float("minZ", Math.Round(resMinZ, 3)),
                CombatLogField.Float("maxX", Math.Round(resMaxX, 3)),
                CombatLogField.Float("maxZ", Math.Round(resMaxZ, 3)))
            : CombatLogField.Null("restoredAabb");

        Write(
            CombatLogLevel.Info,
            CombatLogCategory.Trust,
            "trust.terrain.diff",
            src ?? "DynamicFloorSampler",
            null,
            string.IsNullOrEmpty(dutyKey) ? CombatLogField.Null("dutyKey") : CombatLogField.Str("dutyKey", dutyKey),
            string.IsNullOrEmpty(stageId) ? CombatLogField.Null("stageId") : CombatLogField.Str("stageId", stageId),
            mapEffectsField,
            CombatLogField.Int("disappearedCells", disappearedCells),
            disappearedAabbField,
            CombatLogField.Int("restoredCells", restoredCells),
            restoredAabbField,
            CombatLogField.Int("reachableCells", reachableCells),
            CombatLogField.Int("disconnectedCells", disconnectedCells));
    }

    /// <summary>记录脚本声明场地边界与实时物理地面/玩家落点不一致告警（<c>trust.arena_mismatch</c>）。</summary>
    public void WriteTrustArenaMismatch(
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
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        Write(
            CombatLogLevel.Warning,
            CombatLogCategory.Trust,
            "trust.arena_mismatch",
            src ?? "ArenaPhysicsValidator",
            kind,
            CombatLogField.Str("kind", kind),
            string.IsNullOrEmpty(dutyKey) ? CombatLogField.Null("dutyKey") : CombatLogField.Str("dutyKey", dutyKey),
            string.IsNullOrEmpty(stageId) ? CombatLogField.Null("stageId") : CombatLogField.Str("stageId", stageId),
            CombatLogField.Float("durationSec", float.IsFinite(durationSec) ? Math.Round(durationSec, 3) : 0.0),
            CombatLogField.Float("playerX", float.IsFinite(playerX) ? Math.Round(playerX, 3) : 0.0),
            CombatLogField.Float("playerZ", float.IsFinite(playerZ) ? Math.Round(playerZ, 3) : 0.0),
            float.IsFinite(signedDistanceInside)
                ? CombatLogField.Float("signedDistanceInside", Math.Round(signedDistanceInside, 3))
                : CombatLogField.Null("signedDistanceInside"),
            CombatLogField.Int("insideBlockedCells", insideBlockedCells),
            CombatLogField.Str("arenaKind", arenaKind));
    }
}

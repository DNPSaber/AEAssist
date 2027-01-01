using System.Numerics;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Evaluates observed and modeled hazards at the relevant server snapshot.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private const long BurstDeduplicationWindowMs = 250L;
        private const long HazardHistoryRetentionMs = 900L;

        private readonly List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> _previousHazards = new(32);
        private readonly List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> _evalHazardsScratch = new(32);
        private readonly List<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> _hazardHistory = new(128);

        private float _estimatedArenaRadius;

        private readonly Dictionary<uint, long> _lastEvaluatedActionMs = new(128);

        private void EvaluateEffects(ref Frame frame)
        {
            // 结算本帧敌方 ActionEffect（完整支持显式形状/踩圈/击退/不可规避与移动/旋转危险）。
            // radarSnap.Hazards / previousHazards 以 frame.Header.SampledAtMs（即 elapsedMs）为基准；simNowMs 含 BaseSimTimeMs=1000ms 仅用于 quantizer。
            frame.NowSec = frame.ElapsedMs * 0.001f;
            for (var i = 0; i < _frameActionEffects.Count; i++)
            {
                var ae = _frameActionEffects[i];
                if (IsExcludedNonHostileSource(ae.SourceActorId, ae.SourceDataId, _actorById))
                    continue;

                // 滑动 250ms 窗口内同一技能的多目标/多实例 helper FFLogs burst 仅评估一次，避免跨 200ms 整除边界双计。
                var shouldEvaluateSpatial = ae.ActionId == 0u
                    || !_lastEvaluatedActionMs.TryGetValue(ae.ActionId, out var prevEvalMs)
                    || (frame.ElapsedMs - prevEvalMs) >= BurstDeduplicationWindowMs;
                if (ae.ActionId != 0u && shouldEvaluateSpatial)
                    _lastEvaluatedActionMs[ae.ActionId] = frame.ElapsedMs;

                // 对带读条完成快照的 ActionEffect，统一回溯至 FFXIV 服务端读条快照时刻（castSnap.EndAtMs）评估位置与历史危险区，
                // 避免把读条结束后 +250~300ms 才到达的 ActionEffect 误判为“提前走回危险区”或漏判“快照时站在危险内”。
                var aeSrcObjId = ResolveObjectId(ae.SourceActorId, _actorById, _selfObjectId);
                var hasCastSnap = TryFindCompletedCastSnapshot(_completedCastSnapshots, aeSrcObjId, ae.ActionId, frame.ElapsedMs, out var castSnap);
                var useCastSnapshot = ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap, frame.ElapsedMs, castSnap.EndAtMs);
                var evalSimNowMs = useCastSnapshot ? BaseSimTimeMs + castSnap.EndAtMs : _simNowMs;
                var evalSec = useCastSnapshot ? castSnap.EndAtMs * 0.001f : frame.NowSec;
                var evalServerPosXZ = useCastSnapshot
                    ? ResolveCastSnapshotServerPosXZ(_quantizer, evalSimNowMs, frame.ServerNowXZ)
                    : frame.ServerNowXZ;
                var evalHazards = _previousHazards;
                if (shouldEvaluateSpatial && useCastSnapshot)
                {
                    ResolveHazardsAtCastSnapshot(_hazardHistory, castSnap.EndAtMs, ae.ActionId, _previousHazards, _evalHazardsScratch);
                    evalHazards = _evalHazardsScratch;
                }

                var mitChecked = false;
                if (_timeline.HitRules.TryGetValue(ae.ActionId, out var rule))
                {
                    if (rule.Kind == ReplayHitRuleKind.Unavoidable)
                    {
                        _adjudicator.RecordHazardCheck(frame.ElapsedMs, _encounterHost.ActiveDutyKey, ae.ActionId, ae.Label, ae.SourceDataId,
                            isUnavoidable: true, wasHit: true, isFatal: false, frame.ServerNowXZ, frame.GhostXZ, 0f, 0.0, "Unavoidable");
                        _adjudicator.RecordMitigationCheck(frame.ElapsedMs, ae.ActionId, ae.Label, frame.PlayerHasMitigation, frame.ServerNowXZ, frame.GhostXZ);
                        mitChecked = true;
                    }
                    else if (rule.Kind == ReplayHitRuleKind.Knockback)
                    {
                        _adjudicator.RecordKnockbackCheck(frame.ElapsedMs, ae.ActionId, frame.PlayerKbImmune, frame.ServerNowXZ, frame.GhostXZ);
                    }
                    else if (rule.Kind == ReplayHitRuleKind.SoakMandatoryGoal)
                    {
                        var goalCenter = rule.CenterX.HasValue && rule.CenterZ.HasValue
                            ? new Vector2(rule.CenterX.Value, rule.CenterZ.Value)
                            : ResolveEventPosition(ae, _actorById, frame.ElapsedMs);
                        var goalRadius = rule.OuterRadius > 0f ? rule.OuterRadius : 2.0f;
                        var dist = Vector2.Distance(frame.ServerNowXZ, goalCenter);
                        var marginYalms = goalRadius - dist;
                        var wasHit = marginYalms < 0f;
                        var marginMs = wasHit
                            ? 0.0
                            : _quantizer.ComputeSafetyLeadTimeMs(_simNowMs, BaseSimTimeMs, p => Vector2.Distance(p, goalCenter) <= goalRadius);
                        _adjudicator.RecordHazardCheck(frame.ElapsedMs, _encounterHost.ActiveDutyKey, ae.ActionId, rule.ActionName ?? ae.Label, ae.SourceDataId,
                            isUnavoidable: false, wasHit: wasHit, isFatal: wasHit, frame.ServerNowXZ, frame.GhostXZ, marginYalms, marginMs, "ExplicitSoakGoal");
                        _fourAxis.RecordMandatoryGoalOutcome(!wasHit);
                        if (wasHit)
                            _fourAxis.RecordUnplannedHit(isFatal: true);
                    }
                    else if (rule.Kind != ReplayHitRuleKind.FromActiveHazards)
                    {
                        var center = rule.CenterX.HasValue && rule.CenterZ.HasValue
                            ? new Vector2(rule.CenterX.Value, rule.CenterZ.Value)
                            : ResolveEventPosition(ae, _actorById, frame.ElapsedMs);
                        var facing = ResolveEventFacing(ae, _actorById, frame.ElapsedMs);
                        var prim = ReplayOverrideStaging.BuildHazardFromRule(rule, center, facing, frame.NowSec);
                        var sdf = prim.SignedDistance(frame.ServerNowXZ);
                        var wasHit = sdf < 0f;
                        var isFatalHit = wasHit && prim.DangerWeight >= 3.0f;
                        var marginMs = wasHit
                            ? 0.0
                            : _quantizer.ComputeSafetyLeadTimeMs(_simNowMs, BaseSimTimeMs, p => prim.SignedDistance(p) >= 0f);
                        _adjudicator.RecordHazardCheck(frame.ElapsedMs, _encounterHost.ActiveDutyKey, ae.ActionId, rule.ActionName ?? ae.Label, ae.SourceDataId,
                            isUnavoidable: false, wasHit: wasHit, isFatal: isFatalHit, frame.ServerNowXZ, frame.GhostXZ, sdf, marginMs, $"ExplicitRule:{rule.Kind}");
                        if (wasHit)
                            _fourAxis.RecordUnplannedHit(isFatal: isFatalHit);
                    }
                    else if (shouldEvaluateSpatial && evalHazards.Count > 0)
                    {
                        EvaluateHazardHit(_adjudicator, _fourAxis, evalHazards, _actionData, _quantizer, evalSimNowMs, frame.ElapsedMs, evalSec, _estimatedArenaRadius, _encounterHost.ActiveDutyKey, ae, evalServerPosXZ, frame.GhostXZ);
                    }
                }
                else if (shouldEvaluateSpatial && evalHazards.Count > 0)
                {
                    EvaluateHazardHit(_adjudicator, _fourAxis, evalHazards, _actionData, _quantizer, evalSimNowMs, frame.ElapsedMs, evalSec, _estimatedArenaRadius, _encounterHost.ActiveDutyKey, ae, evalServerPosXZ, frame.GhostXZ);
                }

                if (!mitChecked && ae.IsUnavoidable)
                    _adjudicator.RecordMitigationCheck(frame.ElapsedMs, ae.ActionId, ae.Label, frame.PlayerHasMitigation, frame.ServerNowXZ, frame.GhostXZ);

                // 独立 Lumina 读条几何基准探针（在读条快照时刻评估服务端位置，并对照近 900ms 危险历史缓冲）。
                var isExplicitlyUnavoidable = _timeline.HitRules.TryGetValue(ae.ActionId, out var gtRule)
                    && gtRule.Kind == ReplayHitRuleKind.Unavoidable;
                if (shouldEvaluateSpatial && !isExplicitlyUnavoidable && !ae.IsUnavoidable)
                {
                    EvaluateIndependentGroundTruthHit(
                        _adjudicator,
                        _hazardHistory,
                        _actionData,
                        _actorById,
                        _lastKnownActorPosXZ,
                        _lastKnownActorFacing,
                        _allyLiveXZ,
                        _perceptionSink,
                        _selfObjectId,
                        _estimatedArenaRadius,
                        frame.ElapsedMs,
                        evalSec,
                        ae,
                        hasCastSnap ? castSnap : null,
                        evalServerPosXZ,
                        frame.GhostXZ);
                }
            }
        }
    }

    private static void EvaluateHazardHit(
        MechanicAdjudicator adjudicator,
        FourAxisMetricsTracker fourAxis,
        List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazards,
        IMemApiData actionData,
        ClientPositionPacketQuantizer quantizer,
        long simNowMs,
        long elapsedMs,
        float nowSec,
        float estimatedArenaRadius,
        string? phaseId,
        ReplayTimelineEvent ae,
        Vector2 serverPosXZ,
        Vector2 ghostXZ)
    {
        // 单体平砍/普攻（CastType=1 且 EffectRange<=0.5）绝不当作场地 AoE 机制受击判定。
        ActionGeometryInfo aeGeom = default;
        var hasAeGeom = ae.ActionId != 0u && actionData.TryGetActionGeometry(ae.ActionId, out aeGeom);
        if (hasAeGeom && aeGeom.CastType == 1 && aeGeom.EffectRange <= 0.5f)
            return;

        // 判断是否为全屏/非空间 AoE，避免未绑定 ActionId 的临时危险原语误匹配到全屏伤害或普攻。
        var fullArenaThreshold = MathF.Max(30f, estimatedArenaRadius * 1.45f);
        var isNonSpatialOrRaidwide = hasAeGeom
            && (aeGeom.CastType is not (2 or 3 or 4 or 5 or 8 or 10 or 11 or 12 or 13)
                || aeGeom.EffectRange <= 0.5f
                || (aeGeom.CastType is 2 or 5 && aeGeom.EffectRange >= fullArenaThreshold));

        if (!TryComputeWorstActiveHazardHit(hazards, ae.ActionId, ae.FacingRad, isNonSpatialOrRaidwide, nowSec, serverPosXZ, out var worst, out var worstSdf))
            return;

        var wasHit = worstSdf < 0f;
        var isFatalHit = wasHit && worst.DangerWeight >= 3.0f;
        var marginMs = wasHit
            ? 0.0
            : quantizer.ComputeSafetyLeadTimeMs(simNowMs, BaseSimTimeMs, p => worst.SignedDistance(p) >= 0f);

        adjudicator.RecordHazardCheck(
            elapsedMs,
            phaseId,
            ae.ActionId,
            ae.Label,
            ae.SourceDataId,
            isUnavoidable: false,
            wasHit: wasHit,
            isFatal: isFatalHit,
            serverPlayerXZ: serverPosXZ,
            ghostXZ: ghostXZ,
            safetyMarginYalms: worstSdf,
            safetyMarginMs: marginMs,
            reason: $"ActiveHazard:{worst.Kind}");
        if (wasHit)
            fourAxis.RecordUnplannedHit(isFatal: isFatalHit);
    }

    /// <summary>判断危险原语在受击裁决时是否应被忽略（击退前像或玩家自身动态分散圈）。</summary>
    public static bool IsHazardSkippedInEvaluation(in HazardPrimitive primitive, uint ruleId) =>
        IsKnockbackPreImageHazard(in primitive, ruleId)
        || primitive.Certainty == HazardCertainty.SelfOwnedDynamic;

    /// <summary>读条结束后允许回溯到读条快照时刻评估独立真值受击的最大窗口（毫秒）。</summary>
    public const long CastSnapshotEvaluationWindowMs = 650L;

    /// <summary>判断独立真值命中的技能是否已被当前危险原语建模（支持 ActionId=0 时回退匹配 RuleId）。</summary>
    public static bool IsGroundTruthModeledByHazard(uint hazardActionId, uint hazardRuleId, uint actionId) =>
        hazardActionId == actionId || (hazardActionId == 0u && hazardRuleId == actionId);

    /// <summary>判断读条结算后的 ActionEffect 是否应回溯到服务端读条完成快照时刻评估。</summary>
    public static bool ShouldEvaluateGroundTruthAtCastSnapshot(bool hasCastSnap, long elapsedMs, long castEndAtMs) =>
        hasCastSnap && elapsedMs > castEndAtMs && (elapsedMs - castEndAtMs) <= CastSnapshotEvaluationWindowMs;

    /// <summary>判断独立真值命中的技能在指定评估时刻是否已被滑动危险历史缓冲中的有效原语建模。</summary>
    public static bool IsGroundTruthModeledInHistory(
        IReadOnlyList<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazardHistory,
        uint actionId,
        float evalSec)
    {
        for (var h = 0; h < hazardHistory.Count; h++)
        {
            var item = hazardHistory[h];
            if (IsKnockbackPreImageHazard(item.Primitive, item.RuleId))
                continue;
            if (IsGroundTruthModeledByHazard(item.ActionId, item.RuleId, actionId)
                && evalSec >= item.Primitive.StartSec - 0.50f
                && evalSec <= item.Primitive.EndSec + 0.50f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>在读条快照时刻从滑动危险历史中选择最匹配的帧快照；优先选取含目标技能且不晚于 <paramref name="castEndAtMs"/> 的最近帧。</summary>
    public static void ResolveHazardsAtCastSnapshot(
        IReadOnlyList<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazardHistory,
        long castEndAtMs,
        uint actionId,
        IReadOnlyList<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> fallbackHazards,
        List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> output)
    {
        output.Clear();
        const long BeforeWindowMs = 100L;
        const long AfterWindowMs = 50L;

        var chosenAtMs = long.MinValue;
        var foundActionMatchBefore = false;
        var bestAbsDiff = long.MaxValue;
        var bestBefore = false;

        for (var i = 0; i < hazardHistory.Count; i++)
        {
            var item = hazardHistory[i];
            var diff = item.AtMs - castEndAtMs;
            if (diff < -BeforeWindowMs || diff > AfterWindowMs)
                continue;

            var isBefore = diff <= 0L;
            var absDiff = Math.Abs(diff);
            var matchesAction = actionId != 0u && !IsHazardSkippedInEvaluation(in item.Primitive, item.RuleId) && item.ActionId == actionId;

            if (matchesAction && isBefore)
            {
                if (!foundActionMatchBefore || item.AtMs > chosenAtMs)
                {
                    foundActionMatchBefore = true;
                    chosenAtMs = item.AtMs;
                }
                continue;
            }

            if (foundActionMatchBefore)
                continue;

            if (absDiff < bestAbsDiff || (absDiff == bestAbsDiff && isBefore && !bestBefore))
            {
                bestAbsDiff = absDiff;
                bestBefore = isBefore;
                chosenAtMs = item.AtMs;
            }
        }

        if (chosenAtMs != long.MinValue)
        {
            for (var i = 0; i < hazardHistory.Count; i++)
            {
                var item = hazardHistory[i];
                if (item.AtMs == chosenAtMs)
                    output.Add((item.Primitive, item.ActionId, item.RuleId));
            }
        }

        if (output.Count == 0)
        {
            for (var i = 0; i < fallbackHazards.Count; i++)
                output.Add(fallbackHazards[i]);
        }
    }

    private static bool IsInsideActiveHazard(List<(HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazards, float nowSec, Vector2 posXZ)
    {
        for (var h = 0; h < hazards.Count; h++)
        {
            var item = hazards[h];
            var hz = item.Primitive;
            if (IsKnockbackPreImageHazard(hz, item.RuleId))
                continue;
            if (nowSec >= hz.StartSec - 0.15f && nowSec <= hz.EndSec + 0.15f)
            {
                var evalHz = hz.IsMovingOrRotating ? hz.AtTime(nowSec) : hz;
                if (evalHz.SignedDistance(posXZ) < 0f)
                    return true;
            }
        }

        return false;
    }

    private static void EvaluateIndependentGroundTruthHit(
        MechanicAdjudicator adjudicator,
        List<(long AtMs, HazardPrimitive Primitive, uint ActionId, uint RuleId)> hazardHistory,
        IMemApiData actionData,
        Dictionary<long, ReplayActorTrack> actorById,
        Dictionary<ulong, Vector2> lastKnownActorPosXZ,
        Dictionary<ulong, float> lastKnownActorFacing,
        Dictionary<ulong, Vector2> allyLiveXZ,
        EncounterMechanicSink? perceptionSink,
        ulong selfObjectId,
        float estimatedArenaRadius,
        long elapsedMs,
        float evalSec,
        ReplayTimelineEvent ae,
        CompletedCastSnapshot? castSnap,
        Vector2 serverPosXZ,
        Vector2 ghostXZ)
    {
        if (ae.ActionId == 0u || !actionData.TryGetActionGeometry(ae.ActionId, out var geo))
            return;

        // 仅校验空间 AoE CastType，跳过单体（1）与未定义/全场型。
        if (geo.CastType is not (2 or 3 or 4 or 5 or 8 or 10 or 11 or 12 or 13))
            return;

        var range = (float)geo.EffectRange;
        if (range <= 0.5f)
            return;

        // 跳过覆盖整个场地的不可规避全屏圆 AoE（例如 Raidwide）。
        var fullArenaRadiusThreshold = MathF.Max(30f, estimatedArenaRadius * 1.45f);
        if (geo.CastType is 2 or 5 && range >= fullArenaRadiusThreshold)
            return;

        var hasCastLoc = castSnap?.CastLocationXZ is not null && (geo.TargetArea || castSnap.Value.CastLocationXZ!.Value.LengthSquared() > 1e-4f);
        var targetObjId = castSnap?.TargetObjId
            ?? (ae.TargetActorId.HasValue ? ResolveObjectId(ae.TargetActorId.Value, actorById, selfObjectId) : (ulong?)null);
        var isTargetCenteredCircle = geo.CastType == 2 && geo.Range > 0 && !geo.TargetArea && !hasCastLoc;

        // 目标为队友/自身且当前处于分摊/直线分摊承伤窗口时，不把合法分摊误判为可规避单人 AoE 受击。
        if (perceptionSink is not null && targetObjId.HasValue && targetObjId.Value != 0UL)
        {
            var isTargetPartyMember = targetObjId.Value == selfObjectId || allyLiveXZ.ContainsKey(targetObjId.Value);
            if (isTargetPartyMember && (isTargetCenteredCircle || geo.CastType is 2 or 4 or 8))
            {
                var isDeclaredAvoidable = false;
                var recentAvoid = perceptionSink.RecentAvoidableHazardActionIds;
                for (var ri = 0; ri < recentAvoid.Length; ri++)
                {
                    if (recentAvoid[ri] == ae.ActionId)
                    {
                        isDeclaredAvoidable = true;
                        break;
                    }
                }

                var isPartyStackActive = perceptionSink.IsExpectedSoakActive(evalSec)
                    || (perceptionSink.HasGoal
                        && perceptionSink.LastGoalHintKind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack)
                    || perceptionSink.ActiveStackGoalTargetId == targetObjId.Value;

                if (!isDeclaredAvoidable && isPartyStackActive)
                    return;
            }
        }

        Vector2 origin;
        if (hasCastLoc)
            origin = castSnap!.Value.CastLocationXZ!.Value;
        else if (isTargetCenteredCircle && targetObjId.HasValue && targetObjId.Value != 0UL && lastKnownActorPosXZ.TryGetValue(targetObjId.Value, out var targetPos))
            origin = targetPos;
        else if (castSnap.HasValue)
            origin = castSnap.Value.SourcePosXZ;
        else
            origin = ResolveEventPosition(ae, actorById, elapsedMs);

        var facing = castSnap?.FacingRad
            ?? ae.FacingRad
            ?? ResolveEventFacing(ae, actorById, elapsedMs);
        var halfWidth = MathF.Max(1.0f, geo.XAxisModifier * 0.5f);

        HazardPrimitive prim;
        string shapeLabel;
        if (geo.CastType == 8
            && targetObjId.HasValue
            && targetObjId.Value != 0UL
            && lastKnownActorPosXZ.TryGetValue(targetObjId.Value, out var chargeEnd)
            && Vector2.DistanceSquared(origin, chargeEnd) > 1e-4f)
        {
            prim = HazardPrimitive.CreateCapsule(origin, chargeEnd, halfWidth, evalSec, evalSec + 0.1f, id: ae.ActionId);
            shapeLabel = "ChargeCapsule";
        }
        else
        {
            switch (geo.CastType)
            {
                case 3:
                case 13:
                {
                    var halfAngleRad = ReplayActionGeometryFactory.TryGetOmenConeHalfAngleRad(geo.OmenId, out var omenHalfAngle)
                        ? omenHalfAngle
                        : MathF.PI / 4f;
                    prim = HazardPrimitive.CreateCone(origin, facing, range, halfAngleRad, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Cone";
                    break;
                }
                case 4:
                case 8:
                    prim = HazardPrimitive.CreateRect(origin, facing, range, halfWidth, 0f, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Rect";
                    break;
                case 12:
                    prim = HazardPrimitive.CreateRect(origin, facing, range, halfWidth, range, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "CenteredRect";
                    break;
                case 10:
                    prim = HazardPrimitive.CreateDonut(origin, MathF.Min(range * 0.45f, MathF.Max(2f, geo.XAxisModifier)), range, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Donut";
                    break;
                case 11:
                    prim = HazardPrimitive.CreateCross(origin, facing, range, halfWidth, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Cross";
                    break;
                default:
                    prim = HazardPrimitive.CreateCircle(origin, range, evalSec, evalSec + 0.1f, id: ae.ActionId);
                    shapeLabel = "Circle";
                    break;
            }
        }

        var sdf = prim.SignedDistance(serverPosXZ);
        if (sdf >= 0f)
            return;

        var modeledInHazards = IsGroundTruthModeledInHistory(hazardHistory, ae.ActionId, evalSec);

        adjudicator.RecordIndependentGroundTruthHit(
            elapsedMs,
            ae.ActionId,
            ae.Label,
            modeledInHazards,
            serverPosXZ,
            ghostXZ,
            sdf,
            shapeLabel);
    }
}

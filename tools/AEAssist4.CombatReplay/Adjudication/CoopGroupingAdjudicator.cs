using System.Globalization;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Adjudication;

/// <summary>
/// 多人协作与分组机制裁判器：
/// 逐帧消费 <see cref="EncounterMechanicSink"/> 中的槽位分配、强制分摊目标、自身动态分散圈、耦合距离带与场地边界，
/// 结合全队实时坐标对多踩塔人数、分摊漏接/双分摊重叠、分散炸队友、连线拉断及场地即死墙执行去重结算，
/// 并将致死协作违例上报至 <see cref="MechanicAdjudicator"/>。
/// </summary>
public sealed class CoopGroupingAdjudicator
{
    private const float TowerRadiusToleranceYalms = 0.35f;
    private const float StackMinRadiusYalms = 4.5f;
    private const float StackRadiusToleranceYalms = 0.50f;
    private const float SpreadInnerToleranceYalms = 0.35f;
    private const float SpreadMaxRadiusYalms = 12.0f;
    private const float CoupledBandToleranceYalms = 0.50f;
    private const float CoupledBandContinuousTriggerSec = 1.0f;
    private const float DeathwallGraceAfterPullSec = 2.0f;
    private const float DeathwallGraceAfterArenaChangeSec = 1.0f;
    private const float ArenaChangeEpsilonYalms = 0.5f;
    private const float DeathwallToleranceYalms = 0.50f;
    private const float DeathwallDebounceSec = 3.0f;
    private const float StaleArenaGhostOutsideThresholdYalms = 25.0f;
    private const float ViolationDebounceWindowSec = 1.0f;
    private const float PostResolveWindowSec = 0.08f;

    private readonly record struct DebounceKey(byte Kind, uint RuleId, byte StageIndex);

    private readonly HashSet<int> _resolvedKeys = [];
    private readonly Dictionary<DebounceKey, float> _lastViolationSec = [];
    private readonly Dictionary<long, float> _continuousBandViolationSec = [];
    private float _lastDeathwallViolationSec = float.NegativeInfinity;
    private bool _hasLastArenaBounds;
    private ArenaBoundsKind _lastArenaKind;
    private Vector2 _lastArenaCenterXZ;
    private float _lastArenaParam1;
    private float _lastArenaParam2;
    private float _arenaChangeGraceUntilSec = float.NegativeInfinity;

    /// <summary>多踩塔或槽位分配违例次数（漏踩、超踩或踩入禁用槽）。</summary>
    public int TowerViolations { get; private set; }

    /// <summary>强制分摊漏接或双分摊重叠碰撞违例次数。</summary>
    public int StackViolations { get; private set; }

    /// <summary>自身动态分散圈波及队友违例次数。</summary>
    public int SpreadViolations { get; private set; }

    /// <summary>耦合连线距离带违例次数（过近或拉断）。</summary>
    public int TetherViolations { get; private set; }

    /// <summary>越界掉落或触碰场地即死墙违例次数。</summary>
    public int DeathwallViolations { get; private set; }

    /// <summary>累计协作机制违例总数。</summary>
    public int TotalViolations =>
        TowerViolations + StackViolations + SpreadViolations + TetherViolations + DeathwallViolations;

    /// <summary>重置所有违例计数与去重状态。</summary>
    public void Reset()
    {
        TowerViolations = 0;
        StackViolations = 0;
        SpreadViolations = 0;
        TetherViolations = 0;
        DeathwallViolations = 0;
        _resolvedKeys.Clear();
        _lastViolationSec.Clear();
        _continuousBandViolationSec.Clear();
        _lastDeathwallViolationSec = float.NegativeInfinity;
        _hasLastArenaBounds = false;
        _lastArenaKind = ArenaBoundsKind.Unbounded;
        _lastArenaCenterXZ = Vector2.Zero;
        _lastArenaParam1 = 0f;
        _lastArenaParam2 = 0f;
        _arenaChangeGraceUntilSec = float.NegativeInfinity;
    }

    /// <summary>通知裁判器发生了服务端强制切场传送，开启短暂即死墙宽限窗以避免过渡帧误报。</summary>
    public void NotifyArenaTransition(float nowSec)
    {
        if (float.IsFinite(nowSec))
            _arenaChangeGraceUntilSec = MathF.Max(_arenaChangeGraceUntilSec, nowSec + DeathwallGraceAfterArenaChangeSec);
    }

    /// <summary>在单帧推进时对当前活跃分组与协作不变量执行去重判定。</summary>
    public void EvaluateTick(
        float nowSec,
        float dtSec,
        Vector2 serverPosXZ,
        ReadOnlySpan<Vector2> allyPositionsXZ,
        ReadOnlySpan<ulong> allyEntityIds,
        ulong selfEntityId,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator) =>
        EvaluateTick(
            nowSec,
            dtSec,
            serverPosXZ,
            ghostXZ: new Vector2(float.NaN, float.NaN),
            allyPositionsXZ,
            allyEntityIds,
            allyPartySlots: ReadOnlySpan<int>.Empty,
            allyPartyPositions: ReadOnlySpan<PartyPosition>.Empty,
            selfEntityId,
            selfPartySlot: -1,
            selfPartyPosition: PartyPosition.None,
            sink,
            adjudicator);

    /// <summary>在单帧推进时结合真实队友槽位、职能位与真实玩家轨迹对当前活跃分组与协作不变量执行去重判定。</summary>
    public void EvaluateTick(
        float nowSec,
        float dtSec,
        Vector2 serverPosXZ,
        Vector2 ghostXZ,
        ReadOnlySpan<Vector2> allyPositionsXZ,
        ReadOnlySpan<ulong> allyEntityIds,
        ReadOnlySpan<int> allyPartySlots,
        ReadOnlySpan<PartyPosition> allyPartyPositions,
        ulong selfEntityId,
        int selfPartySlot,
        PartyPosition selfPartyPosition,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator)
    {
        if (sink is null || adjudicator is null || !float.IsFinite(nowSec) || !IsFinite(serverPosXZ))
            return;

        var effectiveDt = float.IsFinite(dtSec) && dtSec > 0f ? dtSec : 0.017f;
        var atMs = (long)MathF.Round(MathF.Max(0f, nowSec) * 1000f);
        var hasDistinctGhost = IsFinite(ghostXZ);
        var effectiveGhostXZ = hasDistinctGhost ? ghostXZ : serverPosXZ;
        var selfSlot = selfPartySlot >= 0 ? selfPartySlot : ResolveSelfSlot(allyEntityIds, selfEntityId);

        EvaluateSlotAssignments(
            nowSec,
            effectiveDt,
            atMs,
            serverPosXZ,
            effectiveGhostXZ,
            allyPositionsXZ,
            allyEntityIds,
            allyPartySlots,
            allyPartyPositions,
            selfEntityId,
            selfSlot,
            selfPartyPosition,
            sink,
            adjudicator);
        EvaluateStackGoalsAndOverlaps(nowSec, effectiveDt, atMs, serverPosXZ, effectiveGhostXZ, sink, adjudicator);
        EvaluateSelfSpreadHazards(nowSec, effectiveDt, atMs, serverPosXZ, effectiveGhostXZ, allyPositionsXZ, allyEntityIds, selfEntityId, sink, adjudicator);
        EvaluateCoupledBands(nowSec, effectiveDt, atMs, serverPosXZ, effectiveGhostXZ, allyPositionsXZ, allyEntityIds, selfEntityId, sink, adjudicator);
        EvaluateArenaDeathwall(nowSec, atMs, serverPosXZ, effectiveGhostXZ, hasDistinctGhost, sink, adjudicator);
    }

    private void EvaluateSlotAssignments(
        float nowSec,
        float effectiveDt,
        long atMs,
        Vector2 serverPosXZ,
        Vector2 ghostXZ,
        ReadOnlySpan<Vector2> allyPositionsXZ,
        ReadOnlySpan<ulong> allyEntityIds,
        ReadOnlySpan<int> allyPartySlots,
        ReadOnlySpan<PartyPosition> allyPartyPositions,
        ulong selfEntityId,
        int selfSlot,
        PartyPosition selfPartyPosition,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator)
    {
        var selfPresentInAllies = false;
        if (selfEntityId != 0UL)
        {
            for (var a = 0; a < allyEntityIds.Length; a++)
            {
                if (allyEntityIds[a] == selfEntityId)
                {
                    selfPresentInAllies = true;
                    break;
                }
            }
        }

        var specs = sink.SlotAssignments;
        for (var i = 0; i < specs.Length; i++)
        {
            ref readonly var spec = ref specs[i];
            if (!float.IsFinite(spec.ResolveAtSec) || spec.ResolveAtSec <= 0f)
                continue;
            if (!IsCrossingResolveTime(nowSec, effectiveDt, spec.ResolveAtSec))
                continue;

            var slotCount = Math.Min((int)spec.SlotCount, 8);
            if (slotCount <= 0)
                continue;

            var dedupKey = HashCode.Combine(
                1,
                spec.RuleId,
                spec.StageIndex,
                QuantizeHalfSec(spec.ResolveAtSec),
                slotCount);
            if (!_resolvedKeys.Add(dedupKey))
                continue;

            var slotViolationDebounceKey = new DebounceKey(1, spec.RuleId, spec.StageIndex);
            if (IsDebounced(slotViolationDebounceKey, nowSec))
                continue;

            var selfAllowedBySpec = spec.AllowedPartyMask.IsEmpty || spec.AllowedPartyMask.Has(selfSlot);
            var selfInAnyValidSlot = false;
            var hasUnderSoakedEligibleSlot = false;
            var underSoakedSlotIndex = -1;
            var underSoakedCount = 0;
            var underSoakedMin = 0;
            var recordedViolation = false;

            for (var s = 0; s < slotCount; s++)
            {
                var slot = spec.Slots[s];
                var hasSoakerRule = slot.MinSoakers > 0 || slot.MaxSoakers > 0 || spec.IsSingleSoakerTowerSet;
                if (!hasSoakerRule)
                    continue;

                var minSoakers = slot.MinSoakers > 0 ? (int)slot.MinSoakers : (spec.IsSingleSoakerTowerSet ? 1 : 0);
                var maxSoakers = slot.MaxSoakers > 0
                    ? Math.Max((int)slot.MaxSoakers, minSoakers)
                    : (minSoakers > 0 ? minSoakers : (spec.IsSingleSoakerTowerSet ? 1 : 0));

                var radius = MathF.Max(0.5f, slot.CoreRadiusYalms) + TowerRadiusToleranceYalms;
                var radiusSq = radius * radius;
                var selfInSlot = IsFinite(slot.AnchorXZ) && Vector2.DistanceSquared(serverPosXZ, slot.AnchorXZ) <= radiusSq;
                var selfForbiddenBySlot = !slot.ForbiddenPartyMask.IsEmpty && slot.ForbiddenPartyMask.Has(selfSlot);
                var hasPositionFilter = !spec.IsSingleSoakerTowerSet
                    && slot.AllowedPositions != PartyPositionMask.None
                    && slot.AllowedPositions != PartyPositionMask.All;
                var selfPositionAllowed = !hasPositionFilter
                    || selfPartyPosition == PartyPosition.None
                    || (slot.AllowedPositions & selfPartyPosition.ToMask()) != PartyPositionMask.None;
                var selfEligibleForSlot = selfAllowedBySpec && !selfForbiddenBySlot && selfPositionAllowed;

                var count = (selfInSlot && selfEligibleForSlot) ? 1 : 0;
                for (var a = 0; a < allyPositionsXZ.Length; a++)
                {
                    if (selfEntityId != 0UL && a < allyEntityIds.Length && allyEntityIds[a] == selfEntityId)
                        continue;

                    var allySlot = a < allyPartySlots.Length && allyPartySlots[a] >= 0
                        ? allyPartySlots[a]
                        : (selfPresentInAllies ? a : a + 1);

                    // 排除显式禁用槽位成员与被 AllowedPartyMask 剔除的分摊点名载体（避免载体本身被重复计入导致虚假超踩）。
                    if (!slot.ForbiddenPartyMask.IsEmpty && slot.ForbiddenPartyMask.Has(allySlot))
                        continue;
                    if (!spec.AllowedPartyMask.IsEmpty && !spec.AllowedPartyMask.Has(allySlot))
                        continue;
                    if (hasPositionFilter
                        && a < allyPartyPositions.Length
                        && allyPartyPositions[a] != PartyPosition.None
                        && (slot.AllowedPositions & allyPartyPositions[a].ToMask()) == PartyPositionMask.None)
                    {
                        continue;
                    }

                    var allyPos = allyPositionsXZ[a];
                    if (IsFinite(allyPos) && IsFinite(slot.AnchorXZ) && Vector2.DistanceSquared(allyPos, slot.AnchorXZ) <= radiusSq)
                        count++;
                }

                if (selfInSlot && selfEligibleForSlot)
                    selfInAnyValidSlot = true;

                if (selfInSlot && selfForbiddenBySlot && !recordedViolation)
                {
                    recordedViolation = true;
                    _lastViolationSec[slotViolationDebounceKey] = nowSec;
                    TowerViolations++;
                    adjudicator.RecordCoopViolation(
                        atMs,
                        string.Create(CultureInfo.InvariantCulture, $"Tower forbidden slot soaked (rule={spec.RuleId}, slot={slot.SlotIndex})"),
                        serverPosXZ,
                        ghostXZ,
                        isFatal: true);
                }
                else if (selfInSlot && selfEligibleForSlot && maxSoakers > 0 && count > maxSoakers && !recordedViolation)
                {
                    recordedViolation = true;
                    _lastViolationSec[slotViolationDebounceKey] = nowSec;
                    TowerViolations++;
                    adjudicator.RecordCoopViolation(
                        atMs,
                        string.Create(CultureInfo.InvariantCulture, $"Tower over-soaked (rule={spec.RuleId}, slot={slot.SlotIndex}, count={count}, max={maxSoakers})"),
                        serverPosXZ,
                        ghostXZ,
                        isFatal: true);
                }
                else if (minSoakers > 0 && count < minSoakers && selfEligibleForSlot && !hasUnderSoakedEligibleSlot)
                {
                    hasUnderSoakedEligibleSlot = true;
                    underSoakedSlotIndex = slot.SlotIndex;
                    underSoakedCount = count;
                    underSoakedMin = minSoakers;
                }
            }

            if (!recordedViolation && selfAllowedBySpec && !selfInAnyValidSlot && hasUnderSoakedEligibleSlot)
            {
                _lastViolationSec[slotViolationDebounceKey] = nowSec;
                TowerViolations++;
                adjudicator.RecordCoopViolation(
                    atMs,
                    string.Create(CultureInfo.InvariantCulture, $"Tower under-soaked while self outside valid slots (rule={spec.RuleId}, slot={underSoakedSlotIndex}, count={underSoakedCount}, min={underSoakedMin})"),
                    serverPosXZ,
                    ghostXZ,
                    isFatal: true);
            }
        }
    }

    private void EvaluateStackGoalsAndOverlaps(
        float nowSec,
        float effectiveDt,
        long atMs,
        Vector2 serverPosXZ,
        Vector2 ghostXZ,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator)
    {
        var isStackGoal = sink.HasGoal
            && sink.GoalIsMandatory
            && sink.LastGoalHintKind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack;
        var goalDeadline = float.IsFinite(sink.GoalDeadlineSec) && sink.GoalDeadlineSec > 0f
            ? sink.GoalDeadlineSec
            : sink.Goal.DeadlineSec;

        if (isStackGoal && float.IsFinite(goalDeadline) && goalDeadline > 0f && IsCrossingResolveTime(nowSec, effectiveDt, goalDeadline))
        {
            var stackDebounceKey = new DebounceKey(2, (uint)sink.LastGoalHintKind, 0);
            var dedupKey = HashCode.Combine(
                2,
                (int)sink.LastGoalHintKind,
                QuantizeSec(goalDeadline));
            if (!IsDebounced(stackDebounceKey, nowSec) && _resolvedKeys.Add(dedupKey))
            {
                var insideStack = IsInsideMandatoryStackGoal(serverPosXZ, sink.LastGoalHintKind, sink.Goal, out var distanceDesc);
                if (!insideStack)
                {
                    _lastViolationSec[stackDebounceKey] = nowSec;
                    StackViolations++;
                    adjudicator.RecordCoopViolation(
                        atMs,
                        string.Create(CultureInfo.InvariantCulture, $"Missed mandatory {sink.LastGoalHintKind} ({distanceDesc})"),
                        serverPosXZ,
                        ghostXZ,
                        isFatal: true);
                }
            }
        }

        // 检测同波或并发多组堆叠/分摊锚点在玩家位置处发生双重重叠碰撞。
        Span<Vector2> stackAnchors = stackalloc Vector2[16];
        Span<float> stackRadii = stackalloc float[16];
        var anchorCount = 0;
        var overlapAnchorTimeSec = 0f;

        if (isStackGoal && sink.LastGoalHintKind == GoalHintKind.StackOnAlly
            && float.IsFinite(goalDeadline) && goalDeadline > 0f
            && IsCrossingResolveTime(nowSec, effectiveDt, goalDeadline)
            && IsFinite(sink.Goal.TargetPosition))
        {
            stackAnchors[anchorCount] = sink.Goal.TargetPosition;
            stackRadii[anchorCount] = MathF.Max(sink.Goal.MaxRangeYalms, StackMinRadiusYalms);
            anchorCount++;
            overlapAnchorTimeSec = goalDeadline;
        }

        var specs = sink.SlotAssignments;
        for (var i = 0; i < specs.Length && anchorCount < stackAnchors.Length; i++)
        {
            ref readonly var spec = ref specs[i];
            if (!float.IsFinite(spec.ResolveAtSec) || spec.ResolveAtSec <= 0f)
                continue;
            if (!IsCrossingResolveTime(nowSec, effectiveDt, spec.ResolveAtSec))
                continue;

            var isStackSlotSpec = spec.Mode is SlotAssignmentMode.RoleBalancedPairStack or SlotAssignmentMode.SymbolPairing;
            var slotCount = Math.Min((int)spec.SlotCount, 8);
            for (var s = 0; s < slotCount && anchorCount < stackAnchors.Length; s++)
            {
                var slot = spec.Slots[s];
                if (!isStackSlotSpec && slot.MinSoakers < 2)
                    continue;
                if (!IsFinite(slot.AnchorXZ))
                    continue;

                var r = slot.CoreRadiusYalms > 0.5f ? slot.CoreRadiusYalms : StackMinRadiusYalms;
                stackAnchors[anchorCount] = slot.AnchorXZ;
                stackRadii[anchorCount] = r;
                anchorCount++;
                if (overlapAnchorTimeSec <= 0f)
                    overlapAnchorTimeSec = spec.ResolveAtSec;
            }
        }

        if (anchorCount >= 2)
        {
            for (var a = 0; a < anchorCount; a++)
            {
                for (var b = a + 1; b < anchorCount; b++)
                {
                    var anchorDist = Vector2.Distance(stackAnchors[a], stackAnchors[b]);
                    if (anchorDist <= 0.25f)
                        continue;

                    var rA = stackRadii[a];
                    var rB = stackRadii[b];
                    if (anchorDist >= rA + rB)
                        continue;

                    var dSelfA = Vector2.Distance(serverPosXZ, stackAnchors[a]);
                    var dSelfB = Vector2.Distance(serverPosXZ, stackAnchors[b]);
                    if (dSelfA <= rA && dSelfB <= rB)
                    {
                        var overlapKey = HashCode.Combine(3, QuantizeHalfSec(overlapAnchorTimeSec > 0f ? overlapAnchorTimeSec : nowSec));
                        if (_resolvedKeys.Add(overlapKey))
                        {
                            StackViolations++;
                            adjudicator.RecordCoopViolation(
                                atMs,
                                string.Create(CultureInfo.InvariantCulture, $"Double-stack collision (anchorDist={anchorDist:F2}y < {rA + rB:F2}y, dA={dSelfA:F2}y, dB={dSelfB:F2}y)"),
                                serverPosXZ,
                                ghostXZ,
                                isFatal: true);
                        }
                        return;
                    }
                }
            }
        }
    }

    private void EvaluateSelfSpreadHazards(
        float nowSec,
        float effectiveDt,
        long atMs,
        Vector2 serverPosXZ,
        Vector2 ghostXZ,
        ReadOnlySpan<Vector2> allyPositionsXZ,
        ReadOnlySpan<ulong> allyEntityIds,
        ulong selfEntityId,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator)
    {
        var hazards = sink.Hazards;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Certainty != HazardCertainty.SelfOwnedDynamic || h.Kind != HazardKind.Circle)
                continue;
            if (h.IsInvertedSafeZone || h.DangerWeight <= 0f)
                continue;
            if (!float.IsFinite(h.Param1) || h.Param1 <= SpreadInnerToleranceYalms || h.Param1 > SpreadMaxRadiusYalms)
                continue;
            if (!float.IsFinite(h.EndSec) || h.EndSec <= 0f)
                continue;
            if (!IsCrossingResolveTime(nowSec, effectiveDt, h.EndSec))
                continue;

            var dedupKey = HashCode.Combine(
                4,
                h.Id,
                h.OwnerEntityId,
                QuantizeHalfSec(h.EndSec),
                (int)MathF.Round(h.Param1 * 2f));
            if (!_resolvedKeys.Add(dedupKey))
                continue;

            var hitThreshold = h.Param1 - SpreadInnerToleranceYalms;
            var hitThresholdSq = hitThreshold * hitThreshold;
            var clippedAllies = 0;
            var minDist = float.MaxValue;

            for (var a = 0; a < allyPositionsXZ.Length; a++)
            {
                if (selfEntityId != 0UL && a < allyEntityIds.Length && allyEntityIds[a] == selfEntityId)
                    continue;
                var allyPos = allyPositionsXZ[a];
                if (!IsFinite(allyPos))
                    continue;

                var distSq = Vector2.DistanceSquared(serverPosXZ, allyPos);
                if (distSq < hitThresholdSq)
                {
                    clippedAllies++;
                    var dist = MathF.Sqrt(distSq);
                    if (dist < minDist)
                        minDist = dist;
                }
            }

            if (clippedAllies > 0)
            {
                SpreadViolations++;
                adjudicator.RecordCoopViolation(
                    atMs,
                    string.Create(CultureInfo.InvariantCulture, $"Self spread clipped {clippedAllies} ally(s) (radius={h.Param1:F1}y, minDist={minDist:F2}y)"),
                    serverPosXZ,
                    ghostXZ,
                    isFatal: true);
            }
        }
    }

    private void EvaluateCoupledBands(
        float nowSec,
        float effectiveDt,
        long atMs,
        Vector2 serverPosXZ,
        Vector2 ghostXZ,
        ReadOnlySpan<Vector2> allyPositionsXZ,
        ReadOnlySpan<ulong> allyEntityIds,
        ulong selfEntityId,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator)
    {
        var bands = sink.CoupledBands;
        for (var i = 0; i < bands.Length; i++)
        {
            ref readonly var band = ref bands[i];
            var anchor = ResolveBandAnchor(in band, allyPositionsXZ, allyEntityIds, selfEntityId);
            if (!IsFinite(anchor))
                continue;

            var dist = Vector2.Distance(serverPosXZ, anchor);
            var tooClose = band.MinDistanceYalms > CoupledBandToleranceYalms && dist < band.MinDistanceYalms - CoupledBandToleranceYalms;
            var tooFar = band.MaxDistanceYalms > 0f && dist > band.MaxDistanceYalms + CoupledBandToleranceYalms;
            var violated = tooClose || tooFar;

            if (band.IsContinuous)
            {
                if (nowSec < band.StartSec || (band.EndSec > 0f && nowSec > band.EndSec + PostResolveWindowSec))
                    continue;

                var stateKey = (((long)band.RuleId) << 32) ^ (long)(band.PartnerEntityId & 0xFFFF_FFFFUL);
                if (violated)
                {
                    var accum = _continuousBandViolationSec.TryGetValue(stateKey, out var prev)
                        ? prev + effectiveDt
                        : effectiveDt;
                    _continuousBandViolationSec[stateKey] = accum;

                    if (accum > CoupledBandContinuousTriggerSec)
                    {
                        var dedupKey = HashCode.Combine(6, band.RuleId, band.PartnerEntityId, QuantizeHalfSec(band.StartSec));
                        if (_resolvedKeys.Add(dedupKey))
                        {
                            TetherViolations++;
                            adjudicator.RecordCoopViolation(
                                atMs,
                                FormatBandViolation("Continuous coupled tether", in band, dist, tooClose),
                                serverPosXZ,
                                ghostXZ,
                                isFatal: true);
                        }
                    }
                }
                else
                {
                    _continuousBandViolationSec[stateKey] = 0f;
                }
            }
            else if (float.IsFinite(band.EndSec) && band.EndSec > 0f && IsCrossingResolveTime(nowSec, effectiveDt, band.EndSec))
            {
                var dedupKey = HashCode.Combine(5, band.RuleId, band.PartnerEntityId, QuantizeHalfSec(band.EndSec));
                if (_resolvedKeys.Add(dedupKey) && violated)
                {
                    TetherViolations++;
                    adjudicator.RecordCoopViolation(
                        atMs,
                        FormatBandViolation("Coupled tether snapshot", in band, dist, tooClose),
                        serverPosXZ,
                        ghostXZ,
                        isFatal: true);
                }
            }
        }
    }

    private void EvaluateArenaDeathwall(
        float nowSec,
        long atMs,
        Vector2 serverPosXZ,
        Vector2 ghostXZ,
        bool hasDistinctGhost,
        EncounterMechanicSink sink,
        MechanicAdjudicator adjudicator)
    {
        if (!sink.HasArenaBounds || sink.ArenaBounds.IsUnbounded)
        {
            _hasLastArenaBounds = false;
            return;
        }

        var bounds = sink.ArenaBounds;
        if (_hasLastArenaBounds)
        {
            var centerChanged = Vector2.Distance(_lastArenaCenterXZ, bounds.Center) > ArenaChangeEpsilonYalms;
            var shapeChanged = _lastArenaKind != bounds.Kind
                || MathF.Abs(_lastArenaParam1 - bounds.Param1) > ArenaChangeEpsilonYalms
                || MathF.Abs(_lastArenaParam2 - bounds.Param2) > ArenaChangeEpsilonYalms;
            if (centerChanged || shapeChanged)
                _arenaChangeGraceUntilSec = MathF.Max(_arenaChangeGraceUntilSec, nowSec + DeathwallGraceAfterArenaChangeSec);
        }

        _hasLastArenaBounds = true;
        _lastArenaKind = bounds.Kind;
        _lastArenaCenterXZ = bounds.Center;
        _lastArenaParam1 = bounds.Param1;
        _lastArenaParam2 = bounds.Param2;

        if (nowSec <= DeathwallGraceAfterPullSec || nowSec <= _arenaChangeGraceUntilSec)
            return;

        var sdf = bounds.SignedDistanceInside(serverPosXZ, applyPlayerInset: true);
        if (!float.IsFinite(sdf) || sdf >= -DeathwallToleranceYalms)
            return;

        if (IsOnAnyWalkableIsland(sink.PlatformIslands, serverPosXZ, nowSec))
            return;

        // 当真实录制玩家（ghostXZ）自身也在当前 ArenaBounds 外 >25y 且不在可行走浮岛上时，
        // 说明当前 ArenaBounds 处于转场/小怪间歇等陈旧场地边界（如 ex74 (-400,-400) 或 ex73 (300,300)），抑制虚假坠崖误报。
        if (hasDistinctGhost && IsFinite(ghostXZ))
        {
            var ghostSdf = bounds.SignedDistanceInside(ghostXZ, applyPlayerInset: false);
            if (float.IsFinite(ghostSdf)
                && ghostSdf < -StaleArenaGhostOutsideThresholdYalms
                && !IsOnAnyWalkableIsland(sink.PlatformIslands, ghostXZ, nowSec))
            {
                return;
            }
        }

        if (nowSec - _lastDeathwallViolationSec < DeathwallDebounceSec)
            return;

        _lastDeathwallViolationSec = nowSec;
        DeathwallViolations++;
        adjudicator.RecordCoopViolation(
            atMs,
            string.Create(CultureInfo.InvariantCulture, $"Arena deathwall / out-of-bounds violation (sdf={sdf:F2}y)"),
            serverPosXZ,
            ghostXZ,
            isFatal: true);
    }

    private static bool IsInsideMandatoryStackGoal(
        Vector2 serverPosXZ,
        GoalHintKind hintKind,
        in GoalSpec goal,
        out string distanceDesc)
    {
        var allowedRadius = MathF.Max(goal.MaxRangeYalms, StackMinRadiusYalms) + StackRadiusToleranceYalms;
        if (hintKind == GoalHintKind.LineStack && goal.Kind == GoalKind.SoakCorridor)
        {
            var rel = serverPosXZ - goal.TargetPosition;
            var fwd = MechanicsMath.DirectionFromFacing(goal.TargetFacingRadians);
            var right = new Vector2(-fwd.Y, fwd.X);
            var along = Vector2.Dot(rel, fwd);
            var lateral = MathF.Abs(Vector2.Dot(rel, right));
            var minAlong = MathF.Max(0f, goal.MinRangeYalms - 1.0f);
            var maxAlong = MathF.Max(goal.CorridorLengthYalms, 12.0f) + 1.0f;
            var distToOrigin = rel.Length();
            if ((along >= minAlong && along <= maxAlong && lateral <= allowedRadius) || distToOrigin <= allowedRadius)
            {
                distanceDesc = string.Empty;
                return true;
            }

            distanceDesc = string.Create(CultureInfo.InvariantCulture, $"along={along:F2}y, lateral={lateral:F2}y, maxHalfW={allowedRadius:F2}y");
            return false;
        }

        var dist = Vector2.Distance(serverPosXZ, goal.TargetPosition);
        if (dist <= allowedRadius)
        {
            distanceDesc = string.Empty;
            return true;
        }

        distanceDesc = string.Create(CultureInfo.InvariantCulture, $"dist={dist:F2}y > allowed={allowedRadius:F2}y");
        return false;
    }

    private static Vector2 ResolveBandAnchor(
        in CoupledBandSpec band,
        ReadOnlySpan<Vector2> allyPositionsXZ,
        ReadOnlySpan<ulong> allyEntityIds,
        ulong selfEntityId)
    {
        if (band.PartnerEntityId != 0UL && band.PartnerEntityId != selfEntityId)
        {
            var count = Math.Min(allyPositionsXZ.Length, allyEntityIds.Length);
            for (var i = 0; i < count; i++)
            {
                if (allyEntityIds[i] == band.PartnerEntityId && IsFinite(allyPositionsXZ[i]))
                    return allyPositionsXZ[i];
            }
        }

        return band.AnchorXZ;
    }

    private static string FormatBandViolation(string prefix, in CoupledBandSpec band, float dist, bool tooClose) =>
        tooClose
            ? string.Create(CultureInfo.InvariantCulture, $"{prefix} too close (rule={band.RuleId}, dist={dist:F2}y < min={band.MinDistanceYalms:F2}y)")
            : string.Create(CultureInfo.InvariantCulture, $"{prefix} stretched/broken (rule={band.RuleId}, dist={dist:F2}y > max={band.MaxDistanceYalms:F2}y)");

    private static bool IsOnAnyWalkableIsland(ReadOnlySpan<PlatformIslandSpec> islands, Vector2 posXZ, float nowSec)
    {
        for (var i = 0; i < islands.Length; i++)
        {
            ref readonly var island = ref islands[i];
            if (!island.IsWalkableAt(nowSec))
                continue;
            var bounds = island.Bounds.ToArenaBounds();
            if (!bounds.IsUnbounded && bounds.SignedDistanceInside(posXZ, applyPlayerInset: true) >= -DeathwallToleranceYalms)
                return true;
        }

        return false;
    }

    private static int ResolveSelfSlot(ReadOnlySpan<ulong> allyEntityIds, ulong selfEntityId)
    {
        if (selfEntityId != 0UL)
        {
            for (var i = 0; i < allyEntityIds.Length; i++)
            {
                if (allyEntityIds[i] == selfEntityId)
                    return i;
            }
        }

        return 0;
    }

    private bool IsDebounced(DebounceKey key, float nowSec) =>
        _lastViolationSec.TryGetValue(key, out var lastSec) && (nowSec - lastSec) < ViolationDebounceWindowSec;

    private static bool IsCrossingResolveTime(float nowSec, float effectiveDt, float resolveAtSec) =>
        nowSec >= resolveAtSec - effectiveDt - 1e-4f && nowSec <= resolveAtSec + PostResolveWindowSec;

    private static int QuantizeHalfSec(float sec) =>
        float.IsFinite(sec) ? (int)MathF.Round(sec * 2f) : 0;

    private static int QuantizeSec(float sec) =>
        float.IsFinite(sec) ? (int)MathF.Round(sec) : 0;

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
}

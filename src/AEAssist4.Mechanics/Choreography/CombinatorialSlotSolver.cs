using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 8 人组合槽位与防震荡重绑定求解器。
/// <b>P0 修复</b>：按 <c>StageIndex</c>（<see cref="MaxStages"/> = 8）预分配完全隔离的 <c>StageState</c> 槽，
/// 彻底根除同帧多阶段循环互相调用 <c>ResetState()</c> 清空驻留计时/Tabu 锁/承诺锁的缺陷。
/// </summary>
public sealed class CombinatorialSlotSolver
{
    /// <summary>最大并发隔离阶段槽数。</summary>
    public const int MaxStages = 8;
    /// <summary>最大并发追踪规则状态槽数（支持同 StageIndex 多条不同 RuleId 规则并行不互相清空）。</summary>
    public const int MaxTrackedRules = 16;
    /// <summary>最大成员数。</summary>
    public const int MaxSize = 8;
    /// <summary>最大候选槽位数（支持最多 16 座并发塔）。</summary>
    public const int MaxSlots = 16;
    /// <summary>启动保护期最短持续时长（秒）。</summary>
    public const float StartupProtectionDurationSec = 1.2f;
    /// <summary>启动保护期要求的最短剩余时间（秒）。</summary>
    public const float StartupMinRemainingSec = 2.5f;
    /// <summary>单向离槽后的 Tabu 禁回退锁时长（秒）。</summary>
    public const float TabuLockDurationSec = 1.5f;
    /// <summary>高移速路过过滤阈值（y/s）。</summary>
    public const float PassThroughSpeedThresholdYps = 1.2f;
    /// <summary>默认占位检测半径（y，兼容别名，等同进入滞回半径）。</summary>
    public const float DefaultOccupancyRadiusYalms = 1.8f;
    /// <summary>占位进入滞回半径（y）。</summary>
    public const float DefaultOccupancyEnterRadiusYalms = 1.8f;
    /// <summary>占位离开滞回半径（y）。</summary>
    public const float DefaultOccupancyLeaveRadiusYalms = 2.2f;
    /// <summary>法系炮台重绑定惯性惩罚代价。</summary>
    public const float CasterRebindInertiaPenalty = 6.0f;
    /// <summary>离开活跃驻留锚点圆盘默认惩罚代价。</summary>
    public const float DefaultStationLeavePenalty = 12.0f;
    /// <summary>法系读条/驻留锚点内礼让驻留额外阈值（秒）。</summary>
    public const float CasterYieldDwellBonusSec = 0.25f;
    /// <summary>驻留锚点默认有效求解半径（y）。</summary>
    public const float DefaultStationRadiusYalms = 2.85f;
    /// <summary>空槽可达余量（秒）。</summary>
    public const float MinEmptySlotReachMarginSec = 0.30f;
    private const float TowerEdgeToleranceYalms = 0.4f;
    private const float ForbiddenSlotCost = 10_000f;
    private const float UnreachableTowerCostPenalty = 1_000f;
    private const float SingleSoakerAllyOccupiedBonus = 250f;
    private const float SingleSoakerApproachSpeedThresholdYps = 4.5f;
    private const float SingleSoakerCommitBreakMarginSec = 0.5f;

    private sealed class StageState
    {
        public byte StageIndex;
        public uint ActiveRuleId;
        public bool Initialized;
        public float RuleStartSec;
        public float LastUpdateSec;
        public float TowerResolveAtSec;
        public int TowerCount;
        private readonly Vector2[] _towerAnchors = new Vector2[MaxSlots];
        public int StandardSelfSlot = -1;
        public int CommittedSelfSlot = -1;
        public int TotalSelfRebinds;
        public bool SelfLocked;
        public readonly float[] TabuUntilSec = new float[MaxSlots];
        public readonly ulong[] TrackedAllyIds = new ulong[MaxSize];
        public readonly ulong[] LastAssignedMemberIdBySlot = new ulong[MaxSlots];
        public readonly float[] AllySlotDwellSec = new float[MaxSize * MaxSlots];
        public readonly bool[] AllyOccupyingSlot = new bool[MaxSize * MaxSlots];

        public void Reset()
        {
            StageIndex = 0;
            ActiveRuleId = 0u;
            Initialized = false;
            RuleStartSec = 0f;
            LastUpdateSec = 0f;
            TowerResolveAtSec = 0f;
            TowerCount = 0;
            StandardSelfSlot = -1;
            CommittedSelfSlot = -1;
            TotalSelfRebinds = 0;
            SelfLocked = false;
            Array.Clear(TabuUntilSec);
            Array.Clear(TrackedAllyIds);
            Array.Clear(LastAssignedMemberIdBySlot);
            Array.Clear(AllySlotDwellSec);
            Array.Clear(AllyOccupyingSlot);
        }

        public void AlignTowers(in SlotAssignmentSpec rule, int count)
        {
            var unchanged = count == TowerCount;
            for (var s = 0; unchanged && s < count; s++)
                unchanged = _towerAnchors[s] == rule.Slots[s].AnchorXZ;
            if (unchanged)
                return;

            // Open towers can be removed or reordered between frames of the same wave.
            if (TowerCount > 0)
            {
                const float toleranceSq = 0.25f * 0.25f;
                const float unmatched = (MaxSlots + 1) * toleranceSq;
                var size = Math.Max(count, TowerCount);
                Span<float> costs = stackalloc float[size * size];
                costs.Fill(unmatched);
                for (var s = 0; s < count; s++)
                {
                    var anchor = rule.Slots[s].AnchorXZ;
                    for (var old = 0; old < TowerCount; old++)
                    {
                        var distanceSq = Vector2.DistanceSquared(anchor, _towerAnchors[old]);
                        if (distanceSq <= toleranceSq)
                            costs[s * size + old] = distanceSq;
                    }
                }

                // Match each previous tower at most once, preferring the nearest anchors.
                Span<int> previous = stackalloc int[size];
                SlotSolverAlgorithms.SolveHungarian(costs, size, previous);
                previous = previous[..count];
                for (var s = 0; s < count; s++)
                    if (costs[s * size + previous[s]] == unmatched)
                        previous[s] = -1;

                if (CommittedSelfSlot >= 0)
                    CommittedSelfSlot = previous.IndexOf(CommittedSelfSlot);
                if (StandardSelfSlot >= 0)
                    StandardSelfSlot = previous.IndexOf(StandardSelfSlot);
                RemapColumns(LastAssignedMemberIdBySlot, previous);
                RemapColumns(TabuUntilSec, previous);
                RemapColumns(AllySlotDwellSec, previous);
                RemapColumns(AllyOccupyingSlot, previous);
            }

            TowerCount = count;
            for (var s = 0; s < count; s++)
                _towerAnchors[s] = rule.Slots[s].AnchorXZ;
        }

        private static void RemapColumns<T>(T[] table, ReadOnlySpan<int> previous) where T : unmanaged
        {
            Span<T> original = stackalloc T[MaxSlots];
            for (var offset = 0; offset < table.Length; offset += MaxSlots)
            {
                var row = table.AsSpan(offset, MaxSlots);
                row.CopyTo(original);
                row.Clear();
                for (var s = 0; s < previous.Length; s++)
                    if (previous[s] >= 0)
                        row[s] = original[previous[s]];
            }
        }
    }

    private readonly StageState[] _stages;

    /// <summary>构造阶段与规则隔离的组合槽位求解器。</summary>
    public CombinatorialSlotSolver()
    {
        _stages = new StageState[MaxTrackedRules];
        for (var i = 0; i < MaxTrackedRules; i++)
            _stages[i] = new StageState();
    }

    /// <summary>重置全部追踪状态槽。</summary>
    public void ResetAllStages()
    {
        for (var i = 0; i < _stages.Length; i++)
            _stages[i].Reset();
    }

    /// <summary>仅重置指定阶段索引的全部状态槽（不影响其余阶段）。</summary>
    public void ResetStage(int stageIndex)
    {
        if ((uint)stageIndex >= MaxStages)
            return;
        for (var i = 0; i < _stages.Length; i++)
        {
            if (_stages[i].Initialized && _stages[i].StageIndex == stageIndex)
                _stages[i].Reset();
        }
    }

    /// <summary>读取指定阶段槽位的只读调试快照（零分配；同阶段多规则时返回最近更新者）。</summary>
    public bool TryGetStageDebugState(
        int stageIndex,
        float nowSec,
        out uint ruleId,
        out int selfSlot,
        out int standardSelfSlot,
        out bool selfLocked,
        out int totalSelfRebinds,
        out byte tabuMask) =>
        TryGetStageDebugState(stageIndex, 0u, nowSec, out ruleId, out selfSlot, out standardSelfSlot, out selfLocked, out totalSelfRebinds, out tabuMask);

    /// <summary>按 <c>(stageIndex, ruleId)</c> 读取指定规则槽位的只读调试快照（零分配；<paramref name="ruleIdFilter"/> 为 0 时匹配该阶段最近更新规则）。</summary>
    public bool TryGetStageDebugState(
        int stageIndex,
        uint ruleIdFilter,
        float nowSec,
        out uint ruleId,
        out int selfSlot,
        out int standardSelfSlot,
        out bool selfLocked,
        out int totalSelfRebinds,
        out byte tabuMask)
    {
        StageState? matched = null;
        if ((uint)stageIndex < MaxStages)
        {
            for (var i = 0; i < _stages.Length; i++)
            {
                var cand = _stages[i];
                if (!cand.Initialized || cand.StageIndex != stageIndex)
                    continue;
                if (ruleIdFilter != 0u && cand.ActiveRuleId != ruleIdFilter)
                    continue;
                if (matched is null || cand.LastUpdateSec >= matched.LastUpdateSec)
                    matched = cand;
            }
        }

        if (matched is null)
        {
            ruleId = 0u;
            selfSlot = -1;
            standardSelfSlot = -1;
            selfLocked = false;
            totalSelfRebinds = 0;
            tabuMask = 0;
            return false;
        }

        ruleId = matched.ActiveRuleId;
        selfSlot = matched.CommittedSelfSlot;
        standardSelfSlot = matched.StandardSelfSlot;
        selfLocked = matched.SelfLocked;
        totalSelfRebinds = matched.TotalSelfRebinds;
        byte mask = 0;
        for (var i = 0; i < MaxSize; i++)
        {
            if (nowSec < matched.TabuUntilSec[i])
                mask |= (byte)(1 << i);
        }

        tabuMask = mask;
        return true;
    }

    private StageState FindOrAllocateStageState(byte stageIdx, uint ruleId, float nowSec)
    {
        var freeIdx = -1;
        var staleSameStageIdx = -1;
        var staleSameStageSec = float.PositiveInfinity;
        var lruIdx = 0;
        var lruSec = float.PositiveInfinity;

        for (var i = 0; i < _stages.Length; i++)
        {
            var st = _stages[i];
            if (st.Initialized && st.StageIndex == stageIdx && st.ActiveRuleId == ruleId)
                return st;

            if (!st.Initialized)
            {
                if (freeIdx < 0)
                    freeIdx = i;
                continue;
            }

            if (st.StageIndex == stageIdx && (nowSec - st.LastUpdateSec) > 0.05f && st.LastUpdateSec < staleSameStageSec)
            {
                staleSameStageSec = st.LastUpdateSec;
                staleSameStageIdx = i;
            }

            if (st.LastUpdateSec < lruSec)
            {
                lruSec = st.LastUpdateSec;
                lruIdx = i;
            }
        }

        if (freeIdx >= 0)
            return _stages[freeIdx];
        if (staleSameStageIdx >= 0)
            return _stages[staleSameStageIdx];
        return _stages[lruIdx];
    }

    /// <summary>求解单个规则的 8 人槽位分配（按 <c>(StageIndex, RuleId)</c> 严格隔离运行态）。</summary>
    public SlotSolveResult Solve(
        in SlotAssignmentSpec rule,
        DutyStrategyRuntime strategy,
        ReadOnlySpan<SlotMemberState> members,
        float nowSec,
        float exitMarginSec = 0.2f)
    {
        var stageIdx = Math.Clamp((int)rule.StageIndex, 0, MaxStages - 1);
        var state = FindOrAllocateStageState((byte)stageIdx, rule.RuleId, nowSec);
        var slotCount = Math.Min((int)rule.SlotCount, MaxSlots);
        var memberCount = Math.Min(members.Length, MaxSize);
        var n = Math.Min(slotCount, memberCount);

        if (n <= 0)
            return EmptyResult(stageIdx);

        // An authored slot-level position commitment keeps its original commitments; otherwise single-soaker towers use live occupancy.
        var singleSoakers = rule.IsSingleSoakerTowerSet && !HasAuthoredSlotAssignments(in rule, slotCount);
        var isSingleSoakerTowerRule = !singleSoakers
            && rule.Mode != SlotAssignmentMode.RoleBalancedPairStack
            && !HasMultiSoakerSlot(in rule, slotCount)
            && IsSingleSoakerTowerRule(in rule, slotCount);
        var towerResolveAt = (singleSoakers || isSingleSoakerTowerRule) && float.IsFinite(rule.ResolveAtSec)
            ? rule.ResolveAtSec
            : 0f;
        // 规则切换、时间回退或承诺槽超出当前分配范围时，只重置本追踪槽。
        if (!state.Initialized || state.StageIndex != stageIdx || state.ActiveRuleId != rule.RuleId || nowSec < state.LastUpdateSec - 0.5f
            || singleSoakers != (state.TowerCount > 0)
            || (!singleSoakers && state.CommittedSelfSlot >= slotCount)
            || MathF.Abs(state.TowerResolveAtSec - towerResolveAt) > 0.15f)
        {
            state.Reset();
            state.StageIndex = (byte)stageIdx;
            state.ActiveRuleId = rule.RuleId;
            state.TowerResolveAtSec = towerResolveAt;
            state.Initialized = true;
            state.RuleStartSec = nowSec;
            state.LastUpdateSec = nowSec;
        }

        var dt = Math.Clamp(nowSec - state.LastUpdateSec, 0f, 0.5f);
        state.LastUpdateSec = nowSec;

        var elapsed = MathF.Max(0f, nowSec - state.RuleStartSec);
        var remaining = MathF.Max(0f, rule.ResolveAtSec - nowSec);
        var gatePhase = elapsed < StartupProtectionDurationSec && remaining > StartupMinRemainingSec
            ? RebindGatePhase.StartupProtection
            : (remaining <= MathF.Max(1.0f, exitMarginSec + 0.5f) ? RebindGatePhase.CommitLocked : RebindGatePhase.PassiveFillWindow);

        if (singleSoakers)
            return SolveSingleSoakerTowers(state, (byte)stageIdx, in rule, strategy, members[..memberCount], slotCount,
                gatePhase, nowSec, dt, remaining, exitMarginSec);

        if (rule.Mode == SlotAssignmentMode.RoleBalancedPairStack)
            return SolveRoleBalancedPairStack(state, (byte)stageIdx, in rule, strategy, members[..memberCount], slotCount, gatePhase);

        if (HasMultiSoakerSlot(in rule, slotCount))
            return SolveMultiSoakerCapacity(state, (byte)stageIdx, in rule, strategy, members[..memberCount], slotCount, gatePhase);

        // 全员候选筛选：保留全部合法存活队员（不按 slotCount 截断），确保 3 球/6 非坦等 slotCount < eligibleCount 场景全员参与竞争与占位追踪。
        Span<int> selectedIdx = stackalloc int[MaxSize];
        var selectedCount = 0;
        for (var i = 0; i < memberCount && selectedCount < MaxSize; i++)
        {
            ref readonly var candMem = ref members[i];
            var pSlot = candMem.PartySlotIndex >= 0 ? candMem.PartySlotIndex : i;
            var allowed = rule.AllowedPartyMask.IsEmpty || rule.AllowedPartyMask.Has(pSlot);
            if (allowed && candMem.IsAlive && !candMem.IsIncapacitated && !candMem.PositionUnavailable)
                selectedIdx[selectedCount++] = i;
        }
        // 若合法存活成员不足 slotCount，补入其余可用位置成员（仍在代价矩阵中赋 10_000f 惩罚）。
        for (var i = 0; i < memberCount && selectedCount < slotCount && selectedCount < MaxSize; i++)
        {
            if (members[i].PositionUnavailable)
                continue;
            var already = false;
            for (var k = 0; k < selectedCount; k++)
            {
                if (selectedIdx[k] == i) { already = true; break; }
            }
            if (!already)
                selectedIdx[selectedCount++] = i;
        }

        // 构造对齐后的工作成员切片与本机索引。
        Span<SlotMemberState> workMembers = stackalloc SlotMemberState[selectedCount];
        var selfIdx = -1;
        for (var m = 0; m < selectedCount; m++)
        {
            var origIdx = selectedIdx[m];
            workMembers[m] = members[origIdx];
            if (workMembers[m].IsSelf)
                selfIdx = m;
        }

        // 构建方阵代价矩阵（matrixSize = Max(slotCount, selectedCount)）：
        // 多余列为 0 代价虚拟未分配槽位，让全部合格成员同场竞争最小总代价；多余行为 0 代价虚拟成员。
        var matrixSize = Math.Max(slotCount, selectedCount);
        Span<float> costs = stackalloc float[matrixSize * matrixSize];
        costs.Clear();
        if (selectedCount < MaxSize)
            state.TrackedAllyIds.AsSpan(selectedCount).Clear();

        var singleSoakerReqDwell = 0f;
        if (isSingleSoakerTowerRule)
        {
            UpdateAllyDwell(state, workMembers, in rule, selfIdx, slotCount, dt, allowSingleSoakerInwardApproach: true);
            if (selfIdx >= 0)
            {
                singleSoakerReqDwell = strategy.GetAsymmetricYieldDwellSec(workMembers[selfIdx].PartyPosition);
                if (remaining <= StartupMinRemainingSec)
                    singleSoakerReqDwell *= 0.5f;
            }
        }

        for (var m = 0; m < selectedCount; m++)
        {
            ref readonly var mem = ref workMembers[m];
            var partyMaskSlot = mem.PartySlotIndex >= 0 ? mem.PartySlotIndex : selectedIdx[m];
            var allowedMember = rule.AllowedPartyMask.IsEmpty || rule.AllowedPartyMask.Has(partyMaskSlot);
            var ineligible = !allowedMember || !mem.IsAlive || mem.IsIncapacitated;
            for (var s = 0; s < slotCount; s++)
            {
                var cand = rule.Slots[s];
                if (ineligible || (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(partyMaskSlot)))
                {
                    costs[(m * matrixSize) + s] = ForbiddenSlotCost;
                    continue;
                }

                var cost = Vector2.Distance(mem.PositionXZ, cand.AnchorXZ);
                var disallowedPosition = cand.AllowedPositions != PartyPositionMask.None && mem.PartyPosition != PartyPosition.None &&
                    (cand.AllowedPositions & mem.PartyPosition.ToMask()) == PartyPositionMask.None;
                if (disallowedPosition)
                    cost += 500f;
                if (rule.IsSingleSoakerTowerSet && !disallowedPosition && float.IsFinite(remaining) && remaining > 0f)
                {
                    var edgeDist = MathF.Max(0f, cost - GoalSpec.ComputeSafeSoakRadius(cand.CoreRadiusYalms));
                    if (edgeDist > (remaining * mem.EffectiveMoveSpeed) + 0.5f)
                        cost += UnreachableTowerCostPenalty;
                }
                if (cand.PreferredPosition != PartyPosition.None && cand.PreferredPosition == mem.PartyPosition)
                    cost -= 25f;
                if (cand.Symbol != PairSymbol.None && mem.Symbol != PairSymbol.None)
                    cost += cand.Symbol == mem.Symbol ? -200f : 2_000f;
                if (cand.PairGroupId != 0 && mem.GroupTag != SlotGroupTag.None)
                    cost += (byte)mem.GroupTag == cand.PairGroupId ? -150f : 500f;
                if (cand.UptimeAffinity != SlotUptimeAffinity.Default)
                {
                    var affinityMatch = cand.UptimeAffinity switch
                    {
                        SlotUptimeAffinity.MeleeMaxUptime => mem.Role is JobRole.MeleeDps or JobRole.Tank,
                        SlotUptimeAffinity.CasterLowMove => mem.Role is JobRole.MagicDps or JobRole.Healer,
                        SlotUptimeAffinity.RangedFlex or SlotUptimeAffinity.OuterBait => mem.Role is JobRole.RangedDps or JobRole.MagicDps,
                        _ => false
                    };
                    if (affinityMatch)
                        cost -= 4f;
                }
                if (mem.Role is JobRole.MagicDps or JobRole.Healer && state.CommittedSelfSlot >= 0 && mem.IsSelf && s != state.CommittedSelfSlot)
                    cost += CasterRebindInertiaPenalty;
                if (mem.HasActiveStationAnchor)
                {
                    var stationR = mem.ActiveStationRadiusYalms > 0.05f ? mem.ActiveStationRadiusYalms : DefaultStationRadiusYalms;
                    if (Vector2.Distance(cand.AnchorXZ, mem.ActiveStationCenterXZ) > stationR)
                        cost += mem.StationLeavePenalty > 0f ? mem.StationLeavePenalty : DefaultStationLeavePenalty;
                }
                if (isSingleSoakerTowerRule && !mem.IsSelf && !disallowedPosition)
                {
                    var cellIdx = (m * MaxSlots) + s;
                    var allySettledInSlot = state.AllyOccupyingSlot[cellIdx]
                        && (state.CommittedSelfSlot < 0
                            || s != state.CommittedSelfSlot
                            || state.AllySlotDwellSec[cellIdx] >= singleSoakerReqDwell);
                    if (allySettledInSlot)
                        cost -= SingleSoakerAllyOccupiedBonus;
                }
                cost += strategy.GetRoleRank(mem.PartyPosition) * 0.01f;
                costs[(m * matrixSize) + s] = cost;
            }
        }

        Span<int> assign = stackalloc int[matrixSize];
        assign.Fill(-1);
        var totalCost = SlotSolverAlgorithms.SolveHungarian(costs, matrixSize, assign);
        if (!float.IsFinite(totalCost))
            return EmptyResult(stageIdx);

        var reason = SlotRebindReason.None;
        var didRebind = false;

        if (selfIdx >= 0)
        {
            var rawSolvedSelfSlot = assign[selfIdx];
            var solvedSelfSlot = (uint)rawSolvedSelfSlot < (uint)slotCount
                && costs[(selfIdx * matrixSize) + rawSolvedSelfSlot] < ForbiddenSlotCost
                ? rawSolvedSelfSlot
                : -1;
            if (state.CommittedSelfSlot >= 0
                && (state.CommittedSelfSlot >= slotCount
                    || costs[(selfIdx * matrixSize) + state.CommittedSelfSlot] >= ForbiddenSlotCost))
            {
                state.CommittedSelfSlot = solvedSelfSlot;
                if (solvedSelfSlot >= 0)
                {
                    state.TotalSelfRebinds++;
                    didRebind = true;
                    reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                }
                else
                {
                    state.SelfLocked = false;
                }
            }
            else if (state.CommittedSelfSlot < 0)
            {
                if (solvedSelfSlot >= 0)
                {
                    state.StandardSelfSlot = solvedSelfSlot;
                    state.CommittedSelfSlot = solvedSelfSlot;
                    reason = SlotRebindReason.InitialAssignment;
                }
            }
            else
            {
                var curSlot = state.CommittedSelfSlot;
                if (!isSingleSoakerTowerRule && gatePhase == RebindGatePhase.PassiveFillWindow)
                    UpdateAllyDwell(state, workMembers, rule, selfIdx, slotCount, dt);

                var curSlotDist = rule.IsSingleSoakerTowerSet
                    ? MathF.Max(
                        0f,
                        Vector2.Distance(workMembers[selfIdx].PositionXZ, rule.Slots[curSlot].AnchorXZ)
                            - GoalSpec.ComputeSafeSoakRadius(rule.Slots[curSlot].CoreRadiusYalms))
                    : 0f;
                var curSlotUnreachable = rule.IsSingleSoakerTowerSet
                    && float.IsFinite(remaining)
                    && curSlotDist > 0.05f
                    && (curSlotDist / workMembers[selfIdx].EffectiveMoveSpeed) > remaining;

                if (gatePhase == RebindGatePhase.CommitLocked)
                {
                    var brokeLockForSingleSoakerYield = false;
                    if ((isSingleSoakerTowerRule || curSlotUnreachable)
                        && solvedSelfSlot >= 0
                        && solvedSelfSlot != curSlot
                        && nowSec >= state.TabuUntilSec[solvedSelfSlot]
                        && !IsSlotOccupiedByEligibleAlly(state, workMembers, selectedIdx[..selectedCount], in rule, selfIdx, solvedSelfSlot))
                    {
                        var usurped = isSingleSoakerTowerRule && CheckAllyOccupyingSlot(
                            state, workMembers, selectedIdx[..selectedCount], in rule, selfIdx, curSlot, singleSoakerReqDwell,
                            requireSlotEligibility: true,
                            out _, out _);
                        if (usurped || curSlotUnreachable)
                        {
                            var targetDist = MathF.Max(
                                0f,
                                Vector2.Distance(workMembers[selfIdx].PositionXZ, rule.Slots[solvedSelfSlot].AnchorXZ)
                                    - GoalSpec.ComputeSafeSoakRadius(rule.Slots[solvedSelfSlot].CoreRadiusYalms));
                            var travelTime = targetDist / workMembers[selfIdx].EffectiveMoveSpeed;
                            if (remaining > travelTime + SingleSoakerCommitBreakMarginSec)
                            {
                                CommitRebind(state, curSlot, solvedSelfSlot, nowSec);
                                state.SelfLocked = false;
                                didRebind = true;
                                reason = usurped
                                    ? SlotRebindReason.AllyConfirmedOccupancyFill
                                    : SlotRebindReason.TowerOccupancyChanged;
                                brokeLockForSingleSoakerYield = true;
                            }
                        }
                    }

                    if (!brokeLockForSingleSoakerYield)
                    {
                        state.SelfLocked = true;
                        reason = SlotRebindReason.BlockedByCommitLock;
                    }
                }
                else if (solvedSelfSlot != curSlot)
                {
                    var targetUnreachableFallback = curSlotUnreachable
                        && solvedSelfSlot >= 0
                        && nowSec >= state.TabuUntilSec[solvedSelfSlot]
                        && !IsSlotOccupiedByEligibleAlly(state, workMembers, selectedIdx[..selectedCount], in rule, selfIdx, solvedSelfSlot);
                    if (targetUnreachableFallback)
                    {
                        var targetDist = MathF.Max(
                            0f,
                            Vector2.Distance(workMembers[selfIdx].PositionXZ, rule.Slots[solvedSelfSlot].AnchorXZ)
                                - GoalSpec.ComputeSafeSoakRadius(rule.Slots[solvedSelfSlot].CoreRadiusYalms));
                        if ((targetDist / workMembers[selfIdx].EffectiveMoveSpeed) + exitMarginSec <= remaining)
                        {
                            CommitRebind(state, curSlot, solvedSelfSlot, nowSec);
                            didRebind = true;
                            reason = SlotRebindReason.TowerOccupancyChanged;
                        }
                        else
                        {
                            targetUnreachableFallback = false;
                        }
                    }

                    // MECH-031：仅当 solvedSelfSlot 原归属者已阵亡（或无人持有）时才允许立即补位，防止任意队友阵亡触发与存活队友互换。
                    var targetSlotVacatedByDeath = !targetUnreachableFallback && solvedSelfSlot >= 0 && IsSlotVacatedByDeadAlly(state, members[..memberCount], solvedSelfSlot);
                    if (targetUnreachableFallback)
                    {
                        // 已因原承诺塔运动学不可达切向可达空塔。
                    }
                    else if (gatePhase == RebindGatePhase.StartupProtection)
                    {
                        if (targetSlotVacatedByDeath && nowSec >= state.TabuUntilSec[solvedSelfSlot])
                        {
                            CommitRebind(state, curSlot, solvedSelfSlot, nowSec);
                            didRebind = true;
                            reason = SlotRebindReason.AllyDiedImmediateFill;
                        }
                        else
                        {
                            reason = SlotRebindReason.BlockedByStartupProtection;
                        }
                    }
                    else
                    {
                        var reqDwell = isSingleSoakerTowerRule
                            ? singleSoakerReqDwell
                            : strategy.GetAsymmetricYieldDwellSec(workMembers[selfIdx].PartyPosition)
                              + (workMembers[selfIdx].IsCasting || workMembers[selfIdx].HasActiveStationAnchor
                                  ? CasterYieldDwellBonusSec
                                  : 0f);
                        var usurped = CheckAllyOccupyingSlot(
                            state, workMembers, selectedIdx[..selectedCount], in rule, selfIdx, curSlot, reqDwell,
                            requireSlotEligibility: isSingleSoakerTowerRule,
                            out var passThrough, out var lowDwell);
                        var targetDist = solvedSelfSlot >= 0
                            ? Vector2.Distance(workMembers[selfIdx].PositionXZ, rule.Slots[solvedSelfSlot].AnchorXZ)
                            : 0f;
                        if (isSingleSoakerTowerRule && solvedSelfSlot >= 0)
                            targetDist = MathF.Max(0f, targetDist - GoalSpec.ComputeSafeSoakRadius(rule.Slots[solvedSelfSlot].CoreRadiusYalms));
                        var reachOk = solvedSelfSlot < 0
                            || ((targetDist / workMembers[selfIdx].EffectiveMoveSpeed) + exitMarginSec) <= (remaining - MinEmptySlotReachMarginSec);

                        if (solvedSelfSlot >= 0 && nowSec < state.TabuUntilSec[solvedSelfSlot])
                            reason = SlotRebindReason.BlockedByTabuLock;
                        else if (passThrough)
                            reason = SlotRebindReason.RejectedHighSpeedPassThrough;
                        else if (lowDwell)
                            reason = SlotRebindReason.RejectedInsufficientDwell;
                        else if ((usurped || targetSlotVacatedByDeath) && !reachOk)
                            reason = SlotRebindReason.RejectedInsufficientReachMargin;
                        else if (usurped)
                        {
                            CommitRebind(state, curSlot, solvedSelfSlot, nowSec);
                            didRebind = true;
                            reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                        }
                        else if (targetSlotVacatedByDeath)
                        {
                            CommitRebind(state, curSlot, solvedSelfSlot, nowSec);
                            didRebind = true;
                            reason = SlotRebindReason.AllyDiedImmediateFill;
                        }
                    }
                }
            }
            if (state.CommittedSelfSlot >= 0 && solvedSelfSlot != state.CommittedSelfSlot)
            {
                // 门控拒绝换位时固定本机槽位，重新求解队友分配，避免两人占同一槽。
                var selfCosts = costs.Slice(selfIdx * matrixSize, matrixSize);
                var committedCost = selfCosts[state.CommittedSelfSlot];
                selfCosts.Fill(float.PositiveInfinity);
                selfCosts[state.CommittedSelfSlot] = committedCost;
                totalCost = SlotSolverAlgorithms.SolveHungarian(costs, matrixSize, assign);
                if (!float.IsFinite(totalCost))
                    return EmptyResult(stageIdx);
            }
        }

        // 记录本帧各槽位归属成员，供下一帧判断槽位是否真正因原主阵亡而空出（MECH-031）。
        Array.Clear(state.LastAssignedMemberIdBySlot);
        var entries = default(SlotAssignmentEntryBuffer8);
        var entryCount = 0;
        for (var i = 0; i < selectedCount; i++)
        {
            var sIdx = assign[i];
            if ((uint)sIdx >= (uint)slotCount || costs[(i * matrixSize) + sIdx] >= ForbiddenSlotCost)
                continue;
            state.LastAssignedMemberIdBySlot[sIdx] = workMembers[i].EntityId;
            var anchor = rule.Slots[sIdx].AnchorXZ;
            entries[entryCount++] = new SlotAssignmentEntry
            {
                EntityId = workMembers[i].EntityId,
                SlotIndex = sIdx,
                AnchorXZ = anchor,
                StageIndex = (byte)stageIdx,
                IsLocked = workMembers[i].IsSelf && state.SelfLocked
            };
        }

        var selfSlotFinal = selfIdx >= 0 ? state.CommittedSelfSlot : -1;
        var selfAnchor = (uint)selfSlotFinal < (uint)slotCount ? rule.Slots[selfSlotFinal].AnchorXZ : Vector2.Zero;

        return new SlotSolveResult(entries, entryCount, SlotSolveMode.HungarianIndependent, gatePhase, reason,
            didRebind, state.SelfLocked, selfSlotFinal, state.StandardSelfSlot, selfAnchor,
            state.TotalSelfRebinds, totalCost, (byte)stageIdx);
    }

    private static bool HasAuthoredSlotAssignments(in SlotAssignmentSpec rule, int slotCount)
    {
        for (var s = 0; s < slotCount; s++)
        {
            var slot = rule.Slots[s];
            if (slot.PreferredPosition != PartyPosition.None)
                return true;
            if (slot.AllowedPositions != PartyPositionMask.None && slot.AllowedPositions != PartyPositionMask.All)
                return true;
        }
        return false;
    }

    private static bool HasMultiSoakerSlot(in SlotAssignmentSpec rule, int slotCount)
    {
        for (var s = 0; s < slotCount; s++)
        {
            var slot = rule.Slots[s];
            if (slot.MinSoakers > 1 || slot.MaxSoakers > 1)
                return true;
        }
        return false;
    }

    private static bool IsSingleSoakerTowerRule(in SlotAssignmentSpec rule, int slotCount)
    {
        if (rule.IsSingleSoakerTowerSet)
            return true;
        for (var s = 0; s < slotCount; s++)
        {
            if (rule.Slots[s].MaxSoakers == 1)
                return true;
        }
        return false;
    }

    private static bool IsEligibleForSlot(
        in SlotAssignmentSpec rule,
        in SlotCandidateSpec cand,
        in SlotMemberState mem,
        int partyMaskSlot)
    {
        if (!mem.IsAlive || mem.IsIncapacitated || mem.PositionUnavailable)
            return false;
        if (!rule.AllowedPartyMask.IsEmpty && !rule.AllowedPartyMask.Has(partyMaskSlot))
            return false;
        if (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(partyMaskSlot))
            return false;
        if (cand.AllowedPositions != PartyPositionMask.None && mem.PartyPosition != PartyPosition.None
            && (cand.AllowedPositions & mem.PartyPosition.ToMask()) == PartyPositionMask.None)
            return false;
        return true;
    }

    private static SlotSolveResult SolveMultiSoakerCapacity(
        StageState state,
        byte stageIndex,
        in SlotAssignmentSpec rule,
        DutyStrategyRuntime strategy,
        ReadOnlySpan<SlotMemberState> members,
        int slotCount,
        RebindGatePhase gatePhase)
    {
        Span<int> eligibleIdx = stackalloc int[MaxSize];
        var eligibleCount = 0;
        for (var i = 0; i < members.Length && eligibleCount < MaxSize; i++)
        {
            ref readonly var m = ref members[i];
            var pSlot = m.PartySlotIndex >= 0 ? m.PartySlotIndex : i;
            var allowed = rule.AllowedPartyMask.IsEmpty || rule.AllowedPartyMask.Has(pSlot);
            if (!allowed || !m.IsAlive || m.IsIncapacitated || m.PositionUnavailable)
                continue;
            eligibleIdx[eligibleCount++] = i;
        }

        if (eligibleCount == 0)
            return EmptyResult(stageIndex);

        Span<int> minCap = stackalloc int[slotCount];
        Span<int> maxCap = stackalloc int[slotCount];
        Span<int> allocated = stackalloc int[slotCount];
        allocated.Clear();
        for (var s = 0; s < slotCount; s++)
        {
            var slot = rule.Slots[s];
            var minS = Math.Clamp((int)slot.MinSoakers, 1, MaxSize);
            var maxS = slot.MaxSoakers > 0 ? Math.Clamp((int)slot.MaxSoakers, minS, MaxSize) : minS;
            minCap[s] = minS;
            maxCap[s] = maxS;
        }

        Span<int> virtualToSlot = stackalloc int[MaxSize];
        Span<bool> virtualIsOptional = stackalloc bool[MaxSize];
        var vCount = 0;

        // 第一轮：按 vital 优先轮转铺满各槽位的 MinSoakers 必踩名额（上限 8）。
        for (var vitalPass = 0; vitalPass < 2 && vCount < MaxSize; vitalPass++)
        {
            var wantVital = vitalPass == 0;
            bool added;
            do
            {
                added = false;
                for (var s = 0; s < slotCount && vCount < MaxSize; s++)
                {
                    if (rule.Slots[s].IsVitalSlot != wantVital || allocated[s] >= minCap[s])
                        continue;
                    virtualToSlot[vCount] = s;
                    virtualIsOptional[vCount] = false;
                    vCount++;
                    allocated[s]++;
                    added = true;
                }
            }
            while (added);
        }

        // 第二轮：若合格人数多于最小名额总和，轮转补足 MaxSoakers 可选名额。
        if (vCount < eligibleCount && vCount < MaxSize)
        {
            bool added;
            do
            {
                added = false;
                for (var s = 0; s < slotCount && vCount < eligibleCount && vCount < MaxSize; s++)
                {
                    if (allocated[s] >= maxCap[s])
                        continue;
                    virtualToSlot[vCount] = s;
                    virtualIsOptional[vCount] = true;
                    vCount++;
                    allocated[s]++;
                    added = true;
                }
            }
            while (added);
        }

        if (vCount == 0)
            return EmptyResult(stageIndex);

        var matrixSize = Math.Max(vCount, eligibleCount);
        Span<float> costs = stackalloc float[matrixSize * matrixSize];
        costs.Clear();

        var selfEligibleIdx = -1;
        for (var e = 0; e < eligibleCount; e++)
        {
            ref readonly var mem = ref members[eligibleIdx[e]];
            if (mem.IsSelf)
                selfEligibleIdx = e;
            var pSlot = mem.PartySlotIndex >= 0 ? mem.PartySlotIndex : eligibleIdx[e];
            var posBit = mem.PartyPosition != PartyPosition.None ? mem.PartyPosition.ToMask() : PartyPositionMask.None;
            for (var v = 0; v < vCount; v++)
            {
                var s = virtualToSlot[v];
                var cand = rule.Slots[s];
                if (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(pSlot))
                {
                    costs[(e * matrixSize) + v] = ForbiddenSlotCost;
                    continue;
                }

                var cost = Vector2.Distance(mem.PositionXZ, cand.AnchorXZ);
                if (cand.AllowedPositions != PartyPositionMask.None && posBit != PartyPositionMask.None
                    && (cand.AllowedPositions & posBit) == PartyPositionMask.None)
                    cost += 500f;
                if (cand.PreferredPosition != PartyPosition.None && cand.PreferredPosition == mem.PartyPosition)
                    cost -= 25f;
                if (virtualIsOptional[v])
                    cost += 50f;
                if (mem.IsSelf && state.CommittedSelfSlot == s)
                    cost -= 1.5f;
                cost += strategy.GetRoleRank(mem.PartyPosition) * 0.01f;
                costs[(e * matrixSize) + v] = cost;
            }
        }

        Span<int> assign = stackalloc int[matrixSize];
        assign.Fill(-1);
        var totalCost = SlotSolverAlgorithms.SolveHungarian(costs, matrixSize, assign);
        if (!float.IsFinite(totalCost))
            return EmptyResult(stageIndex);

        Span<int> slotCounts = stackalloc int[slotCount];
        slotCounts.Clear();
        Span<int> memberSlot = stackalloc int[eligibleCount];
        memberSlot.Fill(-1);
        for (var e = 0; e < eligibleCount; e++)
        {
            var v = assign[e];
            if ((uint)v < (uint)vCount && costs[(e * matrixSize) + v] < ForbiddenSlotCost)
            {
                var s = virtualToSlot[v];
                memberSlot[e] = s;
                slotCounts[s]++;
            }
        }

        var reason = SlotRebindReason.None;
        var didRebind = false;
        var selfSlotFinal = -1;
        if (selfEligibleIdx >= 0)
        {
            var solvedSelfSlot = memberSlot[selfEligibleIdx];
            ref readonly var selfMem = ref members[eligibleIdx[selfEligibleIdx]];
            var selfPartySlot = selfMem.PartySlotIndex >= 0 ? selfMem.PartySlotIndex : eligibleIdx[selfEligibleIdx];
            var selfPosBit = selfMem.PartyPosition != PartyPosition.None ? selfMem.PartyPosition.ToMask() : PartyPositionMask.None;

            if (state.CommittedSelfSlot < 0)
            {
                if (solvedSelfSlot >= 0)
                {
                    state.StandardSelfSlot = solvedSelfSlot;
                    state.CommittedSelfSlot = solvedSelfSlot;
                    reason = SlotRebindReason.InitialAssignment;
                }
            }
            else if (state.CommittedSelfSlot >= slotCount)
            {
                state.CommittedSelfSlot = solvedSelfSlot;
                if (solvedSelfSlot >= 0)
                {
                    state.TotalSelfRebinds++;
                    didRebind = true;
                    reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                }
            }
            else
            {
                var curSlot = state.CommittedSelfSlot;
                var curCand = rule.Slots[curSlot];
                var curForbidden = !curCand.ForbiddenPartyMask.IsEmpty && curCand.ForbiddenPartyMask.Has(selfPartySlot);
                var curDisallowed = curCand.AllowedPositions != PartyPositionMask.None
                    && selfPosBit != PartyPositionMask.None
                    && (curCand.AllowedPositions & selfPosBit) == PartyPositionMask.None;

                if (curForbidden || curDisallowed)
                {
                    state.CommittedSelfSlot = solvedSelfSlot;
                    if (solvedSelfSlot >= 0)
                    {
                        state.TotalSelfRebinds++;
                        didRebind = true;
                        reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                    }
                    else
                    {
                        state.SelfLocked = false;
                    }
                }
                else if (solvedSelfSlot >= 0 && solvedSelfSlot != curSlot)
                {
                    if (gatePhase == RebindGatePhase.CommitLocked)
                    {
                        state.SelfLocked = true;
                        reason = SlotRebindReason.BlockedByCommitLock;
                    }
                    else if (gatePhase == RebindGatePhase.StartupProtection)
                    {
                        reason = SlotRebindReason.BlockedByStartupProtection;
                    }
                    else if (slotCounts[curSlot] >= minCap[curSlot] && slotCounts[solvedSelfSlot] <= minCap[solvedSelfSlot])
                    {
                        state.CommittedSelfSlot = solvedSelfSlot;
                        state.TotalSelfRebinds++;
                        didRebind = true;
                        reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                    }
                }
            }

            selfSlotFinal = state.CommittedSelfSlot;
            if (selfSlotFinal >= 0 && selfSlotFinal < slotCount)
                memberSlot[selfEligibleIdx] = selfSlotFinal;
        }

        var entries = default(SlotAssignmentEntryBuffer8);
        var entryCount = 0;
        for (var e = 0; e < eligibleCount; e++)
        {
            var sIdx = memberSlot[e];
            if ((uint)sIdx >= (uint)slotCount)
                continue;
            ref readonly var mem = ref members[eligibleIdx[e]];
            entries[entryCount++] = new SlotAssignmentEntry
            {
                EntityId = mem.EntityId,
                SlotIndex = sIdx,
                AnchorXZ = rule.Slots[sIdx].AnchorXZ,
                StageIndex = stageIndex,
                IsLocked = mem.IsSelf && state.SelfLocked
            };
        }

        var selfAnchor = (uint)selfSlotFinal < (uint)slotCount ? rule.Slots[selfSlotFinal].AnchorXZ : Vector2.Zero;
        return new SlotSolveResult(entries, entryCount, SlotSolveMode.HungarianIndependent, gatePhase, reason,
            didRebind, state.SelfLocked, selfSlotFinal, state.StandardSelfSlot, selfAnchor,
            state.TotalSelfRebinds, totalCost, stageIndex);
    }

    private static SlotSolveResult SolveRoleBalancedPairStack(
        StageState state,
        byte stageIndex,
        in SlotAssignmentSpec rule,
        DutyStrategyRuntime strategy,
        ReadOnlySpan<SlotMemberState> members,
        int slotCount,
        RebindGatePhase gatePhase)
    {
        Span<int> eligibleIdx = stackalloc int[MaxSize];
        var eligibleCount = 0;
        for (var i = 0; i < members.Length && eligibleCount < MaxSize; i++)
        {
            ref readonly var m = ref members[i];
            var pSlot = m.PartySlotIndex >= 0 ? m.PartySlotIndex : i;
            var allowed = rule.AllowedPartyMask.IsEmpty || rule.AllowedPartyMask.Has(pSlot);
            if (!allowed || !m.IsAlive || m.IsIncapacitated || m.PositionUnavailable)
                continue;
            eligibleIdx[eligibleCount++] = i;
        }

        if (eligibleCount == 0)
            return EmptyResult(stageIndex);

        Span<int> assignedSlot = stackalloc int[MaxSize];
        assignedSlot.Fill(-1);
        Span<int> slotCounts = stackalloc int[slotCount];
        slotCounts.Clear();

        // 1. 优先严格按 AllowedPositions 轻锐/职能掩码分配（高于距离与黑魔纹 StationLeavePenalty）。
        var unmatchedCount = 0;
        Span<int> unmatchedOrder = stackalloc int[MaxSize];
        for (var e = 0; e < eligibleCount; e++)
        {
            var mIdx = eligibleIdx[e];
            ref readonly var mem = ref members[mIdx];
            var pSlot = mem.PartySlotIndex >= 0 ? mem.PartySlotIndex : mIdx;
            var posBit = mem.PartyPosition != PartyPosition.None ? mem.PartyPosition.ToMask() : PartyPositionMask.None;

            var bestRestrictedSlot = -1;
            var bestRestrictedCost = float.PositiveInfinity;
            if (posBit != PartyPositionMask.None)
            {
                for (var s = 0; s < slotCount; s++)
                {
                    var cand = rule.Slots[s];
                    if (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(pSlot))
                        continue;
                    if (cand.AllowedPositions == PartyPositionMask.None || cand.AllowedPositions == PartyPositionMask.All)
                        continue;
                    if ((cand.AllowedPositions & posBit) == PartyPositionMask.None)
                        continue;

                    var cost = Vector2.Distance(mem.PositionXZ, cand.AnchorXZ);
                    if (!float.IsFinite(cost))
                        continue;
                    if (cand.PreferredPosition != PartyPosition.None && cand.PreferredPosition == mem.PartyPosition)
                        cost -= 25f;
                    if (cost < bestRestrictedCost)
                    {
                        bestRestrictedCost = cost;
                        bestRestrictedSlot = s;
                    }
                }
            }

            if (bestRestrictedSlot >= 0)
            {
                assignedSlot[e] = bestRestrictedSlot;
                slotCounts[bestRestrictedSlot]++;
            }
            else
            {
                unmatchedOrder[unmatchedCount++] = e;
            }
        }

        // 2. 未命中显式分组掩码的成员，按职能排序 + 距离均衡分配到上限 ceil(eligible / slotCount) 的槽位。
        if (unmatchedCount > 0)
        {
            for (var i = 1; i < unmatchedCount; i++)
            {
                var keyE = unmatchedOrder[i];
                ref readonly var keyMem = ref members[eligibleIdx[keyE]];
                var keyRank = strategy.GetRoleRank(keyMem.PartyPosition);
                var keyId = keyMem.EntityId;
                var j = i - 1;
                while (j >= 0)
                {
                    ref readonly var prevMem = ref members[eligibleIdx[unmatchedOrder[j]]];
                    var prevRank = strategy.GetRoleRank(prevMem.PartyPosition);
                    if (prevRank < keyRank || (prevRank == keyRank && prevMem.EntityId <= keyId))
                        break;
                    unmatchedOrder[j + 1] = unmatchedOrder[j];
                    j--;
                }
                unmatchedOrder[j + 1] = keyE;
            }

            var targetCap = (eligibleCount + slotCount - 1) / slotCount;
            Span<int> slotCap = stackalloc int[slotCount];
            for (var s = 0; s < slotCount; s++)
            {
                slotCap[s] = rule.Slots[s].MaxSoakers > 0
                    ? Math.Min(MaxSize, (int)rule.Slots[s].MaxSoakers)
                    : targetCap;
            }

            for (var u = 0; u < unmatchedCount; u++)
            {
                var e = unmatchedOrder[u];
                var mIdx = eligibleIdx[e];
                ref readonly var mem = ref members[mIdx];
                var pSlot = mem.PartySlotIndex >= 0 ? mem.PartySlotIndex : mIdx;
                var posBit = mem.PartyPosition != PartyPosition.None ? mem.PartyPosition.ToMask() : PartyPositionMask.None;

                var bestSlot = -1;
                var bestCost = float.PositiveInfinity;
                for (var pass = 0; pass < 2 && bestSlot < 0; pass++)
                {
                    var enforceCap = pass == 0;
                    for (var s = 0; s < slotCount; s++)
                    {
                        var cand = rule.Slots[s];
                        if (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(pSlot))
                            continue;
                        if (enforceCap && slotCounts[s] >= slotCap[s])
                            continue;

                        var cost = Vector2.Distance(mem.PositionXZ, cand.AnchorXZ);
                        if (!float.IsFinite(cost))
                            continue;
                        if (cand.AllowedPositions != PartyPositionMask.None && posBit != PartyPositionMask.None
                            && (cand.AllowedPositions & posBit) == PartyPositionMask.None)
                            cost += 500f;
                        if (cand.PreferredPosition != PartyPosition.None && cand.PreferredPosition == mem.PartyPosition)
                            cost -= 25f;
                        if (cost < bestCost)
                        {
                            bestCost = cost;
                            bestSlot = s;
                        }
                    }
                }

                if (bestSlot >= 0)
                {
                    assignedSlot[e] = bestSlot;
                    slotCounts[bestSlot]++;
                }
            }
        }

        var selfEligibleIdx = -1;
        for (var e = 0; e < eligibleCount; e++)
        {
            if (members[eligibleIdx[e]].IsSelf)
            {
                selfEligibleIdx = e;
                break;
            }
        }

        var reason = SlotRebindReason.None;
        var didRebind = false;
        var selfSlotFinal = -1;

        if (selfEligibleIdx >= 0)
        {
            var solvedSelfSlot = assignedSlot[selfEligibleIdx];
            ref readonly var selfMem = ref members[eligibleIdx[selfEligibleIdx]];
            var selfPosBit = selfMem.PartyPosition != PartyPosition.None ? selfMem.PartyPosition.ToMask() : PartyPositionMask.None;

            if (state.CommittedSelfSlot < 0)
            {
                if (solvedSelfSlot >= 0)
                {
                    state.StandardSelfSlot = solvedSelfSlot;
                    state.CommittedSelfSlot = solvedSelfSlot;
                    reason = SlotRebindReason.InitialAssignment;
                }
            }
            else if (state.CommittedSelfSlot >= slotCount)
            {
                state.CommittedSelfSlot = solvedSelfSlot;
                if (solvedSelfSlot >= 0)
                {
                    state.TotalSelfRebinds++;
                    didRebind = true;
                    reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                }
            }
            else if (solvedSelfSlot != state.CommittedSelfSlot)
            {
                var curSlot = state.CommittedSelfSlot;
                var curCand = rule.Slots[curSlot];
                var selfPartySlot = selfMem.PartySlotIndex >= 0 ? selfMem.PartySlotIndex : eligibleIdx[selfEligibleIdx];
                var curForbidden = !curCand.ForbiddenPartyMask.IsEmpty && curCand.ForbiddenPartyMask.Has(selfPartySlot);
                var curDisallowed = curCand.AllowedPositions != PartyPositionMask.None
                    && selfPosBit != PartyPositionMask.None
                    && (curCand.AllowedPositions & selfPosBit) == PartyPositionMask.None;
                if (curForbidden || curDisallowed)
                {
                    state.CommittedSelfSlot = solvedSelfSlot;
                    if (solvedSelfSlot >= 0)
                    {
                        state.TotalSelfRebinds++;
                        didRebind = true;
                        reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                    }
                    else
                    {
                        state.SelfLocked = false;
                    }
                }
                else if (solvedSelfSlot >= 0)
                {
                    if (gatePhase == RebindGatePhase.CommitLocked)
                    {
                        state.SelfLocked = true;
                        reason = SlotRebindReason.BlockedByCommitLock;
                    }
                    else if (gatePhase == RebindGatePhase.StartupProtection)
                    {
                        reason = SlotRebindReason.BlockedByStartupProtection;
                    }
                    else if (gatePhase == RebindGatePhase.PassiveFillWindow
                        && slotCounts[solvedSelfSlot] <= 1
                        && slotCounts[curSlot] >= 1)
                    {
                        state.CommittedSelfSlot = solvedSelfSlot;
                        state.TotalSelfRebinds++;
                        didRebind = true;
                        reason = SlotRebindReason.AllyConfirmedOccupancyFill;
                    }
                }
            }

            selfSlotFinal = state.CommittedSelfSlot;
            if (selfSlotFinal >= 0)
                assignedSlot[selfEligibleIdx] = selfSlotFinal;
        }

        var entries = default(SlotAssignmentEntryBuffer8);
        var entryCount = 0;
        var totalCost = 0f;
        for (var e = 0; e < eligibleCount; e++)
        {
            var sIdx = assignedSlot[e];
            if ((uint)sIdx >= (uint)slotCount)
                continue;
            ref readonly var mem = ref members[eligibleIdx[e]];
            var anchor = rule.Slots[sIdx].AnchorXZ;
            var d = Vector2.Distance(mem.PositionXZ, anchor);
            if (float.IsFinite(d))
                totalCost += d;
            entries[entryCount++] = new SlotAssignmentEntry
            {
                EntityId = mem.EntityId,
                SlotIndex = sIdx,
                AnchorXZ = anchor,
                StageIndex = stageIndex,
                IsLocked = mem.IsSelf && state.SelfLocked
            };
        }

        var selfAnchor = (uint)selfSlotFinal < (uint)slotCount ? rule.Slots[selfSlotFinal].AnchorXZ : Vector2.Zero;
        return new SlotSolveResult(entries, entryCount, SlotSolveMode.HungarianIndependent, gatePhase, reason,
            didRebind, state.SelfLocked, selfSlotFinal, state.StandardSelfSlot, selfAnchor,
            state.TotalSelfRebinds, totalCost, stageIndex);
    }

    private static SlotSolveResult SolveSingleSoakerTowers(
        StageState state, byte stageIndex, in SlotAssignmentSpec rule, DutyStrategyRuntime strategy, ReadOnlySpan<SlotMemberState> members,
        int slotCount, RebindGatePhase phase, float nowSec, float dt, float remaining, float exitMarginSec)
    {
        state.AlignTowers(in rule, slotCount);

        // Pad the smaller side so an eight-player party can compete for two towers.
        const float unavailable = 10_000f;
        const float covered = 1_000f;
        var size = Math.Max(members.Length, slotCount);
        Span<float> costs = stackalloc float[size * size];
        costs.Fill(unavailable);
        Span<int> rows = stackalloc int[members.Length];
        Span<int> columns = stackalloc int[slotCount];
        OrderTowerInputs(in rule, members, rows, columns);
        UpdateAllyDwell(state, members, in rule, -1, slotCount, dt);

        for (var row = 0; row < rows.Length; row++)
        {
            var m = rows[row];
            ref readonly var member = ref members[m];
            var partySlot = member.PartySlotIndex >= 0 ? member.PartySlotIndex : m;
            if (member.PositionUnavailable || !member.IsAlive || member.IsIncapacitated || !rule.AllowedPartyMask.Has(partySlot))
            {
                state.TrackedAllyIds[m] = 0;
                continue;
            }

            // Only replacements need the extra travel margin. Keep final edge corrections until resolution.
            var fillReach = MathF.Max(0f, remaining - exitMarginSec - MinEmptySlotReachMarginSec) * member.EffectiveMoveSpeed;
            var committedReach = remaining > 0f
                ? MathF.Max(TowerEdgeToleranceYalms, (remaining - exitMarginSec) * member.EffectiveMoveSpeed)
                : 0f;
            var passing = member.VelocityXZ.LengthSquared() > PassThroughSpeedThresholdYps * PassThroughSpeedThresholdYps;
            var assigned = member.EntityId != 0 && state.LastAssignedMemberIdBySlot.AsSpan(0, slotCount).Contains(member.EntityId);
            for (var col = 0; col < columns.Length; col++)
            {
                var s = columns[col];
                var slot = rule.Slots[s];
                var dist = Vector2.Distance(member.PositionXZ, slot.AnchorXZ);
                var previous = state.LastAssignedMemberIdBySlot[s];
                var incumbent = previous != 0 && previous == member.EntityId;
                var reach = incumbent ? committedReach : fillReach;
                if (slot.ForbiddenPartyMask.Has(partySlot) || !float.IsFinite(dist) || dist > slot.CoreRadiusYalms + reach)
                    continue;

                var cost = dist + strategy.GetRoleRank(member.PartyPosition) * 0.01f;
                var cell = m * MaxSlots + s;
                if (incumbent && state.AllyOccupyingSlot[cell] && dist <= slot.CoreRadiusYalms + TowerEdgeToleranceYalms)
                    cost -= covered + slot.CoreRadiusYalms + TowerEdgeToleranceYalms;
                else if (dist <= slot.CoreRadiusYalms)
                {
                    // A fast crossing or one late position sample must not displace an approaching soaker.
                    var settled = incumbent || (!passing && (previous == 0 || assigned
                        || state.AllySlotDwellSec[cell] >= strategy.GetAsymmetricYieldDwellSec(member.PartyPosition)));
                    cost += settled ? -covered : 100f;
                }
                if (incumbent)
                    cost -= phase == RebindGatePhase.PassiveFillWindow ? 1.5f : 100f;
                costs[row * size + col] = cost;
            }
        }

        Span<int> assignment = stackalloc int[size];
        if (!float.IsFinite(SlotSolverAlgorithms.SolveHungarian(costs, size, assignment)))
            return EmptyResult(stageIndex);

        var entries = default(SlotAssignmentEntryBuffer8);
        var count = 0;
        var selfSlot = -1;
        var total = 0f;
        Array.Clear(state.LastAssignedMemberIdBySlot);
        for (var row = 0; row < rows.Length; row++)
        {
            var col = assignment[row];
            if ((uint)col >= slotCount || costs[row * size + col] >= unavailable)
                continue;
            var s = columns[col];
            ref readonly var member = ref members[rows[row]];
            if (member.IsSelf)
                selfSlot = s;
            state.LastAssignedMemberIdBySlot[s] = member.EntityId;
            total += costs[row * size + col];
            entries[count++] = new SlotAssignmentEntry
            {
                EntityId = member.EntityId, SlotIndex = s, AnchorXZ = rule.Slots[s].AnchorXZ,
                StageIndex = stageIndex, IsLocked = member.IsSelf && phase == RebindGatePhase.CommitLocked
            };
        }

        var initial = state.StandardSelfSlot < 0 && selfSlot >= 0;
        if (initial)
            state.StandardSelfSlot = selfSlot;
        var changed = !initial && selfSlot != state.CommittedSelfSlot;
        if (changed)
            CommitRebind(state, state.CommittedSelfSlot, selfSlot, nowSec);
        else
            state.CommittedSelfSlot = selfSlot;
        state.SelfLocked = selfSlot >= 0 && phase == RebindGatePhase.CommitLocked;
        var reason = initial ? SlotRebindReason.InitialAssignment
            : changed ? SlotRebindReason.TowerOccupancyChanged : SlotRebindReason.None;
        return new SlotSolveResult(entries, count, SlotSolveMode.HungarianIndependent, phase, reason,
            changed, state.SelfLocked, selfSlot, state.StandardSelfSlot,
            selfSlot >= 0 ? rule.Slots[selfSlot].AnchorXZ : Vector2.Zero, state.TotalSelfRebinds, total, stageIndex);
    }

    // Hungarian tie breaking depends on input order. Neither the local player's row nor cast arrival order is shared.
    private static void OrderTowerInputs(in SlotAssignmentSpec rule, ReadOnlySpan<SlotMemberState> members,
        Span<int> rows, Span<int> columns)
    {
        for (var m = 0; m < rows.Length; m++)
        {
            var i = m;
            while (i > 0 && members[rows[i - 1]].EntityId > members[m].EntityId)
            {
                rows[i] = rows[i - 1];
                i--;
            }
            rows[i] = m;
        }
        for (var s = 0; s < columns.Length; s++)
        {
            var pos = rule.Slots[s].AnchorXZ;
            var i = s;
            while (i > 0)
            {
                var prev = rule.Slots[columns[i - 1]].AnchorXZ;
                if (prev.X < pos.X || (prev.X == pos.X && prev.Y <= pos.Y))
                    break;
                columns[i] = columns[i - 1];
                i--;
            }
            columns[i] = s;
        }
    }

    private static bool IsSlotVacatedByDeadAlly(StageState state, ReadOnlySpan<SlotMemberState> allMembers, int slotIndex)
    {
        if ((uint)slotIndex >= MaxSlots)
            return false;
        var prevOwnerId = state.LastAssignedMemberIdBySlot[slotIndex];
        if (prevOwnerId == 0UL)
            return false;
        for (var i = 0; i < allMembers.Length; i++)
        {
            if (allMembers[i].EntityId == prevOwnerId)
                return !allMembers[i].IsSelf && !allMembers[i].IsAlive;
        }
        // 原主已不在候选列表（阵亡剔除或离场）时亦视为因离场空出。
        return HasDeadAlly(allMembers);
    }

    private static SlotSolveResult EmptyResult(int stageIdx) =>
        new(default, 0, SlotSolveMode.HungarianIndependent, RebindGatePhase.StartupProtection,
            SlotRebindReason.None, false, false, -1, -1, Vector2.Zero, 0, 0f, (byte)stageIdx);

    private static void CommitRebind(StageState state, int oldSlot, int newSlot, float nowSec)
    {
        if ((uint)oldSlot < MaxSlots)
            state.TabuUntilSec[oldSlot] = nowSec + TabuLockDurationSec;
        state.CommittedSelfSlot = newSlot;
        state.TotalSelfRebinds++;
    }

    private static void UpdateAllyDwell(
        StageState state,
        ReadOnlySpan<SlotMemberState> members,
        in SlotAssignmentSpec rule,
        int selfIdx,
        int n,
        float dt,
        bool allowSingleSoakerInwardApproach = false)
    {
        for (var m = 0; m < members.Length; m++)
        {
            if (m == selfIdx) continue;
            var id = members[m].EntityId;
            if (state.TrackedAllyIds[m] != id)
            {
                state.TrackedAllyIds[m] = id;
                Array.Clear(state.AllySlotDwellSec, m * MaxSlots, MaxSlots);
                Array.Clear(state.AllyOccupyingSlot, m * MaxSlots, MaxSlots);
            }

            var speed = members[m].VelocityXZ.Length();
            for (var s = 0; s < n; s++)
            {
                var anchor = rule.Slots[s].AnchorXZ;
                var coreR = rule.Slots[s].CoreRadiusYalms;
                var dist = Vector2.Distance(members[m].PositionXZ, anchor);
                var enterRadius = MathF.Max(DefaultOccupancyEnterRadiusYalms, coreR);
                var leaveRadius = MathF.Max(DefaultOccupancyLeaveRadiusYalms, coreR + 0.4f);
                var cellIdx = (m * MaxSlots) + s;
                var withinRadius = state.AllyOccupyingSlot[cellIdx] ? dist <= leaveRadius : dist <= enterRadius;
                var speedSettled = speed <= PassThroughSpeedThresholdYps
                    || (allowSingleSoakerInwardApproach
                        && dist <= coreR
                        && speed <= SingleSoakerApproachSpeedThresholdYps
                        && Vector2.Dot(members[m].VelocityXZ, anchor - members[m].PositionXZ) > 0f);
                if (members[m].IsAlive && withinRadius && speedSettled)
                {
                    state.AllyOccupyingSlot[cellIdx] = true;
                    state.AllySlotDwellSec[cellIdx] += dt;
                }
                else
                {
                    state.AllyOccupyingSlot[cellIdx] = false;
                    state.AllySlotDwellSec[cellIdx] = 0f;
                }
            }
        }
    }

    private static bool CheckAllyOccupyingSlot(
        StageState state,
        ReadOnlySpan<SlotMemberState> members,
        ReadOnlySpan<int> selectedIdx,
        in SlotAssignmentSpec rule,
        int selfIdx,
        int slotIdx,
        float requiredDwell,
        bool requireSlotEligibility,
        out bool passThrough,
        out bool lowDwell)
    {
        passThrough = false;
        lowDwell = false;
        var cand = rule.Slots[slotIdx];
        var slotAnchor = cand.AnchorXZ;
        var leaveRadius = MathF.Max(DefaultOccupancyLeaveRadiusYalms, cand.CoreRadiusYalms + 0.4f);
        for (var m = 0; m < members.Length; m++)
        {
            if (m == selfIdx || !members[m].IsAlive) continue;
            if (requireSlotEligibility)
            {
                var pSlot = members[m].PartySlotIndex >= 0 ? members[m].PartySlotIndex : selectedIdx[m];
                if (!IsEligibleForSlot(in rule, in cand, in members[m], pSlot))
                    continue;
            }
            var dwell = state.AllySlotDwellSec[(m * MaxSlots) + slotIdx];
            if (dwell >= requiredDwell)
            {
                passThrough = false;
                lowDwell = false;
                return true;
            }
            if (dwell > 0f)
                lowDwell = true;
            else if (Vector2.Distance(members[m].PositionXZ, slotAnchor) <= leaveRadius
                && members[m].VelocityXZ.Length() > PassThroughSpeedThresholdYps)
                passThrough = true;
        }
        return false;
    }

    private static bool IsSlotOccupiedByEligibleAlly(
        StageState state,
        ReadOnlySpan<SlotMemberState> members,
        ReadOnlySpan<int> selectedIdx,
        in SlotAssignmentSpec rule,
        int selfIdx,
        int slotIdx)
    {
        var cand = rule.Slots[slotIdx];
        for (var m = 0; m < members.Length; m++)
        {
            if (m == selfIdx || !state.AllyOccupyingSlot[(m * MaxSlots) + slotIdx])
                continue;
            var pSlot = members[m].PartySlotIndex >= 0 ? members[m].PartySlotIndex : selectedIdx[m];
            if (IsEligibleForSlot(in rule, in cand, in members[m], pSlot))
                return true;
        }
        return false;
    }

    private static bool HasDeadAlly(ReadOnlySpan<SlotMemberState> members)
    {
        for (var i = 0; i < members.Length; i++)
            if (!members[i].IsSelf && !members[i].IsAlive) return true;
        return false;
    }
}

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
    /// <summary>最大成员/槽位数。</summary>
    public const int MaxSize = 8;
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

    private sealed class StageState
    {
        public uint ActiveRuleId;
        public bool Initialized;
        public float RuleStartSec;
        public float LastUpdateSec;
        public int StandardSelfSlot = -1;
        public int CommittedSelfSlot = -1;
        public int TotalSelfRebinds;
        public bool SelfLocked;
        public readonly float[] TabuUntilSec = new float[MaxSize];
        public readonly ulong[] TrackedAllyIds = new ulong[MaxSize];
        public readonly ulong[] LastAssignedMemberIdBySlot = new ulong[MaxSize];
        public readonly float[] AllySlotDwellSec = new float[MaxSize * MaxSize];
        public readonly bool[] AllyOccupyingSlot = new bool[MaxSize * MaxSize];

        public void Reset()
        {
            ActiveRuleId = 0u;
            Initialized = false;
            RuleStartSec = 0f;
            LastUpdateSec = 0f;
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
    }

    private readonly StageState[] _stages;

    /// <summary>构造阶段隔离的组合槽位求解器。</summary>
    public CombinatorialSlotSolver()
    {
        _stages = new StageState[MaxStages];
        for (var i = 0; i < MaxStages; i++)
            _stages[i] = new StageState();
    }

    /// <summary>重置全部 8 个隔离阶段状态槽。</summary>
    public void ResetAllStages()
    {
        for (var i = 0; i < MaxStages; i++)
            _stages[i].Reset();
    }

    /// <summary>仅重置指定阶段索引的状态槽（不影响其余阶段）。</summary>
    public void ResetStage(int stageIndex)
    {
        if ((uint)stageIndex < MaxStages)
            _stages[stageIndex].Reset();
    }

    /// <summary>读取指定阶段槽位的只读调试快照（零分配）。</summary>
    public bool TryGetStageDebugState(
        int stageIndex,
        float nowSec,
        out uint ruleId,
        out int selfSlot,
        out int standardSelfSlot,
        out bool selfLocked,
        out int totalSelfRebinds,
        out byte tabuMask)
    {
        if ((uint)stageIndex >= MaxStages || !_stages[stageIndex].Initialized)
        {
            ruleId = 0u;
            selfSlot = -1;
            standardSelfSlot = -1;
            selfLocked = false;
            totalSelfRebinds = 0;
            tabuMask = 0;
            return false;
        }

        var st = _stages[stageIndex];
        ruleId = st.ActiveRuleId;
        selfSlot = st.CommittedSelfSlot;
        standardSelfSlot = st.StandardSelfSlot;
        selfLocked = st.SelfLocked;
        totalSelfRebinds = st.TotalSelfRebinds;
        byte mask = 0;
        for (var i = 0; i < MaxSize; i++)
        {
            if (nowSec < st.TabuUntilSec[i])
                mask |= (byte)(1 << i);
        }

        tabuMask = mask;
        return true;
    }

    /// <summary>求解单个规则的 8 人槽位分配（按 <see cref="SlotAssignmentSpec.StageIndex"/> 严格隔离运行态）。</summary>
    public SlotSolveResult Solve(
        in SlotAssignmentSpec rule,
        DutyStrategyRuntime strategy,
        ReadOnlySpan<SlotMemberState> members,
        float nowSec,
        float exitMarginSec = 0.2f)
    {
        var stageIdx = Math.Clamp((int)rule.StageIndex, 0, MaxStages - 1);
        var state = _stages[stageIdx];
        var slotCount = Math.Min((int)rule.SlotCount, MaxSize);
        var memberCount = Math.Min(members.Length, MaxSize);
        var n = Math.Min(slotCount, memberCount);

        if (n <= 0)
            return EmptyResult(stageIdx);

        // 规则切换、时间回退或承诺槽超出当前分配范围时，只重置本阶段。
        if (!state.Initialized || state.ActiveRuleId != rule.RuleId || nowSec < state.LastUpdateSec - 0.5f
            || state.CommittedSelfSlot >= n)
        {
            state.Reset();
            state.ActiveRuleId = rule.RuleId;
            state.Initialized = true;
            state.RuleStartSec = nowSec;
            state.LastUpdateSec = nowSec;
        }

        var dt = Math.Clamp(nowSec - state.LastUpdateSec, 0f, 0.5f);
        state.LastUpdateSec = nowSec;

        var elapsed = MathF.Max(0f, nowSec - state.RuleStartSec);
        var remaining = MathF.Max(0f, rule.ResolveAtSec - nowSec);

        // MECH-004：先按 AllowedPartyMask + 存活/可行动筛选出最多 n 个候选成员，避免 slotCount < memberCount 时误截断。
        Span<int> selectedIdx = stackalloc int[MaxSize];
        var selectedCount = 0;
        for (var i = 0; i < memberCount && selectedCount < n; i++)
        {
            ref readonly var candMem = ref members[i];
            var pSlot = candMem.PartySlotIndex >= 0 ? candMem.PartySlotIndex : i;
            var allowed = rule.AllowedPartyMask.IsEmpty || rule.AllowedPartyMask.Has(pSlot);
            if (allowed && candMem.IsAlive && !candMem.IsIncapacitated)
                selectedIdx[selectedCount++] = i;
        }
        // 若合法存活成员不足 n，补入其余成员（仍在代价矩阵中赋 10_000f 惩罚）。
        for (var i = 0; i < memberCount && selectedCount < n; i++)
        {
            var already = false;
            for (var k = 0; k < selectedCount; k++)
            {
                if (selectedIdx[k] == i) { already = true; break; }
            }
            if (!already)
                selectedIdx[selectedCount++] = i;
        }

        // 构造对齐后的工作成员切片与本机索引。
        Span<SlotMemberState> workMembers = stackalloc SlotMemberState[n];
        var selfIdx = -1;
        for (var m = 0; m < n; m++)
        {
            var origIdx = selectedIdx[m];
            workMembers[m] = members[origIdx];
            if (workMembers[m].IsSelf)
                selfIdx = m;
        }

        // 构建代价矩阵（严格尊重 AllowedPartyMask 与每槽 ForbiddenPartyMask；不合法/阵亡/失能/被禁成员赋固定惩罚 10_000f）。
        Span<float> costs = stackalloc float[n * n];
        for (var m = 0; m < n; m++)
        {
            ref readonly var mem = ref workMembers[m];
            var partyMaskSlot = mem.PartySlotIndex >= 0 ? mem.PartySlotIndex : selectedIdx[m];
            var allowedMember = rule.AllowedPartyMask.IsEmpty || rule.AllowedPartyMask.Has(partyMaskSlot);
            var ineligible = !allowedMember || !mem.IsAlive || mem.IsIncapacitated;
            for (var s = 0; s < n; s++)
            {
                var cand = rule.Slots[s];
                if (ineligible || (!cand.ForbiddenPartyMask.IsEmpty && cand.ForbiddenPartyMask.Has(partyMaskSlot)))
                {
                    costs[(m * n) + s] = 10_000f;
                    continue;
                }

                var cost = Vector2.Distance(mem.PositionXZ, cand.AnchorXZ);
                if (cand.AllowedPositions != PartyPositionMask.None && mem.PartyPosition != PartyPosition.None &&
                    (cand.AllowedPositions & mem.PartyPosition.ToMask()) == PartyPositionMask.None)
                    cost += 500f;
                if (cand.PreferredPosition != PartyPosition.None && cand.PreferredPosition == mem.PartyPosition)
                    cost -= 25f;
                if (mem.Role is JobRole.MagicDps or JobRole.Healer && state.CommittedSelfSlot >= 0 && mem.IsSelf && s != state.CommittedSelfSlot)
                    cost += CasterRebindInertiaPenalty;
                if (mem.HasActiveStationAnchor)
                {
                    var stationR = mem.ActiveStationRadiusYalms > 0.05f ? mem.ActiveStationRadiusYalms : DefaultStationRadiusYalms;
                    if (Vector2.Distance(cand.AnchorXZ, mem.ActiveStationCenterXZ) > stationR)
                        cost += mem.StationLeavePenalty > 0f ? mem.StationLeavePenalty : DefaultStationLeavePenalty;
                }
                cost += strategy.GetRoleRank(mem.PartyPosition) * 0.01f;
                costs[(m * n) + s] = cost;
            }
        }

        Span<int> assign = stackalloc int[n];
        assign.Fill(-1);
        var totalCost = SlotSolverAlgorithms.SolveHungarian(costs, n, assign);
        if (!float.IsFinite(totalCost))
            return EmptyResult(stageIdx);

        var gatePhase = elapsed < StartupProtectionDurationSec && remaining > StartupMinRemainingSec
            ? RebindGatePhase.StartupProtection
            : (remaining <= MathF.Max(1.0f, exitMarginSec + 0.5f) ? RebindGatePhase.CommitLocked : RebindGatePhase.PassiveFillWindow);

        var reason = SlotRebindReason.None;
        var didRebind = false;

        if (selfIdx >= 0)
        {
            var solvedSelfSlot = assign[selfIdx];
            if (state.CommittedSelfSlot < 0)
            {
                state.StandardSelfSlot = solvedSelfSlot;
                state.CommittedSelfSlot = solvedSelfSlot;
                reason = SlotRebindReason.InitialAssignment;
            }
            else
            {
                var curSlot = state.CommittedSelfSlot;
                if (gatePhase == RebindGatePhase.PassiveFillWindow)
                    UpdateAllyDwell(state, workMembers, rule, selfIdx, n, dt);

                if (gatePhase == RebindGatePhase.CommitLocked)
                {
                    state.SelfLocked = true;
                    reason = SlotRebindReason.BlockedByCommitLock;
                }
                else if (solvedSelfSlot != curSlot)
                {
                    // MECH-031：仅当 solvedSelfSlot 原归属者已阵亡（或无人持有）时才允许立即补位，防止任意队友阵亡触发与存活队友互换。
                    var targetSlotVacatedByDeath = IsSlotVacatedByDeadAlly(state, members[..memberCount], solvedSelfSlot);
                    if (gatePhase == RebindGatePhase.StartupProtection)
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
                        var reqDwell = strategy.GetAsymmetricYieldDwellSec(workMembers[selfIdx].PartyPosition);
                        if (workMembers[selfIdx].IsCasting || workMembers[selfIdx].HasActiveStationAnchor)
                            reqDwell += CasterYieldDwellBonusSec;
                        var usurped = CheckAllyOccupyingSlot(state, workMembers, in rule, selfIdx, curSlot, reqDwell, out var passThrough, out var lowDwell);
                        var travelSec = Vector2.Distance(workMembers[selfIdx].PositionXZ, rule.Slots[solvedSelfSlot].AnchorXZ) / workMembers[selfIdx].EffectiveMoveSpeed;
                        var reachOk = (travelSec + exitMarginSec) <= (remaining - MinEmptySlotReachMarginSec);

                        if (nowSec < state.TabuUntilSec[solvedSelfSlot])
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
            if (solvedSelfSlot != state.CommittedSelfSlot)
            {
                // 门控拒绝换位时固定本机槽位，重新求解队友分配，避免两人占同一槽。
                var selfCosts = costs.Slice(selfIdx * n, n);
                var committedCost = selfCosts[state.CommittedSelfSlot];
                selfCosts.Fill(float.PositiveInfinity);
                selfCosts[state.CommittedSelfSlot] = committedCost;
                totalCost = SlotSolverAlgorithms.SolveHungarian(costs, n, assign);
                if (!float.IsFinite(totalCost))
                    return EmptyResult(stageIdx);
            }
        }

        // 记录本帧各槽位归属成员，供下一帧判断槽位是否真正因原主阵亡而空出（MECH-031）。
        Array.Clear(state.LastAssignedMemberIdBySlot);
        var entries = default(SlotAssignmentEntryBuffer8);
        for (var i = 0; i < n; i++)
        {
            var sIdx = assign[i];
            if ((uint)sIdx < MaxSize)
                state.LastAssignedMemberIdBySlot[sIdx] = workMembers[i].EntityId;
            var anchor = (uint)sIdx < (uint)slotCount ? rule.Slots[sIdx].AnchorXZ : Vector2.Zero;
            entries[i] = new SlotAssignmentEntry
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

        return new SlotSolveResult(entries, n, SlotSolveMode.HungarianIndependent, gatePhase, reason,
            didRebind, state.SelfLocked, selfSlotFinal, state.StandardSelfSlot, selfAnchor,
            state.TotalSelfRebinds, totalCost, (byte)stageIdx);
    }

    private static bool IsSlotVacatedByDeadAlly(StageState state, ReadOnlySpan<SlotMemberState> allMembers, int slotIndex)
    {
        if ((uint)slotIndex >= MaxSize)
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
        if ((uint)oldSlot < MaxSize)
            state.TabuUntilSec[oldSlot] = nowSec + TabuLockDurationSec;
        state.CommittedSelfSlot = newSlot;
        state.TotalSelfRebinds++;
    }

    private static void UpdateAllyDwell(StageState state, ReadOnlySpan<SlotMemberState> members, in SlotAssignmentSpec rule, int selfIdx, int n, float dt)
    {
        for (var m = 0; m < n; m++)
        {
            if (m == selfIdx) continue;
            var id = members[m].EntityId;
            if (state.TrackedAllyIds[m] != id)
            {
                state.TrackedAllyIds[m] = id;
                Array.Clear(state.AllySlotDwellSec, m * MaxSize, MaxSize);
                Array.Clear(state.AllyOccupyingSlot, m * MaxSize, MaxSize);
            }

            var speed = members[m].VelocityXZ.Length();
            for (var s = 0; s < n; s++)
            {
                var dist = Vector2.Distance(members[m].PositionXZ, rule.Slots[s].AnchorXZ);
                var enterRadius = MathF.Max(DefaultOccupancyEnterRadiusYalms, rule.Slots[s].CoreRadiusYalms);
                var leaveRadius = MathF.Max(DefaultOccupancyLeaveRadiusYalms, rule.Slots[s].CoreRadiusYalms + 0.4f);
                var cellIdx = (m * MaxSize) + s;
                var withinRadius = state.AllyOccupyingSlot[cellIdx] ? dist <= leaveRadius : dist <= enterRadius;
                if (members[m].IsAlive && withinRadius && speed <= PassThroughSpeedThresholdYps)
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

    private static bool CheckAllyOccupyingSlot(StageState state, ReadOnlySpan<SlotMemberState> members, in SlotAssignmentSpec rule, int selfIdx, int slotIdx, float requiredDwell, out bool passThrough, out bool lowDwell)
    {
        passThrough = false;
        lowDwell = false;
        var slotAnchor = rule.Slots[slotIdx].AnchorXZ;
        var leaveRadius = MathF.Max(DefaultOccupancyLeaveRadiusYalms, rule.Slots[slotIdx].CoreRadiusYalms + 0.4f);
        for (var m = 0; m < members.Length; m++)
        {
            if (m == selfIdx || !members[m].IsAlive) continue;
            var dwell = state.AllySlotDwellSec[(m * MaxSize) + slotIdx];
            if (dwell >= requiredDwell)
                return true;
            if (dwell > 0f)
                lowDwell = true;
            else if (Vector2.Distance(members[m].PositionXZ, slotAnchor) <= leaveRadius
                && members[m].VelocityXZ.Length() > PassThroughSpeedThresholdYps)
                passThrough = true;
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

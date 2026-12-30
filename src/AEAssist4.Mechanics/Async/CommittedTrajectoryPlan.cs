using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>预分配已承诺时间参数化轨迹方案。</summary>
public sealed class CommittedTrajectoryPlan
{
    /// <summary>最大轨迹段数。</summary>
    public const int MaxSegments = 32;
    /// <summary>最大禁止弧数。</summary>
    public const int MaxForbiddenArcs = 8;
    /// <summary>最大诊断走廊中心点数。</summary>
    public const int MaxCorridorCenters = 64;

    /// <summary>轨迹段数组。</summary>
    public readonly TrajectorySegment[] Segments = new TrajectorySegment[MaxSegments];
    /// <summary>有效轨迹段数。</summary>
    public int SegmentCount;
    /// <summary>禁止弧数组。</summary>
    public readonly ForbiddenFacingArc[] ForbiddenArcs = new ForbiddenFacingArc[MaxForbiddenArcs];
    /// <summary>有效禁止弧数。</summary>
    public int ForbiddenArcCount;
    /// <summary>诊断用 L1 SIPP 走廊单元中心缓冲。</summary>
    public readonly Vector2[] CorridorCenters = new Vector2[MaxCorridorCenters];
    /// <summary>有效走廊单元中心数。</summary>
    public int CorridorCenterCount;
    /// <summary>最终目标安全点 XZ。</summary>
    public Vector2 TargetPointXZ;
    /// <summary>首步航点 XZ。</summary>
    public Vector2 NextWaypointXZ;
    /// <summary>是否包含 SIPP 原地等待。</summary>
    public bool HasSippWait;
    /// <summary>SIPP 等待点 XZ。</summary>
    public Vector2 WaitPointXZ;
    /// <summary>SIPP 等待秒数。</summary>
    public float WaitDurationSec;
    /// <summary>目标点最小危险 SDF。</summary>
    public float TargetMinHazardSdf;
    /// <summary>评估候选点数。</summary>
    public int EvaluatedCandidates;
    /// <summary>展开 SIPP 节点数。</summary>
    public int ExpandedSippNodes;
    /// <summary>窄缝重搜次数。</summary>
    public int NarrowGapRetries;
    /// <summary>是否需要移动。</summary>
    public bool NeedsMove;
    /// <summary>几何规划层是否需要位移。</summary>
    public bool PlanNeedsMove;
    /// <summary>当前帧是否允许立即开始物理移动。</summary>
    public bool MovePermittedNow;
    /// <summary>读条职业 4 态机动档位。</summary>
    public CasterMovementRegime Regime;
    /// <summary>已规划的滑步棘轮步数。</summary>
    public byte SlidecastStepsPlanned;
    /// <summary>距必须移动的宽裕秒数。</summary>
    public float TimeUntilMandatoryMoveSec = float.PositiveInfinity;
    /// <summary>距快照死线的宽裕秒数。</summary>
    public float SlackToDeadlineSec = float.PositiveInfinity;
    /// <summary>最早威胁或强制目标绝对死线时刻（秒；无威胁为正无穷）。</summary>
    public float EarliestThreatSec = float.PositiveInfinity;
    /// <inheritdoc cref="SolverResult.ArenaReturnThreatSec"/>
    public float? ArenaReturnThreatSec;
    /// <summary>规划折线总路径长度（yalms）。</summary>
    public float PathLengthYalms;
    /// <summary>预计按当前移速完成折线路径的耗时（秒）。</summary>
    public float EstimatedTravelSec;
    /// <summary>3D 场景引导路径紧迫度分级。</summary>
    public GuideUrgencyTier UrgencyTier;
    /// <summary>归一化紧迫度 [0..1]。</summary>
    public float Urgency01;
    /// <summary>完成目标所需位移距离（yalms）。</summary>
    public float RequiredMoveDistanceYalms;
    /// <summary>推荐滑步方向。</summary>
    public Vector2 PreferredSlidecastDir;
    /// <summary>目标点是否保持在活跃驻留锚点圆盘内。</summary>
    public bool StayedInStationAnchor;
    /// <summary>是否存在有效随机分支先验。</summary>
    public bool HasStochasticPrior;
    /// <summary>未来随机窗强制走位概率。</summary>
    public float StochasticMoveProb;
    /// <summary>未来随机窗 P95 强制位移距离（yalms）。</summary>
    public float StochasticMoveDistanceP95Yalms;
    /// <summary>未来随机窗 CVaR-20% 瞬发 GCD 当量需求。</summary>
    public float StochasticMoveDemandCvarGcds;
    /// <summary>驻留锚点 20s 驻留概率。</summary>
    public float StochasticStationDwellProb;
    /// <summary>未来随机窗均值瞬发 GCD 当量需求。</summary>
    public float ExpectedInstantDemandMeanGcds;
    /// <summary>随机先验的共同可证视界（毫秒；0 表示未知/无有效窗口，不得据此放宽保守）。</summary>
    public int StochasticWindowHorizonMs;
    /// <summary>特殊模式标记位。</summary>
    public TacticalSpecialModeFlags SpecialModeFlags;
    /// <summary>静止时间窗。</summary>
    public StillnessWindowSpec StillnessWindow;
    /// <summary>命中层级。</summary>
    public SolveTier Tier;
    /// <summary>是否建议防击退。</summary>
    public bool WantAntiKnockback;
    /// <summary>是否建议疾跑。</summary>
    public bool WantSprint;
    /// <summary>是否必须打断读条。</summary>
    public bool MustInterruptCast;
    /// <summary>求解输入时刻。</summary>
    public float SolvedAtSec;
    /// <summary>承诺切换时刻。</summary>
    public float CommitAtSec;
    /// <summary>所属纪元号。</summary>
    public ulong Epoch;
    /// <summary>提交代际号。</summary>
    public long Generation;
    /// <summary>采样时间戳（毫秒）。</summary>
    public long InputSampledAtMs;
    /// <summary>实际求解耗时（微秒）。</summary>
    public long SolveDurationMicroseconds;
    /// <summary>是否被抢占取消。</summary>
    public bool WasPreempted;
    /// <summary>是否有效。</summary>
    public bool IsValid;
    /// <summary>当前可执行阶段是否包含活跃非平面过渡动作（弹跳/传送/交互/特殊技能/状态区域）。</summary>
    public bool HasActiveTransitionAction;
    /// <summary>当前可执行阶段的首个非平面过渡动作段（仅 <see cref="HasActiveTransitionAction"/> 为 true 时有效）。</summary>
    public TrajectorySegment ActiveTransitionSegment;
    /// <summary>Stage 0 是否采用了「火中取栗（等待旧威胁结算后跨入）」时空解。</summary>
    public bool UsedAftermathCandidate;
    /// <summary>Stage 0 目标点对应的 Stage +1/+2 前瞻 Cost-to-Go 估计值（yalms 等效）。</summary>
    public float Stage1CostToGoYalms;
    /// <summary>Stage 0 目标点满足的硬约束条数。</summary>
    public int SatisfiedHardConstraintCount;
    /// <summary>参与求解的硬约束总条数。</summary>
    public int TotalHardConstraintCount;
    /// <summary>Stage 0 目标点对应的连续战斗输出价值代价。</summary>
    public float CombatValueCost;
    /// <summary>规划器选出的离散位移边执行方案（Evade / ReEngage / AnchorReturn）。</summary>
    public PlannedMobilityAction PlannedMobility;

    /// <summary>获取当前可执行阶段（Stage 0，排除后续虚线前瞻段）的轨迹段数量。</summary>
    public int GetStage0SegmentCount()
    {
        var total = Math.Clamp(SegmentCount, 0, MaxSegments);
        var count = 0;
        while (count < total && (Segments[count].Flags & TrajectorySegmentFlags.IsFutureLookahead) == 0)
            count++;
        return count;
    }

    /// <summary>当前轨迹方案的结束逻辑时刻（秒）。</summary>
    public float EndSec
    {
        get
        {
            var count = GetStage0SegmentCount();
            if (!IsValid || count == 0)
                return SolvedAtSec;
            ref readonly var last = ref Segments[count - 1];
            return MathF.Max(last.ArriveAtSec, last.DepartAtSec);
        }
    }

    /// <summary>清空本槽。</summary>
    public void Clear()
    {
        SegmentCount = 0; ForbiddenArcCount = 0; CorridorCenterCount = 0;
        TargetPointXZ = Vector2.Zero; NextWaypointXZ = Vector2.Zero;
        HasSippWait = false; WaitPointXZ = Vector2.Zero; WaitDurationSec = 0f;
        TargetMinHazardSdf = 0f; EvaluatedCandidates = 0; ExpandedSippNodes = 0; NarrowGapRetries = 0;
        NeedsMove = false;
        PlanNeedsMove = false;
        MovePermittedNow = false;
        Regime = CasterMovementRegime.TurretHold;
        SlidecastStepsPlanned = 0;
        TimeUntilMandatoryMoveSec = float.PositiveInfinity;
        SlackToDeadlineSec = float.PositiveInfinity;
        EarliestThreatSec = float.PositiveInfinity;
        ArenaReturnThreatSec = null;
        PathLengthYalms = 0f;
        EstimatedTravelSec = 0f;
        UrgencyTier = GuideUrgencyTier.None;
        Urgency01 = 0f;
        RequiredMoveDistanceYalms = 0f;
        PreferredSlidecastDir = Vector2.Zero;
        StayedInStationAnchor = false;
        HasStochasticPrior = false;
        StochasticMoveProb = 0f;
        StochasticMoveDistanceP95Yalms = 0f;
        StochasticMoveDemandCvarGcds = 0f;
        StochasticStationDwellProb = 0f;
        ExpectedInstantDemandMeanGcds = 0f;
        StochasticWindowHorizonMs = 0;
        SpecialModeFlags = TacticalSpecialModeFlags.None;
        StillnessWindow = default; Tier = SolveTier.None; WantAntiKnockback = false; WantSprint = false;
        MustInterruptCast = false; SolvedAtSec = 0f; CommitAtSec = 0f; Epoch = 0; Generation = 0;
        InputSampledAtMs = 0; SolveDurationMicroseconds = 0; WasPreempted = false; IsValid = false;
        HasActiveTransitionAction = false; ActiveTransitionSegment = default;
        UsedAftermathCandidate = false; Stage1CostToGoYalms = 0f;
        SatisfiedHardConstraintCount = 0; TotalHardConstraintCount = 0; CombatValueCost = 0f;
        PlannedMobility = PlannedMobilityAction.None;
    }

    /// <summary>原地深拷贝。</summary>
    public void CopyFrom(CommittedTrajectoryPlan source)
    {
        SegmentCount = Math.Clamp(source.SegmentCount, 0, MaxSegments);
        if (SegmentCount > 0) Array.Copy(source.Segments, Segments, SegmentCount);
        ForbiddenArcCount = Math.Clamp(source.ForbiddenArcCount, 0, MaxForbiddenArcs);
        if (ForbiddenArcCount > 0) Array.Copy(source.ForbiddenArcs, ForbiddenArcs, ForbiddenArcCount);
        CorridorCenterCount = Math.Clamp(source.CorridorCenterCount, 0, MaxCorridorCenters);
        if (CorridorCenterCount > 0) Array.Copy(source.CorridorCenters, CorridorCenters, CorridorCenterCount);
        TargetPointXZ = source.TargetPointXZ; NextWaypointXZ = source.NextWaypointXZ;
        HasSippWait = source.HasSippWait; WaitPointXZ = source.WaitPointXZ; WaitDurationSec = source.WaitDurationSec;
        TargetMinHazardSdf = source.TargetMinHazardSdf; EvaluatedCandidates = source.EvaluatedCandidates;
        ExpandedSippNodes = source.ExpandedSippNodes; NarrowGapRetries = source.NarrowGapRetries;
        NeedsMove = source.NeedsMove;
        PlanNeedsMove = source.PlanNeedsMove;
        MovePermittedNow = source.MovePermittedNow;
        Regime = source.Regime;
        SlidecastStepsPlanned = source.SlidecastStepsPlanned;
        TimeUntilMandatoryMoveSec = source.TimeUntilMandatoryMoveSec;
        SlackToDeadlineSec = source.SlackToDeadlineSec;
        EarliestThreatSec = source.EarliestThreatSec;
        ArenaReturnThreatSec = source.ArenaReturnThreatSec;
        PathLengthYalms = source.PathLengthYalms;
        EstimatedTravelSec = source.EstimatedTravelSec;
        UrgencyTier = source.UrgencyTier;
        Urgency01 = source.Urgency01;
        RequiredMoveDistanceYalms = source.RequiredMoveDistanceYalms;
        PreferredSlidecastDir = source.PreferredSlidecastDir;
        StayedInStationAnchor = source.StayedInStationAnchor;
        HasStochasticPrior = source.HasStochasticPrior;
        StochasticMoveProb = source.StochasticMoveProb;
        StochasticMoveDistanceP95Yalms = source.StochasticMoveDistanceP95Yalms;
        StochasticMoveDemandCvarGcds = source.StochasticMoveDemandCvarGcds;
        StochasticStationDwellProb = source.StochasticStationDwellProb;
        ExpectedInstantDemandMeanGcds = source.ExpectedInstantDemandMeanGcds;
        StochasticWindowHorizonMs = source.StochasticWindowHorizonMs;
        SpecialModeFlags = source.SpecialModeFlags; StillnessWindow = source.StillnessWindow;
        Tier = source.Tier; WantAntiKnockback = source.WantAntiKnockback; WantSprint = source.WantSprint;
        MustInterruptCast = source.MustInterruptCast; SolvedAtSec = source.SolvedAtSec; CommitAtSec = source.CommitAtSec;
        Epoch = source.Epoch; Generation = source.Generation; InputSampledAtMs = source.InputSampledAtMs;
        SolveDurationMicroseconds = source.SolveDurationMicroseconds; WasPreempted = source.WasPreempted; IsValid = source.IsValid;
        HasActiveTransitionAction = source.HasActiveTransitionAction;
        ActiveTransitionSegment = source.ActiveTransitionSegment;
        UsedAftermathCandidate = source.UsedAftermathCandidate;
        Stage1CostToGoYalms = source.Stage1CostToGoYalms;
        SatisfiedHardConstraintCount = source.SatisfiedHardConstraintCount;
        TotalHardConstraintCount = source.TotalHardConstraintCount;
        CombatValueCost = source.CombatValueCost;
        PlannedMobility = source.PlannedMobility;
    }

    /// <summary>O(1) 插值采样（仅评估当前可执行阶段，不驱动预览段或后续虚线前瞻段）。</summary>
    public bool EvaluateAt(float nowSec, out TrajectorySample sample)
    {
        var count = GetStage0SegmentCount();
        if (!IsValid || count == 0) { sample = default; return false; }
        ref readonly var first = ref Segments[0];
        if ((first.Flags & TrajectorySegmentFlags.IsPreviewOnly) != 0)
        {
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = first.StartXZ, SegmentEndXZ = first.StartXZ,
                ActiveSegmentIndex = 0, MoveMode = TrajectoryMoveMode.Stop,
                HasFacingLock = first.HasFacingLock, LockedFacingRad = first.LockedFacingRad,
                StageIndex = first.StageIndex, IsCompleted = true, ActionMeta = first.ActionMeta
            };
            return true;
        }
        if (nowSec <= CommitAtSec)
        {
            var dur = first.ArriveAtSec - CommitAtSec;
            var stationaryMode = first.MoveMode is TrajectoryMoveMode.Wait
                or TrajectoryMoveMode.Stop
                or TrajectoryMoveMode.DutyAction
                or TrajectoryMoveMode.Interact;
            var vel = dur > 1e-5f && !stationaryMode ? (first.EndXZ - first.StartXZ) / dur : Vector2.Zero;
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = first.StartXZ, SegmentEndXZ = first.EndXZ,
                ActiveSegmentIndex = 0, VelocityXZ = vel, MoveMode = first.MoveMode,
                IsWaiting = first.MoveMode == TrajectoryMoveMode.Wait,
                HasFacingLock = first.HasFacingLock, LockedFacingRad = first.LockedFacingRad,
                StageIndex = first.StageIndex, RequiresSprint = first.RequiresSprint,
                ActionMeta = first.ActionMeta
            };
            return true;
        }
        int lo = 0, hi = count - 1, matched = count;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (nowSec <= MathF.Max(Segments[mid].ArriveAtSec, Segments[mid].DepartAtSec)) { matched = mid; hi = mid - 1; }
            else lo = mid + 1;
        }
        if (matched >= count)
        {
            ref readonly var last = ref Segments[count - 1];
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = last.EndXZ, SegmentEndXZ = last.EndXZ,
                ActiveSegmentIndex = count - 1, MoveMode = TrajectoryMoveMode.Stop,
                HasFacingLock = last.HasFacingLock, LockedFacingRad = last.LockedFacingRad,
                StageIndex = last.StageIndex, IsCompleted = true, ActionMeta = last.ActionMeta
            };
            return true;
        }
        ref readonly var active = ref Segments[matched];
        var segStart = matched == 0 ? CommitAtSec : MathF.Max(Segments[matched - 1].ArriveAtSec, Segments[matched - 1].DepartAtSec);
        if (active.MoveMode is TrajectoryMoveMode.DutyAction or TrajectoryMoveMode.Interact)
        {
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = active.EndXZ, SegmentEndXZ = active.EndXZ,
                ActiveSegmentIndex = matched, VelocityXZ = Vector2.Zero, MoveMode = active.MoveMode,
                IsWaiting = false, HasFacingLock = active.HasFacingLock, LockedFacingRad = active.LockedFacingRad,
                StageIndex = active.StageIndex, RequiresSprint = false, ActionMeta = active.ActionMeta
            };
            return true;
        }
        if (active.MoveMode is TrajectoryMoveMode.JumpPad or TrajectoryMoveMode.Portal)
        {
            var flightEnd = MathF.Max(active.ArriveAtSec, active.DepartAtSec);
            var dur = flightEnd - segStart;
            var alpha = dur > 1e-5f ? Math.Clamp((nowSec - segStart) / dur, 0f, 1f) : 1f;
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = Vector2.Lerp(active.StartXZ, active.EndXZ, alpha),
                SegmentEndXZ = active.EndXZ, ActiveSegmentIndex = matched,
                VelocityXZ = Vector2.Zero, MoveMode = active.MoveMode, IsWaiting = false,
                HasFacingLock = active.HasFacingLock, LockedFacingRad = active.LockedFacingRad,
                StageIndex = active.StageIndex, RequiresSprint = false, ActionMeta = active.ActionMeta
            };
            return true;
        }
        if (nowSec < active.ArriveAtSec && active.MoveMode != TrajectoryMoveMode.Wait)
        {
            var dur = active.ArriveAtSec - segStart;
            var alpha = dur > 1e-5f ? Math.Clamp((nowSec - segStart) / dur, 0f, 1f) : 1f;
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = Vector2.Lerp(active.StartXZ, active.EndXZ, alpha),
                SegmentEndXZ = active.EndXZ, ActiveSegmentIndex = matched,
                VelocityXZ = dur > 1e-5f ? (active.EndXZ - active.StartXZ) / dur : Vector2.Zero,
                MoveMode = active.MoveMode, HasFacingLock = active.HasFacingLock,
                LockedFacingRad = active.LockedFacingRad, StageIndex = active.StageIndex,
                RequiresSprint = active.RequiresSprint, ActionMeta = active.ActionMeta
            };
            return true;
        }
        var wait = active.MoveMode == TrajectoryMoveMode.Wait
            || (active.DepartAtSec > active.ArriveAtSec + 1e-4f && active.MoveMode != TrajectoryMoveMode.StateZone);
        sample = new TrajectorySample
        {
            IsValid = true, PositionXZ = active.EndXZ, SegmentEndXZ = active.EndXZ,
            ActiveSegmentIndex = matched, MoveMode = wait ? TrajectoryMoveMode.Wait : active.MoveMode,
            IsWaiting = wait, HasFacingLock = active.HasFacingLock,
            LockedFacingRad = active.LockedFacingRad, StageIndex = active.StageIndex,
            RequiresSprint = active.RequiresSprint, ActionMeta = active.ActionMeta
        };
        return true;
    }

    /// <summary>
    /// 结合当前玩家坐标的 O(1) 轨迹采样：在常规跑动/滑步段上沿折线执行单调空间投影推进，
    /// 跳过已落在玩家身后的短段终点，避免异步延迟期间玩家已前进却被拉回首航点折返抽搐。
    /// 遇等待或急停段绝不跨越。
    /// </summary>
    public bool EvaluateAt(float nowSec, Vector2 currentSelfXZ, out TrajectorySample sample, float maxProjectionCorridorYalms = 0.75f)
    {
        if (!EvaluateAt(nowSec, out sample))
            return false;

        if (sample.IsCompleted
            || sample.IsWaiting
            || sample.MoveMode is not (TrajectoryMoveMode.Run or TrajectoryMoveMode.Slidecast or TrajectoryMoveMode.ForcedMarch))
        {
            return true;
        }

        var count = GetStage0SegmentCount();
        var idx = sample.ActiveSegmentIndex;
        if ((uint)idx >= (uint)count)
            return true;

        const float WaypointPassRadiusSq = 0.30f * 0.30f;
        var corridorSq = maxProjectionCorridorYalms * maxProjectionCorridorYalms;
        while (idx + 1 < count)
        {
            ref readonly var cur = ref Segments[idx];
            ref readonly var next = ref Segments[idx + 1];
            if (next.MoveMode is not (TrajectoryMoveMode.Run or TrajectoryMoveMode.Slidecast or TrajectoryMoveMode.ForcedMarch)
                || (next.Flags & (TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsPreviewOnly)) != 0)
            {
                break;
            }

            var segVec = cur.EndXZ - cur.StartXZ;
            var segLenSq = segVec.LengthSquared();
            var nearEnd = Vector2.DistanceSquared(currentSelfXZ, cur.EndXZ) <= WaypointPassRadiusSq;
            var passedEnd = segLenSq <= 1e-6f
                || (Vector2.Dot(currentSelfXZ - cur.EndXZ, segVec) >= 0f
                    && DistanceSquaredPointToSegment(currentSelfXZ, next.StartXZ, next.EndXZ) <= corridorSq);
            if (!nearEnd && !passedEnd)
                break;

            idx++;
        }

        if (idx == sample.ActiveSegmentIndex)
            return true;

        ref readonly var adv = ref Segments[idx];
        var segStart = idx == 0 ? CommitAtSec : MathF.Max(Segments[idx - 1].ArriveAtSec, Segments[idx - 1].DepartAtSec);
        var dur = adv.ArriveAtSec - segStart;
        var vel = dur > 1e-5f ? (adv.EndXZ - adv.StartXZ) / dur : Vector2.Zero;
        sample = sample with
        {
            ActiveSegmentIndex = idx,
            SegmentEndXZ = adv.EndXZ,
            VelocityXZ = vel,
            MoveMode = adv.MoveMode,
            HasFacingLock = adv.HasFacingLock,
            LockedFacingRad = adv.LockedFacingRad,
            StageIndex = adv.StageIndex,
            RequiresSprint = adv.RequiresSprint,
            ActionMeta = adv.ActionMeta
        };
        return true;
    }

    /// <summary>计算点到二维线段的最短距离平方（零分配）。</summary>
    internal static float DistanceSquaredPointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq <= 1e-8f)
            return Vector2.DistanceSquared(p, a);
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        var proj = a + (ab * t);
        return Vector2.DistanceSquared(p, proj);
    }
}

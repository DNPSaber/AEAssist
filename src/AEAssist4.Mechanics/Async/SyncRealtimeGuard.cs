using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>同步实时护栏决策原因。</summary>
public enum RealtimeGuardReason : byte
{
    /// <summary>正常跟踪已承诺轨迹。</summary>
    TrackingCommittedPlan = 0,
    /// <summary>安全空闲。</summary>
    IdleSafe = 1,
    /// <summary>静止/热病/冻结急停。</summary>
    StillnessEmergencyStop = 2,
    /// <summary>方案陈旧回退。</summary>
    PlanStaleFallback = 3,
    /// <summary>追踪偏差回退。</summary>
    TrackingDeviationFallback = 4,
    /// <summary>突发危险回退。</summary>
    ImminentHazardReflexFallback = 5,
    /// <summary>轻超时拼接超差。</summary>
    LateCommitMismatch = 6
}

/// <summary>同步实时护栏单帧输入。</summary>
public readonly struct RealtimeGuardInput
{
    /// <summary>当前纪元号。</summary>
    public ulong CurrentEpoch { get; init; }
    /// <summary>采样时间戳（毫秒）。</summary>
    public long SampledAtMs { get; init; }
    /// <summary>逻辑时间（秒）。</summary>
    public float NowSec { get; init; }
    /// <summary>自身坐标。</summary>
    public Vector2 SelfPositionXZ { get; init; }
    /// <summary>自身朝向。</summary>
    public float SelfFacingRad { get; init; }
    /// <summary>有效移速。</summary>
    public float MoveSpeedYalmsPerSec { get; init; }
    /// <summary>是否读条中。</summary>
    public bool IsCasting { get; init; }
    /// <summary>剩余读条时长。</summary>
    public float RemainingCastSec { get; init; }
    /// <summary>是否滑步窗口。</summary>
    public bool SlidecastWindowActive { get; init; }
    /// <summary>静止时间窗。</summary>
    public StillnessWindowSpec StillnessWindow { get; init; }
    /// <summary>延迟预算。</summary>
    public LatencyBudgetModel LatencyBudget { get; init; }
    /// <summary>可行走域。</summary>
    public WalkableDomain WalkableDomain { get; init; }
    /// <summary>当前目标规约。</summary>
    public GoalSpec Goal { get; init; }
    /// <summary>是否启用读条职业炮台模式（护栏回退时保留 4 态读条门控）。</summary>
    public bool TurretModeEnabled { get; init; }
    /// <summary>可选求解器配置（缺省按 <see cref="TurretModeEnabled"/> 与延迟预算构造）。</summary>
    public SolverConfig? SolverConfig { get; init; }
    /// <summary>调用方将自行执行同步回退求解时置为 true，避免护栏内部重复同步求解。</summary>
    public bool SkipReflexSolve { get; init; }
}

/// <summary>同步实时护栏单帧输出。</summary>
public readonly struct RealtimeGuardDecision
{
    /// <summary>原因码。</summary>
    public RealtimeGuardReason Reason { get; init; }
    /// <summary>是否需移动。</summary>
    public bool NeedsMove { get; init; }
    /// <summary>目标点。</summary>
    public Vector2 TargetPointXZ { get; init; }
    /// <summary>期望速度。</summary>
    public Vector2 DesiredVelocityXZ { get; init; }
    /// <summary>是否锁向。</summary>
    public bool HasFacingLock { get; init; }
    /// <summary>锁定朝向弧度。</summary>
    public float LockedFacingRad { get; init; }
    /// <summary>是否抑制普通动作。</summary>
    public bool SuppressActions { get; init; }
    /// <summary>是否抑制朝向目标动作。</summary>
    public bool SuppressTargetFacingActions { get; init; }
    /// <summary>是否强制断条。</summary>
    public bool ForceCancelCast { get; init; }
    /// <summary>是否停平 A。</summary>
    public bool StopAutoAttack { get; init; }
    /// <summary>是否触发回退。</summary>
    public bool GuardFallbackActive { get; init; }
    /// <summary>是否建议重排。</summary>
    public bool RequestReplan { get; init; }
    /// <summary>特殊模式。</summary>
    public WorldSpecialMode ImminentSpecialMode { get; init; }
    /// <summary>是否建议疾跑。</summary>
    public bool WantSprint { get; init; }
    /// <summary>是否建议防击退。</summary>
    public bool WantAntiKnockback { get; init; }
}

/// <summary>主线程硬实时同步护栏（热路径严格 0 B 堆分配）。</summary>
public sealed class SyncRealtimeGuard
{
    /// <summary>追踪偏差熔断阈值（yalms）。</summary>
    public const float MaxTrackingDeviationYalms = 0.60f;
    /// <summary>最大允许方案陈旧度（毫秒）。</summary>
    public const long MaxAllowedStalenessMs = 150L;
    /// <summary>轻超时最大允许拼接误差（yalms）。</summary>
    public const float MaxLateCommitSpliceErrorYalms = 0.25f;
    /// <summary>突发危险前瞻窗口（秒）。</summary>
    public const float ImminentHazardHorizonSec = 0.30f;

    private readonly HybridAvoidanceSolver _reflexSolver = new();
    private readonly SolverWorkspace _reflexWorkspace = new();
    private CommittedTrajectoryPlan _activePlan = new();
    private CommittedTrajectoryPlan _pendingPlan = new();
    private bool _hasActivePlan;
    private bool _hasPendingPlan;

    /// <summary>尝试获取护栏当前正在跟踪的已承诺轨迹方案。</summary>
    public bool TryGetActivePlan(out CommittedTrajectoryPlan plan)
    {
        if (_hasActivePlan && _activePlan.IsValid)
        {
            plan = _activePlan;
            return true;
        }

        plan = null!;
        return false;
    }

    /// <summary>清空当前与待切换轨迹。</summary>
    public void Reset()
    {
        _activePlan.Clear(); _pendingPlan.Clear();
        _hasActivePlan = false; _hasPendingPlan = false;
    }

    /// <summary>登记候选轨迹。</summary>
    public bool StageCandidatePlan(CommittedTrajectoryPlan candidate, ulong currentEpoch)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (!candidate.IsValid || candidate.WasPreempted || candidate.Epoch != currentEpoch) return false;
        if (_hasActivePlan && _activePlan.Epoch == currentEpoch && candidate.Generation <= _activePlan.Generation) return false;
        if (_hasPendingPlan && _pendingPlan.Epoch == currentEpoch && candidate.Generation <= _pendingPlan.Generation) return false;
        _pendingPlan.CopyFrom(candidate);
        _hasPendingPlan = true;
        return true;
    }

    /// <summary>执行单帧同步实时护栏评估。</summary>
    public RealtimeGuardDecision Evaluate(
        in RealtimeGuardInput input,
        ReadOnlySpan<HazardPrimitive> frameHazards,
        ReadOnlySpan<ForbiddenFacingArc> frameForbiddenArcs,
        CommittedTrajectoryPlan? newlyPublishedPlan = null)
    {
        if (_hasActivePlan && _activePlan.Epoch != input.CurrentEpoch) { _activePlan.Clear(); _hasActivePlan = false; }
        if (_hasPendingPlan && _pendingPlan.Epoch != input.CurrentEpoch) { _pendingPlan.Clear(); _hasPendingPlan = false; }
        if (newlyPublishedPlan is not null) StageCandidatePlan(newlyPublishedPlan, input.CurrentEpoch);

        var gazeActive = TrySolveMinimumSafeFacing(input.SelfFacingRad, input.NowSec, input.LatencyBudget,
            frameForbiddenArcs, _hasActivePlan ? _activePlan.ForbiddenArcs.AsSpan(0, _activePlan.ForbiddenArcCount) : ReadOnlySpan<ForbiddenFacingArc>.Empty,
            out var gazeFacing);

        var stillness = input.StillnessWindow.IsActive ? input.StillnessWindow : (_hasActivePlan ? _activePlan.StillnessWindow : default);
        if (stillness.IsActive && input.NowSec >= stillness.StartSec - input.LatencyBudget.ComputeStillnessPreCutSec() &&
            !input.LatencyBudget.ShouldReleaseStillness(stillness.StatusRemovedOrResolved, input.NowSec, stillness.ScheduledEndSec))
        {
            return new RealtimeGuardDecision
            {
                Reason = RealtimeGuardReason.StillnessEmergencyStop, NeedsMove = false,
                TargetPointXZ = input.SelfPositionXZ, HasFacingLock = gazeActive, LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                SuppressActions = true, SuppressTargetFacingActions = gazeActive, ForceCancelCast = input.IsCasting,
                StopAutoAttack = true, ImminentSpecialMode = stillness.Mode != WorldSpecialMode.None ? stillness.Mode : WorldSpecialMode.Pyretic
            };
        }

        var lateMismatch = false;
        if (_hasPendingPlan && input.NowSec + 1e-4f >= _pendingPlan.CommitAtSec)
        {
            if (_pendingPlan.EvaluateAt(input.NowSec, out var pendingSample) &&
                Vector2.Distance(input.SelfPositionXZ, pendingSample.PositionXZ) <= MaxLateCommitSpliceErrorYalms)
            {
                (_activePlan, _pendingPlan) = (_pendingPlan, _activePlan);
                _hasActivePlan = true; _pendingPlan.Clear(); _hasPendingPlan = false;
            }
            else { _pendingPlan.Clear(); _hasPendingPlan = false; lateMismatch = true; }
        }

        var selfUnsafe = HasImminentHazardViolation(frameHazards, input.SelfPositionXZ, input.NowSec, input.LatencyBudget);
        if (_hasActivePlan && input.NowSec > _activePlan.EndSec)
        {
            _activePlan.Clear();
            _hasActivePlan = false;
        }

        if (!_hasActivePlan || !_activePlan.EvaluateAt(input.NowSec, out var sample))
        {
            if (selfUnsafe || lateMismatch)
                return BuildReflex(in input, frameHazards, lateMismatch ? RealtimeGuardReason.LateCommitMismatch : RealtimeGuardReason.ImminentHazardReflexFallback, gazeActive, gazeFacing, input.TurretModeEnabled);

            return new RealtimeGuardDecision
            {
                Reason = RealtimeGuardReason.IdleSafe, TargetPointXZ = input.SelfPositionXZ,
                HasFacingLock = gazeActive, LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                SuppressTargetFacingActions = gazeActive, StopAutoAttack = gazeActive
            };
        }

        var stalenessMs = Math.Max(0L, input.SampledAtMs - _activePlan.InputSampledAtMs);
        var err = Vector2.Distance(input.SelfPositionXZ, sample.PositionXZ);
        if (stalenessMs > MaxAllowedStalenessMs)
            return BuildReflex(in input, frameHazards, RealtimeGuardReason.PlanStaleFallback, gazeActive, gazeFacing, input.TurretModeEnabled);
        if (err > MaxTrackingDeviationYalms)
            return BuildReflex(in input, frameHazards, RealtimeGuardReason.TrackingDeviationFallback, gazeActive, gazeFacing, input.TurretModeEnabled);
        if (selfUnsafe)
            return BuildReflex(in input, frameHazards, RealtimeGuardReason.ImminentHazardReflexFallback, gazeActive, gazeFacing, input.TurretModeEnabled);

        var activeSegMove = !sample.IsWaiting && sample.MoveMode != TrajectoryMoveMode.Stop;
        var lookaheadTargetXZ = sample.SegmentEndXZ;
        if (activeSegMove
            && sample.ActiveSegmentIndex + 1 < _activePlan.SegmentCount
            && Vector2.Distance(input.SelfPositionXZ, lookaheadTargetXZ) <= 0.25f)
        {
            ref readonly var nextSeg = ref _activePlan.Segments[sample.ActiveSegmentIndex + 1];
            if (nextSeg.MoveMode is not (TrajectoryMoveMode.Wait or TrajectoryMoveMode.Stop))
                lookaheadTargetXZ = nextSeg.EndXZ;
        }

        var needsMove = activeSegMove
            && (_activePlan.NeedsMove || Vector2.Distance(input.SelfPositionXZ, lookaheadTargetXZ) > 0.25f);
        return new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan, NeedsMove = needsMove,
            TargetPointXZ = needsMove ? lookaheadTargetXZ : input.SelfPositionXZ,
            DesiredVelocityXZ = needsMove ? sample.VelocityXZ : Vector2.Zero,
            HasFacingLock = gazeActive || sample.HasFacingLock,
            LockedFacingRad = gazeActive ? gazeFacing : (sample.HasFacingLock ? sample.LockedFacingRad : input.SelfFacingRad),
            SuppressTargetFacingActions = gazeActive || sample.HasFacingLock,
            StopAutoAttack = gazeActive || sample.HasFacingLock,
            WantSprint = sample.RequiresSprint || _activePlan.WantSprint,
            WantAntiKnockback = _activePlan.WantAntiKnockback
        };
    }

    /// <summary>求解多凝视禁止弧并集补集下的最小转角安全朝向。</summary>
    public static bool TrySolveMinimumSafeFacing(
        float currentFacingRad, float nowSec, in LatencyBudgetModel budget,
        ReadOnlySpan<ForbiddenFacingArc> primary, ReadOnlySpan<ForbiddenFacingArc> secondary, out float safeFacingRad)
    {
        Span<AngleInterval> raw = stackalloc AngleInterval[32];
        var rawCount = 0;
        AppendActiveArcs(primary, nowSec, budget, raw, ref rawCount);
        AppendActiveArcs(secondary, nowSec, budget, raw, ref rawCount);
        if (rawCount == 0) { safeFacingRad = MechanicsMath.WrapAngleRad(currentFacingRad); return false; }

        for (var i = 1; i < rawCount; i++)
        {
            var k = raw[i]; var j = i - 1;
            while (j >= 0 && raw[j].Start > k.Start) { raw[j + 1] = raw[j]; j--; }
            raw[j + 1] = k;
        }
        Span<AngleInterval> merged = stackalloc AngleInterval[32];
        var mCount = 0; var cur = raw[0];
        for (var i = 1; i < rawCount; i++)
        {
            if (raw[i].Start <= cur.End + 1e-5f) cur = new AngleInterval(cur.Start, MathF.Max(cur.End, raw[i].End));
            else { merged[mCount++] = cur; cur = raw[i]; }
        }
        merged[mCount++] = cur;

        var norm = MechanicsMath.WrapAngleRad(currentFacingRad);
        var forbidden = false;
        for (var i = 0; i < mCount; i++)
            if (norm >= merged[i].Start - 1e-5f && norm <= merged[i].End + 1e-5f) { forbidden = true; break; }
        if (!forbidden) { safeFacingRad = norm; return true; }

        var best = norm; var bestTurn = float.PositiveInfinity;
        for (var i = 0; i < mCount; i++)
        {
            var gs = merged[i].End;
            var ge = i + 1 < mCount ? merged[i + 1].Start : merged[0].Start + MechanicsMath.TwoPi;
            if (ge - gs <= 1e-4f) continue;
            var margin = MathF.Min(0.02f, (ge - gs) * 0.25f);
            var candA = MechanicsMath.WrapAngleRad(gs + margin);
            var turnA = MathF.Abs(MechanicsMath.WrapAngleRad(candA - norm));
            if (turnA < bestTurn) { bestTurn = turnA; best = candA; }
            var candB = MechanicsMath.WrapAngleRad(ge - margin);
            var turnB = MathF.Abs(MechanicsMath.WrapAngleRad(candB - norm));
            if (turnB < bestTurn) { bestTurn = turnB; best = candB; }
        }
        safeFacingRad = float.IsFinite(bestTurn) ? best : MechanicsMath.WrapAngleRad(norm + MathF.PI);
        return true;
    }

    private RealtimeGuardDecision BuildReflex(in RealtimeGuardInput input, ReadOnlySpan<HazardPrimitive> hazards, RealtimeGuardReason reason, bool gazeActive, float gazeFacing, bool turretModeEnabled = false)
    {
        if (input.SkipReflexSolve)
        {
            return new RealtimeGuardDecision
            {
                Reason = reason,
                NeedsMove = false,
                TargetPointXZ = input.SelfPositionXZ,
                HasFacingLock = gazeActive,
                LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                SuppressTargetFacingActions = gazeActive,
                StopAutoAttack = gazeActive,
                GuardFallbackActive = true,
                RequestReplan = true
            };
        }

        var ps = new SolverPlayerState { Position = input.SelfPositionXZ, MoveSpeedYalmsPerSec = input.MoveSpeedYalmsPerSec > 0.1f ? input.MoveSpeedYalmsPerSec : 6.0f, IsCasting = input.IsCasting, RemainingCastSec = input.RemainingCastSec, SlidecastWindowActive = input.SlidecastWindowActive };
        var baseCfg = input.SolverConfig ?? (turretModeEnabled ? SolverConfig.CasterTurret : SolverConfig.Default);
        var safetyMargin = input.SolverConfig.HasValue ? baseCfg.SafetyMarginYalms : input.LatencyBudget.SpatialMarginYalms;
        var cfg = baseCfg with
        {
            TurretModeEnabled = turretModeEnabled || baseCfg.TurretModeEnabled,
            SafetyMarginYalms = safetyMargin,
            SnapshotCushionSec = input.LatencyBudget.ComputeExitMarginSec(true),
            MaxSippExpandedNodes = Math.Min(baseCfg.MaxSippExpandedNodes > 0 ? baseCfg.MaxSippExpandedNodes : 256, 256),
            MaxNarrowGapRetries = Math.Min(baseCfg.MaxNarrowGapRetries >= 0 ? baseCfg.MaxNarrowGapRetries : 1, 1)
        };
        var domain = input.WalkableDomain;
        var goal = input.Goal;
        var res = _reflexSolver.Solve(_reflexWorkspace, in domain, hazards, in goal, in ps, input.NowSec, in cfg);
        var tgt = res.NeedsMove ? res.NextWaypoint : input.SelfPositionXZ;
        var delta = tgt - input.SelfPositionXZ;
        var len = delta.Length();
        var forceCancelCast = res.MustInterruptCast;
        if (forceCancelCast && input.SlidecastWindowActive
            && HasSafeSlidecastExitMargin(hazards, input.SelfPositionXZ, res.TargetPoint, ps.MoveSpeedYalmsPerSec, input.NowSec, input.LatencyBudget))
        {
            forceCancelCast = false;
        }
        return new RealtimeGuardDecision
        {
            Reason = reason, NeedsMove = res.NeedsMove, TargetPointXZ = tgt,
            DesiredVelocityXZ = res.NeedsMove && len > 1e-4f ? (delta / len) * ps.MoveSpeedYalmsPerSec : Vector2.Zero,
            HasFacingLock = gazeActive, LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
            SuppressTargetFacingActions = gazeActive, ForceCancelCast = forceCancelCast,
            StopAutoAttack = gazeActive, GuardFallbackActive = true, RequestReplan = true,
            WantSprint = res.WantSprint, WantAntiKnockback = res.WantAntiKnockback
        };
    }

    private static bool HasSafeSlidecastExitMargin(ReadOnlySpan<HazardPrimitive> hazards, Vector2 selfPos, Vector2 targetPos, float speed, float nowSec, in LatencyBudgetModel budget)
    {
        var earliestThreat = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec) continue;
            var evalSec = MathF.Max(nowSec, h.StartSec);
            if (h.SignedDistanceAt(selfPos, evalSec) < budget.SpatialMarginYalms && h.StartSec < earliestThreat)
                earliestThreat = h.StartSec;
        }
        if (!float.IsFinite(earliestThreat))
            return true;
        var dist = Vector2.Distance(selfPos, targetPos);
        var effectiveSpeed = speed > 0.1f ? speed : 6.0f;
        var cushion = budget.ComputeExitMarginSec(true);
        return (dist / effectiveSpeed) + cushion <= earliestThreat - nowSec;
    }

    private static bool HasImminentHazardViolation(ReadOnlySpan<HazardPrimitive> hazards, Vector2 pos, float nowSec, in LatencyBudgetModel budget)
    {
        var horizonEnd = nowSec + ImminentHazardHorizonSec;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec || h.StartSec > horizonEnd) continue;
            var evalSec = MathF.Max(nowSec, MathF.Min(h.StartSec, horizonEnd));
            if (h.SignedDistanceAt(pos, evalSec) < budget.SpatialMarginYalms) return true;
        }
        return false;
    }

    private static void AppendActiveArcs(ReadOnlySpan<ForbiddenFacingArc> arcs, float nowSec, in LatencyBudgetModel budget, Span<AngleInterval> dest, ref int count)
    {
        for (var i = 0; i < arcs.Length; i++)
        {
            ref readonly var arc = ref arcs[i];
            if (arc.HalfAngleRad <= 1e-5f) continue;
            if (nowSec < arc.ActivateAtSec - budget.ComputeFacingPreLockSec(arc.IsReturnStun) || nowSec > arc.ExpireAtSec) continue;
            var half = Math.Clamp(arc.HalfAngleRad, 0f, MathF.PI);
            if (half >= MathF.PI - 1e-4f) { if (count < dest.Length) dest[count++] = new(-MathF.PI, MathF.PI); continue; }
            var c = MechanicsMath.WrapAngleRad(arc.CenterAngleRad);
            var s = c - half; var e = c + half;
            if (s < -MathF.PI) { if (count < dest.Length) dest[count++] = new(s + MechanicsMath.TwoPi, MathF.PI); if (count < dest.Length) dest[count++] = new(-MathF.PI, e); }
            else if (e > MathF.PI) { if (count < dest.Length) dest[count++] = new(s, MathF.PI); if (count < dest.Length) dest[count++] = new(-MathF.PI, e - MechanicsMath.TwoPi); }
            else if (count < dest.Length) dest[count++] = new(s, e);
        }
    }

    private readonly record struct AngleInterval(float Start, float End);
}

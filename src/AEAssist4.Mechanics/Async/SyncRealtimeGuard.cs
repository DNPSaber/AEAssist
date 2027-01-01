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
    LateCommitMismatch = 6,
    /// <summary>已承诺轨迹自然执行完成且当前安全（无需回退同步重解）。</summary>
    CompletedSafe = 7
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
    /// <summary>纯辅助模式（<c>ControlMovement == false</c>）：手动走位偏离建议轨迹或晚提交拼接失配时不触发回退告警，仅静默请求重规划（不抑制真实危险告警）。</summary>
    public bool AssistOnlyMode { get; init; }
    /// <summary>玩家当前非平面遍历状态、所在岛屿与滞空锁快照。</summary>
    public TraversalStateSnapshot TraversalState { get; init; }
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
    /// <summary>沿当前步行折线超前时允许按垂距放行的最大点距上限（yalms；超出说明发生位移/瞬移跳变，必须立即重解）。</summary>
    public const float MaxForwardLeadLineRelaxYalms = 1.40f;
    /// <summary>最大允许方案陈旧度（毫秒）。</summary>
    public const long MaxAllowedStalenessMs = 150L;
    /// <summary>轻超时最大允许点距拼接误差（yalms）。</summary>
    public const float MaxLateCommitSpliceErrorYalms = 0.25f;
    /// <summary>轻超时新计划首段折线最大允许垂距拼接误差（yalms）。</summary>
    public const float MaxLateCommitSpliceLineDeviationYalms = 0.45f;
    /// <summary>轨迹自然完成后的安全驻留宽限窗口（秒），避免结束后立即跌落同步回退。</summary>
    public const float CompletedPlanGraceSec = 0.50f;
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

    /// <summary>
    /// 直接采纳同步回退或冷启动求解产出的有效轨迹方案作为当前活跃轨迹，
    /// 消除同步回退与后台异步旧计划之间 20ms 级高频目标往返跳变（零堆分配）。
    /// </summary>
    public bool AdoptSyncPlan(CommittedTrajectoryPlan syncPlan, ulong currentEpoch)
    {
        ArgumentNullException.ThrowIfNull(syncPlan);
        if (!syncPlan.IsValid || syncPlan.WasPreempted || syncPlan.Epoch != currentEpoch)
            return false;

        _activePlan.CopyFrom(syncPlan);
        _hasActivePlan = true;
        _pendingPlan.Clear();
        _hasPendingPlan = false;
        return true;
    }

    // Only discard a trajectory when the confirmed landing is this frame's walkable position.
    public bool TryReanchorAfterDisplacement(Vector2 landing, Vector2 self, in WalkableDomain domain, float nowSec)
    {
        if (landing != self || !float.IsFinite(self.X) || !float.IsFinite(self.Y)
            || !float.IsFinite(nowSec) || !domain.ContainsWalkable(self, nowSec))
            return false;
        Reset();
        return true;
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
        var latencyBudget = input.LatencyBudget;
        if (stillness.IsEnforcedAt(input.NowSec, in latencyBudget))
        {
            var effectiveMode = stillness.Mode != WorldSpecialMode.None ? stillness.Mode : WorldSpecialMode.Pyretic;
            var suppressActions = effectiveMode == WorldSpecialMode.Pyretic;
            return new RealtimeGuardDecision
            {
                Reason = RealtimeGuardReason.StillnessEmergencyStop, NeedsMove = false,
                TargetPointXZ = input.SelfPositionXZ, HasFacingLock = gazeActive, LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                SuppressActions = suppressActions, SuppressTargetFacingActions = gazeActive, ForceCancelCast = input.IsCasting && suppressActions,
                StopAutoAttack = suppressActions, ImminentSpecialMode = effectiveMode
            };
        }

        var walkableDomain = input.WalkableDomain;
        var traversalState = input.TraversalState;
        var lateMismatch = false;
        if (_hasPendingPlan && input.NowSec + 1e-4f >= _pendingPlan.CommitAtSec)
        {
            if (IsLateCommitSpliceCompatible(_pendingPlan, input.NowSec, input.SelfPositionXZ, in walkableDomain, frameHazards, in latencyBudget, in traversalState))
            {
                (_activePlan, _pendingPlan) = (_pendingPlan, _activePlan);
                _hasActivePlan = true; _pendingPlan.Clear(); _hasPendingPlan = false;
            }
            else { _pendingPlan.Clear(); _hasPendingPlan = false; lateMismatch = true; }
        }

        var arrivalDeadband = input.SolverConfig is { ArrivalDeadbandYalms: > 0.05f } cfgDeadband
            ? cfgDeadband.ArrivalDeadbandYalms
            : 0.25f;
        var effectiveSafetyMargin = input.SolverConfig is { SafetyMarginYalms: > 0f } cfgMargin
            ? cfgMargin.SafetyMarginYalms
            : input.LatencyBudget.SpatialMarginYalms;
        var effectiveCushionSec = MathF.Max(
            input.SolverConfig is { SnapshotCushionSec: > 0f } cfgCushion
                ? cfgCushion.SnapshotCushionSec
                : SolverConfig.Default.SnapshotCushionSec,
            input.LatencyBudget.ComputeExitMarginSec(willStopAtGoal: true));
        var baseCompletionHorizonSec = input.SolverConfig is { L0HorizonSafeSec: > 0f } cfgHorizon
            ? cfgHorizon.L0HorizonSafeSec
            : SolverConfig.Default.L0HorizonSafeSec;
        var maxLongCastHorizonSec = input.SolverConfig is { MaxLongCastHorizonSec: > 0f } cfgMaxLong
            ? cfgMaxLong.MaxLongCastHorizonSec
            : SolverConfig.Default.MaxLongCastHorizonSec;
        var completionHorizonSec = HybridAvoidanceSolver.ComputeEffectiveHorizonSecForSpan(
            frameHazards,
            input.SelfPositionXZ,
            input.NowSec,
            baseCompletionHorizonSec,
            maxLongCastHorizonSec,
            effectiveSafetyMargin,
            effectiveCushionSec,
            in traversalState);
        var outsideLearnedDeathwall = !walkableDomain.LearnedDeathwall.IsUnbounded
            && !walkableDomain.LearnedDeathwall.ContainsPlayer(input.SelfPositionXZ);
        var selfUnsafe = !traversalState.IsAirborneOrLocked
            && (outsideLearnedDeathwall
                || HasImminentHazardViolation(frameHazards, input.SelfPositionXZ, input.NowSec, input.LatencyBudget, effectiveSafetyMargin, in traversalState));

        if (_hasActivePlan && input.NowSec > _activePlan.EndSec)
        {
            var withinGrace = (input.NowSec - _activePlan.EndSec) <= CompletedPlanGraceSec;
            if (withinGrace
                && !selfUnsafe
                && !lateMismatch
                && Vector2.Distance(input.SelfPositionXZ, _activePlan.TargetPointXZ) <= arrivalDeadband + 0.05f
                && IsPositionSafeForCompletion(frameHazards, input.SelfPositionXZ, input.NowSec, effectiveSafetyMargin, completionHorizonSec, effectiveCushionSec, in traversalState)
                && input.Goal.IsSatisfiedAt(input.SelfPositionXZ))
            {
                return new RealtimeGuardDecision
                {
                    Reason = RealtimeGuardReason.CompletedSafe,
                    NeedsMove = false,
                    TargetPointXZ = input.SelfPositionXZ,
                    DesiredVelocityXZ = Vector2.Zero,
                    HasFacingLock = gazeActive,
                    LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                    SuppressTargetFacingActions = gazeActive,
                    StopAutoAttack = gazeActive,
                    WantAntiKnockback = _activePlan.WantAntiKnockback
                };
            }

            _activePlan.Clear();
            _hasActivePlan = false;
        }

        if (!_hasActivePlan || !_activePlan.EvaluateAt(input.NowSec, input.SelfPositionXZ, out var sample, MaxTrackingDeviationYalms))
        {
            if (input.TraversalState.IsAirborneOrLocked)
            {
                return new RealtimeGuardDecision
                {
                    Reason = RealtimeGuardReason.TrackingCommittedPlan, NeedsMove = false,
                    TargetPointXZ = input.SelfPositionXZ, DesiredVelocityXZ = Vector2.Zero,
                    HasFacingLock = gazeActive, LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                    SuppressTargetFacingActions = gazeActive, StopAutoAttack = gazeActive
                };
            }

            var selfThreatenedWithoutPlan = selfUnsafe
                || (!traversalState.IsAirborneOrLocked
                    && HasDelayedSnapshotViolation(frameHazards, input.SelfPositionXZ, input.NowSec, effectiveSafetyMargin, effectiveCushionSec, in traversalState));
            if (selfThreatenedWithoutPlan)
                return BuildReflex(in input, frameHazards, RealtimeGuardReason.ImminentHazardReflexFallback, gazeActive, gazeFacing, input.TurretModeEnabled);
            if (lateMismatch)
            {
                if (input.AssistOnlyMode)
                {
                    _activePlan.Clear();
                    _hasActivePlan = false;
                    return new RealtimeGuardDecision
                    {
                        Reason = RealtimeGuardReason.IdleSafe,
                        TargetPointXZ = input.SelfPositionXZ,
                        HasFacingLock = gazeActive,
                        LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                        SuppressTargetFacingActions = gazeActive,
                        StopAutoAttack = gazeActive,
                        GuardFallbackActive = false,
                        RequestReplan = true
                    };
                }
                return BuildReflex(in input, frameHazards, RealtimeGuardReason.LateCommitMismatch, gazeActive, gazeFacing, input.TurretModeEnabled);
            }

            if (input.AssistOnlyMode && _hasActivePlan)
            {
                _activePlan.Clear();
                _hasActivePlan = false;
                return new RealtimeGuardDecision
                {
                    Reason = RealtimeGuardReason.IdleSafe,
                    TargetPointXZ = input.SelfPositionXZ,
                    HasFacingLock = gazeActive,
                    LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                    SuppressTargetFacingActions = gazeActive,
                    StopAutoAttack = gazeActive,
                    GuardFallbackActive = false,
                    RequestReplan = true
                };
            }

            return new RealtimeGuardDecision
            {
                Reason = RealtimeGuardReason.IdleSafe, TargetPointXZ = input.SelfPositionXZ,
                HasFacingLock = gazeActive, LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                SuppressTargetFacingActions = gazeActive, StopAutoAttack = gazeActive
            };
        }

        // 原子滞空/弹跳/传送段：严禁触发追踪偏差或瞬时反射回退，保持中立零速度防止空中误输入。
        var isAtomicFlight = input.TraversalState.IsAirborneOrLocked
            || sample.MoveMode is TrajectoryMoveMode.JumpPad or TrajectoryMoveMode.Portal;
        if (isAtomicFlight)
        {
            return new RealtimeGuardDecision
            {
                Reason = RealtimeGuardReason.TrackingCommittedPlan,
                NeedsMove = false,
                TargetPointXZ = sample.SegmentEndXZ,
                DesiredVelocityXZ = Vector2.Zero,
                HasFacingLock = gazeActive || sample.HasFacingLock,
                LockedFacingRad = gazeActive ? gazeFacing : (sample.HasFacingLock ? sample.LockedFacingRad : input.SelfFacingRad),
                SuppressTargetFacingActions = gazeActive || sample.HasFacingLock,
                StopAutoAttack = gazeActive || sample.HasFacingLock,
                WantSprint = false,
                WantAntiKnockback = _activePlan.WantAntiKnockback
            };
        }

        // 特殊技能/场景交互静止触发窗：输出中立零速度急停，不触发前瞻位移覆盖。
        if (sample.MoveMode is TrajectoryMoveMode.DutyAction or TrajectoryMoveMode.Interact)
        {
            return new RealtimeGuardDecision
            {
                Reason = RealtimeGuardReason.TrackingCommittedPlan,
                NeedsMove = false,
                TargetPointXZ = input.SelfPositionXZ,
                DesiredVelocityXZ = Vector2.Zero,
                HasFacingLock = gazeActive || sample.HasFacingLock,
                LockedFacingRad = gazeActive ? gazeFacing : (sample.HasFacingLock ? sample.LockedFacingRad : input.SelfFacingRad),
                SuppressTargetFacingActions = gazeActive || sample.HasFacingLock,
                StopAutoAttack = gazeActive || sample.HasFacingLock,
                WantSprint = false,
                WantAntiKnockback = _activePlan.WantAntiKnockback
            };
        }

        var stalenessMs = Math.Max(0L, input.SampledAtMs - _activePlan.InputSampledAtMs);
        var err = ComputeTrackingDeviation(_activePlan, in sample, input.SelfPositionXZ);
        if (stalenessMs > MaxAllowedStalenessMs)
        {
            _activePlan.Clear();
            _hasActivePlan = false;
            return BuildReflex(in input, frameHazards, RealtimeGuardReason.PlanStaleFallback, gazeActive, gazeFacing, input.TurretModeEnabled);
        }
        if (err > MaxTrackingDeviationYalms)
        {
            _activePlan.Clear();
            _hasActivePlan = false;
            if (input.AssistOnlyMode)
            {
                if (selfUnsafe
                    || (!traversalState.IsAirborneOrLocked
                        && HasDelayedSnapshotViolation(frameHazards, input.SelfPositionXZ, input.NowSec, effectiveSafetyMargin, effectiveCushionSec, in traversalState)))
                {
                    return BuildReflex(in input, frameHazards, RealtimeGuardReason.ImminentHazardReflexFallback, gazeActive, gazeFacing, input.TurretModeEnabled);
                }

                return new RealtimeGuardDecision
                {
                    Reason = RealtimeGuardReason.IdleSafe,
                    TargetPointXZ = input.SelfPositionXZ,
                    HasFacingLock = gazeActive,
                    LockedFacingRad = gazeActive ? gazeFacing : input.SelfFacingRad,
                    SuppressTargetFacingActions = gazeActive,
                    StopAutoAttack = gazeActive,
                    GuardFallbackActive = false,
                    RequestReplan = true
                };
            }

            return BuildReflex(in input, frameHazards, RealtimeGuardReason.TrackingDeviationFallback, gazeActive, gazeFacing, input.TurretModeEnabled);
        }
        var activeSegMove = !sample.IsWaiting && !sample.IsCompleted && sample.MoveMode != TrajectoryMoveMode.Stop;
        // 若当前计划静止且延迟快照 AoE 已进入快照缓冲窗，或新刷出的即时危险覆盖了当前计划到达落点，则立即熔断回退。
        // 到达落点检测仅收窄至 ImminentHazardHorizonSec（0.30s + 快照缓冲），防止远期 Wave +1 威胁误熔断正在执行的 Wave 0 / L2 SIPP 逃生计划。
        var stationaryDelayedThreat = !activeSegMove
            && !traversalState.IsAirborneOrLocked
            && HasDelayedSnapshotViolation(frameHazards, input.SelfPositionXZ, input.NowSec, effectiveSafetyMargin, effectiveCushionSec, in traversalState);
        var planTargetCompromised = activeSegMove
            && _activePlan.Tier != SolveTier.Unavoidable
            && !traversalState.IsAirborneOrLocked
            && !IsPositionSafeForCompletion(
                frameHazards,
                _activePlan.TargetPointXZ,
                MathF.Max(input.NowSec, _activePlan.EndSec),
                effectiveSafetyMargin,
                ImminentHazardHorizonSec,
                effectiveCushionSec,
                in traversalState);
        // 若已提交的计划携带生存必选的离散位移救援且落点安全，不得因原地/保底步行终点仍在即发危险内而误熔断丢弃位移计划。
        var mobilityRescueActive = _activePlan.PlannedMobility.HasAction
            && _activePlan.PlannedMobility.IsSurvivalMandatory
            && IsPositionSafeForCompletion(
                frameHazards,
                _activePlan.PlannedMobility.LandingPosXZ,
                MathF.Max(input.NowSec, _activePlan.PlannedMobility.ExecuteAtSec),
                effectiveSafetyMargin,
                ImminentHazardHorizonSec,
                effectiveCushionSec,
                in traversalState);
        if (!mobilityRescueActive && (selfUnsafe || stationaryDelayedThreat || planTargetCompromised))
            return BuildReflex(in input, frameHazards, RealtimeGuardReason.ImminentHazardReflexFallback, gazeActive, gazeFacing, input.TurretModeEnabled);

        var lookaheadTargetXZ = sample.SegmentEndXZ;
        var stage0Count = _activePlan.GetStage0SegmentCount();
        var activeSegIndex = sample.ActiveSegmentIndex;
        if (activeSegMove
            && activeSegIndex + 1 < stage0Count
            && Vector2.Distance(input.SelfPositionXZ, lookaheadTargetXZ) <= 0.25f)
        {
            ref readonly var nextSeg = ref _activePlan.Segments[activeSegIndex + 1];
            if (nextSeg.MoveMode is not (TrajectoryMoveMode.Wait
                or TrajectoryMoveMode.Stop
                or TrajectoryMoveMode.Knockback
                or TrajectoryMoveMode.JumpPad
                or TrajectoryMoveMode.Portal
                or TrajectoryMoveMode.Interact
                or TrajectoryMoveMode.DutyAction
                or TrajectoryMoveMode.StateZone)
                && (nextSeg.Flags & (TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsPreviewOnly)) == 0)
            {
                activeSegIndex++;
                lookaheadTargetXZ = nextSeg.EndXZ;
            }
        }

        // 若当前已处于最终可执行段且落入终点死区、原地安全并满足目标，立即停步避免多余抖动。
        var isFinalStage0Seg = stage0Count == 0 || activeSegIndex >= stage0Count - 1;
        var distToTarget = Vector2.Distance(input.SelfPositionXZ, lookaheadTargetXZ);
        var withinFinalSafeDeadband = isFinalStage0Seg
            && distToTarget <= arrivalDeadband
            && IsPositionSafeForCompletion(frameHazards, input.SelfPositionXZ, input.NowSec, effectiveSafetyMargin, completionHorizonSec, effectiveCushionSec, in traversalState)
            && input.Goal.IsSatisfiedAt(input.SelfPositionXZ);

        var needsMove = activeSegMove
            && !withinFinalSafeDeadband
            && (_activePlan.NeedsMove || distToTarget > arrivalDeadband);
        return new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan, NeedsMove = needsMove,
            TargetPointXZ = needsMove ? lookaheadTargetXZ : input.SelfPositionXZ,
            DesiredVelocityXZ = needsMove ? sample.VelocityXZ : Vector2.Zero,
            HasFacingLock = gazeActive || sample.HasFacingLock,
            LockedFacingRad = gazeActive ? gazeFacing : (sample.HasFacingLock ? sample.LockedFacingRad : input.SelfFacingRad),
            SuppressTargetFacingActions = gazeActive || sample.HasFacingLock,
            StopAutoAttack = gazeActive || sample.HasFacingLock,
            RequestReplan = lateMismatch,
            WantSprint = sample.RequiresSprint || _activePlan.WantSprint,
            WantAntiKnockback = _activePlan.WantAntiKnockback
        };
    }

    private const float ProgressiveGazeMaxTightenSourceRad = MathF.PI * 0.45f;
    private const float ProgressiveGazeTightHalfAngleRad = MathF.PI * 0.30f;
    private const float ProgressiveGazeMinimalHalfAngleRad = MathF.PI * 0.26f;

    /// <summary>求解多凝视禁止弧并集补集下的最小转角安全朝向（3+ 眼宽弧覆满整圆时按 0.30π → 0.26π 渐进收紧）。</summary>
    public static bool TrySolveMinimumSafeFacing(
        float currentFacingRad, float nowSec, in LatencyBudgetModel budget,
        ReadOnlySpan<ForbiddenFacingArc> primary, ReadOnlySpan<ForbiddenFacingArc> secondary, out float safeFacingRad)
    {
        var norm = MechanicsMath.WrapAngleRad(currentFacingRad);
        if (!TrySolveMinimumSafeFacingPass(norm, nowSec, in budget, primary, secondary, maxGazeHalfAngleClampRad: 0f, out safeFacingRad, out var hasActiveArc))
        {
            if (!hasActiveArc)
                return false;
            if (!TrySolveMinimumSafeFacingPass(norm, nowSec, in budget, primary, secondary, ProgressiveGazeTightHalfAngleRad, out safeFacingRad, out _)
                && !TrySolveMinimumSafeFacingPass(norm, nowSec, in budget, primary, secondary, ProgressiveGazeMinimalHalfAngleRad, out safeFacingRad, out _))
            {
                safeFacingRad = MechanicsMath.WrapAngleRad(norm + MathF.PI);
            }
        }
        return true;
    }

    private static bool TrySolveMinimumSafeFacingPass(
        float norm, float nowSec, in LatencyBudgetModel budget,
        ReadOnlySpan<ForbiddenFacingArc> primary, ReadOnlySpan<ForbiddenFacingArc> secondary,
        float maxGazeHalfAngleClampRad, out float safeFacingRad, out bool hasActiveArc)
    {
        Span<AngleInterval> raw = stackalloc AngleInterval[64];
        var rawCount = 0;
        AppendActiveArcs(primary, nowSec, budget, raw, ref rawCount, maxGazeHalfAngleClampRad);
        AppendActiveArcs(secondary, nowSec, budget, raw, ref rawCount, maxGazeHalfAngleClampRad);
        if (rawCount == 0)
        {
            hasActiveArc = false;
            safeFacingRad = norm;
            return false;
        }

        hasActiveArc = true;
        for (var i = 1; i < rawCount; i++)
        {
            var k = raw[i]; var j = i - 1;
            while (j >= 0 && raw[j].Start > k.Start) { raw[j + 1] = raw[j]; j--; }
            raw[j + 1] = k;
        }
        Span<AngleInterval> merged = stackalloc AngleInterval[64];
        var mCount = 0; var cur = raw[0];
        for (var i = 1; i < rawCount; i++)
        {
            if (raw[i].Start <= cur.End + 1e-5f) cur = new AngleInterval(cur.Start, MathF.Max(cur.End, raw[i].End));
            else { merged[mCount++] = cur; cur = raw[i]; }
        }
        merged[mCount++] = cur;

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
        if (float.IsFinite(bestTurn))
        {
            safeFacingRad = best;
            return true;
        }

        safeFacingRad = MechanicsMath.WrapAngleRad(norm + MathF.PI);
        return false;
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

        var ps = new SolverPlayerState { Position = input.SelfPositionXZ, MoveSpeedYalmsPerSec = input.MoveSpeedYalmsPerSec > 0.1f ? input.MoveSpeedYalmsPerSec : 6.0f, IsCasting = input.IsCasting, RemainingCastSec = input.RemainingCastSec, SlidecastWindowActive = input.SlidecastWindowActive, TraversalState = input.TraversalState };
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
        var traversalState = input.TraversalState;
        if (forceCancelCast && input.SlidecastWindowActive
            && HasSafeSlidecastExitMargin(hazards, input.SelfPositionXZ, res.TargetPoint, ps.MoveSpeedYalmsPerSec, input.NowSec, input.LatencyBudget, in traversalState))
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

    private static bool HasSafeSlidecastExitMargin(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 selfPos,
        Vector2 targetPos,
        float speed,
        float nowSec,
        in LatencyBudgetModel budget,
        in TraversalStateSnapshot traversalState)
    {
        var earliestThreat = float.PositiveInfinity;
        var horizonEnd = nowSec + MathF.Max(ImminentHazardHorizonSec, (Vector2.Distance(selfPos, targetPos) / (speed > 0.1f ? speed : 6.0f)) + budget.ComputeExitMarginSec(true));
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec || h.StartSec > horizonEnd) continue;
            var winStart = MathF.Max(nowSec, h.StartSec);
            var winEnd = MathF.Min(horizonEnd, h.EndSec);
            if (!HazardSweep.IsPointSafeAcross(in h, selfPos, winStart, winEnd, budget.SpatialMarginYalms, budget.SpatialMarginYalms))
            {
                var threatSec = h.IsMovingOrRotating && h.StartSec <= nowSec ? winStart : MathF.Max(nowSec, h.StartSec);
                if (threatSec < earliestThreat)
                    earliestThreat = threatSec;
            }
        }
        if (!float.IsFinite(earliestThreat))
            return true;
        var dist = Vector2.Distance(selfPos, targetPos);
        var effectiveSpeed = speed > 0.1f ? speed : 6.0f;
        var cushion = budget.ComputeExitMarginSec(true);
        return (dist / effectiveSpeed) + cushion <= earliestThreat - nowSec;
    }

    private static bool IsLateCommitSpliceCompatible(
        CommittedTrajectoryPlan pending,
        float nowSec,
        Vector2 selfPosXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> frameHazards,
        in LatencyBudgetModel budget,
        in TraversalStateSnapshot traversalState)
    {
        if (!pending.EvaluateAt(nowSec, selfPosXZ, out var pendingSample, MaxTrackingDeviationYalms))
            return false;

        // 快速路径：与时间插值点严格在刚性 0.25y 容差内。
        if (Vector2.Distance(selfPosXZ, pendingSample.PositionXZ) <= MaxLateCommitSpliceErrorYalms)
            return true;

        // 携带生存必选离散位移救援且落点安全时，允许在最大追踪偏差内直接接管，避免保底步行中点/等待段处于即发危险内触发 LateCommitMismatch 丢弃救命位移。
        if (pending.PlannedMobility.HasAction
            && pending.PlannedMobility.IsSurvivalMandatory
            && Vector2.Distance(selfPosXZ, pendingSample.PositionXZ) <= MaxTrackingDeviationYalms
            && IsPositionSafeForCompletion(
                frameHazards,
                pending.PlannedMobility.LandingPosXZ,
                MathF.Max(nowSec, pending.PlannedMobility.ExecuteAtSec),
                budget.SpatialMarginYalms,
                ImminentHazardHorizonSec,
                budget.ComputeExitMarginSec(true),
                in traversalState))
        {
            return true;
        }

        // 放宽刚性点距误杀：对于可跑动首段，校验点到首段折线的垂距与直达可行性。
        var stage0Count = pending.GetStage0SegmentCount();
        if (stage0Count <= 0
            || pendingSample.IsWaiting
            || pendingSample.IsCompleted
            || pendingSample.MoveMode is not (TrajectoryMoveMode.Run or TrajectoryMoveMode.Slidecast or TrajectoryMoveMode.ForcedMarch))
        {
            return false;
        }

        var segIdx = Math.Clamp(pendingSample.ActiveSegmentIndex, 0, stage0Count - 1);
        ref readonly var seg = ref pending.Segments[segIdx];
        var distToSegSq = CommittedTrajectoryPlan.DistanceSquaredPointToSegment(selfPosXZ, seg.StartXZ, seg.EndXZ);
        if (distToSegSq > MaxLateCommitSpliceLineDeviationYalms * MaxLateCommitSpliceLineDeviationYalms)
            return false;

        // 限制纵向漂移在最大追踪偏差内，防止拼接完全过时的旧轨迹。
        if (Vector2.Distance(selfPosXZ, pendingSample.PositionXZ) > MaxTrackingDeviationYalms)
            return false;

        // 校验当前位置与指向段终点中点的可行走性与瞬时安全可达性。
        var mid = (selfPosXZ + seg.EndXZ) * 0.5f;
        if ((!domain.Arena.IsUnbounded || domain.FloorGrid is { HasData: true })
            && (!domain.ContainsWalkable(selfPosXZ, nowSec) || !domain.ContainsWalkable(mid, nowSec)))
            return false;
        if (!traversalState.IsAirborneOrLocked && HasImminentHazardViolation(frameHazards, mid, nowSec, in budget, budget.SpatialMarginYalms, in traversalState))
            return false;

        return true;
    }

    private static float ComputeTrackingDeviation(
        CommittedTrajectoryPlan plan,
        in TrajectorySample sample,
        Vector2 selfPosXZ)
    {
        var pointErr = Vector2.Distance(selfPosXZ, sample.PositionXZ);
        if (pointErr <= MaxTrackingDeviationYalms || pointErr > MaxForwardLeadLineRelaxYalms)
            return pointErr;

        // 玩家在规划折线上略微超前（例如疾跑或起步更快）时，按当前段的垂距与端点距离放行，避免误熔断。
        var stage0Count = plan.GetStage0SegmentCount();
        if (sample.IsWaiting
            || sample.IsCompleted
            || (uint)sample.ActiveSegmentIndex >= (uint)stage0Count
            || sample.MoveMode is not (TrajectoryMoveMode.Run or TrajectoryMoveMode.Slidecast or TrajectoryMoveMode.ForcedMarch))
        {
            return pointErr;
        }

        ref readonly var seg = ref plan.Segments[sample.ActiveSegmentIndex];
        var lineErr = MathF.Sqrt(CommittedTrajectoryPlan.DistanceSquaredPointToSegment(selfPosXZ, seg.StartXZ, seg.EndXZ));
        // 若仍在折线廊道内且沿前进方向超前（未落后于起点），采用折线垂距判定。
        var segVec = seg.EndXZ - seg.StartXZ;
        if (segVec.LengthSquared() > 1e-6f && Vector2.Dot(selfPosXZ - sample.PositionXZ, segVec) >= 0f)
            return lineErr;

        return pointErr;
    }

    private static bool IsPositionSafeForCompletion(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pos,
        float nowSec,
        float safetyMargin,
        float horizonSec,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState)
    {
        var horizonEnd = nowSec + MathF.Max(ImminentHazardHorizonSec, horizonSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec || h.StartSec - snapshotCushionSec > horizonEnd)
                continue;
            var winStart = MathF.Max(nowSec, h.StartSec);
            var winEnd = MathF.Min(horizonEnd + snapshotCushionSec, h.EndSec);
            if (winEnd < winStart)
                winEnd = winStart;
            if (!HazardSweep.IsPointSafeAcross(in h, pos, winStart, winEnd, safetyMargin, safetyMargin))
                return false;
        }
        return true;
    }

    private static bool HasImminentHazardViolation(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pos,
        float nowSec,
        in LatencyBudgetModel budget,
        float safetyMargin,
        in TraversalStateSnapshot traversalState)
    {
        var margin = MathF.Max(budget.SpatialMarginYalms, safetyMargin);
        var horizonEnd = nowSec + ImminentHazardHorizonSec;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.StartSec > horizonEnd || h.EndSec <= nowSec) continue;
            var winStart = MathF.Max(nowSec, h.StartSec);
            var winEnd = MathF.Min(horizonEnd, h.EndSec);
            if (!HazardSweep.IsPointSafeAcross(in h, pos, winStart, winEnd, margin, margin))
                return true;
        }
        return false;
    }

    private static bool HasDelayedSnapshotViolation(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pos,
        float nowSec,
        float safetyMargin,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState)
    {
        var horizonEnd = nowSec + ImminentHazardHorizonSec;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var h))
                continue;
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec || h.StartSec - snapshotCushionSec > horizonEnd)
                continue;
            var winStart = MathF.Max(nowSec, h.StartSec);
            var winEnd = MathF.Min(horizonEnd + snapshotCushionSec, h.EndSec);
            if (winEnd < winStart)
                winEnd = winStart;
            if (!HazardSweep.IsPointSafeAcross(in h, pos, winStart, winEnd, safetyMargin, safetyMargin))
                return true;
        }
        return false;
    }

    private static void AppendActiveArcs(
        ReadOnlySpan<ForbiddenFacingArc> arcs, float nowSec, in LatencyBudgetModel budget,
        Span<AngleInterval> dest, ref int count, float maxGazeHalfAngleClampRad = 0f)
    {
        for (var i = 0; i < arcs.Length; i++)
        {
            ref readonly var arc = ref arcs[i];
            if (arc.HalfAngleRad <= 1e-5f) continue;
            if (nowSec < arc.ActivateAtSec - budget.ComputeFacingPreLockSec(arc.IsReturnStun) || nowSec > arc.ExpireAtSec) continue;
            var rawHalf = arc.HalfAngleRad;
            if (maxGazeHalfAngleClampRad > 0f
                && rawHalf > maxGazeHalfAngleClampRad
                && rawHalf <= ProgressiveGazeMaxTightenSourceRad)
            {
                rawHalf = maxGazeHalfAngleClampRad;
            }
            var half = Math.Clamp(rawHalf, 0f, MathF.PI);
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

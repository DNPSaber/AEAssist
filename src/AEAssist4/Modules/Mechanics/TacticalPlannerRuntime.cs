using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>单帧战术求解运行时的只读输出快照（纯值类型、零堆分配）。</summary>
public readonly struct TacticalSolveFrameOutput
{
    /// <summary>求解器产出的单帧结果（含多层硬约束满足度、输出价值代价、火中取栗与离散位移方案）。</summary>
    public SolverResult Result { get; init; }
    /// <summary>最终生效的可行走域（含无界走廊 L0 落点验证更新后的补丁）。</summary>
    public WalkableDomain Domain { get; init; }
    /// <summary>当前玩家坐标是否位于活跃危险原语内。</summary>
    public bool PlayerInDangerHint { get; init; }
    /// <summary>本帧实际送入求解器的未来前瞻威胁数量（0..32）。</summary>
    public int FutureHazardCount { get; init; }
    /// <summary>最终合并了求解器/实时护栏定向弹跳垫锁向后的有效锁向弧度。</summary>
    public float? EffectiveLockedFacingRad { get; init; }
    /// <summary>本帧求解器收敛后实际体现的有效额外安全余量（yalms，供诊断与回归观测）。</summary>
    public float EffectiveExtraClearanceYalms { get; init; }
}

/// <summary>
/// 战术求解运行时（单线程调用入口、零堆分配）：
/// 统一合并 <see cref="EncounterMechanicSink.FutureHazards"/> 与远期波次前瞻威胁（替换写死的 <c>futureHazardCount = 0</c>），
/// 将 <see cref="HardConstraintBuffer"/>、<see cref="CombatValueField"/>、<c>FutureHazards</c> 与 <see cref="MobilityOptionBuffer"/>
/// 完整送入 <see cref="MechanicsSolveDispatcher"/>，并托管多波 <see cref="CommittedTrajectoryPlan"/>、
/// 双缓冲雷达快照与 <see cref="MechanicsUnplannedHitTracker"/> 统计。
/// </summary>
public sealed class TacticalPlannerRuntime : IDisposable
{
    private const float DeferredWaveStartThresholdSec = 0.15f;
    private const float NormalMoveSpeedYalmsPerSec = 6.0f;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly MechanicsUnplannedHitTracker _unplannedHits;
    private readonly RollingPatchSampler? _patchSampler;
    private readonly MovementArbiter? _movementArbiter;

    private readonly HazardPrimitive[] _futureHazards = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
    private readonly KinematicsSpec[] _sortedKnockbacks = new KinematicsSpec[EncounterMechanicSink.MaxKnockbacks];
    private readonly BranchSafeRegion[] _choreographyBranchScratch = new BranchSafeRegion[8];
    private readonly RadarRenderSnapshot[] _radarBuffers = [new(), new()];
    private readonly RadarGuideBuilder _radarGuides = new();

    private int _futureHazardCount;
    private int _readRadarIndex;
    private bool _hasRadarSnapshot;
    private bool _disposed;

    /// <summary>构造战术求解运行时。</summary>
    public TacticalPlannerRuntime(
        Configuration configuration,
        EncounterHost encounterHost,
        MechanicsSolveDispatcher solveDispatcher,
        MechanicsUnplannedHitTracker unplannedHits,
        RollingPatchSampler? patchSampler = null,
        MovementArbiter? movementArbiter = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _solveDispatcher = solveDispatcher ?? throw new ArgumentNullException(nameof(solveDispatcher));
        _unplannedHits = unplannedHits ?? throw new ArgumentNullException(nameof(unplannedHits));
        _patchSampler = patchSampler;
        _movementArbiter = movementArbiter;
    }

    /// <summary>最近一帧是否已生成有效雷达/3D 场景引导快照。</summary>
    public bool HasRadarSnapshot => _hasRadarSnapshot;

    /// <summary>最近一帧求解器认为玩家所处站位是否安全。</summary>
    public bool LastPlayerThoughtSafe { get; private set; } = true;

    /// <summary>最近一帧实际送入求解器的未来前瞻威胁数量。</summary>
    public int LastFutureHazardCount => _futureHazardCount;

    /// <summary>最近一帧未来前瞻威胁只读切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardPrimitive> LastFutureHazards => _futureHazards.AsSpan(0, _futureHazardCount);

    /// <summary>最近一帧求解结果。</summary>
    public SolverResult LastResult => _solveDispatcher.LastResult;

    /// <summary>最近一帧规划出的离散位移方案。</summary>
    public PlannedMobilityAction LastPlannedMobility => _solveDispatcher.LastResult.PlannedMobility;

    /// <summary>最近一帧求解轨迹段只读切片（零堆分配）。</summary>
    public ReadOnlySpan<TrajectorySegment> LastSegments => _solveDispatcher.LastSegments;

    /// <summary>最近一帧 Stage 0 是否包含活跃非平面过渡动作。</summary>
    public bool LastHasActiveTransitionAction => _solveDispatcher.LastHasActiveTransitionAction;

    /// <summary>最近一帧 Stage 0 首个非平面过渡动作段。</summary>
    public TrajectorySegment LastActiveTransitionSegment => _solveDispatcher.LastActiveTransitionSegment;

    /// <summary>最近一帧实时护栏决策理由。</summary>
    public RealtimeGuardReason LastGuardReason => _solveDispatcher.LastGuardReason;

    /// <summary>最近一帧实时护栏决策快照。</summary>
    public RealtimeGuardDecision LastGuardDecision => _solveDispatcher.LastGuardDecision;

    /// <summary>最近一帧动态收敛后体现的有效额外安全余量（yalms）。</summary>
    public float LastEffectiveExtraClearanceYalms { get; private set; }

    /// <summary>累计观测到的非计划吃伤次数。</summary>
    public int TotalUnplannedHitCount => _unplannedHits.TotalHitCount;

    /// <summary>获取求解调度器只读诊断统计。</summary>
    public SolveDispatchStats GetSolveStats() => _solveDispatcher.GetStats();

    /// <summary>复制最近观测到的非计划吃伤记录。</summary>
    public int CopyRecentUnplannedHits(Span<UnplannedHitRecord> destination) => _unplannedHits.CopyRecent(destination);

    /// <summary>清空内存中的非计划吃伤历史记录。</summary>
    public void ClearUnplannedHitHistory() => _unplannedHits.ClearHistory();

    /// <summary>尝试获取最新双缓冲雷达渲染快照。</summary>
    public bool TryGetSnapshot(out RadarRenderSnapshot snapshot)
    {
        if (!_hasRadarSnapshot)
        {
            snapshot = null!;
            return false;
        }

        snapshot = _radarBuffers[_readRadarIndex];
        return true;
    }

    /// <summary>
    /// 收集当帧与远期波次的 <c>FutureHazards</c> 并执行同步/异步多层求解（零堆分配）。
    /// </summary>
    public TacticalSolveFrameOutput Solve(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        CombatObjectiveBuilder objectiveBuilder,
        in CombatObjectiveFrameOutput objective,
        bool controlMovement = true,
        Vector2? observedLanding = null)
    {
        var settings = _configuration.Mechanics;
        var sink = perceptionPipeline.Sink;
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;
        var playerPos3D = perception.PlayerPos3D;
        var playerXZ = perception.PlayerXZ;
        var arena = perception.Arena;
        var domain = perception.Domain;
        var activeHazards = objectiveBuilder.ResolvedHazards;
        var goal = objective.SolverGoal;
        var playerState = objective.PlayerState;
        var forbiddenArcs = objectiveBuilder.ForbiddenArcs;
        var clippedForbiddenArcs = forbiddenArcs[..Math.Min(forbiddenArcs.Length, TacticalInputSlot.MaxForbiddenArcs)];

        // 合并 EncounterMechanicSink.FutureHazards 与主威胁中尚未生效的远期波次（StartSec > nowSec + 0.15f），去重零分配。
        _futureHazardCount = CollectFutureHazards(
            sink.FutureHazards,
            activeHazards,
            nowSec,
            _futureHazards);
        var futureHazards = _futureHazards.AsSpan(0, _futureHazardCount);

        var playerInDangerHint = CombatObjectiveBuilder.IsPointInsideAnyHazard(
            activeHazards,
            playerXZ,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            horizonSec: settings.Coop.ToSolverConfig().L0HorizonSafeSec,
            snapshotCushionSec: settings.Coop.SnapshotCushionSec);

        var useChoreographyBranches = sink.ActiveBranchMask == 0 && objective.HasChoreographyBranchRegions;
        var activeBranchMask = useChoreographyBranches ? objective.ChoreographyBranchMask : sink.ActiveBranchMask;
        ReadOnlySpan<BranchSafeRegion> branchRegions;
        if (useChoreographyBranches)
        {
            for (var i = 0; i < 8; i++)
                _choreographyBranchScratch[i] = objective.ChoreographyBranchRegions[i];
            branchRegions = _choreographyBranchScratch;
        }
        else
        {
            branchRegions = sink.BranchRegions;
        }
        var hasResolvedBranch = !useChoreographyBranches && sink.HasResolvedBranch;

        var result = _solveDispatcher.SolveFrame(
            in domain,
            in arena,
            activeHazards,
            in goal,
            in playerState,
            nowSec,
            nowMs,
            perception.SelfVelocityXZ,
            perception.SelfFacingRad,
            perceptionPipeline.AllyPoses,
            playerInDangerHint,
            turretModeEnabled: objective.IsTurretMode,
            branchRegions: branchRegions,
            activeBranchMask: activeBranchMask,
            resolvedBranchId: useChoreographyBranches ? (byte)0 : sink.ResolvedBranchId,
            hasResolvedBranch: hasResolvedBranch,
            holdPolicyMode: objective.HoldPolicyMode,
            forbiddenArcs: clippedForbiddenArcs,
            goalDeadlineSec: objective.GoalDeadlineSec,
            futureHazards: futureHazards,
            nextStageSlotAnchors: objectiveBuilder.NextStageSlotAnchors,
            nextStageSlotDeadlines: objectiveBuilder.NextStageSlotDeadlines,
            stillnessWindow: objective.EffectiveStillness,
            platformIslands: sink.PlatformIslands,
            affordances: sink.Affordances,
            hardConstraints: objective.HardConstraints,
            combatValue: objective.SolverCombatValue,
            mobilityOptions: objective.MobilityOptions,
            controlMovement: controlMovement,
            allowDungeonExitIdle: objective.AllowDungeonExitIdle,
            observedLanding: observedLanding);

        // M-08: 无界走廊 L0 解析落点按需经 RollingPatchSampler.ValidateL0LandingPoint 兜底校验（每帧至多 3 次）。
        if (arena.IsUnbounded && _patchSampler is not null && _patchSampler.Patch.HasAnchor)
        {
            const int MaxL0LandingValidationRetries = 3;
            for (var validationAttempt = 0;
                 validationAttempt < MaxL0LandingValidationRetries
                 && result.NeedsMove
                 && result.Tier == SolveTier.L0Analytic;
                 validationAttempt++)
            {
                if (_patchSampler.ValidateL0LandingPoint(playerPos3D, result.TargetPoint, nowSec))
                    break;

                var blockedVec = result.TargetPoint - playerXZ;
                if (blockedVec.LengthSquared() > 1e-4f)
                    _patchSampler.RecordBlockedDirection(playerXZ, blockedVec, nowSec);

                domain = new WalkableDomain(arena, _patchSampler.Patch, perception.Domain.FloorGrid, perception.LearnedDeathwall);
                perceptionPipeline.UpdateLastDomain(in domain);
                _solveDispatcher.ResetTransientAndInvalidateEpoch();
                result = _solveDispatcher.SolveFrame(
                    in domain,
                    in arena,
                    activeHazards,
                    in goal,
                    in playerState,
                    nowSec,
                    nowMs,
                    perception.SelfVelocityXZ,
                    perception.SelfFacingRad,
                    perceptionPipeline.AllyPoses,
                    playerInDangerHint,
                    turretModeEnabled: objective.IsTurretMode,
                    branchRegions: branchRegions,
                    activeBranchMask: activeBranchMask,
                    resolvedBranchId: useChoreographyBranches ? (byte)0 : sink.ResolvedBranchId,
                    hasResolvedBranch: hasResolvedBranch,
                    holdPolicyMode: objective.HoldPolicyMode,
                    forbiddenArcs: clippedForbiddenArcs,
                    goalDeadlineSec: objective.GoalDeadlineSec,
                    futureHazards: futureHazards,
                    nextStageSlotAnchors: objectiveBuilder.NextStageSlotAnchors,
                    nextStageSlotDeadlines: objectiveBuilder.NextStageSlotDeadlines,
                    stillnessWindow: objective.EffectiveStillness,
                    platformIslands: sink.PlatformIslands,
                    affordances: sink.Affordances,
                    hardConstraints: objective.HardConstraints,
                    combatValue: objective.SolverCombatValue,
                    mobilityOptions: objective.MobilityOptions);
            }
        }

        // 合并求解器/实时护栏产出的定向弹跳垫锁向（仅当无更高优先级的脚本/凝视/强移/回返锁向时生效）。
        var effectiveLockedFacingRad = objective.EffectiveLockedFacingRad;
        if (effectiveLockedFacingRad is null)
        {
            var guardDec = _solveDispatcher.LastGuardDecision;
            if (guardDec.HasFacingLock && float.IsFinite(guardDec.LockedFacingRad))
            {
                effectiveLockedFacingRad = guardDec.LockedFacingRad;
            }
            else if (_solveDispatcher.LastHasActiveTransitionAction)
            {
                var activeSeg = _solveDispatcher.LastActiveTransitionSegment;
                if (activeSeg.HasFacingLock
                    && (activeSeg.Flags & TrajectorySegmentFlags.RequiresFacingLockForTrigger) != 0
                    && float.IsFinite(activeSeg.LockedFacingRad))
                {
                    effectiveLockedFacingRad = activeSeg.LockedFacingRad;
                }
            }
        }

        // 统计本帧求解器在零 DPS 损失原则下实际保留的有效额外安全余量（不篡改持久化设置）。
        var configuredExtra = MathF.Max(0f, settings.Coop.ExtraSafetyClearanceYalms);
        var hardMargin = settings.Coop.SafetyMarginYalms;
        float effectiveExtraClearance;
        if (activeHazards.IsEmpty || configuredExtra <= 1e-3f)
        {
            effectiveExtraClearance = configuredExtra;
        }
        else if (float.IsFinite(result.TargetMinHazardSdf))
        {
            effectiveExtraClearance = Math.Clamp(result.TargetMinHazardSdf - hardMargin, 0f, configuredExtra);
        }
        else
        {
            var effGoal = objective.EffectiveGoal;
            effectiveExtraClearance = CombatObjectiveBuilder.ComputeDynamicExtraSafetyClearance(
                in effGoal,
                playerXZ,
                activeHazards,
                nowSec,
                hardMargin,
                configuredExtra,
                objective.IsTurretMode,
                objective.IsCasting,
                perception.HasActiveStationAnchor,
                objective.TargetInAttackRing);
        }

        LastEffectiveExtraClearanceYalms = effectiveExtraClearance;
        LastPlayerThoughtSafe = !result.NeedsMove && result.Tier != SolveTier.Unavoidable;

        return new TacticalSolveFrameOutput
        {
            Result = result,
            Domain = domain,
            PlayerInDangerHint = playerInDangerHint,
            FutureHazardCount = _futureHazardCount,
            EffectiveLockedFacingRad = effectiveLockedFacingRad,
            EffectiveExtraClearanceYalms = effectiveExtraClearance
        };
    }

    /// <summary>记录非计划吃伤统计并按需发布双缓冲 2D 雷达 / 3D 场景引导快照。</summary>
    public void RecordAndVisualize(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        CombatObjectiveBuilder objectiveBuilder,
        in CombatObjectiveFrameOutput objective,
        in TacticalSolveFrameOutput solveOut,
        bool controlMove,
        bool takeoverActive,
        MechanicsTakeoverReason takeoverReason,
        bool stillnessEnforced,
        bool holdCasts)
    {
        var settings = _configuration.Mechanics;
        var sink = perceptionPipeline.Sink;
        var result = solveOut.Result;
        var activeHazards = objectiveBuilder.ResolvedHazards;
        var hitHint = FormatHitHint(result.Tier, controlMove);
        var hitEncounterInfo = CombatLog.IsActive ? _encounterHost.GetDebugInfo() : default;
        var hitCtx = new UnplannedHitContext
        {
            NowSec = perception.NowSec,
            PlayerThoughtSafe = LastPlayerThoughtSafe,
            IsUnavoidable = result.Tier == SolveTier.Unavoidable,
            NeedsMove = result.NeedsMove,
            ControlMovement = controlMove,
            MechanicHint = hitHint,
            DutyKey = CombatLog.IsActive ? hitEncounterInfo.DutyKey : null,
            ActiveModule = CombatLog.IsActive ? _encounterHost.ActiveModuleName : null,
            ScriptState = CombatLog.IsActive ? hitEncounterInfo.ScriptState.ToString() : null,
            StageId = CombatLog.IsActive ? perception.CurrentStageId : null,
            SolverTier = result.Tier,
            TargetPointXZ = result.TargetPoint,
            SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
            TakeoverActive = takeoverActive,
            TakeoverReason = CombatLog.IsActive ? takeoverReason.ToString() : null,
            MovementOwner = CombatLog.IsActive ? _movementArbiter?.Owner.ToString() : null,
            StillnessEnforced = stillnessEnforced,
            HoldCasts = controlMove && holdCasts,
            Arena = perception.Arena,
            ActiveHazards = activeHazards,
            ActiveGazes = sink.Gazes,
            EngineOwnedActionIds = sink.EngineOwnedActionIds,
            KnownRaidwideActionIds = sink.KnownRaidwideActionIds,
            KnownSpreadActionIds = sink.KnownSpreadActionIds,
            KnownSpreadOwnerIds = sink.KnownSpreadOwnerIds,
            RecentAvoidableHazardActionIds = sink.RecentAvoidableHazardActionIds,
            ExpectedSoakActive = sink.IsExpectedSoakActive(perception.NowSec),
        };
        _unplannedHits.ObserveFrame(in frame, in hitCtx);

        var needVisual = settings.Radar.Enabled || (settings.Enabled && settings.Radar.ShowWorld3DOverlay);
        if (needVisual)
        {
            var arena = perception.Arena;
            var playerState = objective.PlayerState;
            var suppressKnockbackDependent = objective.AntiKnockbackPlan == AntiKnockbackPlanMode.PlanAUseAntiKnockback
                || objective.KnockbackPlan.Mode == KnockbackArbitrationMode.AlreadyImmuneStay;
            PublishVisualSnapshot(
                in frame,
                perception.PartyRoster,
                sink,
                objectiveBuilder.SlotDebugEntries,
                objective.Choreography,
                perception.PlayerPos3D,
                in arena,
                perception.LearnedDeathwall,
                perception.Domain.FloorGrid,
                activeHazards,
                objectiveBuilder.MergedHazards,
                suppressKnockbackDependent,
                in result,
                in playerState,
                perception.LocalPlayerSlot,
                perception.NowSec,
                perception.SafetyMarginYalms,
                controlMove,
                perception.HasEncounterEngine,
                populateBlockedTiles: settings.Radar.Enabled);
        }
        else
        {
            _hasRadarSnapshot = false;
        }
    }

    /// <summary>
    /// 零堆分配提取未来前瞻威胁：合并 <paramref name="sinkFutureHazards"/> 与
    /// <paramref name="primaryHazards"/> 中晚于首波（Stage 0）起效时刻的远期波次（<c>StartSec &gt; max(nowSec, earliestPrimaryStartSec) + 0.15f</c>），
    /// 自动去重并排除击退逆像，避免预快照偏移（如 <c>hitSec - 0.35s</c>）导致首波自身污染未来前瞻槽位。
    /// </summary>
    internal static int CollectFutureHazards(
        ReadOnlySpan<HazardPrimitive> sinkFutureHazards,
        ReadOnlySpan<HazardPrimitive> primaryHazards,
        float nowSec,
        Span<HazardPrimitive> destination)
    {
        var count = 0;

        for (var i = 0; i < sinkFutureHazards.Length && count < destination.Length; i++)
        {
            ref readonly var h = ref sinkFutureHazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f || h.EndSec <= nowSec)
                continue;
            if (ContainsDuplicateHazard(destination[..count], in h))
                continue;
            destination[count++] = h;
        }

        var earliestPrimaryStartSec = float.PositiveInfinity;
        for (var i = 0; i < primaryHazards.Length; i++)
        {
            ref readonly var h = ref primaryHazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f || h.EndSec <= nowSec)
                continue;
            if (h.StartSec < earliestPrimaryStartSec)
                earliestPrimaryStartSec = h.StartSec;
        }

        var stage0AnchorSec = float.IsFinite(earliestPrimaryStartSec)
            ? MathF.Max(nowSec, earliestPrimaryStartSec)
            : nowSec;
        var deferredStartFloor = stage0AnchorSec + DeferredWaveStartThresholdSec;

        for (var i = 0; i < primaryHazards.Length && count < destination.Length; i++)
        {
            ref readonly var h = ref primaryHazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage
                || h.DangerWeight <= 0f
                || h.EndSec <= nowSec
                || h.StartSec <= deferredStartFloor)
            {
                continue;
            }
            if (ContainsDuplicateHazard(destination[..count], in h))
                continue;
            destination[count++] = h;
        }

        return count;
    }

    private static bool ContainsDuplicateHazard(ReadOnlySpan<HazardPrimitive> existing, in HazardPrimitive candidate)
    {
        for (var i = 0; i < existing.Length; i++)
        {
            ref readonly var e = ref existing[i];
            if (MathF.Abs(e.StartSec - candidate.StartSec) > 0.15f || !e.HasSameForecastOrientation(in candidate))
                continue;
            if (e.Id != 0u && e.Id == candidate.Id)
                return true;
            if (Vector2.DistanceSquared(e.Origin, candidate.Origin) <= 0.0225f
                && MathF.Abs(e.Param1 - candidate.Param1) <= 0.15f
                && MathF.Abs(e.Param2 - candidate.Param2) <= 0.15f
                && MathF.Abs(e.EndSec - candidate.EndSec) <= 0.15f)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>复位瞬态求解纪元与非计划吃伤计数。</summary>
    public void ResetTransientAndInvalidateEpoch(bool resetUnplannedHits = true)
    {
        _futureHazardCount = 0;
        _solveDispatcher.ResetTransientAndInvalidateEpoch();
        if (resetUnplannedHits)
            _unplannedHits.Reset();
    }

    /// <summary>清空双缓冲雷达快照与可见标记，防止死亡/过场/丢帧期间残留旧 AoE 画面。</summary>
    public void ClearVisualSnapshot()
    {
        _hasRadarSnapshot = false;
        _radarGuides.Clear();
        for (var i = 0; i < _radarBuffers.Length; i++)
            _radarBuffers[i].Clear();
    }

    /// <summary>停机并释放求解工作区与后台线程。</summary>
    public void StopAndRelease()
    {
        _futureHazardCount = 0;
        ClearVisualSnapshot();
        LastPlayerThoughtSafe = true;
        LastEffectiveExtraClearanceYalms = 0f;
        _unplannedHits.Reset();
        _solveDispatcher.StopAndRelease();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopAndRelease();
        _solveDispatcher.Dispose();
    }

    private void PublishVisualSnapshot(
        in CombatFrame frame,
        in PartyRosterSnapshot roster,
        EncounterMechanicSink sink,
        ReadOnlySpan<SlotDebugEntry> slotDebugEntries,
        in PhaseChoreographyEvaluation choreography,
        Vector3 playerPos3D,
        in ArenaBounds arena,
        in ArenaBounds learnedDeathwall,
        DynamicFloorGrid? floorGrid,
        ReadOnlySpan<HazardPrimitive> resolvedHazards,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        bool suppressKnockbackDependent,
        in SolverResult result,
        in SolverPlayerState playerState,
        int localPlayerSlot,
        float nowSec,
        float safetyMargin,
        bool controlMove,
        bool hasEncounterEngine,
        bool populateBlockedTiles)
    {
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var writeIdx = 1 - _readRadarIndex;
        var snap = _radarBuffers[writeIdx];
        snap.ClearForReuse();
        snap.NowSec = nowSec;
        snap.FieldWaymarks = frame.FieldWaymarks;
        snap.SelfPosition = playerXZ;
        snap.SelfY = playerPos3D.Y;
        snap.SelfFacingRad = frame.Player.FacingRadians ?? 0f;
        snap.Arena = arena;
        snap.LearnedDeathwall = learnedDeathwall;
        snap.ArenaFingerprint = ArenaTopologyResolver.ComputeClipFingerprint(in arena, in learnedDeathwall);
        snap.NeedsMove = result.NeedsMove;
        snap.PlanNeedsMove = result.PlanNeedsMove;
        snap.MovePermittedNow = result.MovePermittedNow;
        snap.Regime = result.Regime;
        snap.SlackToDeadlineSec = result.SlackToDeadlineSec;
        snap.TimeUntilMandatoryMoveSec = result.TimeUntilMandatoryMoveSec;
        snap.EarliestThreatSec = result.EarliestThreatSec;
        snap.PathLengthYalms = result.PathLengthYalms;
        snap.EstimatedTravelSec = result.EstimatedTravelSec;
        snap.UrgencyTier = result.UrgencyTier;
        snap.Urgency01 = result.Urgency01;
        snap.WantSprint = result.WantSprint;
        snap.WantAntiKnockback = result.WantAntiKnockback;
        snap.MustInterruptCast = result.MustInterruptCast;
        snap.HasAntiKnockbackImmunity = playerState.HasObservedAntiKnockbackImmunity;
        snap.AntiKnockbackImmunityRemainingSec = playerState.AntiKnockbackImmunityRemainingSec;
        snap.MoveSpeedYalmsPerSec = playerState.MoveSpeedYalmsPerSec > 0.1f ? playerState.MoveSpeedYalmsPerSec : NormalMoveSpeedYalmsPerSec;
        snap.LastTier = result.Tier;
        snap.IsUnavoidable = result.Tier == SolveTier.Unavoidable;
        snap.TargetPointXZ = result.TargetPoint;
        snap.NextWaypointXZ = result.NextWaypoint;
        snap.HasSippWait = result.HasSippWait;
        snap.WaitPointXZ = result.WaitPoint;
        snap.WaitDurationSec = result.WaitDurationSec;
        snap.IsControlMovementActive = controlMove;
        snap.HasEncounterEngine = hasEncounterEngine;
        snap.InCombat = frame.Player.InCombat ?? (frame.Encounter.InCombat == true);
        snap.ChoreographyStage = choreography.Stage;
        snap.ChoreographyAnchorXZ = choreography.ResolvedAnchorXZ;
        snap.ChoreographyToleranceYalms = choreography.ToleranceYalms;
        snap.ActiveDutyKey = _encounterHost.ActiveDutyKey ?? string.Empty;

        var writtenHazards = 0;
        for (var i = 0; i < resolvedHazards.Length && writtenHazards < RadarRenderSnapshot.MaxHazards; i++)
        {
            ref readonly var resolved = ref resolvedHazards[i];
            if (resolved.Kind == HazardKind.KnockbackPreImage
                || resolved.DangerWeight <= 0f
                || !float.IsFinite(resolved.EndSec)
                || resolved.EndSec <= nowSec)
            {
                continue;
            }

            snap.Hazards[writtenHazards++] = new RadarHazardItem(
                resolved,
                MathF.Max(0f, resolved.EndSec - nowSec),
                resolved.ActionId,
                resolved.Id,
                resolved.SourceKind,
                playerPos3D.Y);
        }
        // CooperativeHazardResolver intentionally omits SelfOwnedDynamic and early-lead AllyOwnedDynamic
        // circles from resolvedHazards so the solver does not flee self-attached markers; append them
        // here for radar display and replay accounting using inlined HazardPrimitive metadata.
        writtenHazards = AppendDynamicRadarHazards(
            snap.Hazards,
            writtenHazards,
            rawHazards,
            suppressKnockbackDependent,
            nowSec,
            playerPos3D.Y);
        snap.HazardCount = writtenHazards;

        snap.KnockbackCount = PopulateKnockbackGuides(
            sink.Knockbacks,
            _sortedKnockbacks,
            snap.Knockbacks,
            playerXZ,
            in arena,
            resolvedHazards,
            in result,
            in playerState,
            localPlayerSlot,
            nowSec,
            safetyMargin);

        var sc = Math.Min(slotDebugEntries.Length, RadarRenderSnapshot.MaxSlotAnchors);
        for (var i = 0; i < sc; i++)
        {
            ref readonly var sd = ref slotDebugEntries[i];
            snap.SlotAnchors[i] = new SlotAnchorGuideItem(
                sd.StageIndex,
                sd.SelfSlotIndex,
                sd.SelfAnchorXZ,
                IsSelf: true,
                sd.IsSelfLocked,
                sd.GatePhase);
        }
        snap.SlotAnchorCount = sc;

        var wps = _solveDispatcher.LastWaypoints;
        var wc = Math.Min(wps.Length, RadarRenderSnapshot.MaxWaypoints);
        for (var i = 0; i < wc; i++)
            snap.Waypoints[i] = wps[i];
        snap.WaypointCount = wc;

        var segs = _solveDispatcher.LastSegments;
        var segCount = Math.Min(segs.Length, RadarRenderSnapshot.MaxTrajectorySegments);
        for (var i = 0; i < segCount; i++)
            snap.TrajectorySegments[i] = segs[i];
        snap.TrajectorySegmentCount = segCount;
        snap.HasActiveTransitionAction = _solveDispatcher.LastHasActiveTransitionAction;
        snap.ActiveTransitionSegment = _solveDispatcher.LastActiveTransitionSegment;

        var islands = sink.PlatformIslands;
        var ic = Math.Min(islands.Length, RadarRenderSnapshot.MaxIslands);
        for (var i = 0; i < ic; i++)
        {
            ref readonly var isl = ref islands[i];
            snap.Islands[i] = new RadarIslandFootprint(
                isl.IslandId,
                isl.Bounds.ToArenaBounds(),
                isl.ElevationY,
                isl.IsWalkableNow);
        }
        snap.IslandCount = ic;

        var debug = _configuration.Mechanics.Debug;
        if (debug.ShowCorridorCells || debug.ShowSippPath)
        {
            var cells = _solveDispatcher.LastCorridorCenters;
            var cc = Math.Min(cells.Length, RadarRenderSnapshot.MaxCorridorCenters);
            for (var i = 0; i < cc; i++)
                snap.SippCorridorCenters[i] = cells[i];
            snap.SippCorridorCount = cc;
        }

        _radarGuides.Populate(in frame, sink, snap, in roster);
        if (!populateBlockedTiles || floorGrid is not { HasData: true })
        {
            snap.DynamicBlockedCellCount = 0;
            snap.DynamicFloorCellSizeYalms = DynamicFloorGrid.CellSizeYalms;
            snap.CachedDynamicFloorTopologyVersion = -1;
        }
        else if ((long)snap.CachedDynamicFloorTopologyVersion != floorGrid.TopologyVersion)
        {
            snap.DynamicBlockedCellCount = floorGrid.CopyBlockedCellCenters(snap.DynamicBlockedCells);
            snap.DynamicFloorCellSizeYalms = DynamicFloorGrid.CellSizeYalms;
            snap.CachedDynamicFloorTopologyVersion = unchecked((int)floorGrid.TopologyVersion);
        }
        _readRadarIndex = writeIdx;
        _hasRadarSnapshot = true;
    }

    /// <summary>过滤并映射单个非自身实体为雷达标记（仅保留存活的小队成员与可选中敌对首领）。</summary>
    internal static bool TryBuildRadarEntity(in EntitySnapshot entity, ulong selfObjectId, out RadarEntityItem item)
    {
        if (entity.ObjectId == selfObjectId || entity.PositionYalms is not { } ep || entity.IsDead == true)
        {
            item = default;
            return false;
        }

        if (entity.Category == CombatEntityCategory.PartyMember)
        {
            item = new RadarEntityItem(
                new Vector2(ep.X, ep.Z),
                entity.FacingRadians ?? 0f,
                entity.HitboxRadiusYalms ?? 1.0f,
                IsBoss: false,
                IsSelf: false,
                IsParty: true);
            return true;
        }

        if (entity.Category == CombatEntityCategory.Hostile && entity.IsBoss == true && entity.IsTargetable == true)
        {
            item = new RadarEntityItem(
                new Vector2(ep.X, ep.Z),
                entity.FacingRadians ?? 0f,
                entity.HitboxRadiusYalms ?? 1.0f,
                IsBoss: true,
                IsSelf: false,
                IsParty: false);
            return true;
        }

        item = default;
        return false;
    }

    /// <summary>生成按剩余结算时间升序排列的击退/吸引引导项集合（零堆分配）。</summary>
    internal static int PopulateKnockbackGuides(
        ReadOnlySpan<KinematicsSpec> sourceKnockbacks,
        Span<KinematicsSpec> sortScratch,
        Span<KnockbackGuideItem> destination,
        Vector2 playerXZ,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in SolverResult result,
        in SolverPlayerState playerState,
        int localPlayerSlot,
        float nowSec,
        float safetyMarginYalms)
    {
        var cap = Math.Min(sortScratch.Length, destination.Length);
        var filtered = 0;
        for (var i = 0; i < sourceKnockbacks.Length && filtered < cap; i++)
        {
            ref readonly var kb = ref sourceKnockbacks[i];
            if (!float.IsFinite(kb.EndSec) || kb.EndSec <= nowSec)
                continue;
            if (!kb.TargetPartyMask.IsEmpty && !kb.TargetPartyMask.Has(localPlayerSlot))
                continue;

            sortScratch[filtered++] = kb;
        }

        for (var i = 1; i < filtered; i++)
        {
            var key = sortScratch[i];
            var keyRem = MathF.Max(0f, key.EndSec - nowSec);
            var j = i - 1;
            while (j >= 0 && MathF.Max(0f, sortScratch[j].EndSec - nowSec) > keyRem)
            {
                sortScratch[j + 1] = sortScratch[j];
                j--;
            }
            sortScratch[j + 1] = key;
        }

        for (var i = 0; i < filtered; i++)
        {
            ref readonly var kb = ref sortScratch[i];
            var remSec = MathF.Max(0f, kb.EndSec - nowSec);
            var immunityState = KnockbackPreImage.EvaluateImmunityState(
                kb.ImmuneCanNegate,
                playerState.HasObservedAntiKnockbackImmunity,
                playerState.AntiKnockbackImmunityRemainingSec,
                remSec,
                latencyBufferSec: 0.30f);

            var landingSafety = KnockbackPreImage.EvaluateLandingSafety(
                in kb,
                playerXZ,
                in arena,
                activeHazards,
                nowSec,
                out var predictedLanding,
                out var clampedLanding,
                safetyMarginYalms);

            var hasTargetLanding = false;
            var targetLanding = Vector2.Zero;
            if (result.PlanNeedsMove
                && landingSafety is KnockbackLandingSafety.OutOfBounds or KnockbackLandingSafety.LandsInHazard)
            {
                var preImage = kb.ToKnockbackPreImage();
                targetLanding = preImage.ComputeLandingPoint(result.TargetPoint);
                hasTargetLanding = true;
            }

            destination[i] = new KnockbackGuideItem(
                kb.OriginXZ,
                kb.DirectionRad,
                kb.DistanceYalms,
                kb.IsRadial,
                remSec,
                kb.ImmuneCanNegate,
                predictedLanding,
                clampedLanding,
                landingSafety,
                immunityState,
                hasTargetLanding,
                targetLanding);
        }

        return filtered;
    }

    private static string FormatHitHint(SolveTier tier, bool controlMove) => (tier, controlMove) switch
    {
        (SolveTier.None, true) => "tier=None,mode=takeover",
        (SolveTier.None, false) => "tier=None,mode=assist_only",
        (SolveTier.L0Stay, true) => "tier=L0Stay,mode=takeover",
        (SolveTier.L0Stay, false) => "tier=L0Stay,mode=assist_only",
        (SolveTier.L0Analytic, true) => "tier=L0Analytic,mode=takeover",
        (SolveTier.L0Analytic, false) => "tier=L0Analytic,mode=assist_only",
        (SolveTier.L1CoarseSipp, true) => "tier=L1CoarseSipp,mode=takeover",
        (SolveTier.L1CoarseSipp, false) => "tier=L1CoarseSipp,mode=assist_only",
        (SolveTier.L2AnalyticRefined, true) => "tier=L2AnalyticRefined,mode=takeover",
        (SolveTier.L2AnalyticRefined, false) => "tier=L2AnalyticRefined,mode=assist_only",
        (SolveTier.Unavoidable, true) => "tier=Unavoidable,mode=takeover",
        (SolveTier.Unavoidable, false) => "tier=Unavoidable,mode=assist_only",
        (_, true) => "tier=Unknown,mode=takeover",
        (_, false) => "tier=Unknown,mode=assist_only"
    };

    /// <summary>向雷达渲染槽补入未重复的活跃 SelfOwnedDynamic / AllyOwnedDynamic 危险原语（零堆分配）。</summary>
    internal static int AppendDynamicRadarHazards(
        RadarHazardItem[] destination,
        int writtenHazards,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        bool suppressKnockbackDependent,
        float nowSec,
        float playerY)
    {
        var baseWrittenHazards = writtenHazards;
        for (var i = 0; i < rawHazards.Length && writtenHazards < destination.Length; i++)
        {
            ref readonly var raw = ref rawHazards[i];
            if (raw.Certainty is not (HazardCertainty.SelfOwnedDynamic or HazardCertainty.AllyOwnedDynamic)
                || raw.Kind == HazardKind.KnockbackPreImage
                || (suppressKnockbackDependent && raw.KnockbackDependent)
                || raw.DangerWeight <= 0f
                || !float.IsFinite(raw.EndSec)
                || raw.EndSec <= nowSec)
            {
                continue;
            }

            var duplicated = false;
            for (var j = 0; j < baseWrittenHazards; j++)
            {
                ref readonly var existing = ref destination[j];
                if (raw.Id != 0u && existing.RuleId == raw.Id)
                {
                    duplicated = true;
                    break;
                }
                if ((raw.Id == 0u || existing.RuleId == 0u)
                    && raw.ActionId != 0u
                    && existing.ActionId == raw.ActionId
                    && raw.OwnerEntityId != 0UL
                    && existing.Primitive.OwnerEntityId == raw.OwnerEntityId
                    && existing.Primitive.Kind == raw.Kind)
                {
                    duplicated = true;
                    break;
                }
            }
            if (duplicated)
                continue;

            destination[writtenHazards++] = new RadarHazardItem(
                raw,
                MathF.Max(0f, raw.EndSec - nowSec),
                raw.ActionId,
                raw.Id,
                raw.SourceKind,
                playerY);
        }

        return writtenHazards;
    }
}

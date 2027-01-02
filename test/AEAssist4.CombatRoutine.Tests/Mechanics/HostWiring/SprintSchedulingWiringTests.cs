using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.HostWiring;

/// <summary>
/// 宿主冲刺调度接线行为测试：验证三档诉求（生存救命 / 脚本与多波预开 / 保输出）、
/// 63s 时间轴预留、职业护栏、AutoSprint 开关门控与零循环 DI 解析。
/// </summary>
public sealed class SprintSchedulingWiringTests
{
    private const ulong PlayerId = 1001UL;
    private const ulong BossId = 2001UL;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }

    private sealed class StubCombatRoutineService : ICombatRoutineService
    {
        public List<SprintScheduleRequest> SubmittedRequests { get; } = [];
        public List<string?> CancelledSources { get; } = [];
        public SprintScheduleRequest? CurrentPending { get; private set; }
        public bool PausedDirectInvoked { get; private set; }

        public bool IsEnabled { get; set; } = true;
        public bool IsPaused { get; set; }
        public bool IsStopped { get; set; }
        public bool IsAutoMitigationEnabled { get; set; }
        public bool IsAutoPotionEnabled { get; set; }
        public bool IsBurstEnabled { get; set; }
        public bool IsAoeEnabled { get; set; }
        public bool IsAutoInterruptEnabled { get; set; }
        public bool IsProactiveAttackEnabled { get; set; }
        public CombatDutyMode DutyMode { get; set; }
        public CombatRoutineSnapshot Snapshot => throw new NotSupportedException();
        public ContractActionResult RequestSprint(string source = "ui-sprint") => new(true, ErrorCode.None, null);
        public bool InvokeNamedCommand(string name, string? invokerKey = null) => false;

        public ContractActionResult RequestSprintScheduled(in SprintScheduleRequest request)
        {
            SubmittedRequests.Add(request);
            CurrentPending = request;
            return new(true, ErrorCode.None, null);
        }

        public bool CancelScheduledSprint(string? source = null)
        {
            CancelledSources.Add(source);
            if (CurrentPending is not { } cur)
                return false;
            if (source is not null && !string.Equals(cur.Source, source, StringComparison.Ordinal))
                return false;
            CurrentPending = null;
            return true;
        }

        public SprintScheduleRequest? PendingScheduledSprint => CurrentPending;

        public bool TryExecutePausedSprintDirect(in SprintScheduleRequest request, bool actionsSuppressed, bool imminentSpecialBlocksAction)
        {
            PausedDirectInvoked = !actionsSuppressed && !imminentSpecialBlocksAction;
            return PausedDirectInvoked;
        }
    }

    private sealed class RecordingExecutionHost : IActionExecutionHost
    {
        public List<uint> SubmittedActionIds { get; } = [];

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            var id = CombatRoutineService.TryParseHostUtilityActionId(intent.ActionKey, out var utilId) ? utilId : 1u;
            return new FrozenSubmission(ErrorCode.None, id, ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));
        }

        public ErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => ErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            SubmittedActionIds.Add(actualId);
            return true;
        }
    }

    [Fact]
    public void TryBuildSprintScheduleRequest_ClassifiesSurvivalScriptMultiWaveAndUptimeTiers()
    {
        var frame = MakeCombatFrame(10_000L, JobId.Samurai, JobRole.MeleeDps, inCombat: true);
        var meleeGoal = GoalSpec.CreateMeleeTargetRing(Vector2.Zero, 1.5f, 5.85f);

        // 1. 第一档（生存救命）：WantSprint + SprintRequired -> MandatoryHard，破除 63s 时间轴预留。
        var survivalResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = true,
            UrgencyTier = GuideUrgencyTier.SprintRequired,
            SlackToDeadlineSec = 0.20f,
            EarliestThreatSec = 12.0f,
            TimeUntilMandatoryMoveSec = 0.20f,
            RequiredMoveDistanceYalms = 13.0f
        };
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in survivalResult, in meleeGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: false, hasTimelineOrStrategySprintReserve: true, out var survivalReq));
        Assert.Equal(SprintSchedulePriority.MandatoryHard, survivalReq.Priority);
        Assert.Equal(MechanicsCoordinator.MechanicsSprintSource, survivalReq.Source);
        Assert.True(survivalReq.IsInHardPonrWindow(10_000L));

        // 2. 第二档（脚本窗口预开）：仅 _sink.WantSprint 为真 -> ContingencySafety。
        var stayResult = new SolverResult { NeedsMove = false, PlanNeedsMove = false };
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in stayResult, in meleeGoal, goalIsMandatory: false, sinkWantSprint: true,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: false, hasTimelineOrStrategySprintReserve: false, out var scriptReq));
        Assert.Equal(SprintSchedulePriority.ContingencySafety, scriptReq.Priority);

        // 3. 第二档（多波轨迹前瞻预开）：两波累计移动 >= 14y -> ContingencySafety。
        ReadOnlySpan<TrajectorySegment> multiWave =
        [
            new TrajectorySegment { StartXZ = new Vector2(0f, 0f), EndXZ = new Vector2(8f, 0f), ArriveAtSec = 12.0f, DepartAtSec = 12.0f, MoveMode = TrajectoryMoveMode.Run, StageIndex = 0 },
            new TrajectorySegment { StartXZ = new Vector2(8f, 0f), EndXZ = new Vector2(8f, 8f), ArriveAtSec = 16.0f, DepartAtSec = 16.0f, MoveMode = TrajectoryMoveMode.Run, StageIndex = 1, Flags = TrajectorySegmentFlags.IsFutureLookahead }
        ];
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in stayResult, in meleeGoal, goalIsMandatory: false, sinkWantSprint: false,
            multiWave, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: false, hasTimelineOrStrategySprintReserve: false, out var multiWaveReq));
        Assert.Equal(SprintSchedulePriority.ContingencySafety, multiWaveReq.Priority);

        // 4. 第三档（保近战输出）：长距离走位 >= 6y 无时间轴预留 -> UptimeOptimization；有 63s 预留时被抑制。
        var uptimeResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = false,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            SlackToDeadlineSec = 3.0f,
            TimeUntilMandatoryMoveSec = 3.0f,
            RequiredMoveDistanceYalms = 7.5f
        };
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in uptimeResult, in meleeGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: false, hasTimelineOrStrategySprintReserve: false, out var uptimeReq));
        Assert.Equal(SprintSchedulePriority.UptimeOptimization, uptimeReq.Priority);

        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in uptimeResult, in meleeGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: false, hasTimelineOrStrategySprintReserve: true, out _));

        // 5. 第三档（保法系读条输出）：7.5y 宽裕走位不乱开疾跑；真正长距（>=12y）且有迫近有限死线才触发 UptimeOptimization。
        var casterFrame = MakeCombatFrame(10_000L, JobId.BlackMage, JobRole.MagicDps, inCombat: true);
        var rangedGoal = GoalSpec.CreateRangedCircle(Vector2.Zero, 24f);
        var shortCasterResult = uptimeResult with
        {
            Regime = CasterMovementRegime.PlannedInstant,
            EarliestThreatSec = 15.2f
        };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in shortCasterResult, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        var longCasterResult = uptimeResult with
        {
            Regime = CasterMovementRegime.PlannedInstant,
            RequiredMoveDistanceYalms = 12.5f,
            EarliestThreatSec = 14.5f,
            SlackToDeadlineSec = 1.8f
        };
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in longCasterResult, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out var casterReq));
        Assert.Equal(SprintSchedulePriority.UptimeOptimization, casterReq.Priority);
    }

    [Theory]
    [InlineData(false, 0.759f, -312.5494f, 1.700592f)]
    [InlineData(true, 62.79630f, -238.56763f, 2.538139f)]
    public void ArenaReturn_MovesImmediatelyWithoutSpendingSprint(bool circle, float x, float z, float distance)
    {
        var arena = circle
            ? ArenaBounds.CreateCircle(new Vector2(60f, -248f), 7.8f)
            : ArenaBounds.CreateRect(new Vector2(0f, -331f), 17.5f, 17.5f);
        var player = SolverPlayerState.Standing(new Vector2(x, z));
        var goal = GoalSpec.None();
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), WalkableDomain.FromArena(arena),
            ReadOnlySpan<HazardPrimitive>.Empty, goal, player, 10f, SolverConfig.CasterTurret);

        Assert.True(result.NeedsMove);
        Assert.True(result.MovePermittedNow);
        Assert.Equal(0f, result.TimeUntilMandatoryMoveSec);
        Assert.Equal(distance, result.RequiredMoveDistanceYalms, 0.001f);

        var frame = MakeCombatFrame(10_000L, JobId.BlackMage, JobRole.MagicDps, inCombat: true);
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in result, in goal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in result, in goal, goalIsMandatory: false, sinkWantSprint: true,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out var scriptRequest));
        Assert.Equal(SprintSchedulePriority.ContingencySafety, scriptRequest.Priority);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArenaReturn_DispatchedPlanInterruptsCastingWithoutSprint(bool asyncEnabled)
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = asyncEnabled;
        using var dispatcher = new MechanicsSolveDispatcher(config, new StopwatchComputeClock());
        var arena = ArenaBounds.CreateCircle(new Vector2(60f, -248f), 7.8f);
        var domain = WalkableDomain.FromArena(arena);
        var player = SolverPlayerState.Standing(new Vector2(62.79630f, -238.56763f)) with
        {
            IsCasting = true,
            RemainingCastSec = 1.8f
        };
        var goal = GoalSpec.None();
        SolverResult Solve(float nowSec) => dispatcher.SolveFrame(
            domain, arena, [], goal, player, nowSec, (long)(nowSec * 1000), Vector2.Zero, 0f, [],
            playerInDangerHint: true, turretModeEnabled: true);

        var result = Solve(10f);
        if (asyncEnabled)
        {
            Assert.True(SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > 0, 5000));
            result = Solve(10.05f);
            Assert.Equal(MechanicsSolveMode.AsyncCommitted, dispatcher.LastSolveMode);
        }
        Assert.True(result.NeedsMove);
        Assert.True(result.MustInterruptCast);
        Assert.Equal(0f, result.TimeUntilMandatoryMoveSec);
        Assert.True(dispatcher.LastSegmentCount > 0);
        var frame = MakeCombatFrame(10_050L, JobId.BlackMage, JobRole.MagicDps, inCombat: true);
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in result, in goal, goalIsMandatory: false, sinkWantSprint: false,
            dispatcher.LastSegments, nowSec: 10.05f, nowMs: 10_050L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));
    }

    [Theory]
    [InlineData(false, 10f, true)]
    [InlineData(false, 12f, false)]
    [InlineData(true, 10.8f, true)]
    [InlineData(true, 12f, false)]
    public void ArenaReturn_UsesActualHazardOrSoakDeadline(bool soak, float deadline, bool shouldSprint)
    {
        var arena = ArenaBounds.CreateRect(new Vector2(0f, -331f), 17.5f, 17.5f);
        var player = SolverPlayerState.Standing(new Vector2(0f, soak ? -308f : -312.5494f));
        var goal = soak
            ? GoalSpec.CreateSoakDisk(new Vector2(0f, -314.25f), 0.5f) with { DeadlineSec = deadline }
            : GoalSpec.None();
        ReadOnlySpan<HazardPrimitive> hazards = soak ? [] : [HazardPrimitive.CreateCircle(player.Position, 1f, deadline, 13f)];
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), WalkableDomain.FromArena(arena),
            hazards, goal, player, 10f, SolverConfig.CasterTurret);

        Assert.True(result.NeedsMove);
        Assert.Equal(0f, result.TimeUntilMandatoryMoveSec);
        var frame = MakeCombatFrame(10_000L, JobId.BlackMage, JobRole.MagicDps, inCombat: true);
        Assert.Equal(shouldSprint, MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in result, in goal, goalIsMandatory: soak, sinkWantSprint: false,
            [], nowSec: 10f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out var request));
        if (shouldSprint)
            Assert.Equal(SprintSchedulePriority.MandatoryHard, request.Priority);
    }

    [Theory]
    [InlineData(true, 0u, BossId, 0L, true)]
    [InlineData(false, 3077u, BossId, 3000L, true)]
    [InlineData(false, 3077u, 0UL, 0L, true)]
    [InlineData(false, 3077u, PlayerId, 3000L, false)]
    [InlineData(false, 3077u, 1002UL, 3000L, false)]
    [InlineData(false, 3077u, BossId, -1L, false)]
    [InlineData(false, 50u, BossId, 3000L, false)]
    public void ArenaReturn_RespectsLearnedDeathwallAndPlayerBoundaryDamage(
        bool learned, uint statusId, ulong source, long remainingMs, bool shouldSprint)
    {
        var arena = ArenaBounds.CreateRect(new Vector2(0f, -331f), 17.5f, 17.5f);
        var domain = new WalkableDomain(arena, learnedDeathwall: learned ? arena : default);
        var player = SolverPlayerState.Standing(new Vector2(0.759f, -312.5494f));
        var goal = GoalSpec.None();
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), domain, [],
            goal, player, 10f, SolverConfig.CasterTurret);
        var frame = MakeCombatFrame(10_000L, JobId.BlackMage, JobRole.MagicDps, inCombat: true) with
        {
            Party = new[] { new PartyMemberSnapshot { Slot = 2, ObjectId = 1002UL } },
            Statuses = new[] { new StatusSnapshot(PlayerId, statusId, source, remainingMs, null) { IsPermanent = remainingMs == 0L } }
        };

        Assert.Equal(shouldSprint, MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in frame, in result, in goal, goalIsMandatory: false, sinkWantSprint: false,
            [], nowSec: 10f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out var request));
        if (shouldSprint)
            Assert.Equal(SprintSchedulePriority.MandatoryHard, request.Priority);
    }

    [Fact]
    public void TryBuildSprintScheduleRequest_DoesNotTriggerSurvivalSprintOnPlannedInstantZeroTtiOrInfiniteDeadline()
    {
        var casterFrame = MakeCombatFrame(10_000L, JobId.BlackMage, JobRole.MagicDps, inCombat: true);
        var rangedGoal = GoalSpec.CreateRangedCircle(Vector2.Zero, 24f);

        // 1. 无截止死线的软移动（复现 T1200 509.28s 回魔纹）：即使 TimeUntilMandatoryMoveSec 为 0 也不得触发 MandatoryHard 断条冲刺。
        var noDeadlineResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = false,
            Regime = CasterMovementRegime.PlannedInstant,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            SlackToDeadlineSec = float.PositiveInfinity,
            EarliestThreatSec = float.PositiveInfinity,
            TimeUntilMandatoryMoveSec = 0f,
            RequiredMoveDistanceYalms = 2.66f
        };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in noDeadlineResult, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 509.35f, nowMs: 509_355L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        // 2. PlannedInstant 宽裕移动（复现 T1200 514.49s 距判定仍有 4.56s）：TimeUntilMandatoryMoveSec=0 但真实宽裕 3.9s，绝不触发生存冲刺。
        var amplePlannedInstant = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = false,
            Regime = CasterMovementRegime.PlannedInstant,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            SlackToDeadlineSec = 3.9f,
            EarliestThreatSec = 519.05f,
            TimeUntilMandatoryMoveSec = 0f,
            RequiredMoveDistanceYalms = 1.44f
        };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in amplePlannedInstant, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 514.49f, nowMs: 514_494L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        // 3. 真实紧迫逃生（距判定 1.50s，步行 10y 需 1.67s 超时、疾跑 1.28s 可救回）：仍正确升级为 MandatoryHard 生存冲刺。
        var realTightEscape = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = false,
            Regime = CasterMovementRegime.EmergencyBreak,
            UrgencyTier = GuideUrgencyTier.Critical,
            SlackToDeadlineSec = -0.35f,
            EarliestThreatSec = 11.50f,
            TimeUntilMandatoryMoveSec = 0f,
            RequiredMoveDistanceYalms = 10.0f
        };
        Assert.True(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in realTightEscape, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: true, out var tightReq));
        Assert.Equal(SprintSchedulePriority.MandatoryHard, tightReq.Priority);

        // 4. 短距微步（<2.0y）且剩余 0s 的 Unavoidable（复现 Ex75 #1542/#2088/#3749/#1207）：
        // 不得通过 walkMissesMandatoryDeadline 旁路触发 survival 疾跑。
        var shortUnavoidableTier = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = false,
            Tier = SolveTier.Unavoidable,
            Regime = CasterMovementRegime.EmergencyBreak,
            UrgencyTier = GuideUrgencyTier.Unavoidable,
            SlackToDeadlineSec = -0.35f,
            EarliestThreatSec = 10.0f,
            TimeUntilMandatoryMoveSec = 0f,
            RequiredMoveDistanceYalms = 1.42f
        };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in shortUnavoidableTier, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        var shortUnavoidableZeroTti = shortUnavoidableTier with { Tier = SolveTier.L0Stay, RequiredMoveDistanceYalms = 1.38f };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in shortUnavoidableZeroTti, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));
    }

    [Fact]
    public void CasterUptimeSprint_RejectsSlidecastRatchetUntargetableDowntimeFarThreatAndShortMoves()
    {
        var casterFrame = MakeCombatFrame(10_000L, JobId.BlackMage, JobRole.MagicDps, inCombat: true);
        var rangedGoal = GoalSpec.CreateRangedCircle(Vector2.Zero, 24f);

        // 1. SlidecastRatchet 零损滑步（即使距离 13y）绝不消耗 60s 疾跑。
        var slidecastResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            Regime = CasterMovementRegime.SlidecastRatchet,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            EarliestThreatSec = 15.0f,
            SlackToDeadlineSec = 2.0f,
            RequiredMoveDistanceYalms = 13.0f
        };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in slidecastResult, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        // 2. Boss 不可选中停机转场（复现 T1295 274.141s）：绝不开 UptimeOptimization 疾跑。
        var downtimeFrame = casterFrame with { CurrentTarget = default, Entities = ReadOnlyMemory<EntitySnapshot>.Empty };
        var longPlanned = slidecastResult with { Regime = CasterMovementRegime.PlannedInstant };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in downtimeFrame, in longPlanned, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        // 3. 12.5s 远期威胁或软目标漂移（复现 T1295 342.264s / 377s）：超过 8s 窗口不开输出疾跑。
        var farThreat = longPlanned with { EarliestThreatSec = 22.5f, SlackToDeadlineSec = 9.5f };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in farThreat, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));

        // 4. 中短距离 7.64y 宽裕走位（复现 T1295 132.975s）：不开输出疾跑。
        var midWalk = longPlanned with { RequiredMoveDistanceYalms = 7.64f, EarliestThreatSec = 15.22f, SlackToDeadlineSec = 3.5f };
        Assert.False(MechanicsCoordinator.TryBuildSprintScheduleRequest(
            in casterFrame, in midWalk, in rangedGoal, goalIsMandatory: false, sinkWantSprint: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L, inCombat: true,
            isTurretMode: true, hasTimelineOrStrategySprintReserve: false, out _));
    }

    [Fact]
    public void BuildResultFromPlan_PreservesInfiniteTimeUntilMandatoryMoveWhenNoFiniteDeadline()
    {
        var plan = new CommittedTrajectoryPlan();
        plan.Clear();
        plan.IsValid = true;
        plan.SolvedAtSec = 509.25f;
        plan.PlanNeedsMove = true;
        plan.NeedsMove = true;
        plan.MovePermittedNow = true;
        plan.Regime = CasterMovementRegime.SlidecastRatchet;
        plan.TimeUntilMandatoryMoveSec = float.PositiveInfinity;
        plan.EarliestThreatSec = float.PositiveInfinity;
        plan.SlackToDeadlineSec = float.PositiveInfinity;
        plan.TargetPointXZ = new Vector2(101.98f, 107.97f);
        plan.RequiredMoveDistanceYalms = 2.66f;
        plan.Tier = SolveTier.L0Analytic;

        var guard = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = true,
            ForceCancelCast = false,
            TargetPointXZ = plan.TargetPointXZ
        };
        var player = SolverPlayerState.Standing(new Vector2(100.21f, 105.97f), 6.0f);

        var res = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in player, nowSec: 509.35f);

        Assert.True(float.IsPositiveInfinity(res.TimeUntilMandatoryMoveSec),
            $"Expected +Infinity TimeUntilMandatoryMoveSec for infinite-deadline plan, got {res.TimeUntilMandatoryMoveSec}.");
        Assert.False(res.MustInterruptCast);
    }

    [Fact]
    public void MechanicsSolverHintsAdapter_DoesNotHoldCastsWhenSubDeadbandStationary()
    {
        var subDeadbandResult = new SolverResult
        {
            NeedsMove = false,
            PlanNeedsMove = true,
            MovePermittedNow = false,
            Regime = CasterMovementRegime.PlannedInstant,
            RequiredMoveDistanceYalms = 0.27f,
            TimeUntilMandatoryMoveSec = 4.87f,
            SlackToDeadlineSec = 4.5f,
            Tier = SolveTier.L0Analytic
        };
        var ctx = new MechanicsSolverHintsContext
        {
            HasActiveModule = true,
            IsTurretMode = true,
            IsMovingToSafety = false,
            SampledAtMs = 504_024L
        };

        var output = MechanicsSolverHintsAdapter.Convert(in subDeadbandResult, in ctx);

        Assert.False(output.HoldCasts);
        Assert.False(output.ForceCancelCast);
    }

    [Fact]
    public void BuildResultFromPlan_UpdatesRequiredMoveDistanceToLiveRemainingAtFinalSafeDeadband()
    {
        var plan = new CommittedTrajectoryPlan();
        plan.Clear();
        plan.IsValid = true;
        plan.SolvedAtSec = 500.0f;
        plan.PlanNeedsMove = true;
        plan.NeedsMove = true;
        plan.MovePermittedNow = true;
        plan.Regime = CasterMovementRegime.PlannedInstant;
        plan.TimeUntilMandatoryMoveSec = 4.5f;
        plan.EarliestThreatSec = 505.0f;
        plan.SlackToDeadlineSec = 4.0f;
        plan.TargetPointXZ = new Vector2(103.0f, 100.0f);
        plan.RequiredMoveDistanceYalms = 3.0f;
        plan.Tier = SolveTier.L0Analytic;

        // 玩家已走到终点死区内（距目标仅 0.27y），护栏停步（NeedsMove=false）。
        var guard = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = false,
            ForceCancelCast = false,
            TargetPointXZ = new Vector2(102.73f, 100.0f)
        };
        var player = SolverPlayerState.Standing(new Vector2(102.73f, 100.0f), 6.0f);

        var res = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in player, nowSec: 500.5f);

        Assert.InRange(res.RequiredMoveDistanceYalms, 0.25f, 0.29f);
        var ctx = new MechanicsSolverHintsContext
        {
            HasActiveModule = true,
            IsTurretMode = true,
            IsMovingToSafety = false,
            SampledAtMs = 500_500L
        };
        var hintsOut = MechanicsSolverHintsAdapter.Convert(in res, in ctx);
        Assert.False(hintsOut.HoldCasts);
    }

    [Fact]
    public void CoordinatorWiresSinkSprintWindowViaLazyServiceProviderAndRespectsAutoSprintToggle()
    {
        const uint territoryId = 9941u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-sprint-wire-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "sprint_wire");
        Directory.CreateDirectory(scriptDir);
        try
        {
            WriteSprintScript(tempDir, scriptDir, territoryId);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.AutoSprintEnabled = true;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var stubCombat = new StubCombatRoutineService();
            var services = new ServiceCollection();
            services.AddSingleton<ICombatRoutineService>(stubCombat);
            using var provider = services.BuildServiceProvider();

            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker(),
                services: provider);

            var frame = MakeCombatFrame(10_000L, JobId.Samurai, JobRole.MeleeDps, inCombat: true, territoryId: territoryId);
            coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            Assert.Single(stubCombat.SubmittedRequests);
            Assert.Equal(SprintSchedulePriority.ContingencySafety, stubCombat.SubmittedRequests[0].Priority);
            Assert.Equal(MechanicsCoordinator.MechanicsSprintSource, stubCombat.SubmittedRequests[0].Source);
            Assert.NotNull(coord.LastSprintRequest);

            // 关闭 AutoSprintEnabled 时，立刻撤销 mechanics.sprint 预约且不再提交。
            config.Mechanics.AutoSprintEnabled = false;
            var frame2 = MakeCombatFrame(10_100L, JobId.Samurai, JobRole.MeleeDps, inCombat: true, territoryId: territoryId);
            coord.OnCombatFrame(in frame2, isCombatPaused: false, isCombatStopped: false);

            Assert.Single(stubCombat.SubmittedRequests);
            Assert.Null(stubCombat.PendingScheduledSprint);
            Assert.Null(coord.LastSprintRequest);
            Assert.Contains(MechanicsCoordinator.MechanicsSprintSource, stubCombat.CancelledSources);

            // 重新开启但玩家已持有冲刺状态（Status 50）时，不得重复提交预约。
            config.Mechanics.AutoSprintEnabled = true;
            var frameWithSprint = frame2 with
            {
                Header = frame2.Header with { SampledAtMs = 10_200L },
                Statuses = new[] { new StatusSnapshot(PlayerId, 50u, PlayerId, RemainingMs: 8_000L, Stacks: null) }
            };
            coord.OnCombatFrame(in frameWithSprint, isCombatPaused: false, isCombatStopped: false);
            Assert.Single(stubCombat.SubmittedRequests);
            Assert.Null(coord.LastSprintRequest);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CombatSchedulerEnforcesTimeline63sSprintReservationAndJobGuardrailsWhileHardPonrOverrides()
    {
        var actionsStub = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.TryCancelCast) => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var sprintEvent = new TimelineEncounterEvent(
            id: "pantokrator_sprint",
            offsetMs: 45_000L,
            actionId: 0u,
            name: "Pantokrator Sprint",
            castMs: 0L,
            impactOffsetMs: 0L,
            kind: TimelineEncounterEventKind.Mechanic,
            damageType: TimelineDamageType.Unknown,
            severity: TimelineEventSeverity.High,
            tags: ["sprint_required"]);
        var schedule = new TimelineSchedule(
            lengthMs: 120_000L,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [],
            events: [sprintEvent]);

        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub,
            timelineContext: () => (schedule, default));

        var host = new RecordingExecutionHost();
        var frameAt10s = MakeCombatFrame(10_000L, JobId.RedMage, JobRole.MagicDps, inCombat: true) with
        {
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 100u,
                InCombat = true,
                IsPvp = false,
                CombatElapsedMs = 10_000L // 距 45s 冲刺预留点 35s（位于 63s 预留窗内）
            }
        };
        var openOgcdState = new ExecutionHostState(
            NowMs: 10_000L,
            ActorId: PlayerId,
            GcdRemainingMs: 1_500f,
            GcdDurationMs: 2_500f,
            AnimationLockMs: 0f,
            IsCasting: false,
            GcdCycle: 1);

        // 1. UptimeOptimization 必须遵守 63s 时间轴预留，不抢占冲刺。
        Assert.True(scheduler.RequestSprintScheduled(new SprintScheduleRequest(
            EarliestMs: 10_000L,
            PonrMs: 12_000L,
            DeadlineMs: 14_000L,
            Priority: SprintSchedulePriority.UptimeOptimization,
            Source: MechanicsCoordinator.MechanicsSprintSource)).Succeeded);
        scheduler.ExecuteFrame(in frameAt10s, openOgcdState, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.SubmittedActionIds);

        // 2. ContingencySafety 在距未来时间轴冲刺点 35s（> 8s）时同样保护预留。
        Assert.True(scheduler.RequestSprintScheduled(new SprintScheduleRequest(
            EarliestMs: 10_000L,
            PonrMs: 12_000L,
            DeadlineMs: 14_000L,
            Priority: SprintSchedulePriority.ContingencySafety,
            Source: MechanicsCoordinator.MechanicsSprintSource)).Succeeded);
        scheduler.ExecuteFrame(in frameAt10s, openOgcdState with { NowMs = 10_100L }, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.SubmittedActionIds);

        // 3. 即使无时间轴预留，软窗 ContingencySafety 也必须遵守 SprintJobGuardrails（RDM 连咏 1249 期间不得吞连咏）。
        var noReserveScheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);
        var dualcastFrame = frameAt10s with
        {
            Header = frameAt10s.Header with { SampledAtMs = 10_200L },
            Statuses = new[] { new StatusSnapshot(PlayerId, SprintJobGuardrails.RedMageDualcastStatusId, PlayerId, RemainingMs: 10_000L, Stacks: null) }
        };
        Assert.True(noReserveScheduler.RequestSprintScheduled(new SprintScheduleRequest(
            EarliestMs: 10_000L,
            PonrMs: 12_000L,
            DeadlineMs: 14_000L,
            Priority: SprintSchedulePriority.ContingencySafety,
            Source: MechanicsCoordinator.MechanicsSprintSource)).Succeeded);
        noReserveScheduler.ExecuteFrame(in dualcastFrame, openOgcdState with { NowMs = 10_200L }, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.SubmittedActionIds);

        // 4. MandatoryHard 进入 Hard PONR 窗后允许破除 63s 时间轴预留并无视连咏强交冲刺。
        Assert.True(scheduler.RequestSprintScheduled(new SprintScheduleRequest(
            EarliestMs: 10_000L,
            PonrMs: 10_300L, // nowMs=10_200 >= 10_300 - 350 -> Hard PONR 窗
            DeadlineMs: 12_000L,
            Priority: SprintSchedulePriority.MandatoryHard,
            Source: MechanicsCoordinator.MechanicsSprintSource)).Succeeded);
        scheduler.ExecuteFrame(in dualcastFrame, openOgcdState with { NowMs = 10_200L }, host, rotation: null, enabled: true, paused: false);
        Assert.Single(host.SubmittedActionIds);
        Assert.Equal(SharedCombatFacts.SprintActionId, host.SubmittedActionIds[0]);
    }

    [Fact]
    public void ServiceCollectionWithMutualConsumerAndCombatRoutineResolvesWithoutCircularDependency()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new Configuration());
        services.AddSingleton<IComputeClock>(new ZeroClock());
        services.AddSingleton<IMemApiData>(new EmptyGeometryData());
        services.AddSingleton<AutoHazardSensor>();
        services.AddSingleton<MechanicsWorldHintsChannel>();
        services.AddSingleton<MechanicsUnplannedHitTracker>();
        services.AddSingleton(sp => new EncounterHost(sp.GetRequiredService<Configuration>(), computeClock: sp.GetRequiredService<IComputeClock>()));
        services.AddSingleton(sp => new MechanicsSolveDispatcher(sp.GetRequiredService<Configuration>(), sp.GetRequiredService<IComputeClock>()));
        services.AddSingleton<MechanicsCoordinator>();
        services.AddSingleton<ICombatFrameConsumer>(sp => sp.GetRequiredService<MechanicsCoordinator>());
        services.AddSingleton<ICombatRoutineService>(sp =>
        {
            // 模拟 CombatRoutineService 构造期消费 IEnumerable<ICombatFrameConsumer>（含 MechanicsCoordinator）。
            var consumers = sp.GetServices<ICombatFrameConsumer>().ToArray();
            Assert.Single(consumers);
            return new StubCombatRoutineService();
        });

        using var provider = services.BuildServiceProvider();
        var combat = provider.GetRequiredService<ICombatRoutineService>();
        var coord = provider.GetRequiredService<MechanicsCoordinator>();
        Assert.NotNull(combat);
        Assert.NotNull(coord);
    }

    [Fact]
    public void CoordinatorEndToEndWiresSolverWantSprintIntoMandatoryHardScheduleRequest()
    {
        const uint territoryId = 9946u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-solversprint-wire-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "solversprint_wire");
        Directory.CreateDirectory(scriptDir);
        try
        {
            var manifest = new DutyManifest
            {
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = "solversprint_wire",
                        TerritoryId = territoryId,
                        HasCustomScript = true,
                        ScriptDirectory = "scripts/solversprint_wire"
                    }
                ]
            };
            var manifestDir = Path.Combine(tempDir, "global", "duties");
            Directory.CreateDirectory(manifestDir);
            File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
            File.WriteAllText(Path.Combine(scriptDir, "SolverSprintScript.cs"), $$"""
                using AEAssist4.Mechanics;

                namespace TestSolverSprintScripts;

                public sealed class SolverSprintScript : EncounterModule, IEncounterScript
                {
                    public string DutyKey => "solversprint_wire";
                    public uint TerritoryId => {{territoryId}}u;

                    public SolverSprintScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                    protected override void OnInitializeComponents() => RegisterComponents();
                    private void RegisterComponents() => ActivatePersistentComponent(new TightEscapeEmitter(this));

                    protected override EncounterStateMachine BuildStateMachine()
                    {
                        var b = new EncounterStateMachineBuilder();
                        b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                        return b.Build();
                    }

                    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                    private sealed class TightEscapeEmitter(EncounterModule module) : EncounterComponent(module)
                    {
                        public override void Reset() { }
                        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                        {
                            // 玩家位于原点，半径 12y 圆形 AoE 在 2.35s 后判定（常速 6y/s 需 >2.04s + 0.45s 缓冲，仅靠冲刺 7.8y/s 可逃脱）。
                            var hazard = HazardSpec.Circle(Vector2.Zero, 12.0f, world.NowSec, world.NowSec + 2.35f, id: 1u);
                            sink.SubmitHazard(in hazard);
                        }
                    }
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.AutoSprintEnabled = true;
            config.Mechanics.Coop.ExtraSafetyClearanceYalms = 0f;
            config.Mechanics.CustomDutiesDirectory = tempDir;

            var stubCombat = new StubCombatRoutineService();
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());
            coord.SetCombatRoutineServiceForTest(stubCombat);

            var frame = MakeCombatFrame(10_000L, JobId.Samurai, JobRole.MeleeDps, inCombat: true, territoryId: territoryId) with
            {
                Player = new PlayerSnapshot(PlayerId, JobId.Samurai, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false) { Role = JobRole.MeleeDps }
            };
            coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            Assert.Single(stubCombat.SubmittedRequests);
            Assert.Equal(SprintSchedulePriority.MandatoryHard, stubCombat.SubmittedRequests[0].Priority);
            Assert.Equal(MechanicsCoordinator.MechanicsSprintSource, stubCombat.SubmittedRequests[0].Source);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private static CombatFrame MakeCombatFrame(long nowMs, JobId jobId, JobRole role, bool inCombat, uint territoryId = 100u)
    {
        var boss = new EntitySnapshot(
            BossId, 1000u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = inCombat, IsPvp = false },
            Player = new PlayerSnapshot(PlayerId, jobId, 100, new Vector3(0f, 0f, 4.0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: inCombat, IsDead: false) { Role = role },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss }
        };
    }

    private static void WriteSprintScript(string tempDir, string scriptDir, uint territoryId)
    {
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "sprint_wire",
                    TerritoryId = territoryId,
                    HasCustomScript = true,
                    ScriptDirectory = "scripts/sprint_wire"
                }
            ]
        };
        var manifestDir = Path.Combine(tempDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(scriptDir, "SprintWireScript.cs"), $$"""
            using AEAssist4.Mechanics;

            namespace TestSprintWireScripts;

            public sealed class SprintWireScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "sprint_wire";
                public uint TerritoryId => {{territoryId}}u;

                public SprintWireScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new SprintEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class SprintEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitSprintWindow(new SprintWindowSpec
                        {
                            WindowId = 1u,
                            Priority = SprintPriority.ContingencySafety,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 5f,
                            MinDistanceYalms = 12f,
                            ReasonCode = "test_sprint_window"
                        });
                    }
                }
            }
            """);
    }
}

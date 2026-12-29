using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.Wave2;

/// <summary>
/// Wave 2 主动离散位移闭环、预转向容差门控、延迟返场安全复核与保守策略门控端到端测试：
/// 覆盖 <see cref="MechanicsSettings.MobilityPolicy"/>、
/// <see cref="CombatObjectiveBuilder.BuildMobilityOptions"/>、
/// <see cref="TacticalActuationBridge"/> 与 <see cref="CombatScheduler.RequestMobilityActionScheduled"/> 全链路。
/// </summary>
public sealed class Wave2MobilityClosedLoopTests : IDisposable
{
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;
    private const uint DancerEnAvantId = 16010u;
    private const uint MonkThunderclapId = 25762u;
    private const uint SamuraiGyotenId = 7492u;
    private const uint WarriorOnslaughtId = 7386u;

    private readonly string _rootDir = Path.Combine(Path.GetTempPath(), "ae4-wave2-mob-" + Guid.NewGuid().ToString("N"));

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

    private sealed class RecordingExecutionHost(uint resolvedId = 0u) : IActionExecutionHost
    {
        public List<(uint ActionId, ResolvedActionTarget Target)> Submitted { get; } = [];

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
            => new(ContractErrorCode.None, resolvedId, ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Submitted.Add((actualId, target));
            return true;
        }
    }

    [Fact]
    public void MechanicsSettings_DefaultsToConservativePolicyAndNormalizesInvalidValues()
    {
        var settings = new MechanicsSettings();
        Assert.Equal(MobilityExecutionPolicy.Conservative, settings.MobilityPolicy);

        settings.MobilityPolicy = (MobilityExecutionPolicy)99;
        settings.Normalize();
        Assert.Equal(MobilityExecutionPolicy.Conservative, settings.MobilityPolicy);

        settings.MobilityPolicy = MobilityExecutionPolicy.Aggressive;
        settings.Normalize();
        Assert.Equal(MobilityExecutionPolicy.Aggressive, settings.MobilityPolicy);

        settings.MobilityPolicy = MobilityExecutionPolicy.Disabled;
        settings.Normalize();
        Assert.Equal(MobilityExecutionPolicy.Disabled, settings.MobilityPolicy);
    }

    [Fact]
    public void ConservativePolicy_BlocksUnauthorizedTier2_AllowsTier0LeaseAndSurvivalOverride()
    {
        var actionsStub = CreateReadyActionStub(charges: 2u);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

        // 1. 保守默认下无租约、非救命的 Tier 2 带威力突进（战士猛攻 7386）被调度器直接拒绝。
        var unauthorizedTier2 = new MobilityScheduleRequest(
            ActionId: WarriorOnslaughtId,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            Policy: MobilityExecutionPolicy.Conservative,
            EarliestMs: 10_000L,
            PonrMs: 10_800L,
            DeadlineMs: 12_000L,
            TargetObjectId: BossId,
            IsSurvivalMandatory: false,
            HasActiveLease: false);
        var denied = scheduler.RequestMobilityActionScheduled(in unauthorizedTier2);
        Assert.False(denied.Succeeded);
        Assert.Equal(ContractErrorCode.CapabilityDenied, denied.ErrorCode);
        Assert.Null(scheduler.PendingScheduledMobility);

        // 2. 保守默认下 Tier 0 纯位移（武僧雷鸣脚 25762）获准进入调度并成功提交。
        var tier0Req = new MobilityScheduleRequest(
            ActionId: MonkThunderclapId,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.ReEngage,
            Policy: MobilityExecutionPolicy.Conservative,
            EarliestMs: 10_000L,
            PonrMs: 10_800L,
            DeadlineMs: 12_000L,
            TargetObjectId: BossId,
            IsSurvivalMandatory: false,
            HasActiveLease: false);
        Assert.True(scheduler.RequestMobilityActionScheduled(in tier0Req).Succeeded);

        var host = new RecordingExecutionHost();
        var frame = MakeFrame(10_000L, 100u, JobId.Monk, JobRole.MeleeDps, new Vector3(12f, 0f, 0f));
        var openOgcd = MakeOpenOgcdState(10_000L);
        scheduler.ExecuteFrame(in frame, openOgcd, host, rotation: null, enabled: true, paused: false);
        Assert.Single(host.Submitted);
        Assert.Equal(MonkThunderclapId, host.Submitted[0].ActionId);
        Assert.Equal(BossId, host.Submitted[0].Target.ObjectId);

        // 3. 在途防重复施放锁：即便立刻重新预约同技能且有 2 层充能，在锁定窗内也不得连续双发。
        var dupTier0 = tier0Req with { EarliestMs = 10_100L, DeadlineMs = 12_100L };
        Assert.True(scheduler.RequestMobilityActionScheduled(in dupTier0).Succeeded);
        scheduler.ExecuteFrame(in frame, openOgcd with { NowMs = 10_100L }, host, rotation: null, enabled: true, paused: false);
        Assert.Single(host.Submitted);

        // 4. 持有有效 ACR 租约的 Tier 2 突进在保守默认下放行（独立战士调度器，避免同调度器切职业触发 ObserveScope 清空挂起预约）。
        var warScheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);
        var leasedTier2 = unauthorizedTier2 with { HasActiveLease = true, EarliestMs = 11_500L, PonrMs = 12_300L, DeadlineMs = 13_500L };
        Assert.True(warScheduler.RequestMobilityActionScheduled(in leasedTier2).Succeeded);
        var warFrame = MakeFrame(11_500L, 100u, JobId.Warrior, JobRole.Tank, new Vector3(12f, 0f, 0f));
        warScheduler.ExecuteFrame(in warFrame, openOgcd with { NowMs = 11_500L }, host, rotation: null, enabled: true, paused: false);
        Assert.Equal(2, host.Submitted.Count);
        Assert.Equal(WarriorOnslaughtId, host.Submitted[1].ActionId);

        // 5. 无租约 Tier 2 但在 IsSurvivalMandatory == true 救命危局下越权放行（且可穿透软窗职业护栏）。
        var samScheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);
        var emergencyTier2 = new MobilityScheduleRequest(
            ActionId: SamuraiGyotenId,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.Evade,
            Policy: MobilityExecutionPolicy.Conservative,
            EarliestMs: 13_000L,
            PonrMs: 13_000L,
            DeadlineMs: 14_500L,
            TargetObjectId: BossId,
            IsSurvivalMandatory: true,
            HasActiveLease: false);
        Assert.True(samScheduler.RequestMobilityActionScheduled(in emergencyTier2).Succeeded);
        var samFrame = MakeFrame(13_000L, 100u, JobId.Samurai, JobRole.MeleeDps, new Vector3(12f, 0f, 0f));
        samScheduler.ExecuteFrame(in samFrame, openOgcd with { NowMs = 13_000L }, host, rotation: null, enabled: true, paused: false);
        Assert.Equal(3, host.Submitted.Count);
        Assert.Equal(SamuraiGyotenId, host.Submitted[2].ActionId);
    }

    private sealed class DashRotation(JobId job, bool? enabled) : IRotationCallbackHost
    {
        public string Name => "dash";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs { get; } = [job];
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; } = enabled.HasValue
            ? new Dictionary<string, SettingValue> { [MobilitySettingKeys.ReserveDash] = SettingValue.FromBool(enabled.Value) }
            : null;
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("dash", ResolverLane.Ogcd)];
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => IntentBuild.Ogcd(new("dash"));
        public void Dispose() { }
    }

    [Theory]
    [InlineData(0UL, 0u, true)]
    [InlineData(BossId, 0u, true)]
    [InlineData(0UL, 1001u, true)]
    [InlineData(BossId + 1, 1001u, false)]
    public void EnemyBackstepHonorsForbiddenTargetsInBothPlanningPaths(ulong entityId, uint dataId, bool blocked)
    {
        var sink = new EncounterMechanicSink();
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            Kind = PriorityTargetKind.Forbidden, EntityId = entityId, DataId = dataId
        });
        var frame = MakeFrame(10_000L, 100u, JobId.Bard, JobRole.RangedDps, new Vector3(6f, 0f, 0f));
        var sampled = frame with { ActionStates = new[] { MakeReadyActionState("repelling-shot", 112u, 1) } };
        foreach (var options in new[]
        {
            CombatObjectiveBuilder.BuildMobilityOptions(in frame, new Vector2(6f, 0f), default, [], 10f, 0f,
                MobilityExecutionPolicy.Conservative, true, default, CreateReadyActionStub(1), sink: sink),
            CombatObjectiveBuilder.BuildMobilityOptions(in sampled, new Vector2(6f, 0f), default, [], 10f, 0f,
                MobilityExecutionPolicy.Conservative, true, default, null, sink: sink)
        })
        {
            Assert.Equal(blocked, options.IsEmpty);
            if (blocked)
                continue;
            Assert.Equal(BossId, options[0].TargetEntityId);
            Assert.Equal(15f, options[0].MaxRangeYalms);
            Assert.Equal(10f, options[0].FixedDistanceYalms);
            Assert.True((options[0].UsageFlags & MobilityEdgeUsageFlags.Backstep) != 0);
        }
    }

    [Theory]
    [InlineData(6f, BossId, false, false, true)]
    [InlineData(6f, BossId, true, false, false)]
    [InlineData(6f, BossId + 1, false, false, false)]
    [InlineData(-6f, BossId, false, false, false)]
    [InlineData(8f, BossId, false, false, true)]
    [InlineData(17f, BossId, false, false, false)]
    [InlineData(17f, BossId, false, false, true, 15f)]
    [InlineData(18f, BossId, false, false, false, 15f)]
    [InlineData(0f, BossId, false, false, false)]
    [InlineData(2f, BossId, false, true, false)]
    [InlineData(2f, BossId, false, false, true)]
    public void DelayedEnemyBackstepRechecksTargetRangeDirectionAndActualLanding(
        float playerX, ulong targetId, bool forbidden, bool unsafeLanding, bool shouldDispatch, float initialX = 6f)
    {
        const uint actionId = 112u;
        var state = MobilitySessionState.CreateDefault();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var sink = new EncounterMechanicSink();
        var plan = new PlannedMobilityAction
        {
            HasAction = true, ActionId = actionId, TargetEntityId = BossId,
            EdgeKind = PlannedMobilityEdgeKind.Evade, IsSurvivalMandatory = true,
            LandingPosXZ = new Vector2(initialX + 10f, 0f), ExecuteAtSec = 10.2f
        };

        Tick(10_000L, initialX, BossId, plan, []);
        Assert.True(state.IsDelayingExecution);
        Assert.Null(state.LastRequest);
        if (forbidden)
            sink.SubmitPriorityTarget(new PriorityTargetSpec { Kind = PriorityTargetKind.Forbidden });
        HazardPrimitive[] hazards = unsafeLanding
            ? [HazardPrimitive.CreateCircle(new Vector2(12f, 0f), 1f, 10.2f, 11.5f)]
            : [];
        Tick(10_200L, playerX, targetId, PlannedMobilityAction.None, hazards);
        Assert.False(state.PendingDelayedMobility.HasAction);
        Assert.Equal(shouldDispatch, state.LastRequest.HasValue);
        if (shouldDispatch)
        {
            Assert.Equal(actionId, state.LastRequest?.ActionId);
            Assert.Equal(BossId, state.LastRequest?.TargetObjectId);
        }
        else
        {
            // 过期的求解结果与缓存的延迟计划要经过相同检查。
            Tick(10_210L, playerX, targetId, plan, hazards);
            Assert.Null(state.LastRequest);
        }

        void Tick(long nowMs, float x, ulong enemyId, PlannedMobilityAction planned, HazardPrimitive[] active)
        {
            var frame = MakeFrame(nowMs, 100u, JobId.Bard, JobRole.RangedDps, new Vector3(x, 0f, 0f),
                actionStates: [MakeReadyActionState("repelling-shot", actionId, 1)]);
            frame = frame with
            {
                CurrentTarget = new CurrentTargetSnapshot(enemyId),
                Entities = new[] { frame.Entities.Span[0] with { ObjectId = enemyId } }
            };
            TickTargetedMobility(ref state, frame, planned, domain, sink, active);
        }
    }

    [Theory]
    [InlineData(10f, 2f)]
    [InlineData(2f, 2f)]
    [InlineData(1f, 2f)]
    [InlineData(0f, 2f)]
    [InlineData(1f, 0.2f)]
    [InlineData(1f, 0f)]
    public void GapCloserLandingMatchesTheActionSafetyProbe(float distance, float hitbox)
    {
        var player = new Vector3(distance, 0f, 0f);
        var frame = MakeFrame(10_000L, 100u, JobId.Monk, JobRole.MeleeDps, player,
            actionStates: [MakeReadyActionState("thunderclap", MonkThunderclapId, 2)]);
        frame = frame with { Entities = new[] { frame.Entities.Span[0] with { HitboxRadiusYalms = hitbox } } };
        var playerXZ = new Vector2(distance, 0f);
        var options = CombatObjectiveBuilder.BuildMobilityOptions(in frame, playerXZ, default, [], 10f, 0f,
            MobilityExecutionPolicy.Conservative, true, default, null);
        var expected = MovementActionCatalog.ComputeTargetDashDestination(player, Vector3.Zero, hitbox);
        Assert.True(options[0].TryGetTargetLanding(playerXZ, out var landing));
        Assert.Equal(new Vector2(expected.X, expected.Z), landing);
    }

    [Theory]
    [InlineData(JobId.Monk, MonkThunderclapId, 10f, false, true, false)]
    [InlineData(JobId.Monk, MonkThunderclapId, 10f, false, false, true)]
    [InlineData(JobId.Monk, MonkThunderclapId, 0f, true, false, false)]
    [InlineData(JobId.Monk, MonkThunderclapId, 20f, false, false, false)]
    [InlineData(JobId.DarkKnight, 36926u, 10f, false, true, false)]
    [InlineData(JobId.DarkKnight, 36926u, 10f, false, false, true)]
    public void DelayedGapCloserRechecksEnemyAndActualLanding(
        JobId job, uint actionId, float enemyZ, bool forbidden, bool unsafeLanding, bool shouldDispatch)
    {
        var state = MobilitySessionState.CreateDefault();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var sink = new EncounterMechanicSink();
        var plan = new PlannedMobilityAction
        {
            HasAction = true, ActionId = actionId, TargetEntityId = BossId,
            EdgeKind = PlannedMobilityEdgeKind.ReEngage,
            LandingPosXZ = new Vector2(2f, 0f), ExecuteAtSec = 10.2f
        };
        var frame = MakeFrame(10_000L, 100u, job, job == JobId.Monk ? JobRole.MeleeDps : JobRole.Tank,
            new Vector3(11f, 0f, 0f), actionStates: [MakeReadyActionState("dash", actionId, 2)]);
        TickTargetedMobility(ref state, frame, plan, domain, sink, []);
        Assert.True(state.IsDelayingExecution);
        Assert.Null(state.LastRequest);

        if (forbidden)
            sink.SubmitPriorityTarget(new PriorityTargetSpec { Kind = PriorityTargetKind.Forbidden, EntityId = BossId });
        var moved = frame with
        {
            Header = new CombatFrameHeader(10_200L, 100u, 1UL),
            Entities = new[] { frame.Entities.Span[0] with { PositionYalms = new Vector3(0f, 0f, enemyZ) } }
        };
        HazardPrimitive[] hazards = unsafeLanding
            ? [HazardPrimitive.CreateCircle(new Vector2(0f, enemyZ), 4f, 10.2f, 11.5f)]
            : [];
        TickTargetedMobility(ref state, moved, PlannedMobilityAction.None, domain, sink, hazards);
        Assert.False(state.PendingDelayedMobility.HasAction);
        Assert.Equal(shouldDispatch, state.LastRequest.HasValue);
        if (shouldDispatch)
            Assert.Equal(BossId, state.LastRequest?.TargetObjectId);
        else
        {
            TickTargetedMobility(ref state, moved, plan, domain, sink, hazards);
            Assert.Null(state.LastRequest);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BackstepRequiresConfirmedFloorAtTheUpdatedLanding(bool confirmed)
    {
        var state = MobilitySessionState.CreateDefault();
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), floorGrid: grid);
        var sink = new EncounterMechanicSink();
        var plan = new PlannedMobilityAction
        {
            HasAction = true, ActionId = 112u, TargetEntityId = BossId,
            EdgeKind = PlannedMobilityEdgeKind.Evade, IsSurvivalMandatory = true,
            LandingPosXZ = new Vector2(16f, 0f), ExecuteAtSec = 10.2f
        };
        grid.SetCellState(plan.LandingPosXZ, DynamicFloorCellState.Walkable);
        var frame = MakeFrame(10_000L, 100u, JobId.Bard, JobRole.RangedDps, new Vector3(6f, 0f, 0f),
            actionStates: [MakeReadyActionState("repelling-shot", 112u, 1)]);
        TickTargetedMobility(ref state, frame, plan, domain, sink, []);
        Assert.True(state.IsDelayingExecution);

        var moved = frame with
        {
            Header = new CombatFrameHeader(10_200L, 100u, 1UL),
            Player = frame.Player with { PositionYalms = new Vector3(2f, 0f, 0f) }
        };
        var landing = new Vector2(12f, 0f);
        if (confirmed)
            grid.SetCellState(landing, DynamicFloorCellState.Walkable);
        Assert.True(domain.ContainsWalkable(landing, 10.2f));
        TickTargetedMobility(ref state, moved, PlannedMobilityAction.None, domain, sink, []);
        Assert.Equal(confirmed, state.LastRequest.HasValue);
        Assert.Equal(confirmed, WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [], [], new Vector2(2f, 0f), landing, 10.2f, 11.7f, 0f, isBlink: false));
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, [], [], new Vector2(2f, 0f), landing, 10.2f, 11.7f, 0f, isBlink: true));
    }

    [Fact]
    public void HazardFreeDashProbesCheckTheResolvedLandingWithoutRestrictingBlinkOrWalk()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var clock = new ZeroClock();
        var hints = new MechanicsWorldHintsChannel();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()), hints);
        var builder = new CombatObjectiveBuilder(config, host);
        var bridge = new TacticalActuationBridge(config, host, hints);

        // 高差会让实际落点移到相邻的地面格。
        var player = new Vector3(8f, 0f, 0f);
        var target = new Vector3(0f, 3f, 0f);
        const float hitbox = 2.6f;
        var frame = MakeFrame(10_000L, 100u, JobId.Monk, JobRole.MeleeDps, player);
        frame = frame with { Entities = new[] { frame.Entities.Span[0] with { PositionYalms = target, HitboxRadiusYalms = hitbox } } };
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        grid.SetCellState(new Vector2(hitbox, 0f), DynamicFloorCellState.Walkable);
        var arena = ArenaBounds.CreateUnbounded();
        var perception = pipeline.EnsurePerceivedForFrame(in frame) with { Arena = arena, Domain = new WalkableDomain(arena, floorGrid: grid) };
        var objective = builder.Build(in frame, pipeline, in perception, false, false, true, default);
        var solve = runtime.Solve(in frame, pipeline, in perception, builder, in objective);
        bridge.Execute(in frame, pipeline, in perception, builder, in objective, runtime, in solve, true, false, false);

        Assert.True(hints.IsMechanicsSolverActive);
        Assert.True(builder.MergedHazards.IsEmpty && builder.ResolvedHazards.IsEmpty && runtime.LastFutureHazards.IsEmpty);
        var landing = hints.ResolveTargetDashDestination(player, target, hitbox);
        var landingXZ = new Vector2(landing.X, landing.Z);
        Assert.Equal(DynamicFloorCellState.Unknown, grid.GetCellState(landingXZ));
        Assert.True(hints.IsPositionSafe(in frame, landing));
        Assert.True(hints.IsDashSafe(in frame, player, landing, isBlink: true));
        Assert.False(hints.IsDashSafe(in frame, player, landing, isBlink: false));
        grid.SetCellState(landingXZ, DynamicFloorCellState.Walkable);
        Assert.True(hints.IsDashSafe(in frame, player, landing, isBlink: false));

        Assert.True(grid.TryWorldToCell(new Vector2(5f, 0f), out var x, out var z));
        Assert.True(grid.SetBarrierBetween(x, z, x + 1, z, blocked: true));
        Assert.True(hints.IsDashSafe(in frame, player, landing, isBlink: true));
        Assert.False(hints.IsDashSafe(in frame, player, landing, isBlink: false));

        Assert.True(grid.SetBarrierBetween(x, z, x + 1, z, blocked: false));
        grid.SetCellState(x, z, DynamicFloorCellState.Blocked);
        Assert.True(hints.IsDashSafe(in frame, player, landing, isBlink: true));
        Assert.False(hints.IsDashSafe(in frame, player, landing, isBlink: false));
    }

    private static void TickTargetedMobility(
        ref MobilitySessionState state, CombatFrame frame, PlannedMobilityAction planned,
        WalkableDomain domain, EncounterMechanicSink sink, HazardPrimitive[] active)
    {
        var settings = new MechanicsSettings { MobilityPolicy = MobilityExecutionPolicy.Conservative };
        var nowMs = frame.Header.SampledAtMs;
        var pos = frame.Player.PositionYalms!.Value;
        var perception = new PerceptionFrameSnapshot { NowMs = nowMs, NowSec = nowMs / 1000f, PlayerXZ = new Vector2(pos.X, pos.Z) };
        var objective = new CombatObjectiveFrameOutput
        {
            MobilityOptions = CombatObjectiveBuilder.BuildMobilityOptions(in frame, perception.PlayerXZ, in domain,
                active, perception.NowSec, 0f, settings.MobilityPolicy, true, default, null, sink: sink)
        };
        var result = new SolverResult { PlanNeedsMove = true, PlannedMobility = planned };
        float? facing = null;
        MobilityFsmSystem.Process(ref state, in frame, in perception, in objective, in result, in domain,
            active, [], [], LatencyBudgetModel.Default, default, settings, controlMove: true,
            isCombatStopped: false, sinkSuppressActions: false, actuationCoordinator: null, combatScheduler: null,
            ref facing, out _, out _);
    }

    [Fact]
    public void ForbidAllTargetsKeepsAllyAndSelfMobility()
    {
        var sink = new EncounterMechanicSink();
        sink.SubmitPriorityTarget(new PriorityTargetSpec { Kind = PriorityTargetKind.Forbidden });
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var ally = new PartyMemberSnapshot(1, 5001UL, JobId.Sage, 100, 10_000u, 10_000u, 10_000u, 10_000u, false)
        {
            IsTargetable = true, PositionYalms = new Vector3(-8f, 0f, 0f)
        };
        var monk = MakeFrame(10_000L, 100u, JobId.Monk, JobRole.MeleeDps, new Vector3(6f, 0f, 0f),
            actionStates: [MakeReadyActionState("thunderclap", MonkThunderclapId, 3)]) with { Party = new[] { ally } };
        var options = CombatObjectiveBuilder.BuildMobilityOptions(in monk, new Vector2(6f, 0f), in domain, [], 10f, 0f,
            MobilityExecutionPolicy.Aggressive, true, default, null, sink: sink);
        Assert.Equal(1, options.Count);
        Assert.Equal(ally.ObjectId, options[0].TargetEntityId);
        var state = MobilitySessionState.CreateDefault();
        var plan = new PlannedMobilityAction
        {
            HasAction = true, ActionId = MonkThunderclapId, TargetEntityId = ally.ObjectId,
            EdgeKind = PlannedMobilityEdgeKind.Evade, LandingPosXZ = options[0].FixedTargetPosXZ, ExecuteAtSec = 10f
        };
        TickTargetedMobility(ref state, monk, plan, domain, sink, []);
        Assert.Equal(ally.ObjectId, state.LastRequest?.TargetObjectId);

        var dancer = MakeFrame(10_000L, 100u, JobId.Dancer, JobRole.RangedDps, Vector3.Zero,
            actionStates: [MakeReadyActionState("en-avant", DancerEnAvantId, 3)]) with { CurrentTarget = default };
        options = CombatObjectiveBuilder.BuildMobilityOptions(in dancer, Vector2.Zero, in domain, [], 10f, 0f,
            MobilityExecutionPolicy.Aggressive, true, default, null, sink: sink);
        Assert.Equal(1, options.Count);
        Assert.Equal(MobilityEdgeTargetMode.SelfForward, options[0].TargetMode);
    }

    [Theory]
    [InlineData(JobId.Paladin, 16461u)]
    [InlineData(JobId.Warrior, WarriorOnslaughtId)]
    [InlineData(JobId.DarkKnight, 36926u)]
    [InlineData(JobId.Gunbreaker, 36934u)]
    public void TankDashReserveKeepsLastChargeForSurvivalInBothPlanningPaths(JobId job, uint actionId)
    {
        using var rotation = new DashRotation(job, true);
        var frame = MakeFrame(10_000L, 100u, job, JobRole.Tank, new Vector3(12f, 0f, 0f)) with
        {
            ReservedDashActionId = JobMobilityProfile.ResolveReservedDashActionId(job, rotation),
        };
        var options = CombatObjectiveBuilder.BuildMobilityOptions(
            in frame, new Vector2(12f, 0f), default, [], 10f, 0f, MobilityExecutionPolicy.Aggressive,
            hasAvoidanceContext: true, default, CreateReadyActionStub(1));
        Assert.Equal(1, options.Count);
        Assert.Equal(actionId, options[0].ActionId);
        Assert.True(options[0].IsSurvivalOnly);

        foreach (var charges in new byte[] { 1, 2 })
        {
            var sampled = frame with { ActionStates = new[] { MakeReadyActionState("dash", actionId, charges) } };
            options = CombatObjectiveBuilder.BuildMobilityOptions(
                in sampled, new Vector2(12f, 0f), default, [], 10f, 0f, MobilityExecutionPolicy.Aggressive,
                hasAvoidanceContext: false, default, null);
            Assert.Equal(1, options.Count);
            Assert.Equal(charges == 1, options[0].IsSurvivalOnly);
        }
    }

    [Theory]
    [InlineData(true, 1u, false, false)]
    [InlineData(true, 0u, false, false)]
    [InlineData(true, 2u, false, true)]
    [InlineData(true, 1u, true, true)]
    [InlineData(false, 1u, false, true)]
    [InlineData(null, 1u, false, true)]
    public void TankDashReserveRechecksPendingRequestAgainstCurrentChargesAndToggle(
        bool? enabled, uint charges, bool survival, bool expected)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null, diagnosticsEnabled: true, actions: CreateReadyActionStub(charges));
        var request = new MobilityScheduleRequest(WarriorOnslaughtId, MobilityTier.Tier2Damaging,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Aggressive, 10_000L, 10_800L, 12_000L, BossId,
            IsSurvivalMandatory: survival, HasActiveLease: true, AllowLastCharge: true);
        Assert.True(scheduler.RequestMobilityActionScheduled(in request).Succeeded);

        using var rotation = new DashRotation(JobId.Warrior, enabled);
        var frame = MakeFrame(10_000L, 100u, JobId.Warrior, JobRole.Tank, new Vector3(12f, 0f, 0f)) with
        {
            ReservedDashActionId = JobMobilityProfile.ResolveReservedDashActionId(JobId.Warrior, rotation),
        };
        var host = new RecordingExecutionHost();
        scheduler.ExecuteFrame(in frame, MakeOpenOgcdState(10_000L), host, rotation: null, enabled: true, paused: false);
        Assert.Equal(expected, host.Submitted.Any(s => s.ActionId == WarriorOnslaughtId));
    }

    [Theory]
    [InlineData(JobId.Warrior, 1u, 2, false)]
    [InlineData(JobId.Warrior, 2u, 2, true)]
    [InlineData(JobId.Paladin, 1u, 2, true)]
    [InlineData(JobId.Warrior, null, 1, false)]
    [InlineData(JobId.Warrior, null, 2, true)]
    public void AutomaticDashRechecksLiveChargesForCurrentJobOnly(
        JobId loadedJob, uint? liveCharges, byte sampledCharges, bool expected)
    {
        using var rotation = new DashRotation(loadedJob, true);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null, diagnosticsEnabled: true, actions: liveCharges is { } charges ? CreateReadyActionStub(charges) : null);
        scheduler.InstallPublication(rotation);
        var frame = MakeFrame(10_000L, 100u, JobId.Warrior, JobRole.Tank, new Vector3(12f, 0f, 0f),
            actionStates: [MakeReadyActionState("dash", WarriorOnslaughtId, sampledCharges)]) with
        {
            ReservedDashActionId = JobMobilityProfile.ResolveReservedDashActionId(JobId.Warrior, rotation),
        };
        var host = new RecordingExecutionHost(WarriorOnslaughtId);
        scheduler.ExecuteFrame(in frame, MakeOpenOgcdState(10_000L), host, rotation, enabled: true, paused: false);
        Assert.Equal(expected, host.Submitted.Any(s => s.ActionId == WarriorOnslaughtId));
    }

    [Fact]
    public void CombatScheduler_MobilityJobGuardrails_NeverInterruptsCastDualcastOrMudraInNonSurvivalWindow()
    {
        var actionsStub = CreateReadyActionStub(charges: 2u);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

        var softReq = new MobilityScheduleRequest(
            ActionId: DancerEnAvantId,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.Evade,
            Policy: MobilityExecutionPolicy.Conservative,
            EarliestMs: 10_000L,
            PonrMs: 10_800L,
            DeadlineMs: 14_000L,
            TargetObjectId: PlayerId,
            IsSurvivalMandatory: false);
        Assert.True(scheduler.RequestMobilityActionScheduled(in softReq).Succeeded);

        var host = new RecordingExecutionHost();
        var openOgcd = MakeOpenOgcdState(10_000L);

        // 1. 读条中不得盲目插队。
        var castingFrame = MakeFrame(10_000L, 100u, JobId.RedMage, JobRole.MagicDps, Vector3.Zero, isCasting: true);
        scheduler.ExecuteFrame(in castingFrame, openOgcd with { IsCasting = true }, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.Submitted);

        // 2. 赤魔连续咏唱（1249）期间不得吞连咏。
        var dualcastFrame = MakeFrame(10_200L, 100u, JobId.RedMage, JobRole.MagicDps, Vector3.Zero,
            statuses: [new StatusSnapshot(PlayerId, SprintJobGuardrails.RedMageDualcastStatusId, PlayerId, 10_000L, null)]);
        scheduler.ExecuteFrame(in dualcastFrame, openOgcd with { NowMs = 10_200L }, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.Submitted);

        // 3. 忍者结印（496）期间不得断印出兔头（独立调度器避免切换职业触发 ObserveScope 清空挂起预约）。
        var ninScheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);
        Assert.True(ninScheduler.RequestMobilityActionScheduled(in softReq).Succeeded);
        var mudraFrame = MakeFrame(10_400L, 100u, JobId.Ninja, JobRole.MeleeDps, Vector3.Zero,
            statuses: [new StatusSnapshot(PlayerId, SprintJobGuardrails.NinjaMudraStatusId, PlayerId, 5_000L, null)]);
        ninScheduler.ExecuteFrame(in mudraFrame, openOgcd with { NowMs = 10_400L }, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.Submitted);

        // 4. 破坏态结束后自然 oGCD 窗口立即可执行。
        var cleanFrame = MakeFrame(10_600L, 100u, JobId.RedMage, JobRole.MagicDps, Vector3.Zero);
        scheduler.ExecuteFrame(in cleanFrame, openOgcd with { NowMs = 10_600L }, host, rotation: null, enabled: true, paused: false);
        Assert.Single(host.Submitted);
        Assert.Equal(DancerEnAvantId, host.Submitted[0].ActionId);
    }

    [Fact]
    public void PlannedMobility_SelfForwardPreFacingGate_WaitsUntilAlignedThenDispatchesToScheduler()
    {
        const uint territoryId = 9985u;
        WriteUrgentWestCircleDuty(territoryId);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var actionsStub = CreateReadyActionStub(charges: 3u);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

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
            actions: actionsStub);
        coord.SetCombatSchedulerForTest(scheduler);

        // 舞者站在 (-2, 0)，半径 10y 圆形必死 AoE 中心 (-4, 0) 将在 1.0s 后判定（步行需 1.37s 逃不出，但前冲 10y 向东 +X 瞬间落到 +8, 0 逃生！）。
        // 第 1 帧：舞者面向正西 (-PI/2)，与要求朝向 (+PI/2) 相反 -> 必须先由 MovementArbiter 预转向，严禁提前交出前冲！
        var misalignedFrame = MakeFrame(
            10_000L,
            territoryId,
            JobId.Dancer,
            JobRole.RangedDps,
            playerPos: new Vector3(-2f, 0f, 0f),
            facingRad: -MathF.PI * 0.5f,
            actionStates: [MakeReadyActionState("en_avant", DancerEnAvantId, charges: 3)]);

        coord.OnCombatFrame(in misalignedFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastPlannedMobility.HasAction, "Expected solver to plan En Avant evade edge");
        Assert.Equal(DancerEnAvantId, coord.LastPlannedMobility.ActionId);
        Assert.True(coord.LastPlannedMobility.RequiresPreFacing);
        Assert.True(coord.ActuationBridge.IsAwaitingMobilityPreFacing);
        Assert.Null(coord.LastMobilityRequest);
        Assert.Null(scheduler.PendingScheduledMobility);
        Assert.NotNull(coord.LatestMicroRequest.LockedFacingRad);
        Assert.True(coord.LatestMicroRequest.PreferFacingOverMove);

        // 第 2 帧：角色已转向至 RequiredPreFacingRad 容差内 -> 立即向 CombatScheduler 提交位移预约并成功施放！
        var alignedFacing = coord.LastPlannedMobility.RequiredPreFacingRad;
        var alignedFrame = MakeFrame(
            10_100L,
            territoryId,
            JobId.Dancer,
            JobRole.RangedDps,
            playerPos: new Vector3(-2f, 0f, 0f),
            facingRad: alignedFacing,
            actionStates: [MakeReadyActionState("en_avant", DancerEnAvantId, charges: 3)]);

        coord.OnCombatFrame(in alignedFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(coord.ActuationBridge.IsAwaitingMobilityPreFacing);
        Assert.NotNull(coord.LastMobilityRequest);
        Assert.Equal(DancerEnAvantId, coord.LastMobilityRequest.Value.ActionId);
        Assert.NotNull(scheduler.PendingScheduledMobility);

        var execHost = new RecordingExecutionHost();
        scheduler.ExecuteFrame(in alignedFrame, MakeOpenOgcdState(10_100L), execHost, rotation: null, enabled: true, paused: false);
        Assert.Single(execHost.Submitted);
        Assert.Equal(DancerEnAvantId, execHost.Submitted[0].ActionId);
    }

    [Fact]
    public void PlannedMobility_DelayedExecuteAtSecReEngage_HoldsUntilReadyAndReVerifiesSafetyBeforeTrigger()
    {
        const uint territoryId = 9986u;
        WritePointBlankThenClearDuty(territoryId, endOffsetSec: 1.2f);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var actionsStub = CreateReadyActionStub(charges: 3u);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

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
            actions: actionsStub);
        coord.SetCombatSchedulerForTest(scheduler);

        // 武僧在 Boss 钢铁 8y 之外 (11, 0)，Boss 在 (0, 0) 钢铁 AoE 在 t=11.2s 结束：
        // t=10.0s：求解器产出延迟返场 ReEngage（ExecuteAtSec > 10.0s），桥接器必须挂起等待，不得提前冲进钢铁！
        var waitingFrame = MakeFrame(
            10_000L,
            territoryId,
            JobId.Monk,
            JobRole.MeleeDps,
            playerPos: new Vector3(11f, 0f, 0f),
            actionStates: [MakeReadyActionState("thunderclap", MonkThunderclapId, charges: 3)]);
        coord.OnCombatFrame(in waitingFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastPlannedMobility.HasAction);
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, coord.LastPlannedMobility.EdgeKind);
        Assert.True(coord.LastPlannedMobility.ExecuteAtSec > 10.05f,
            $"Expected delayed ExecuteAtSec > 10.05s, got {coord.LastPlannedMobility.ExecuteAtSec:F3}");
        Assert.True(coord.ActuationBridge.IsDelayingMobilityExecution);
        Assert.Null(coord.LastMobilityRequest);
        Assert.Null(scheduler.PendingScheduledMobility);

        // t=11.4s：钢铁已结算（落点安全），到点复核通过 -> 立即提交雷鸣脚返场突进至 Boss！
        var clearFrame = MakeFrame(
            11_400L,
            territoryId,
            JobId.Monk,
            JobRole.MeleeDps,
            playerPos: new Vector3(11f, 0f, 0f),
            actionStates: [MakeReadyActionState("thunderclap", MonkThunderclapId, charges: 3)]);
        coord.OnCombatFrame(in clearFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(coord.ActuationBridge.IsDelayingMobilityExecution);
        Assert.NotNull(coord.LastMobilityRequest);
        Assert.Equal(MonkThunderclapId, coord.LastMobilityRequest.Value.ActionId);
        Assert.Equal(BossId, coord.LastMobilityRequest.Value.TargetObjectId);

        var execHost = new RecordingExecutionHost();
        scheduler.ExecuteFrame(in clearFrame, MakeOpenOgcdState(11_400L), execHost, rotation: null, enabled: true, paused: false);
        Assert.Single(execHost.Submitted);
        Assert.Equal(MonkThunderclapId, execHost.Submitted[0].ActionId);
        Assert.Equal(BossId, execHost.Submitted[0].Target.ObjectId);
    }

    [Fact]
    public void ConservativeObjectiveBuilder_BlocksTier2ReEngageWithoutLease_AndAllowsWhenLeased()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;

        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        // 武士持有 25 剑气与晓天（7492，Tier 2 带威力突进），距 Boss 12y（非救命返场）：
        // 1. 保守默认无租约：晓天被标记为 IsSurvivalOnly = true -> 求解器不将其用于常规 ReEngage，LastMobilityRequest 必须为 null。
        var samFrame = MakeFrame(
            10_000L,
            100u,
            JobId.Samurai,
            JobRole.MeleeDps,
            playerPos: new Vector3(12f, 0f, 0f),
            actionStates: [MakeReadyActionState("gyoten", SamuraiGyotenId, charges: 1)],
            samuraiKenki: 50);
        coord.OnCombatFrame(in samFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.True(coord.LastMobilityOptions[0].IsSurvivalOnly);
        Assert.False(coord.LastPlannedMobility.HasAction);
        Assert.Null(coord.LastMobilityRequest);

        // 2. 签发允许提前消耗带威力突进的 ACR 租约后：晓天转为常规授权，求解器规划 ReEngage 并下发预约！
        coord.SetMobilityLease(MobilityLease.GrantDamagingEarly(
            actionId: SamuraiGyotenId,
            allowedUsage: MobilityUsageFlags.ReEngage,
            validWindowMs: 5_000,
            issuedAtMs: 10_000L,
            maxChargesToConsume: 1));
        var samFrame2 = samFrame with { Header = samFrame.Header with { SampledAtMs = 10_100L } };
        coord.OnCombatFrame(in samFrame2, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastMobilityOptions.Count >= 1);
        Assert.False(coord.LastMobilityOptions[0].IsSurvivalOnly);
        Assert.True(coord.LastPlannedMobility.HasAction);
        Assert.Equal(SamuraiGyotenId, coord.LastPlannedMobility.ActionId);
        Assert.NotNull(coord.LastMobilityRequest);
        Assert.True(coord.LastMobilityRequest.Value.HasActiveLease);
    }

    [Fact]
    public void PlannedMobility_DelayedExecuteAtSec_AbortsWhenNewHazardMakesLandingUnsafeAtTriggerTime()
    {
        const uint territoryId = 9987u;
        WritePointBlankThenSecondWaveDuty(territoryId);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var actionsStub = CreateReadyActionStub(charges: 3u);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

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
            actions: actionsStub);
        coord.SetCombatSchedulerForTest(scheduler);

        // t=10.0s：第一波钢铁将于 11.2s 结束 -> 挂起延迟返场计划。
        var frame1 = MakeFrame(
            10_000L,
            territoryId,
            JobId.Monk,
            JobRole.MeleeDps,
            playerPos: new Vector3(11f, 0f, 0f),
            actionStates: [MakeReadyActionState("thunderclap", MonkThunderclapId, charges: 3)]);
        coord.OnCombatFrame(in frame1, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coord.ActuationBridge.IsDelayingMobilityExecution);
        Assert.Null(coord.LastMobilityRequest);

        // t=11.4s：到点瞬间 Boss 脚下刷出新一轮长时致命 AoE（覆盖 Boss 周边 9y，延续 5s）-> 到点复核安全性失败，绝不突进吃伤！
        var frame2 = MakeFrame(
            11_400L,
            territoryId,
            JobId.Monk,
            JobRole.MeleeDps,
            playerPos: new Vector3(11f, 0f, 0f),
            actionStates: [MakeReadyActionState("thunderclap", MonkThunderclapId, charges: 3)]);
        coord.OnCombatFrame(in frame2, isCombatPaused: false, isCombatStopped: false);

        Assert.Null(coord.LastMobilityRequest);
        Assert.Null(scheduler.PendingScheduledMobility);
    }

    [Fact]
    public void RealDiContainer_TacticalActuationBridge_BridgesTier0MobilityIntoCombatRoutineServiceScheduler()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(100u, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Monk,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(12f, 0f, 0f),
            FacingRadians = 0f,
            IsDead = false,
        });
        world.Declare(SimulatedActionSpec.Ogcd(MonkThunderclapId, recastMs: 30_000, rangeYalms: 20f) with { Charges = 3 });
        world.SetEncounter(new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100) { TerritoryId = 100u });
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        world.SetEntities([new SimEntity(boss, "Boss")]);
        world.SetEnemyList([BossId]);
        world.SetCurrentTarget(BossId);
        world.Advance(1_000);

        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
            Mechanics = new MechanicsSettings
            {
                Enabled = true,
                ControlMovement = true,
                AsyncSolverEnabled = false,
                MobilityPolicy = MobilityExecutionPolicy.Conservative
            }
        };
        services.AddSingleton(config);
        using var provider = services.BuildServiceProvider();

        var service = provider.GetRequiredService<CombatRoutineService>();
        var coordinator = provider.GetRequiredService<MechanicsCoordinator>();
        var actuation = provider.GetRequiredService<MechanicsActuationCoordinator>();
        var ui = new RotationUiService();
        var dispatcher = new BindingDispatcher(service, ui);
        var hotkeys = new CombatRoutineHotkeys(
            ui,
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        // 真实 DI 组合根跑一帧 ProcessFrame：
        // MechanicsCoordinator -> TacticalActuationBridge -> MechanicsActuationCoordinator(IMobilityScheduleSource) -> CombatScheduler 提交雷鸣脚（25762）！
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);

        Assert.True(coordinator.LastPlannedMobility.HasAction);
        Assert.Equal(MonkThunderclapId, coordinator.LastPlannedMobility.ActionId);
        Assert.Equal(MonkThunderclapId, actuation.LastConfirmedMobilityActionId);
        Assert.Contains(service.Snapshot.Attempts, a => a.ActualId == MonkThunderclapId && a.TargetObjectId == BossId);
    }

    public void Dispose()
    {
        if (Directory.Exists(_rootDir))
            Directory.Delete(_rootDir, recursive: true);
    }

    private sealed class ReadyActionStub(uint charges) : IMemApiAction
    {
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => true;
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => true;
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(30);
        public uint CurrentCharges(uint spellId) => charges;
        public int MaxCharges(uint spellId) => (int)charges;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 20f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId) => new(true, true, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => new(true, ActionUseFailureKind.None, null);
        public bool TryCancelCast(ulong playerObjectId) => true;
    }

    private static IMemApiAction CreateReadyActionStub(uint charges) => new ReadyActionStub(charges);

    private static ExecutionHostState MakeOpenOgcdState(long nowMs) => new(
        NowMs: nowMs,
        ActorId: PlayerId,
        GcdRemainingMs: 1_500f,
        GcdDurationMs: 2_500f,
        AnimationLockMs: 0f,
        IsCasting: false,
        GcdCycle: 1);

    private static ActionStateSnapshot MakeReadyActionState(string key, uint actionId, byte charges) => new(
        new ActionCatalogKey(key),
        Availability.Available,
        actionId,
        actionId,
        IsUnlocked: true,
        IsUsable: true,
        CooldownDurationMs: 30_000L,
        CooldownRemainingMs: 0L,
        CurrentCharges: charges,
        MaximumCharges: charges,
        NextChargeRemainingMs: 0L,
        CastTimeMs: 0L,
        AnimationLockMs: 600L,
        RecastGroup: null,
        RangeYalms: 20f,
        TargetCompatibility: ActionTargetCompatibility.Hostile,
        IsOffCooldown: true,
        IsResourceSufficient: true);

    private static CombatFrame MakeFrame(
        long nowMs,
        uint territoryId,
        JobId jobId,
        JobRole role,
        Vector3 playerPos,
        float facingRad = 0f,
        bool isCasting = false,
        StatusSnapshot[]? statuses = null,
        ActionStateSnapshot[]? actionStates = null,
        byte samuraiKenki = 0)
    {
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var gauge = jobId == JobId.Samurai
            ? new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(samuraiKenki, 0, SamuraiSen.None, SamuraiKaeshi.None) }
            : default;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(
                PlayerId, jobId, 100, playerPos, facingRad, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false, IsCasting: isCasting)
            {
                Role = role
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            Statuses = statuses ?? [],
            ActionStates = actionStates ?? [],
            JobGauge = gauge
        };
    }

    private void WriteUrgentWestCircleDuty(uint territoryId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_urgent_west");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_urgent_west", "scripts/w2_urgent_west");
        File.WriteAllText(Path.Combine(scriptDir, "UrgentWestScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2MobilityScripts;

            public sealed class UrgentWestScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_urgent_west";
                public uint TerritoryId => {{territoryId}}u;

                public UrgentWestScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new UrgentCircleEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class UrgentCircleEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        var now = world.NowSec;
                        // 1.0s 后结算的大半径 10y 圆形 AoE：从 (-2, 0) 步行逃离至少需 8.25y (>1.37s)，必须用 10y 前冲向东瞬间脱险！
                        sink.SubmitHazard(HazardSpec.Circle(
                            new Vector2(-4f, 0f),
                            radiusYalms: 10f,
                            startSec: now,
                            endSec: now + 1.0f,
                            id: 7101u));
                    }
                }
            }
            """);
    }

    private void WritePointBlankThenClearDuty(uint territoryId, float endOffsetSec)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_pb_clear");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_pb_clear", "scripts/w2_pb_clear");
        File.WriteAllText(Path.Combine(scriptDir, "PointBlankClearScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2MobilityScripts;

            public sealed class PointBlankClearScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_pb_clear";
                public uint TerritoryId => {{territoryId}}u;

                public PointBlankClearScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new PointBlankEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class PointBlankEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    private float _firstSeenSec = float.NaN;
                    public override void Reset() => _firstSeenSec = float.NaN;
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        if (float.IsNaN(_firstSeenSec))
                            _firstSeenSec = world.NowSec;
                        var endSec = _firstSeenSec + {{endOffsetSec.ToString(System.Globalization.CultureInfo.InvariantCulture)}}f;
                        if (world.NowSec >= endSec)
                            return;
                        sink.SubmitHazard(HazardSpec.Circle(
                            Vector2.Zero,
                            radiusYalms: 8f,
                            startSec: _firstSeenSec,
                            endSec: endSec,
                            id: 7201u));
                    }
                }
            }
            """);
    }

    private void WritePointBlankThenSecondWaveDuty(uint territoryId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_pb_unsafe");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_pb_unsafe", "scripts/w2_pb_unsafe");
        File.WriteAllText(Path.Combine(scriptDir, "PointBlankUnsafeScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2MobilityScripts;

            public sealed class PointBlankUnsafeScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_pb_unsafe";
                public uint TerritoryId => {{territoryId}}u;

                public PointBlankUnsafeScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new SecondWaveEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class SecondWaveEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    private float _firstSeenSec = float.NaN;
                    public override void Reset() => _firstSeenSec = float.NaN;
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        if (float.IsNaN(_firstSeenSec))
                            _firstSeenSec = world.NowSec;
                        var wave1End = _firstSeenSec + 1.2f;
                        if (world.NowSec < wave1End)
                        {
                            sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 8f, _firstSeenSec, wave1End, id: 7301u));
                        }
                        else
                        {
                            // 到点瞬间刷出覆盖 Boss 的长时致命 AoE（超出延迟返场窗口），阻断不安全突进。
                            sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 9f, world.NowSec, world.NowSec + 5.0f, id: 7302u));
                        }
                    }
                }
            }
            """);
    }

    private void WriteManifest(uint territoryId, string dutyKey, string scriptDirRel)
    {
        Directory.CreateDirectory(_rootDir);
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = dutyKey,
                    TerritoryId = territoryId,
                    HasCustomScript = true,
                    ScriptDirectory = scriptDirRel
                }
            ]
        };
        var manifestDir = Path.Combine(_rootDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
    }
}

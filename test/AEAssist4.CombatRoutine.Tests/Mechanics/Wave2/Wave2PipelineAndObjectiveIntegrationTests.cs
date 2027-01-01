using System.Numerics;
using System.Text.Json;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.Wave2;

/// <summary>
/// Wave 2 端到端宿主架构集成测试：
/// 验证真实 <see cref="ServiceRegistrar"/> DI 组合根无循环依赖、
/// <see cref="EncounterPerceptionPipeline"/> → <see cref="TargetSelectorService"/> → <see cref="CombatObjectiveBuilder"/> 同帧零滞后转火闭环、
/// <see cref="HardConstraintBuffer"/> + <see cref="CombatValueField"/> + 精确 <c>DirectionalParries</c> + 真北权重、
/// <see cref="KnockbackArbitrator"/> 统一 Plan A/B 仲裁与非零 <c>FutureHazards</c> 多波前瞻。
/// </summary>
public sealed class Wave2PipelineAndObjectiveIntegrationTests : IDisposable
{
    private const ulong PlayerId = 1001UL;
    private const ulong BossId = 2001UL;
    private const ulong AddId = 2002UL;
    private const uint AddDataId = 88202u;

    private readonly string _rootDir = Path.Combine(Path.GetTempPath(), "ae4-wave2-arch-" + Guid.NewGuid().ToString("N"));
    private readonly List<ServiceProvider> _providers = [];
    private readonly List<MockDalamudHost> _hosts = [];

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

    private sealed class StaticActionStub(Func<uint, bool> isReady, Func<uint, uint>? charges = null) : IMemApiAction
    {
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => isReady(spellId);
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => isReady(spellId);
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => isReady(spellId) ? 0f : 60_000f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(120);
        public uint CurrentCharges(uint spellId) => charges?.Invoke(spellId) ?? (isReady(spellId) ? 1u : 0u);
        public int MaxCharges(uint spellId) => 2;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 0f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId) => new(true, true, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => new(true, ActionUseFailureKind.None, null);
    }

    [Fact]
    public void RealDiContainer_ResolvesFourComponentsAndWiresPreTargetAndPrioritySourceWithoutCycles()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100 });
        var provider = BuildProvider(world, out _);

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var targetSelector = provider.GetRequiredService<ICombatFrameTargetSelector>();
        var preConsumers = provider.GetServices<IPreTargetFrameConsumer>().ToArray();
        var frameConsumers = provider.GetServices<ICombatFrameConsumer>().ToArray();
        var prioritySource = provider.GetRequiredService<IMechanicPriorityTargetSource>();
        var perception = provider.GetRequiredService<EncounterPerceptionPipeline>();
        var objectiveBuilder = provider.GetRequiredService<CombatObjectiveBuilder>();
        var plannerRuntime = provider.GetRequiredService<TacticalPlannerRuntime>();
        var actuationBridge = provider.GetRequiredService<TacticalActuationBridge>();
        var coordinator = provider.GetRequiredService<MechanicsCoordinator>();

        Assert.NotNull(routine);
        Assert.IsType<TargetSelectorService>(targetSelector);
        Assert.Same(perception, prioritySource);
        Assert.Contains(preConsumers, c => ReferenceEquals(c, perception));
        Assert.Contains(frameConsumers, c => ReferenceEquals(c, coordinator));
        Assert.Same(perception, coordinator.Perception);
        Assert.Same(objectiveBuilder, coordinator.ObjectiveBuilder);
        Assert.Same(plannerRuntime, coordinator.PlannerRuntime);
        Assert.Same(actuationBridge, coordinator.ActuationBridge);
    }

    [Fact]
    public void SameFrameClosedLoop_PriorityAddSpawns_TargetSwitchesAndObjectiveTargetsAddInSingleFrame()
    {
        const uint territoryId = 9981u;
        WritePriorityAddDuty(territoryId, AddDataId);

        var world = new SimulatedCombatWorld();
        world.SetHeader(territoryId, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, 3.0f),
            FacingRadians = 0f,
            IsDead = false,
        });
        world.Declare(SimulatedActionSpec.Gcd(SamuraiActions.Jinpu.CanonicalId, rangeYalms: 10f) with { ComboDurationMs = 30_000 });
        world.SetEncounter(new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100) { TerritoryId = territoryId });
        var bossEnt = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var addEnt = new EntitySnapshot(
            AddId, AddDataId, CombatEntityCategory.Hostile, new Vector3(12f, 0f, 0f), 1.5f, MathF.PI,
            false, false, null, null, true, true, false, true, 200_000u, 200_000u, 0u, 0u, null);
        world.SetEntities([new SimEntity(bossEnt, "Boss"), new SimEntity(addEnt, "PriorityAdd")]);
        world.SetEnemyList([BossId, AddId]);
        world.SetCurrentTarget(BossId);
        Assert.True(world.TryUseAction(SamuraiActions.Jinpu.CanonicalId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId)).Succeeded);
        world.Advance(2_500);

        var provider = BuildProvider(world, out var config);
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.KeepCurrentTarget = false;

        var host = provider.GetRequiredService<EncounterHost>();
        Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));

        var service = provider.GetRequiredService<CombatRoutineService>();
        var coordinator = provider.GetRequiredService<MechanicsCoordinator>();
        var perception = provider.GetRequiredService<EncounterPerceptionPipeline>();
        var ui = new RotationUiService();
        var dispatcher = new BindingDispatcher(service, ui);
        var hotkeys = new CombatRoutineHotkeys(
            ui,
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        // 仅运行单帧 ProcessFrame：必须同帧完成 机制感知 -> 选敌切至小怪 -> 目标构造器锁定小怪近战攻击环。
        world.Advance(100);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);

        // 1. 感知层已在选敌前暴露优先小怪。
        Assert.Equal(1, perception.PriorityTargetCount);
        Assert.Equal(AddId, perception.GetPriorityTarget(0).EntityId);

        // 2. 自动选敌在同帧（0 帧滞后）已将目标从 Boss 切至优先小怪。
        Assert.Equal(AddId, world.CurrentTargetObjectId);
        Assert.Equal(AddId, service.Snapshot.LastFrame.CurrentTarget.ObjectId);

        // 3. CombatObjectiveBuilder 同帧构造针对该小怪 (12, 0) 的近战攻击环与背面身位价值场。
        var cv = coordinator.LastCombatValueField;
        Assert.True(cv.IsActive);
        Assert.Equal(CombatRangeProfile.Melee, cv.RangeProfile);
        Assert.Equal(12f, cv.TargetPositionXZ.X, precision: 2);
        Assert.Equal(0f, cv.TargetPositionXZ.Y, precision: 2);
        Assert.Equal(PositionalSide.Rear, cv.DesiredPositional);
        Assert.Equal(GoalKind.PositionalSector, coordinator.LastEffectiveGoal.Kind);
        Assert.Equal(12f, coordinator.LastEffectiveGoal.TargetPosition.X, precision: 2);
    }

    [Fact]
    public void FutureHazardsAndLayeredObjectives_FlowNonZeroIntoSolverAndSteerAwayFromNextWave()
    {
        const uint territoryId = 9982u;
        WriteMultiWaveFutureHazardDuty(territoryId);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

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

        // 玩家在 (0, 0)，Boss 在 (0, 0)：
        // - Wave 0（当前生效）：覆盖南半场 Z > -1 的大矩形（玩家需躲向北半场 Z < -1）；
        // - FutureHazard Wave 1（SubmitFutureHazard 注入）：2.0s 后覆盖北西象限 X < 0, Z < 0；
        // - 另有一条远期主威胁（StartSec = now + 2.5s）：验证两路合并去重均被送入求解器。
        var frame = MakeSamuraiFrame(10_000L, territoryId, playerPos: new Vector3(0f, 0f, 0.5f));
        coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        // 断言 FutureHazards 不再为写死的 0，且求解器利用 2-step Cost-to-Go 选出东北安全区（X >= 0, Z < -1）。
        Assert.True(coord.LastFutureHazardCount >= 2, $"Expected >=2 future hazards forwarded, got {coord.LastFutureHazardCount}");
        Assert.True(coord.LastCombatValueField.IsActive);
        Assert.True(coord.LastTakeoverActive);

        var targetXZ = new Vector2(coord.LatestMicroRequest.TargetPoint3D.X, coord.LatestMicroRequest.TargetPoint3D.Z);
        Assert.True(targetXZ.Y < -1.0f, $"Expected escape to North safe half (Z < -1), got {targetXZ}");
        Assert.True(targetXZ.X >= -0.25f, $"Expected 2-step Cost-to-Go to favor North-East (X >= 0) avoiding NW future wave, got {targetXZ}");

        // 同步验证 EncounterMechanicSink.SubmitFutureHazard + TacticalPlannerRuntime.CollectFutureHazards 零分配合并去重。
        var directSink = new EncounterMechanicSink();
        directSink.BeginFrame(10.0f);
        var fh1 = HazardSpec.Circle(new Vector2(-4f, -4f), 5.5f, 12.2f, 14.2f, id: 2001u);
        var fh2 = HazardSpec.Circle(new Vector2(6f, 6f), 4.0f, 13.0f, 15.0f, id: 2003u);
        directSink.SubmitFutureHazard(in fh1);
        directSink.SubmitFutureHazard(in fh2);
        Assert.Equal(2, directSink.FutureHazardCount);

        Span<HazardPrimitive> primaryWithDupAndDeferred =
        [
            fh1.ToPrimitive(), // 与 sink.FutureHazards 重复，须去重
            HazardSpec.Circle(new Vector2(0f, 0f), 3.0f, 10.0f, 12.0f, id: 1001u).ToPrimitive(), // 当前已生效波次，不入 future
            HazardSpec.Circle(new Vector2(-9f, -6f), 4.5f, 13.5f, 15.5f, id: 2002u).ToPrimitive(), // 远期未生效波次，须合入
        ];
        var mergedFuture = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
        var collectedCount = TacticalPlannerRuntime.CollectFutureHazards(directSink.FutureHazards, primaryWithDupAndDeferred, 10.0f, mergedFuture);
        Assert.Equal(3, collectedCount);
    }

    [Fact]
    public void ExactDirectionalParryArcAndTrueNorthWeight_PopulateHardConstraintsAndCombatValueField()
    {
        const uint territoryId = 9983u;
        WriteEastSideDirectionalParryDuty(territoryId);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var positionalChannel = new MeleePositionalSnapshotChannel();
        var trueNorthCharges = 2u;
        var actionsStub = new StaticActionStub(
            id => id == JobActionPositional.TrueNorthActionId && trueNorthCharges > 0u,
            id => id == JobActionPositional.TrueNorthActionId ? trueNorthCharges : 0u);

        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
        var hintsChannel = new MechanicsWorldHintsChannel();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            actions: actionsStub,
            positionalChannel: positionalChannel);

        // 1. 精确东侧定向格挡（DirectionRad = +PI/2, ArcHalfAngleRad = PI/4，而非默认正面 0）：
        //    玩家站在东侧 (+4, 0) 命中东侧格挡弧 -> HardConstraintBuffer 与 CombatValueField 均携带精确东侧弧，且不污染凝视禁向。
        var eastFrame = MakeSamuraiFrame(10_000L, territoryId, playerPos: new Vector3(4f, 0f, 0f));
        coord.OnCombatFrame(in eastFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastCombatValueField.HasDirectionalParry);
        Assert.InRange(coord.LastCombatValueField.DirectionalParryCenterAngleRad, (MathF.PI * 0.5f) - 0.05f, (MathF.PI * 0.5f) + 0.05f);
        Assert.InRange(coord.LastCombatValueField.DirectionalParryHalfAngleRad, (MathF.PI * 0.25f) - 0.05f, (MathF.PI * 0.25f) + 0.05f);
        Assert.False(coord.LastHardConstraints.IsEmpty);
        Assert.True(hintsChannel.LatestOutput.SuppressTargetFacingActions);
        Assert.False(hintsChannel.LatestOutput.WorldHints.ForbiddenDirectionsActive);

        // 玩家站在正北/正南 (0, +4) 位于 Boss 正面但不在东侧格挡弧内 -> 不误触发 SuppressTargetFacingActions！
        var frontFrame = MakeSamuraiFrame(10_100L, territoryId, playerPos: new Vector3(0f, 0f, 4f));
        coord.OnCombatFrame(in frontFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.False(hintsChannel.LatestOutput.SuppressTargetFacingActions);

        // 2. 验证 MeleePositionalSnapshotChannel 复用与真北可用度耦合：
        //    发布来自上游的 Flank 身位快照（即便帧连击为空也直接复用通道快照），并对比 2 层真北 vs 0 层真北的有效身位权重。
        var noParryConfig = new Configuration();
        noParryConfig.Mechanics.Enabled = true;
        noParryConfig.Mechanics.ControlMovement = true;
        noParryConfig.Mechanics.AsyncSolverEnabled = false;
        using var plainHost = new EncounterHost(noParryConfig, computeClock: clock);
        using var plainDisp = new MechanicsSolveDispatcher(noParryConfig, clock);
        using var plainCoord = new MechanicsCoordinator(
            noParryConfig,
            plainHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            plainDisp,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            actions: actionsStub,
            positionalChannel: positionalChannel);

        var channelFrame = MakeSamuraiFrame(12_000L, 100u, playerPos: new Vector3(0f, 0f, 4f), comboLastActionId: 0u);
        var flankSnap = new MeleePositionalSnapshot(
            MeleePositionalAdvisor.Flank,
            BossId,
            ResolvedGcdActionId: 0u,
            HasTrueNorth: false,
            IsValid: true,
            SampledAtMs: 12_000L);
        positionalChannel.Publish(in flankSnap);

        trueNorthCharges = 2u;
        plainCoord.OnCombatFrame(in channelFrame, isCombatPaused: false, isCombatStopped: false);
        var withTwoChargesCv = plainCoord.LastCombatValueField;
        Assert.Equal(PositionalSide.Flank, withTwoChargesCv.DesiredPositional);
        // 持有未消耗的 2 层真北充能绝不压低走身位权重，避免浪费充能。
        Assert.False(withTwoChargesCv.TrueNorthSuppressed);
        Assert.True(withTwoChargesCv.ComputeEffectivePositionalWeight() > 0f);

        trueNorthCharges = 0u;
        var channelFrame2 = MakeSamuraiFrame(12_100L, 100u, playerPos: new Vector3(0f, 0f, 4f), comboLastActionId: 0u);
        var flankSnap2 = flankSnap with { SampledAtMs = 12_100L };
        positionalChannel.Publish(in flankSnap2);
        plainCoord.OnCombatFrame(in channelFrame2, isCombatPaused: false, isCombatStopped: false);
        var withoutChargesCv = plainCoord.LastCombatValueField;
        Assert.Equal(0f, withoutChargesCv.TrueNorthAvailableWeight);
        Assert.Equal(PositionalSide.Flank, withoutChargesCv.DesiredPositional);
        Assert.NotEqual(PositionalExecutionState.AcceptMiss, plainCoord.LastPositionalExecutionState);
        Assert.Equal(withoutChargesCv.ComputeEffectivePositionalWeight(), withTwoChargesCv.ComputeEffectivePositionalWeight(), precision: 4);

        var dueFrame = MakeSamuraiFrame(12_150L, 100u, playerPos: new Vector3(0f, 0f, 4f), comboLastActionId: 0u) with
        {
            ExecutionWindow = channelFrame2.ExecutionWindow with { GcdRemainingMs = 0 }
        };
        var dueSnap = flankSnap with { SampledAtMs = 12_150L };
        positionalChannel.Publish(in dueSnap);
        plainCoord.OnCombatFrame(in dueFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(PositionalExecutionState.AcceptMiss, plainCoord.LastPositionalExecutionState);
        Assert.Equal(PositionalSide.Any, plainCoord.LastCombatValueField.DesiredPositional);
        Assert.Equal(0f, plainCoord.LastCombatValueField.ComputeEffectivePositionalWeight());

        // 仅当真北 Buff 已激活（HasTrueNorth = true）时才显式抑制身位走位权重归零。
        var channelFrame3 = MakeSamuraiFrame(12_200L, 100u, playerPos: new Vector3(0f, 0f, 4f), comboLastActionId: 0u);
        var activeTnSnap = flankSnap with { SampledAtMs = 12_200L, HasTrueNorth = true };
        positionalChannel.Publish(in activeTnSnap);
        plainCoord.OnCombatFrame(in channelFrame3, isCombatPaused: false, isCombatStopped: false);
        var withActiveTnBuffCv = plainCoord.LastCombatValueField;
        Assert.True(withActiveTnBuffCv.TrueNorthSuppressed);
        Assert.Equal(1.0f, withActiveTnBuffCv.TrueNorthAvailableWeight);
        Assert.Equal(0f, withActiveTnBuffCv.ComputeEffectivePositionalWeight());
    }

    [Fact]
    public void KnockbackArbitrator_IntegratedIntoObjectiveBuilder_ChoosesPlanARideAndFallbackProperly()
    {
        const uint territoryId = 9984u;
        const uint dirKbCastId = 59001u;
        WriteDirectionalRideKnockbackDuty(territoryId, dirKbCastId);

        var config = new Configuration();
        config.CombatRoutine.AutoAntiKnockback = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var actionsStub = new StaticActionStub(id => id == FrameworkActionDecision.ArmsLengthId);
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
        var hintsChannel = new MechanicsWorldHintsChannel();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            hintsChannel,
            new MechanicsUnplannedHitTracker(),
            actions: actionsStub);

        // 1. 玩家在东侧 (12, 0)，Boss 在原点 (0, 0)，定向击退向西 (-X) 推送 10y -> 恰好把玩家直接顺推到 (2, 0) Boss 脚下！
        //    KnockbackArbitrator 评估 Plan B（顺推直达近战环 + 省下 120s 防击退 CD）优于 Plan A（交防击退后再跑 7y 贴近）。
        var rideFrame = MakeKnockbackFrame(10_000L, territoryId, dirKbCastId, castRemMs: 3_000L, playerPos: new Vector3(12f, 0f, 0f), emitCastStarted: true);
        coord.OnCombatFrame(in rideFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(KnockbackArbitrationMode.PlanB_RideKnockback, coord.LastKnockbackPlan.Mode);
        Assert.True(coord.LastKnockbackPlan.PlanBLandsInTargetOrNextSafeZone);
        Assert.Equal(AntiKnockbackPlanMode.PlanBIntentionalPosition, coord.LastAntiKnockbackPlan);
        Assert.Null(hintsChannel.LatestOutput.KnockbackAtMs);

        // 2. 玩家已贴近 Boss (-2, 0)，若吃向西 10y 击退将被推至 (-12, 0) 离开近战攻击环 -> Plan A 胜出并抑制击退逆像。
        var stayFrame = MakeKnockbackFrame(10_100L, territoryId, dirKbCastId, castRemMs: 2_900L, playerPos: new Vector3(-2f, 0f, 0f), emitCastStarted: false);
        coord.OnCombatFrame(in stayFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, coord.LastKnockbackPlan.Mode);
        Assert.True(coord.LastKnockbackPlan.SuppressKnockbackPreImage);
        Assert.Equal(AntiKnockbackPlanMode.PlanAUseAntiKnockback, coord.LastAntiKnockbackPlan);
        Assert.NotNull(hintsChannel.LatestOutput.KnockbackAtMs);

        // 距离击退 1.4 秒时已计划防击退，仍无免疫。步行保持 Plan A，位移不能把人送出西界。
        var start = new Vector3(-2f, 0f, 0f);
        var unsafeDestination = new Vector3(-12f, 0f, 0f);
        var pending = MakeKnockbackFrame(11_600L, territoryId, dirKbCastId, 1_400L, start, emitCastStarted: false);
        coord.OnCombatFrame(in pending, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, coord.LastKnockbackPlan.Mode);
        Assert.True(coord.LastKnockbackPlan.SuppressKnockbackPreImage);
        Assert.True(hintsChannel.IsMechanicsSolverActive);
        Assert.True(hintsChannel.IsPositionSafe(in pending, start));
        Assert.False(hintsChannel.IsPositionSafe(in pending, unsafeDestination));
        Assert.False(hintsChannel.IsDashSafe(in pending, start, unsafeDestination));

        // 下一帧确认免疫足够覆盖，落点恢复可用，不能复用上一帧的预像。
        var covered = MakeKnockbackFrame(11_650L, territoryId, dirKbCastId, 1_350L, start, emitCastStarted: false) with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, KnockbackPreImage.ArmsLengthStatusId, PlayerId, 4_000L, null) }
        };
        coord.OnCombatFrame(in covered, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(KnockbackArbitrationMode.AlreadyImmuneStay, coord.LastKnockbackPlan.Mode);
        Assert.True(hintsChannel.IsPositionSafe(in covered, unsafeDestination));
        Assert.True(hintsChannel.IsDashSafe(in covered, start, unsafeDestination));
    }

    public void Dispose()
    {
        for (var i = 0; i < _providers.Count; i++)
            _providers[i].Dispose();
        for (var i = 0; i < _hosts.Count; i++)
            _hosts[i].Dispose();
        if (Directory.Exists(_rootDir))
            Directory.Delete(_rootDir, recursive: true);
    }

    private ServiceProvider BuildProvider(SimulatedCombatWorld world, out Configuration config)
    {
        Directory.CreateDirectory(_rootDir);
        var host = new MockDalamudHost(world);
        _hosts.Add(host);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.Mechanics.CustomDutiesDirectory = _rootDir;
        services.AddSingleton(config);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    private static CombatFrame MakeSamuraiFrame(
        long nowMs,
        uint territoryId,
        Vector3 playerPos,
        uint comboLastActionId = 7478u) // SamuraiActions.Jinpu
    {
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var combo = comboLastActionId > 0u ? new ComboSnapshot(comboLastActionId, 15_000L) : (ComboSnapshot?)null;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(
                PlayerId, JobId.Samurai, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MeleeDps,
                Combo = combo
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss }
        };
    }

    private static CombatFrame MakeKnockbackFrame(
        long nowMs,
        uint territoryId,
        uint castId,
        long castRemMs,
        Vector3 playerPos,
        bool emitCastStarted)
    {
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, true, castId, castRemMs, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            CastTotalMs = 3_000L
        };
        var events = emitCastStarted
            ? new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.CastStarted, BossId, castId, nowMs, 1, 1) })
            : default;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(
                PlayerId, JobId.Samurai, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MeleeDps
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            Events = events
        };
    }

    private void WritePriorityAddDuty(uint territoryId, uint addDataId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_priority_add");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_priority_add", "scripts/w2_priority_add");
        File.WriteAllText(Path.Combine(scriptDir, "PriorityAddScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2Scripts;

            public sealed class PriorityAddScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_priority_add";
                public uint TerritoryId => {{territoryId}}u;

                public PriorityAddScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents()
                    => ActivatePersistentComponent(new AddsPriorityComponent(this, new[] { {{addDataId}}u }, priority: 50, reasonCode: "wave2_add"));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
            }
            """);
    }

    private void WriteMultiWaveFutureHazardDuty(uint territoryId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_future_hazards");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_future_hazards", "scripts/w2_future_hazards");
        File.WriteAllText(Path.Combine(scriptDir, "MultiWaveFutureScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2Scripts;

            public sealed class MultiWaveFutureScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_future_hazards";
                public uint TerritoryId => {{territoryId}}u;

                public MultiWaveFutureScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new FutureEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class FutureEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        var now = world.NowSec;
                        // Wave 0：覆盖南半场（Z in [-1, +15]），逼迫玩家逃向北半场 Z < -1。
                        sink.SubmitHazard(HazardSpec.Rect(
                            new Vector2(0f, -1f),
                            facingRad: 0f,
                            halfWidthYalms: 16f,
                            lengthYalms: 18f,
                            startSec: now,
                            endSec: now + 2.0f,
                            id: 1001u));

                        // Wave 1（远期未生效波次 StartSec = now + 2.2f）：2.2s 后覆盖北西象限，经 CollectFutureHazards 注入求解器 2-step 前瞻。
                        sink.SubmitHazard(HazardSpec.Circle(
                            new Vector2(-4f, -4f),
                            radiusYalms: 5.5f,
                            startSec: now + 2.2f,
                            endSec: now + 4.2f,
                            id: 2001u));

                        // Wave 2（延迟主威胁 StartSec > now + 0.15s）：远期覆盖西侧边缘，验证多波合并提取。
                        sink.SubmitHazard(HazardSpec.Circle(
                            new Vector2(-9f, -6f),
                            radiusYalms: 4.5f,
                            startSec: now + 3.0f,
                            endSec: now + 5.0f,
                            id: 2002u));
                    }
                }
            }
            """);
    }

    private void WriteEastSideDirectionalParryDuty(uint territoryId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_east_parry");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_east_parry", "scripts/w2_east_parry");
        File.WriteAllText(Path.Combine(scriptDir, "EastParryScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2Scripts;

            public sealed class EastParryScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_east_parry";
                public uint TerritoryId => {{territoryId}}u;

                public EastParryScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new EastParryEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class EastParryEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        var now = world.NowSec;
                        // 精确东侧（+PI/2）±45°（PI/4）定向格挡弧。
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.DirectionalParry,
                            SourceEntityId = {{BossId}}UL,
                            ActionOrStatusId = 681u,
                            TriggerAtSec = now + 4.0f,
                            DirectionRad = MathF.PI * 0.5f,
                            ArcHalfAngleRad = MathF.PI * 0.25f,
                            Severity = 3,
                            HintCode = "east_parry"
                        });
                    }
                }
            }
            """);
    }

    private void WriteDirectionalRideKnockbackDuty(uint territoryId, uint castId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", "w2_ride_kb");
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, "w2_ride_kb", "scripts/w2_ride_kb");
        File.WriteAllText(Path.Combine(scriptDir, "RideKbScript.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2Scripts;

            public sealed class RideKbScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "w2_ride_kb";
                public uint TerritoryId => {{territoryId}}u;

                public RideKbScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 20f, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents()
                    => ActivatePersistentComponent(new KnockbackComponent(
                        this,
                        {{castId}}u,
                        distanceYalms: 10f,
                        isRadial: false,
                        ignoreImmunity: false,
                        fixedDirectionRad: -MathF.PI * 0.5f));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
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

using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.Wave2;

/// <summary>
/// Wave 2 跨路端到端接缝回归测试：
/// 覆盖 DutyFlow 首领平面场地无威胁超距主动贴近闭环（及关闭时零入侵、读条/静止/凝视保护），
/// 以及真实 <see cref="ExaflareComponent"/> / <see cref="ConcentricAoeComponent"/> 经
/// <see cref="IMechanicSink.SubmitFutureHazard"/> → <see cref="EncounterMechanicSink"/> →
/// <see cref="TacticalPlannerRuntime"/> → <see cref="HybridAvoidanceSolver"/> 真端到端多波前瞻贯通。
/// </summary>
public sealed class Wave2CrossLaneSeamRegressionTests : IDisposable
{
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;

    private static readonly CombatPositioningDutyContext BoundedBossDutyContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: false,
        IsBossArena: true,
        IsInsideBossArena: true,
        AnchorPosition: Vector3.Zero,
        LeashRadiusYalms: 20f);

    private readonly string _rootDir = Path.Combine(Path.GetTempPath(), "ae4-wave2-seam-" + Guid.NewGuid().ToString("N"));
    private readonly string _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-wave2-seam-cache-" + Guid.NewGuid().ToString("N"));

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

    private sealed class StubMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest { get; set; } = MacroMovementRequest.None;
    }

    private sealed class StubDutyContextSource : ICombatPositioningDutyContextSource
    {
        public CombatPositioningDutyContext CurrentDutyContext { get; set; } = CombatPositioningDutyContext.None;
    }

    private sealed class DirectComponentHostModule : EncounterModule
    {
        public DirectComponentHostModule(ArenaBoundsSpec arena)
            : base(arena)
        {
        }

        public void Attach(EncounterComponent component) => ActivatePersistentComponent(component);

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void DutyFlowEnabled_BoundedBossArena_ZeroAoeZeroMobility_MeleeAt12y_YieldsCombatPositioningAndWalksIntoAttackRing()
    {
        const uint territoryId = 9991u;
        WriteBoundedEmptyBossDuty(territoryId, "w2_seam_boss_empty");

        var world = new SimulatedCombatWorld();
        var startPos = new Vector3(0f, 0f, 12f);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = startPos,
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(navigation);
        var combatNavCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var duty = new MockMemApiDuty(world);
        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
        using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            solveDispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            movementArbiter: arbiter);

        var positioning = new CombatPositioningController();
        var macroSource = new StubMacroSource();
        var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = BoundedBossDutyContext };

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            macroSource,
            duty,
            macroCtrl,
            host.ObjectTable,
            world.Clock,
            combatPositioning: positioning,
            dutyContextSource: dutyCtxSource,
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        var sawMicroWalkDrive = false;
        var enteredAttackRingAndSettled = false;
        var combatPositioningTakeovers = 0;

        for (var tick = 0; tick < 80; tick++)
        {
            var curPos = world.Player.PositionYalms;
            var frame = MakeBossFrame(
                sampledAtMs: 10_000L + (tick * 50L),
                territoryId: territoryId,
                jobId: JobId.Samurai,
                role: JobRole.MeleeDps,
                playerPos: curPos,
                bossHitboxRadius: 3.0f);

            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            positioning.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            service.OnFrameworkUpdate();

            if (tick == 0)
            {
                Assert.True(mechanics.IsBossEngaged);
                Assert.True(mechanics.LastArenaGateAllows);
                Assert.False(mechanics.LastArenaBounds.IsUnbounded);
                Assert.Equal(0, mechanics.LastHazardCount);
                Assert.True(mechanics.LastMobilityOptions.IsEmpty);
                Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
                Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
                Assert.True(mechanics.LastTakeoverActive);
                Assert.True(mechanics.LatestMicroRequest.IsActive);
                Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
                Assert.True(movement.IsOverrideActive);
            }

            Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
            if (service.CurrentOwner == MovementOwner.CombatPositioning)
                combatPositioningTakeovers++;
            if (service.CurrentOwner == MovementOwner.MicroSolver && movement.IsOverrideActive)
                sawMicroWalkDrive = true;

            world.Advance(50);

            var distAfter = Vector2.Distance(new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z), Vector2.Zero);
            var maxAttackR = mechanics.LastCombatValueField.EffectiveMaxAttackRangeYalms;
            if (sawMicroWalkDrive && distAfter <= maxAttackR + 0.02f && !mechanics.LastTakeoverActive)
            {
                // 已走满内收深度并释放移动接管：再推进一帧验证稳定保持静止，不持续抢占移动。
                var settledFrame = MakeBossFrame(
                    sampledAtMs: 10_050L + (tick * 50L),
                    territoryId: territoryId,
                    jobId: JobId.Samurai,
                    role: JobRole.MeleeDps,
                    playerPos: world.Player.PositionYalms,
                    bossHitboxRadius: 3.0f);
                mechanics.OnCombatFrame(in settledFrame, isCombatPaused: false, isCombatStopped: false);
                positioning.OnCombatFrame(in settledFrame, isCombatPaused: false, isCombatStopped: false);
                service.OnFrameworkUpdate();

                Assert.False(mechanics.LastTakeoverActive);
                Assert.False(mechanics.LatestMicroRequest.IsActive);
                enteredAttackRingAndSettled = true;
                break;
            }
        }

        Assert.Equal(0, combatPositioningTakeovers);
        Assert.True(sawMicroWalkDrive);
        Assert.True(enteredAttackRingAndSettled,
            $"Expected melee at 12y to walk into attack ring (<= {mechanics.LastCombatValueField.EffectiveMaxAttackRangeYalms:F2}y), ended at {world.Player.PositionYalms}");
        var finalDist = Vector2.Distance(new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z), Vector2.Zero);
        Assert.True(finalDist <= 6.37f, $"Expected final distance within melee attack ring <= 6.37y, got {finalDist:F3}y");
    }

    [Fact]
    public void DutyFlowDisabled_BoundedBossArena_ZeroAoeZeroMobility_MeleeAt12y_HonorsAutoApproachTargetInCombat()
    {
        const uint territoryId = 9992u;
        WriteBoundedEmptyBossDuty(territoryId, "w2_seam_boss_manual");

        // 1. AutoApproachTargetInCombat = true（默认）：即使 DutyFlow 关闭，近战 12y 仍自动走入攻击环并干净释放。
        {
            var world = new SimulatedCombatWorld();
            var startPos = new Vector3(0f, 0f, 12f);
            world.SetPlayer(world.Player with
            {
                Job = JobId.Samurai,
                Role = JobRole.MeleeDps,
                Level = 100,
                PositionYalms = startPos,
                FacingRadians = MathF.PI,
                IsDead = false
            });
            using var host = new MockDalamudHost(world);

            var config = new Configuration();
            config.DutyFlow.Enabled = false;
            config.DutyFlow.EnableNonBossCombatMovement = false;
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AutoApproachTargetInCombat = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.AutoSprintEnabled = false;
            config.Mechanics.CustomDutiesDirectory = _rootDir;

            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world);
            var macroCtrl = new MacroNavexController(navigation);
            var combatNavCtrl = new MacroNavexController(navigation);
            var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
            var patch = new RollingWalkablePatch();
            var sampler = new RollingPatchSampler(navigation, patch);
            var duty = new MockMemApiDuty(world);
            var clock = new ZeroClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Assert.True(encounterHost.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
            using var mechanics = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(new EmptyGeometryData()),
                solveDispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker(),
                movementArbiter: arbiter);

            var positioning = new CombatPositioningController();
            var macroSource = new StubMacroSource();
            var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = BoundedBossDutyContext with { IsDutyFlowEnabled = false } };

            using var service = new MovementService(
                config,
                arbiter,
                sampler,
                mechanics,
                macroSource,
                duty,
                macroCtrl,
                host.ObjectTable,
                world.Clock,
                combatPositioning: positioning,
                dutyContextSource: dutyCtxSource,
                mechanicsCoordinator: mechanics,
                navigation: navigation);

            var settled = false;
            for (var tick = 0; tick < 80; tick++)
            {
                var frame = MakeBossFrame(
                    sampledAtMs: 10_000L + (tick * 50L),
                    territoryId: territoryId,
                    jobId: JobId.Samurai,
                    role: JobRole.MeleeDps,
                    playerPos: world.Player.PositionYalms,
                    bossHitboxRadius: 3.0f);

                mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
                positioning.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
                service.OnFrameworkUpdate();
                world.Advance(50);

                var dist = Vector2.Distance(new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z), Vector2.Zero);
                if (dist <= mechanics.LastCombatValueField.EffectiveMaxAttackRangeYalms + 0.02f && !mechanics.LastTakeoverActive)
                {
                    var settledFrame = MakeBossFrame(
                        sampledAtMs: 10_050L + (tick * 50L),
                        territoryId: territoryId,
                        jobId: JobId.Samurai,
                        role: JobRole.MeleeDps,
                        playerPos: world.Player.PositionYalms,
                        bossHitboxRadius: 3.0f);
                    mechanics.OnCombatFrame(in settledFrame, isCombatPaused: false, isCombatStopped: false);
                    positioning.OnCombatFrame(in settledFrame, isCombatPaused: false, isCombatStopped: false);
                    service.OnFrameworkUpdate();

                    Assert.False(mechanics.LastTakeoverActive);
                    Assert.False(mechanics.LatestMicroRequest.IsActive);
                    settled = true;
                    break;
                }
            }

            Assert.True(settled, $"Expected melee at 12y to walk into attack ring with DutyFlow disabled, ended at {world.Player.PositionYalms}");
        }

        // 2. AutoApproachTargetInCombat = false：保持 100% 零入侵。
        {
            var world = new SimulatedCombatWorld();
            var startPos = new Vector3(0f, 0f, 12f);
            world.SetPlayer(world.Player with
            {
                Job = JobId.Samurai,
                Role = JobRole.MeleeDps,
                Level = 100,
                PositionYalms = startPos,
                FacingRadians = MathF.PI,
                IsDead = false
            });
            using var host = new MockDalamudHost(world);

            var config = new Configuration();
            config.DutyFlow.Enabled = false;
            config.DutyFlow.EnableNonBossCombatMovement = true;
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AutoApproachTargetInCombat = false;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = _rootDir;

            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world);
            var macroCtrl = new MacroNavexController(navigation);
            var combatNavCtrl = new MacroNavexController(navigation);
            var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
            var patch = new RollingWalkablePatch();
            var sampler = new RollingPatchSampler(navigation, patch);
            var duty = new MockMemApiDuty(world);
            var clock = new ZeroClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Assert.True(encounterHost.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
            using var mechanics = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(new EmptyGeometryData()),
                solveDispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker(),
                movementArbiter: arbiter);

            var positioning = new CombatPositioningController();
            var macroSource = new StubMacroSource();
            var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = BoundedBossDutyContext with { IsDutyFlowEnabled = false } };

            using var service = new MovementService(
                config,
                arbiter,
                sampler,
                mechanics,
                macroSource,
                duty,
                macroCtrl,
                host.ObjectTable,
                world.Clock,
                combatPositioning: positioning,
                dutyContextSource: dutyCtxSource,
                mechanicsCoordinator: mechanics,
                navigation: navigation);

            for (var tick = 0; tick < 10; tick++)
            {
                var frame = MakeBossFrame(
                    sampledAtMs: 10_000L + (tick * 50L),
                    territoryId: territoryId,
                    jobId: JobId.Samurai,
                    role: JobRole.MeleeDps,
                    playerPos: world.Player.PositionYalms,
                    bossHitboxRadius: 3.0f);

                mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
                positioning.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
                service.OnFrameworkUpdate();
                world.Advance(50);

                Assert.True(mechanics.IsBossEngaged);
                Assert.False(mechanics.LastArenaBounds.IsUnbounded);
                Assert.Equal(0, mechanics.LastHazardCount);
                Assert.True(mechanics.LastMobilityOptions.IsEmpty);
                Assert.NotEqual(GoalKind.None, mechanics.LastEffectiveGoal.Kind);
                Assert.False(mechanics.LastTakeoverActive);
                Assert.False(mechanics.LatestMicroRequest.IsActive);
                Assert.Equal(MovementOwner.None, service.CurrentOwner);
                Assert.False(movement.IsOverrideActive);
            }

            Assert.Equal(startPos, world.Player.PositionYalms);
        }
    }

    [Fact]
    public void DutyFlowEnabled_BoundedBossArena_RespectsCastStillnessAndGazeGuards()
    {
        // 1. 读条保护：无论法系（30y 超距读条）还是近战读条（12y 居合读条），读条窗口外严禁打断读条。
        const uint castTerritoryId = 9993u;
        WriteBoundedEmptyBossDuty(castTerritoryId, "w2_seam_cast_guard");
        {
            var config = CreateDutyFlowMechanicsConfig();
            var clock = new ZeroClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Assert.True(encounterHost.PrewarmTerritoryForReplay(castTerritoryId, TimeSpan.FromSeconds(30)));
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var mechanics = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            var samCastingFrame = MakeBossFrame(
                10_000L, castTerritoryId, JobId.Samurai, JobRole.MeleeDps,
                playerPos: new Vector3(0f, 0f, 12f), bossHitboxRadius: 3.0f,
                isCasting: true, castRemainingMs: 1_500L);
            mechanics.OnCombatFrame(in samCastingFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.False(mechanics.LastTakeoverActive);
            Assert.False(mechanics.LatestMicroRequest.IsActive);

            // 读条结束进入瞬发态后立即恢复贴近。
            var samDoneFrame = MakeBossFrame(
                11_600L, castTerritoryId, JobId.Samurai, JobRole.MeleeDps,
                playerPos: new Vector3(0f, 0f, 12f), bossHitboxRadius: 3.0f,
                isCasting: false, castRemainingMs: null);
            mechanics.OnCombatFrame(in samDoneFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.True(mechanics.LastTakeoverActive);
            Assert.True(mechanics.LatestMicroRequest.IsActive);
        }

        // 2. 静止/加速度炸弹（StayStill）锁：即使 DutyFlow 开启且距 Boss 12y，静止窗内必须急停不走步。
        const uint stillnessTerritoryId = 9994u;
        WriteStillnessBossDuty(stillnessTerritoryId, "w2_seam_stillness_guard");
        {
            var config = CreateDutyFlowMechanicsConfig();
            var clock = new ZeroClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Assert.True(encounterHost.PrewarmTerritoryForReplay(stillnessTerritoryId, TimeSpan.FromSeconds(30)));
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var mechanics = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            var frame = MakeBossFrame(10_000L, stillnessTerritoryId, JobId.Samurai, JobRole.MeleeDps, new Vector3(0f, 0f, 12f), 3.0f);
            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            Assert.False(mechanics.LastTakeoverActive);
            Assert.False(mechanics.LatestMicroRequest.IsActive);
            Assert.True(mechanics.LatestMicroRequest.HoldPosition);
        }

        // 3. 凝视保护：凝视预锁窗内必须优先背对停步，严禁面向 Boss 步行贴近。
        const uint gazeTerritoryId = 9995u;
        WriteGazeBossDuty(gazeTerritoryId, "w2_seam_gaze_guard");
        {
            var config = CreateDutyFlowMechanicsConfig();
            var clock = new ZeroClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Assert.True(encounterHost.PrewarmTerritoryForReplay(gazeTerritoryId, TimeSpan.FromSeconds(30)));
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var mechanics = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(new EmptyGeometryData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            var frame = MakeBossFrame(10_000L, gazeTerritoryId, JobId.Samurai, JobRole.MeleeDps, new Vector3(0f, 0f, 12f), 3.0f);
            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            Assert.True(mechanics.LatestMicroRequest.LockedFacingRad.HasValue);
            Assert.True(mechanics.LatestMicroRequest.PreferFacingOverMove);
        }
    }

    [Fact]
    public void RealExaflareAndConcentricComponents_EmitFutureHazardsIntoEncounterMechanicSink_FlowThroughPlannerRuntimeAndSolver()
    {
        const float nowSec = 10.0f;
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var solverCfg = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f };
        var world = new EncounterWorldView { NowSec = nowSec };

        // 1. 真实 ConcentricAoeComponent -> 真实 EncounterMechanicSink -> TacticalPlannerRuntime.CollectFutureHazards -> HybridAvoidanceSolver。
        //    Wave 0 = 中环月环 [6..14]（玩家在 (0, 10.6)：向外逃到 14.3 仅需 3.7y，向内逃到 5.6 需 5.0y）；
        //    Wave 1（仅由 SubmitFutureHazard 发射！）= 外环月环 [8..22]；Wave 2 = 外环月环 [10..22]。
        //    验证真实多波前瞻驱动求解器放弃更近但踩中 Wave 1 的外侧，选择内圈 (R < 6) 完成多波最优解。
        var concentricModule = new DirectComponentHostModule(ArenaBoundsSpec.Rect(Vector2.Zero, 18f, 18f));
        var concentric = new ConcentricAoeComponent(
            concentricModule,
            actionIds: [50001u, 50002u, 50003u],
            innerRadii: [6.0f, 8.0f, 10.0f],
            outerRadii: [14.0f, 22.0f, 22.0f],
            intervalSec: 2.0f,
            reverseOrder: false);
        concentricModule.Attach(concentric);

        var bossActor = new EncounterActor
        {
            EntityId = BossId,
            DataId = 1001u,
            PositionYalms = Vector3.Zero,
            HitboxRadius = 2.0f,
            IsHostile = true,
            IsTargetable = true
        };
        concentric.OnCastStarted(in bossActor, new ActorCastInfo
        {
            ActionId = 50001u,
            LocationXZ = Vector2.Zero,
            HasLocation = true,
            StartSec = nowSec,
            EndSec = nowSec + 2.0f
        }, nowSec);

        var concentricSink = new EncounterMechanicSink();
        concentricSink.BeginFrame(nowSec);
        concentric.Emit(in world, concentricSink);

        Assert.Equal(1, concentricSink.Hazards.Length);
        Assert.Equal(2, concentricSink.FutureHazardCount);

        var collectedConcentricFuture = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
        var collectedConcentricCount = TacticalPlannerRuntime.CollectFutureHazards(
            concentricSink.FutureHazards,
            concentricSink.Hazards,
            nowSec,
            collectedConcentricFuture);
        Assert.Equal(2, collectedConcentricCount);

        var rangedPlayer = new SolverPlayerState
        {
            Position = new Vector2(0f, 10.6f),
            MoveSpeedYalmsPerSec = 6.0f
        };
        var rangedCv = CombatValueField.CreateRanged(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, maxRangeYalms: 24.0f);

        var wsWithoutFuture = new SolverWorkspace();
        var resWithoutFuture = solver.Solve(
            wsWithoutFuture, in domain, concentricSink.Hazards, HardConstraintBuffer.Empty, in rangedCv,
            in rangedPlayer, nowSec, in solverCfg, futureHazards: ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.True(resWithoutFuture.NeedsMove);
        Assert.True(resWithoutFuture.TargetPoint.Length() > 13.5f,
            $"Without future hazards, closer outward escape (>13.5y) should win, got {resWithoutFuture.TargetPoint} (r={resWithoutFuture.TargetPoint.Length():F2})");

        solver.ResetHysteresis();
        var wsWithFuture = new SolverWorkspace();
        var resWithFuture = solver.Solve(
            wsWithFuture, in domain, concentricSink.Hazards, HardConstraintBuffer.Empty, in rangedCv,
            in rangedPlayer, nowSec, in solverCfg, futureHazards: collectedConcentricFuture.AsSpan(0, collectedConcentricCount));
        Assert.True(resWithFuture.NeedsMove);
        Assert.True(wsWithFuture.ActiveFutureHazardCount >= 1);
        Assert.True(resWithFuture.TargetPoint.Length() < 6.0f,
            $"With ConcentricAoeComponent future hazards, solver must steer inward (<6y) to avoid Wave 1 [13..22], got {resWithFuture.TargetPoint} (r={resWithFuture.TargetPoint.Length():F2})");

        // 2. 真实 ExaflareComponent -> 真实 EncounterMechanicSink -> TacticalPlannerRuntime.CollectFutureHazards -> HybridAvoidanceSolver。
        //    地火从 (0, 0) 向东 (+X) 步进 5y，R=5y，间隔 1.8s，共 4 跳；玩家位于 (2.0, 0.0)：
        //    直觉最短脱险向东 (5.5, 0) 会撞进 Wave 1 (5, 0)；多波前瞻必须令求解器向北/南/西侧脱险避开推进走廊。
        var exaModule = new DirectComponentHostModule(ArenaBoundsSpec.Rect(Vector2.Zero, 18f, 18f));
        var exaflare = new ExaflareComponent(
            exaModule,
            firstActionId: 51001u,
            restActionId: 51002u,
            radiusYalms: 5.0f,
            stepDistanceYalms: 5.0f,
            intervalSec: 1.8f,
            totalExplosions: 4);
        exaModule.Attach(exaflare);

        exaflare.OnCastStarted(in bossActor, new ActorCastInfo
        {
            ActionId = 51001u,
            LocationXZ = Vector2.Zero,
            HasLocation = true,
            RotationRad = MathF.PI * 0.5f, // +X（向东推进）
            StartSec = nowSec,
            EndSec = nowSec + 1.5f
        }, nowSec);

        var exaSink = new EncounterMechanicSink();
        exaSink.BeginFrame(nowSec);
        exaflare.Emit(in world, exaSink);

        Assert.True(exaSink.FutureHazardCount >= 2, $"Expected ExaflareComponent to emit >=2 future hazards, got {exaSink.FutureHazardCount}");

        var collectedExaFuture = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
        var collectedExaCount = TacticalPlannerRuntime.CollectFutureHazards(
            exaSink.FutureHazards,
            exaSink.Hazards,
            nowSec,
            collectedExaFuture);
        Assert.True(collectedExaCount >= 2);

        solver.ResetHysteresis();
        var exaPlayer = new SolverPlayerState
        {
            Position = new Vector2(2.0f, 0.0f),
            MoveSpeedYalmsPerSec = 6.0f
        };
        // 对照基线（仅 Wave 0、无 FutureHazards）：从 (2, 0) 最短脱险会径直向东跑进 (5.3+, 0) 撞上 Wave 1 圆心 (5, 0)。
        var wsExaWave0Only = new SolverWorkspace();
        var resExaWave0Only = solver.Solve(
            wsExaWave0Only, in domain, exaSink.Hazards[..1], HardConstraintBuffer.Empty, in rangedCv,
            in exaPlayer, nowSec, in solverCfg, futureHazards: ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.True(resExaWave0Only.NeedsMove);
        Assert.True(MathF.Abs(resExaWave0Only.TargetPoint.Y) < 0.5f,
            $"Without future hazards, shortest escape from (2,0) should head straight East along Z=0, got {resExaWave0Only.TargetPoint}");

        // 真贯通路径（ExaflareComponent -> EncounterMechanicSink.SubmitFutureHazard -> TacticalPlannerRuntime -> HybridAvoidanceSolver）：
        // 多波前瞻将选点侧向偏转出推进中轴线（|Z| >= 3.0y），显著拉开与 Wave 1 圆心 (5, 0) 的距离。
        solver.ResetHysteresis();
        var wsExa = new SolverWorkspace();
        var resExa = solver.Solve(
            wsExa, in domain, exaSink.Hazards, HardConstraintBuffer.Empty, in rangedCv,
            in exaPlayer, nowSec, in solverCfg, futureHazards: collectedExaFuture.AsSpan(0, collectedExaCount));
        Assert.True(resExa.NeedsMove);
        Assert.True(wsExa.ActiveFutureHazardCount >= 1);
        Assert.True(Vector2.Distance(resExa.TargetPoint, Vector2.Zero) >= 5.0f,
            $"Expected target outside Wave 0 exaflare circle, got {resExa.TargetPoint}");
        Assert.True(MathF.Abs(resExa.TargetPoint.Y) >= 3.0f,
            $"Expected multi-wave exaflare lookahead to deflect laterally off the East corridor (|Z|>=3y), got {resExa.TargetPoint}");
        Assert.True(
            Vector2.Distance(resExa.TargetPoint, new Vector2(5f, 0f)) > Vector2.Distance(resExaWave0Only.TargetPoint, new Vector2(5f, 0f)) + 2.5f,
            $"Expected multi-wave target {resExa.TargetPoint} to stay much farther from Wave 1 (5,0) than single-wave target {resExaWave0Only.TargetPoint}");
    }

    [Fact]
    public void RealConcentricComponent_FullMechanicsCoordinatorHostPipeline_PropagatesFutureHazardsAndSteersInward()
    {
        const uint territoryId = 9996u;
        const uint concentricCastId = 50001u;
        WriteRealConcentricComponentDuty(territoryId, "w2_seam_concentric_e2e", concentricCastId);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.Coop.ExtraSafetyClearanceYalms = 0f;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        // 远敏（吟游诗人）位于 (0, 10.6)，Boss 在 (0, 0) 读条 ConcentricAoeComponent 首环 [6..14]；
        // 组件通过 IMechanicSink.SubmitFutureHazard 提交 Wave 1 [13..22] 与 Wave 2 [0..6] 到真实 EncounterMechanicSink，
        // 贯通 TacticalPlannerRuntime -> HybridAvoidanceSolver 产出 LastFutureHazardCount >= 2 并向内圈 (R < 6) 避险。
        var bossCasting = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, true, concentricCastId, 2_000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            CastTotalMs = 2_000L
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, territoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                DutyState = DutyState.InProgress,
                InCombat = true,
                InBossBattle = true,
                IsDutyStarted = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot(
                PlayerId, JobId.Bard, 100, new Vector3(0f, 0f, 10.6f), MathF.PI,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            {
                Role = JobRole.RangedDps,
                HitboxRadiusYalms = 0.5f,
                CurrentTargetObjectId = BossId
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { bossCasting },
            Events = new CombatEventBatch(
                9_950L,
                10_000L,
                new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossId, concentricCastId, 10_000L, 1, 1)
                    {
                        EffectPositionYalms = Vector3.Zero
                    }
                })
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coordinator.Perception.Sink.FutureHazardCount >= 2,
            $"Expected real EncounterMechanicSink.FutureHazardCount >= 2, got {coordinator.Perception.Sink.FutureHazardCount}");
        Assert.True(coordinator.LastFutureHazardCount >= 2,
            $"Expected TacticalPlannerRuntime.LastFutureHazardCount >= 2, got {coordinator.LastFutureHazardCount}");
        Assert.True(coordinator.LastTakeoverActive);
        Assert.True(coordinator.LatestMicroRequest.IsActive);

        var targetXZ = new Vector2(coordinator.LatestMicroRequest.TargetPoint3D.X, coordinator.LatestMicroRequest.TargetPoint3D.Z);
        Assert.True(targetXZ.Length() < 6.0f,
            $"Expected end-to-end ConcentricAoeComponent future-hazard lookahead to choose inner ring (<6y), got {targetXZ} (r={targetXZ.Length():F2})");
    }

    [Fact]
    public void ConservativeTier2_ZeroHazard_DutyFlowDisabled_DoesNotHijackWalkOrSpamSprint()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = false;
        config.Mechanics.AutoSprintEnabled = true;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        // 武士超距 12y（Boss 在 0，Hitbox 3y），0 威胁、无 DutyFlow、保守策略（晓天 7492u 仅作为 IsSurvivalOnly 选项存在）。
        var baseFrame = MakeBossFrame(
            sampledAtMs: 5_000L,
            territoryId: 0u,
            jobId: JobId.Samurai,
            role: JobRole.MeleeDps,
            playerPos: new Vector3(15.0f, 0f, 0f),
            bossHitboxRadius: 3.0f);
        var frame = baseFrame with
        {
            ActionStates = new ActionStateSnapshot[]
            {
                new(
                    new ActionCatalogKey("sam.gyoten"),
                    Availability.Available,
                    7492u,
                    7492u,
                    IsUnlocked: true,
                    IsUsable: true,
                    CooldownDurationMs: 10_000,
                    CooldownRemainingMs: 0,
                    CurrentCharges: 1,
                    MaximumCharges: 1,
                    NextChargeRemainingMs: 0,
                    CastTimeMs: 0,
                    AnimationLockMs: 600,
                    RecastGroup: 0,
                    RangeYalms: 20f,
                    TargetCompatibility: ActionTargetCompatibility.Hostile,
                    IsOffCooldown: true,
                    IsResourceSufficient: true)
            },
            JobGauge = new JobGaugePayload
            {
                Kind = JobGaugeKind.Samurai,
                SchemaVersion = 1,
                Samurai = new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None)
            }
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(coordinator.LastTakeoverActive);
        Assert.False(coordinator.LatestMicroRequest.IsActive);
        Assert.Null(coordinator.LastSprintRequest);
    }

    [Fact]
    public void EncounterPerceptionPipeline_DropsUnavoidableFullArenaAutoCastCircle_PreservesDeclarativeAndDodgeable()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var fullAuto = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 40f, 1f, 3f, id: 1u);
        var smallAuto = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 12f, 1f, 3f, id: 2u);
        var fullDecl = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 40f, 1f, 3f, id: 3u);

        Assert.True(EncounterPerceptionPipeline.IsUnavoidableFullArenaAutoCircle(
            in fullAuto, new HazardMetadata(1001u, 0u, HazardSourceKind.AutoCast), in arena));
        Assert.False(EncounterPerceptionPipeline.IsUnavoidableFullArenaAutoCircle(
            in smallAuto, new HazardMetadata(1002u, 0u, HazardSourceKind.AutoCast), in arena));
        Assert.False(EncounterPerceptionPipeline.IsUnavoidableFullArenaAutoCircle(
            in fullDecl, new HazardMetadata(1003u, 0u, HazardSourceKind.Declarative), in arena));
        Assert.False(EncounterPerceptionPipeline.IsUnavoidableFullArenaAutoCircle(
            in fullAuto, new HazardMetadata(1001u, 0u, HazardSourceKind.AutoCast), ArenaBounds.CreateUnbounded()));
    }

    [Fact]
    public void TopEncounterScript_BeforeProgramLoopCast_DoesNotEmitVitalTetherSlots()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? dutiesDir = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "duties", "top", "scripts", "TopEncounterScript.cs")))
            {
                dutiesDir = candidate;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(dutiesDir);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.CustomDutiesDirectory = dutiesDir!;

        using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: _scriptCacheDir);
        var prewarmed = host.PrewarmTerritoryForReplay(1122u, TimeSpan.FromSeconds(45));
        var dbg = host.GetDebugInfo();
        Assert.True(prewarmed, $"Prewarm failed: state={dbg.ScriptState}, err={dbg.ScriptErrorSummary}, prewarming={dbg.PrewarmingTerritoryId}, dutiesDir={dutiesDir}");

        var frame = MakeBossFrame(
            sampledAtMs: 1_000L,
            territoryId: 1122u,
            jobId: JobId.Samurai,
            role: JobRole.MeleeDps,
            playerPos: new Vector3(100f, 0f, 108f),
            bossHitboxRadius: 3.0f);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1.0f);
        var active = host.EvaluateFrame(in frame, 1.0f, 1L, sink);

        Assert.True(active);
        Assert.Equal(0, sink.SlotAssignments.Length);
        Assert.False(sink.WantSprint);
    }

    public void Dispose()
    {
        TryDeleteDir(_rootDir);
        TryDeleteDir(_scriptCacheDir);
    }

    private Configuration CreateDutyFlowMechanicsConfig()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;
        return config;
    }

    private static CombatFrame MakeBossFrame(
        long sampledAtMs,
        uint territoryId,
        JobId jobId,
        JobRole role,
        Vector3 playerPos,
        float bossHitboxRadius,
        bool isCasting = false,
        long? castRemainingMs = null)
    {
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, bossHitboxRadius, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                DutyState = DutyState.InProgress,
                InCombat = true,
                InBossBattle = true,
                IsDutyStarted = true,
                IsDungeon = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot(
                PlayerId, jobId, 100, playerPos, MathF.PI,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false,
                IsCasting: isCasting, CastRemainingMs: castRemainingMs)
            {
                Role = role,
                HitboxRadiusYalms = 0.5f,
                CurrentTargetObjectId = BossId
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            ActionStates = Array.Empty<ActionStateSnapshot>()
        };
    }

    private void WriteBoundedEmptyBossDuty(uint territoryId, string dutyKey)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", dutyKey);
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, dutyKey, $"scripts/{dutyKey}");
        File.WriteAllText(Path.Combine(scriptDir, $"{dutyKey}.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2SeamScripts;

            public sealed class EmptyBoss_{{territoryId}} : EncounterModule, IEncounterScript
            {
                public string DutyKey => "{{dutyKey}}";
                public uint TerritoryId => {{territoryId}}u;

                public EmptyBoss_{{territoryId}}() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }
                protected override void OnInitializeComponents() { }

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

    private void WriteStillnessBossDuty(uint territoryId, string dutyKey)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", dutyKey);
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, dutyKey, $"scripts/{dutyKey}");
        File.WriteAllText(Path.Combine(scriptDir, $"{dutyKey}.cs"), $$"""
            using System.Numerics;
            using AEAssist4.CombatRoutine.Contracts;
            using AEAssist4.Mechanics;

            namespace TestWave2SeamScripts;

            public sealed class StillnessBoss_{{territoryId}} : EncounterModule, IEncounterScript
            {
                public string DutyKey => "{{dutyKey}}";
                public uint TerritoryId => {{territoryId}}u;

                public StillnessBoss_{{territoryId}}() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new StillnessEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class StillnessEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        var now = world.NowSec;
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Acceleration,
                            StartSec = now,
                            EndSec = now + 2.5f
                        });
                    }
                }
            }
            """);
    }

    private void WriteGazeBossDuty(uint territoryId, string dutyKey)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", dutyKey);
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, dutyKey, $"scripts/{dutyKey}");
        File.WriteAllText(Path.Combine(scriptDir, $"{dutyKey}.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2SeamScripts;

            public sealed class GazeBoss_{{territoryId}} : EncounterModule, IEncounterScript
            {
                public string DutyKey => "{{dutyKey}}";
                public uint TerritoryId => {{territoryId}}u;

                public GazeBoss_{{territoryId}}() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new GazeEmitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class GazeEmitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        var now = world.NowSec;
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Gaze,
                            OriginXZ = Vector2.Zero,
                            StartSec = now,
                            EndSec = now + 0.25f
                        });
                    }
                }
            }
            """);
    }

    private void WriteRealConcentricComponentDuty(uint territoryId, string dutyKey, uint firstCastId)
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", dutyKey);
        Directory.CreateDirectory(scriptDir);
        WriteManifest(territoryId, dutyKey, $"scripts/{dutyKey}");
        File.WriteAllText(Path.Combine(scriptDir, $"{dutyKey}.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2SeamScripts;

            public sealed class ConcentricBoss_{{territoryId}} : EncounterModule, IEncounterScript
            {
                public string DutyKey => "{{dutyKey}}";
                public uint TerritoryId => {{territoryId}}u;

                public ConcentricBoss_{{territoryId}}() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 18f, 18f)) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new ConcentricAoeComponent(
                    this,
                    actionIds: new[] { {{firstCastId}}u, {{firstCastId + 1u}}u, {{firstCastId + 2u}}u },
                    innerRadii: new[] { 6.0f, 8.0f, 10.0f },
                    outerRadii: new[] { 14.0f, 22.0f, 22.0f },
                    intervalSec: 2.0f,
                    reverseOrder: false));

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

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 忽略临时目录清理竞争。
        }
    }
}

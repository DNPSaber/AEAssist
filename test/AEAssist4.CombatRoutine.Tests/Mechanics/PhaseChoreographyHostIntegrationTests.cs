using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 阶段编排宿主闭环集成测试：
/// 验证攻略/标点烘焙切换、SoftDrift 零损失漂移与读条防打断、HardCommit 准时散开与自动回贴攻击环、
/// 手动 WASD 立即抢占步行/冲刺/位移，以及非炮台职业消费 ITimelineTurretGuidanceChannel。
/// </summary>
public sealed class PhaseChoreographyHostIntegrationTests : IDisposable
{
    private const ulong PlayerId = 3101UL;
    private const ulong BossId = 4101UL;
    private const uint TerritoryId = 9801u;
    private const string DutyKey = "choreo_host_test";

    private readonly string _rootDir = Path.Combine(Path.GetTempPath(), "ae4-choreo-host-" + Guid.NewGuid().ToString("N"));
    private readonly string _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-choreo-host-cache-" + Guid.NewGuid().ToString("N"));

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

    public PhaseChoreographyHostIntegrationTests()
    {
        WriteChoreographyDutyFixtures();
    }

    public void Dispose()
    {
        TryDeleteDir(_rootDir);
        TryDeleteDir(_scriptCacheDir);
    }

    [Fact]
    public void StrategySelectionAndWaymarks_RouteSameRoleToDifferentCoordinates()
    {
        var config = CreateBaseConfig("Game8");
        var timeline = new CombatTimelineService();
        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(TerritoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            timelineSnapshot: timeline);

        timeline.SetPhaseState(new TimelinePhaseState("P1", 5_000L, 1));
        var samFrame = MakeFrame(15_000L, combatElapsedMs: 5_000L, JobId.Samurai, JobRole.MeleeDps, new Vector3(0f, 0f, 5.5f));
        mechanics.OnCombatFrame(in samFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.SoftDrift, mechanics.LastChoreographyEvaluation.Stage);
        var game8Anchor = mechanics.LastChoreographyEvaluation.ResolvedAnchorXZ;

        // 切换至 cn-pug 攻略，同一 D1 武士应路由到不同标点烘焙坐标。
        config.Mechanics.ActiveStrategyProfileId = "cn-pug";
        mechanics.InvalidateEpoch();
        mechanics.OnCombatFrame(in samFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.SoftDrift, mechanics.LastChoreographyEvaluation.Stage);
        var cnPugAnchor = mechanics.LastChoreographyEvaluation.ResolvedAnchorXZ;

        Assert.True(Vector2.Distance(game8Anchor, cnPugAnchor) > 10f,
            $"Expected distinct anchors for Game8 ({game8Anchor}) vs cn-pug ({cnPugAnchor})");
        Assert.True(MathF.Abs(game8Anchor.X - (-14f)) < 0.1f, $"Expected Game8 D1 anchor near waymark D (-14, 0), got {game8Anchor}");
        Assert.True(MathF.Abs(cnPugAnchor.X - 14f) < 0.1f, $"Expected cn-pug D1 anchor near waymark B (14, 0), got {cnPugAnchor}");

        // 黑魔 D4 在 Game8 下同样解析出独立标点坐标。
        config.Mechanics.ActiveStrategyProfileId = "Game8";
        mechanics.InvalidateEpoch();
        var blmFrame = MakeFrame(15_100L, combatElapsedMs: 5_100L, JobId.BlackMage, JobRole.MagicDps, new Vector3(0f, 0f, 12f));
        mechanics.OnCombatFrame(in blmFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.SoftDrift, mechanics.LastChoreographyEvaluation.Stage);
        Assert.True(MathF.Abs(mechanics.LastChoreographyEvaluation.ResolvedAnchorXZ.Y - (-14f)) < 0.1f,
            $"Expected Game8 D4 anchor near waymark A (0, -14), got {mechanics.LastChoreographyEvaluation.ResolvedAnchorXZ}");
    }

    [Fact]
    public void MeleeClosedLoop_SoftDriftStaysInAttackRing_HardCommitReaches14y_ThenReApproachesBoss()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, 5.5f),
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);
        var config = CreateBaseConfig("Game8");
        var timeline = new CombatTimelineService();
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
        Assert.True(encounterHost.PrewarmTerritoryForReplay(TerritoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            movementArbiter: arbiter,
            timelineSnapshot: timeline);

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            duty,
            macroCtrl,
            host.ObjectTable,
            world.Clock,
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        var softDriftFrames = 0;
        var softDriftOorFrames = 0;
        var sawHardCommit = false;
        var reachedSpreadByResolve = false;
        var reApproachedAfterHold = false;

        // 阶段时长：ResolveOffsetMs = 10000, PreMoveLeadMs = 6000 (4000..10000), HardCommitLeadMs = 2000, HoldAfterResolveMs = 400
        for (var elapsedMs = 4_500L; elapsedMs <= 14_000L; elapsedMs += 50L)
        {
            timeline.SetPhaseState(new TimelinePhaseState("P1", elapsedMs, 1));
            var frame = MakeFrame(10_000L + elapsedMs, elapsedMs, JobId.Samurai, JobRole.MeleeDps, world.Player.PositionYalms);
            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            service.OnFrameworkUpdate();

            var stage = mechanics.LastChoreographyEvaluation.Stage;
            var posXZ = new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z);
            var distToBoss = Vector2.Distance(posXZ, Vector2.Zero);

            if (stage == ChoreographyStage.SoftDrift)
            {
                softDriftFrames++;
                if (distToBoss > mechanics.LastCombatValueField.EffectiveMaxAttackRangeYalms + 0.05f)
                    softDriftOorFrames++;
                Assert.False(mechanics.LatestMicroRequest.HasActiveHazard);
            }
            else if (stage == ChoreographyStage.HardCommit)
            {
                sawHardCommit = true;
                if (elapsedMs >= 9_900L && elapsedMs <= 10_400L)
                {
                    var distToSpot = Vector2.Distance(posXZ, new Vector2(-14f, 0f));
                    if (distToSpot <= 2.0f)
                        reachedSpreadByResolve = true;
                }
            }
            else if (elapsedMs > 10_600L && stage == ChoreographyStage.None)
            {
                if (distToBoss <= mechanics.LastCombatValueField.EffectiveMaxAttackRangeYalms + 0.05f)
                {
                    reApproachedAfterHold = true;
                    break;
                }
            }

            world.Advance(50);
        }

        Assert.True(softDriftFrames > 0, "Expected at least one SoftDrift frame");
        Assert.Equal(0, softDriftOorFrames);
        Assert.True(sawHardCommit, "Expected promotion from SoftDrift to HardCommit at PONR");
        Assert.True(reachedSpreadByResolve, $"Expected melee to reach 14y spread spot (-14,0) by resolve, ended at {world.Player.PositionYalms}");
        Assert.True(reApproachedAfterHold, $"Expected melee to automatically re-approach boss after HoldAfterResolveMs, ended at {world.Player.PositionYalms}");
    }

    [Fact]
    public void CasterSoftDrift_NeverInterruptsHardcast_MovesDuringSlidecastOrInstant()
    {
        var config = CreateBaseConfig("Game8");
        var timeline = new CombatTimelineService();
        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(TerritoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            timelineSnapshot: timeline);

        timeline.SetPhaseState(new TimelinePhaseState("P1", 5_000L, 1));

        // 读条剩余 1500ms（非滑步窗）：严禁走位与 HoldPosition。起点 (0, -6) 距 A(0, -14) 8y，确保 3.8s 剩余时间处于 SoftDrift。
        var hardcastFrame = MakeFrame(
            15_000L, 5_000L, JobId.BlackMage, JobRole.MagicDps,
            new Vector3(0f, 0f, -6f), isCasting: true, castRemainingMs: 1_500L);
        mechanics.OnCombatFrame(in hardcastFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.SoftDrift, mechanics.LastChoreographyEvaluation.Stage);
        Assert.False(mechanics.LatestMicroRequest.IsActive);
        Assert.False(mechanics.LatestMicroRequest.HoldPosition);

        // 滑步窗内（剩余 300ms）：允许平滑向预站位锚点漂移且不触发危局标志。
        var slidecastFrame = MakeFrame(
            16_200L, 6_200L, JobId.BlackMage, JobRole.MagicDps,
            new Vector3(0f, 0f, -6f), isCasting: true, castRemainingMs: 300L);
        timeline.SetPhaseState(new TimelinePhaseState("P1", 6_200L, 1));
        mechanics.OnCombatFrame(in slidecastFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.SoftDrift, mechanics.LastChoreographyEvaluation.Stage);
        Assert.True(mechanics.LatestMicroRequest.IsActive);
        Assert.False(mechanics.LatestMicroRequest.HasActiveHazard);
    }

    [Fact]
    public void ManualWasdOverride_ImmediatelyPreemptsWalkAndSprintAndMobility()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, 5.5f),
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);
        var config = CreateBaseConfig("Game8");
        config.Mechanics.AutoSprintEnabled = true;
        var timeline = new CombatTimelineService();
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
        Assert.True(encounterHost.PrewarmTerritoryForReplay(TerritoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            movementArbiter: arbiter,
            timelineSnapshot: timeline);

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            duty,
            macroCtrl,
            host.ObjectTable,
            world.Clock,
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        // 先进入 HardCommit 阶段确认主动接管移动。
        timeline.SetPhaseState(new TimelinePhaseState("P1", 8_800L, 1));
        var commitFrame = MakeFrame(18_800L, 8_800L, JobId.Samurai, JobRole.MeleeDps, world.Player.PositionYalms);
        mechanics.OnCombatFrame(in commitFrame, isCombatPaused: false, isCombatStopped: false);
        service.OnFrameworkUpdate();
        Assert.Equal(ChoreographyStage.HardCommit, mechanics.LastChoreographyEvaluation.Stage);
        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);

        // 模拟玩家按下 WASD：仲裁器立即切为 UserManualOverride，并阻断冲刺与主动位移请求。
        movement.SimulatedUserManualOverride = true;
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.UserManualOverride, service.CurrentOwner);

        var manualFrame = MakeFrame(18_850L, 8_850L, JobId.Samurai, JobRole.MeleeDps, world.Player.PositionYalms);
        mechanics.OnCombatFrame(in manualFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Null(mechanics.LastSprintRequest);
        Assert.Null(mechanics.LastMobilityRequest);
    }

    [Fact]
    public void NonTurretJob_HonorsTurretGuidancePrePositionAndPreferStay()
    {
        var config = CreateBaseConfig("Game8");
        config.Mechanics.EnableTimelineChoreography = false;
        var guidance = new TimelineTurretGuidanceChannel();
        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(TerritoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            turretGuidance: guidance);

        // 1. 近战（非炮台）收到 PrePosition 引导时应被采纳为目标。
        var prePos = new TurretPrePositionHint(
            Active: true,
            AnchorYalms: new Vector3(10f, 0f, 0f),
            ToleranceYalms: 1.0f,
            MaxDetourYalms: 25f,
            PhaseBound: false,
            ExpiresAtMs: 30_000L,
            EntryTransitionCount: 0L);
        guidance.SetPrePosition(in prePos, nowMs: 20_000L, runGeneration: 1L);
        var meleeFrame = MakeFrame(20_000L, 1_000L, JobId.Samurai, JobRole.MeleeDps, new Vector3(0f, 0f, 5f));
        mechanics.OnCombatFrame(in meleeFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(GoalKind.PointAnchor, mechanics.LastEffectiveGoal.Kind);
        Assert.True(Vector2.Distance(mechanics.LastEffectiveGoal.TargetPosition, new Vector2(10f, 0f)) < 0.05f);

        // 2. 近战（非炮台）超出射程但收到 PreferStay 时应跳过自动贴近。
        guidance.ClearPrePosition();
        var holdPolicy = new TurretHoldPolicyHint(
            Mode: TimelineTurretHoldMode.PreferStay,
            PhaseBound: false,
            ExpiresAtMs: 30_000L,
            EntryTransitionCount: 0L);
        guidance.SetHoldPolicy(in holdPolicy, nowMs: 20_100L, runGeneration: 1L);
        var oorMeleeFrame = MakeFrame(20_100L, 1_100L, JobId.Samurai, JobRole.MeleeDps, new Vector3(0f, 0f, 12f));
        mechanics.OnCombatFrame(in oorMeleeFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.False(mechanics.LastTakeoverActive);
        Assert.False(mechanics.LatestMicroRequest.IsActive);
    }

    [Fact]
    public void HostChoreography_YieldsWhenHostileCastsHandoffActionOrStillnessActive()
    {
        var config = CreateBaseConfig("Game8");
        var timeline = new CombatTimelineService();
        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(TerritoryId, TimeSpan.FromSeconds(30)));
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            timelineSnapshot: timeline);

        timeline.SetPhaseState(new TimelinePhaseState("P1", 8_800L, 1));
        var normalFrame = MakeFrame(18_800L, 8_800L, JobId.Samurai, JobRole.MeleeDps, new Vector3(0f, 0f, 5.5f));
        mechanics.OnCombatFrame(in normalFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.HardCommit, mechanics.LastChoreographyEvaluation.Stage);

        // Hostile casting a handoff action ID (50040) must cause choreography to yield immediately.
        var castingBoss = new EntitySnapshot(
            BossId, 9001u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, true, 50040u, 3_000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var handoffFrame = normalFrame with
        {
            Header = normalFrame.Header with { SampledAtMs = 18_850L },
            Entities = new[] { castingBoss }
        };
        mechanics.OnCombatFrame(in handoffFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, mechanics.LastChoreographyEvaluation.Stage);
    }

    private Configuration CreateBaseConfig(string strategyId)
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.EnableTimelineChoreography = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.ActiveStrategyProfileId = strategyId;
        config.Mechanics.CustomDutiesDirectory = _rootDir;
        return config;
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        long combatElapsedMs,
        JobId jobId,
        JobRole role,
        Vector3 playerPos,
        bool isCasting = false,
        long? castRemainingMs = null)
    {
        var boss = new EntitySnapshot(
            BossId, 9001u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };

        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, TerritoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = TerritoryId,
                DutyState = DutyState.InProgress,
                InCombat = true,
                InBossBattle = true,
                IsDutyStarted = true,
                IsDungeon = false,
                IsPvp = false,
                CombatElapsedMs = combatElapsedMs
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

    private void WriteChoreographyDutyFixtures()
    {
        var scriptDir = Path.Combine(_rootDir, "scripts", DutyKey);
        var strategiesDir = Path.Combine(_rootDir, "strategies");
        var waymarksDir = Path.Combine(_rootDir, "waymarks");
        Directory.CreateDirectory(scriptDir);
        Directory.CreateDirectory(strategiesDir);
        Directory.CreateDirectory(waymarksDir);

        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = DutyKey,
                    TerritoryId = TerritoryId,
                    HasCustomScript = true,
                    ScriptDirectory = $"scripts/{DutyKey}",
                    StrategiesFile = $"strategies/{DutyKey}.strategies.json",
                    WaymarksFile = $"waymarks/{DutyKey}.waymarks.json"
                }
            ]
        };
        var manifestDir = Path.Combine(_rootDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        var waymarks = new DutyWaymarksDocument
        {
            DutyKey = DutyKey,
            Presets =
            [
                new DutyWaymarkPreset
                {
                    StrategyId = "Game8",
                    Marks = new Dictionary<string, WaymarkPointDto>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["A"] = new() { X = 0f, Y = 0f, Z = -14f },
                        ["B"] = new() { X = 14f, Y = 0f, Z = 0f },
                        ["D"] = new() { X = -14f, Y = 0f, Z = 0f }
                    }
                },
                new DutyWaymarkPreset
                {
                    StrategyId = "cn-pug",
                    Marks = new Dictionary<string, WaymarkPointDto>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["A"] = new() { X = 0f, Y = 0f, Z = -14f },
                        ["B"] = new() { X = 14f, Y = 0f, Z = 0f },
                        ["D"] = new() { X = -14f, Y = 0f, Z = 0f }
                    }
                }
            ]
        };
        File.WriteAllText(Path.Combine(waymarksDir, $"{DutyKey}.waymarks.json"), JsonSerializer.Serialize(waymarks));

        var strategies = new DutyStrategiesDocument
        {
            DutyKey = DutyKey,
            Strategies =
            [
                new DutyStrategyProfile
                {
                    DutyKey = DutyKey,
                    StrategyId = "Game8",
                    DisplayName = "Game8",
                    Choreography =
                    [
                        new StrategyChoreographyCueDto
                        {
                            Id = "p1_spread",
                            PhaseId = "P1",
                            ResolveOffsetMs = 10_000,
                            PreMoveLeadMs = 6_000,
                            HardCommitLeadMs = 2_000,
                            HoldAfterResolveMs = 400,
                            Kind = "FixedRoleAnchor",
                            HandoffActionIds = [50040u],
                            Assignments =
                            [
                                new ChoreographyRoleAssignmentDto
                                {
                                    Roles = ["D1"],
                                    Anchor = new ChoreographyAnchorDto { Frame = "Waymark", Waymark = "D", ToleranceYalms = 1.0f }
                                },
                                new ChoreographyRoleAssignmentDto
                                {
                                    Roles = ["D4"],
                                    Anchor = new ChoreographyAnchorDto { Frame = "Waymark", Waymark = "A", ToleranceYalms = 1.0f }
                                }
                            ]
                        }
                    ]
                },
                new DutyStrategyProfile
                {
                    DutyKey = DutyKey,
                    StrategyId = "cn-pug",
                    DisplayName = "CN PUG",
                    Choreography =
                    [
                        new StrategyChoreographyCueDto
                        {
                            Id = "p1_spread",
                            PhaseId = "P1",
                            ResolveOffsetMs = 10_000,
                            PreMoveLeadMs = 6_000,
                            HardCommitLeadMs = 2_000,
                            HoldAfterResolveMs = 400,
                            Kind = "FixedRoleAnchor",
                            HandoffActionIds = [50040u],
                            Assignments =
                            [
                                new ChoreographyRoleAssignmentDto
                                {
                                    Roles = ["D1"],
                                    Anchor = new ChoreographyAnchorDto { Frame = "Waymark", Waymark = "B", ToleranceYalms = 1.0f }
                                }
                            ]
                        }
                    ]
                }
            ]
        };
        File.WriteAllText(Path.Combine(strategiesDir, $"{DutyKey}.strategies.json"), JsonSerializer.Serialize(strategies));

        File.WriteAllText(Path.Combine(scriptDir, $"{DutyKey}.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestChoreoHostScripts;

            public sealed class ChoreoBoss_{{TerritoryId}} : EncounterModule, IEncounterScript
            {
                public string DutyKey => "{{DutyKey}}";
                public uint TerritoryId => {{TerritoryId}}u;

                public ChoreoBoss_{{TerritoryId}}() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }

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

using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 执行桥接、位移状态机与调度门控修复回归测试：
/// 覆盖 P1-A #1（严格逃生可步行死线与常规突进禁用）、P1-B #9（视界对齐与取消位移不阻塞疾跑）、
/// P1-B #10（Blink 物理地面直通孤岛 Gate 2）、P1-B #15（拦截对无敌目标的带伤害突进）及 P2（SelfForward/SelfBackward 落点重算）。
/// </summary>
public sealed class ActuationAndMobilityFixTests
{
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;
    private const uint WarriorOnslaughtId = 7386u;
    private const uint MonkThunderclapId = 25762u;
    private const uint DancerEnAvantId = 16010u;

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

    private sealed class RecordingExecutionHost : IActionExecutionHost
    {
        public List<(uint ActionId, ResolvedActionTarget Target)> Submitted { get; } = [];

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
            => new(ContractErrorCode.None, 0u, ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Submitted.Add((actualId, target));
            return true;
        }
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BlinkBarrier_UsesEncounterClockAndAllowsEscapeWithoutCrossing(bool future)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(101f);
        sink.SetEncounterTimeOffset(100f);
        var post = HazardSpec.Circle(Vector2.Zero, 0.5f, 0f, 10f) with { BlinkBarrier = new(1f, 3f) };
        if (future)
            sink.SubmitFutureHazard(post);
        else
            sink.SubmitHazard(post);

        Check(-4f, 4f, 101f, false);
        Check(-4f, 4f, 103f, true);
        Check(-0.4f, -4f, 101f, true);
        Check(-0.4f, 4f, 101f, false);

        void Check(float x, float target, float now, bool allowed)
        {
            var from = new Vector2(x, 0f);
            var to = new Vector2(target, 0f);
            Assert.Equal(allowed, MobilityFsmSystem.IsMobilityExecutionSafeNow(
                domain, default, sink.Hazards, sink.FutureHazards, from, to,
                isBlink: true, isAnchorReturn: true, isSurvivalMandatory: false, nowSec: now, safetyMargin: 0.25f));
            Assert.Equal(allowed, WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
                domain, sink.Hazards, sink.FutureHazards, from, to, now, now + 1.5f, margin: 0.25f,
                isBlink: true, allowStrictSurvivalProgress: true));
        }
    }

    [Theory]
    [InlineData(1.8f, true)]   // 通用快照余量不应把屏障开启时间再提前 0.45 秒。
    [InlineData(1.91f, true)]
    [InlineData(1.93f, false)] // 0.08 秒在途期间开启。
    [InlineData(2f, false)]
    [InlineData(3f, true)]
    public void BlinkBarrier_ExecutionAndHintsRespectExplicitWindow(float nowSec, bool allowed)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var wall = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 2f, 0.002f, 2f, 0f, 10f)
            with { BlinkBarrier = new(2f, 3f) };
        var from = new Vector2(-0.01f, 0f);
        var to = Vector2.UnitX;
        Assert.Equal(allowed, MobilityFsmSystem.IsMobilityExecutionSafeNow(
            domain, default, [wall], [], from, to, isBlink: true, isAnchorReturn: false,
            isSurvivalMandatory: true, nowSec: nowSec, safetyMargin: 0.25f, snapshotCushionSec: 0.45f));
        Assert.Equal(allowed, WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            domain, [wall], [], from, to, nowSec, nowSec + 1.5f, margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: true));
    }

    [Fact]
    public void StrictSurvivalEscape_RejectsLandingTooDeepInsideImminentLethalAoe()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 40f));
        // 巨大圆环 AoE：t=10.95s 生效（cushion=0.45s -> 死线 10.50s）。
        // 玩家在圆心 -15y，落点在 -8y（虽然改善了 +7y >= 1.5y，但剩 0.35s 左右无法步行逃出 8y）。
        var aoe = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 15f, startSec: 10.95f, endSec: 12.5f, id: 7001u);
        ReadOnlySpan<HazardPrimitive> hazards = [aoe];

        var startXZ = new Vector2(-1.0f, 0f);
        var landingXZ = new Vector2(6.5f, 0f); // 距边界约 8.5y - 0.25y margin = -8.25y

        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            startXZ, landingXZ,
            fromSec: 10.0f, landingToSec: 11.5f,
            margin: 0.25f, snapshotCushionSec: 0.45f,
            isBlink: false, allowStrictSurvivalProgress: true));

        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            startXZ, landingXZ,
            fromSec: 10.0f, landingToSec: 11.5f,
            margin: 0.25f, snapshotCushionSec: 0.45f,
            isBlink: true, allowStrictSurvivalProgress: true));

        // 同样在已进入读条窗（StartSec - cushion <= fromSec）但距离 EndSec 仅剩 0.5s 时，落点 -8y 仍必须拒绝。
        var imminentActive = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 15f, startSec: 8.0f, endSec: 10.5f, id: 7002u);
        ReadOnlySpan<HazardPrimitive> activeHazards = [imminentActive];
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, activeHazards, ReadOnlySpan<HazardPrimitive>.Empty,
            startXZ, landingXZ,
            fromSec: 10.0f, landingToSec: 11.5f,
            margin: 0.25f, snapshotCushionSec: 0.45f,
            isBlink: false, allowStrictSurvivalProgress: true));
    }

    [Fact]
    public void BuildHintsContext_RoutineDashHints_DoNotAllowStrictSurvivalProgressInsideHazard()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var hints = new MechanicsWorldHintsChannel();
        using var host = new EncounterHost(config, computeClock: new ZeroClock());
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()), hints);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 30f);
        var domain = WalkableDomain.FromArena(arena);

        // 玩家位于月环内 (-8y)，Boss 在内侧 (-4y)：虽有 >= 1.5y 改善，但常规输出突进提示必须返回 false。
        var donut = HazardPrimitive.CreateDonut(Vector2.Zero, innerRadiusYalms: 5f, outerRadiusYalms: 25f, startSec: 8.0f, endSec: 12.0f, id: 7003u);
        ReadOnlySpan<HazardPrimitive> hazards = [donut];

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 100u, InCombat = true },
            Player = new PlayerSnapshot(PlayerId, JobId.Warrior, 100, new Vector3(13.25f, 0f, 0f), 0f, 50_000u, 50_000u, 10_000u, 10_000u, true),
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[]
            {
                new EntitySnapshot(BossId, 1001u, CombatEntityCategory.Hostile, new Vector3(9.25f, 0f, 0f), 1.0f, 0f, false, false, 0u, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
            }
        };
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = 10_000L,
            NowSec = 10.0f,
            PlayerPos3D = frame.Player.PositionYalms!.Value,
            PlayerXZ = new Vector2(13.25f, 0f),
            Arena = arena,
            Domain = domain,
            InCombat = true
        };
        var objective = new CombatObjectiveFrameOutput();
        var solveOut = new TacticalSolveFrameOutput { Domain = domain, Result = default };
        var solverCfg = config.Mechanics.Coop.ToSolverConfig();

        var ctx = WorldHintsAndEdgeLogSystem.BuildHintsContext(
            in frame,
            pipeline,
            in perception,
            in objective,
            in solveOut,
            pipeline.Sink,
            hazards,
            hazards,
            ReadOnlySpan<HazardPrimitive>.Empty,
            default,
            in solverCfg,
            safetyMarginYalms: 0.25f,
            takeoverActive: false,
            isNonHazardApproachOrDrift: false,
            stationDisplacedDurationMs: 0,
            knockbackLeadMs: 3_000L,
            raidwideLeadMs: 5_000L,
            tankBusterLeadMs: 5_000L);

        Assert.False(ctx.IsDashSafe);
    }

    [Theory]
    [InlineData("corridor", true)]
    [InlineData("hazard", false)]
    [InlineData("future", false)]
    [InlineData("goal", false)]
    [InlineData("deadline", false)]
    [InlineData("threat", false)]
    [InlineData("arena", false)]
    [InlineData("deathwall", false)]
    [InlineData("blocked", false)]
    [InlineData("outside", false)]
    public void OnlyAnIsolatedCorridorFloorPredictionCanDeferToManualCasts(string scenario, bool terrainOnly)
    {
        var config = new Configuration();
        using var host = new EncounterHost(config, computeClock: new ZeroClock());
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1245u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1245u, InCombat = true },
            Player = new PlayerSnapshot(PlayerId, JobId.BlackMage, 23, Vector3.Zero, 0, 600, 600, 10_000, 10_000,
                IsMoving: false, InCombat: true)
        };
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(scenario == "outside" ? new Vector2(-35f, 0f) : Vector2.Zero, 0f);
        var origin = new Vector2(-9f, 0f);
        grid.SetCellState(origin, DynamicFloorCellState.Walkable);
        if (scenario == "blocked")
            grid.SetCellState(Vector2.Zero, DynamicFloorCellState.Blocked);
        grid.RecomputeConnectivity(origin, isArenaUnbounded: true);
        var arena = scenario == "arena" ? ArenaBounds.CreateCircle(origin, 2f) : ArenaBounds.CreateUnbounded();
        var deathwall = scenario == "deathwall" ? ArenaBounds.CreateCircle(origin, 2f) : ArenaBounds.CreateUnbounded();
        var domain = new WalkableDomain(arena, floorGrid: grid, learnedDeathwall: deathwall);
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = 10_000L, NowSec = 10f, Arena = arena, Domain = domain, InCombat = true
        };
        var objective = new CombatObjectiveFrameOutput
        {
            IsTurretMode = true,
            GoalIsMandatory = scenario == "goal",
            EffectiveGoal = scenario == "goal" ? GoalSpec.CreateSoakDisk(origin, 1f) : default
        };
        var result = new SolverResult
        {
            Tier = SolveTier.L0Stay,
            EarliestThreatSec = scenario == "threat" ? 11f : float.PositiveInfinity,
            TimeUntilMandatoryMoveSec = scenario == "deadline" ? 0f : float.PositiveInfinity
        };
        if (scenario == "corridor")
        {
            config.Mechanics.AsyncSolverEnabled = false;
            using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroClock());
            result = dispatcher.SolveFrame(domain, arena, [], GoalSpec.None(), SolverPlayerState.Standing(Vector2.Zero),
                10f, 10_000L, default, 0f, [], playerInDangerHint: false, turretModeEnabled: true);
        }
        var solve = new TacticalSolveFrameOutput { Domain = domain, Result = result };
        ReadOnlySpan<HazardPrimitive> active = scenario == "hazard"
            ? [HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 9f, 12f, id: 1u)] : [];
        ReadOnlySpan<HazardPrimitive> future = scenario == "future"
            ? [HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 11f, 12f, id: 2u)] : [];
        var ctx = WorldHintsAndEdgeLogSystem.BuildHintsContext(
            frame, pipeline, perception, objective, solve, pipeline.Sink, active, active, future,
            default, SolverConfig.CasterTurret, 0.25f, false, false, 0, 3_000L, 5_000L, 5_000L);

        var output = MechanicsSolverHintsAdapter.Convert(result, ctx);
        Assert.Equal(0L, output.MaxCastTimeMs);
        Assert.Equal(terrainOnly, output.IsTerrainOnlyCastLimit);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void OutOfCombatUnboundedUnknownOrBlockedFloor_DoesNotClampMaxCastTimeToZeroWithoutHazards(
        bool blockedCell, bool hasActiveHazard, bool expectUnrestrictedCast)
    {
        var config = new Configuration();
        using var host = new EncounterHost(config, computeClock: new ZeroClock());
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()));
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1304u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1304u, InCombat = false, DutyState = DutyState.InProgress },
            Player = new PlayerSnapshot(PlayerId, JobId.RedMage, 100, Vector3.Zero, 0, 180_000, 180_000, 10_000, 10_000,
                IsMoving: false, InCombat: false)
        };
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        var origin = new Vector2(-9f, 0f);
        grid.SetCellState(origin, DynamicFloorCellState.Walkable);
        if (blockedCell)
            grid.SetCellState(Vector2.Zero, DynamicFloorCellState.Blocked);
        grid.RecomputeConnectivity(origin, isArenaUnbounded: true);
        var arena = ArenaBounds.CreateUnbounded();
        var domain = new WalkableDomain(arena, floorGrid: grid, learnedDeathwall: ArenaBounds.CreateUnbounded());
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = 10_000L, NowSec = 10f, Arena = arena, Domain = domain, InCombat = false
        };
        var objective = new CombatObjectiveFrameOutput { IsTurretMode = true };
        var result = new SolverResult
        {
            Tier = SolveTier.L0Stay,
            EarliestThreatSec = hasActiveHazard ? 11f : float.PositiveInfinity,
            TimeUntilMandatoryMoveSec = float.PositiveInfinity
        };
        var solve = new TacticalSolveFrameOutput { Domain = domain, Result = result };
        ReadOnlySpan<HazardPrimitive> active = hasActiveHazard
            ? [HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 9f, 12f, id: 1u)] : [];
        var ctx = WorldHintsAndEdgeLogSystem.BuildHintsContext(
            frame, pipeline, perception, objective, solve, pipeline.Sink, active, active, [],
            default, SolverConfig.CasterTurret, 0.25f, false, false, 0, 3_000L, 5_000L, 5_000L);

        var output = MechanicsSolverHintsAdapter.Convert(result, ctx);
        if (expectUnrestrictedCast)
        {
            Assert.Null(output.MaxCastTimeMs);
            Assert.Null(output.WorldHints.MaxCastTimeMs);
        }
        else
        {
            Assert.Equal(0L, output.MaxCastTimeMs);
        }
    }

    [Fact]
    public void MobilityFsmSystem_HorizonMatchesSurvivalMandatoryAndAnchorReturnRules()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var objective = default(CombatObjectiveFrameOutput);
        // 威胁在 t=3.5s 触发：1.5s 视界允许（救命非锚点回归），6.0s 视界拒绝（非救命或锚点回归）。
        var midFutureHazard = HazardPrimitive.CreateCircle(new Vector2(10f, 0f), 2.5f, startSec: 3.5f, endSec: 5.0f, id: 7010u);
        ReadOnlySpan<HazardPrimitive> futureHazards = [midFutureHazard];

        Assert.True(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective,
            ReadOnlySpan<HazardPrimitive>.Empty, futureHazards,
            Vector2.Zero, new Vector2(10f, 0f),
            isBlink: false, isAnchorReturn: false, isSurvivalMandatory: true,
            nowSec: 0f, safetyMargin: 0.25f, solverHorizonSec: 6.0f));

        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective,
            ReadOnlySpan<HazardPrimitive>.Empty, futureHazards,
            Vector2.Zero, new Vector2(10f, 0f),
            isBlink: false, isAnchorReturn: false, isSurvivalMandatory: false,
            nowSec: 0f, safetyMargin: 0.25f, solverHorizonSec: 6.0f));

        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in objective,
            ReadOnlySpan<HazardPrimitive>.Empty, futureHazards,
            Vector2.Zero, new Vector2(10f, 0f),
            isBlink: true, isAnchorReturn: true, isSurvivalMandatory: true,
            nowSec: 0f, safetyMargin: 0.25f, solverHorizonSec: 6.0f));
    }

    [Fact]
    public void TacticalActuationBridge_CancelledPlannedMobility_DoesNotBlockSprint()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoSprintEnabled = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;

        var clock = new ZeroClock();
        var hints = new MechanicsWorldHintsChannel();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyGeometryData()), hints);
        var builder = new CombatObjectiveBuilder(config, host);
        var bridge = new TacticalActuationBridge(config, host, hints);

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 30f);
        var domain = WalkableDomain.FromArena(arena);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 100u, InCombat = true },
            Player = new PlayerSnapshot(PlayerId, JobId.Warrior, 100, Vector3.Zero, 0f, 50_000u, 50_000u, 10_000u, 10_000u, true),
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[]
            {
                new EntitySnapshot(BossId, 1001u, CombatEntityCategory.Hostile, new Vector3(15f, 0f, 0f), 1.0f, 0f, false, false, 0u, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
            }
        };
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = 10_000L,
            NowSec = 10.0f,
            PlayerPos3D = Vector3.Zero,
            PlayerXZ = Vector2.Zero,
            Arena = arena,
            Domain = domain,
            InCombat = true,
            HasSprintStatus = false
        };
        var objective = new CombatObjectiveFrameOutput
        {
            GoalIsMandatory = true,
            EffectiveGoal = GoalSpec.CreatePointAnchor(new Vector2(20f, 0f), 1.0f),
            SolverGoal = GoalSpec.CreatePointAnchor(new Vector2(20f, 0f), 1.0f)
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                NeedsMove = true,
                PlanNeedsMove = true,
                MovePermittedNow = true,
                TargetPoint = new Vector2(20f, 0f),
                NextWaypoint = new Vector2(20f, 0f),
                RequiredMoveDistanceYalms = 20f,
                WantSprint = true,
                Tier = SolveTier.L0Analytic,
                UrgencyTier = GuideUrgencyTier.Critical,
                PlannedMobility = new PlannedMobilityAction
                {
                    HasAction = true,
                    ActionId = WarriorOnslaughtId,
                    TargetEntityId = BossId,
                    EdgeKind = PlannedMobilityEdgeKind.ReEngage,
                    IsSurvivalMandatory = false,
                    LandingPosXZ = new Vector2(14f, 0f),
                    ExecuteAtSec = 10.0f
                }
            }
        };

        bridge.Execute(in frame, pipeline, in perception, builder, in objective, runtime, in solveOut, controlMove: true, isCombatPaused: false, isCombatStopped: false);

        // Conservative 策略拒绝无租约非救命 Tier 2 突进后，FSM 已清空 LastRequest，疾跑不得被残留 PlannedMobility.HasAction 阻断。
        Assert.Null(bridge.LastMobilityRequest);
        Assert.NotNull(bridge.LastSprintRequest);
    }

    [Fact]
    public void BlinkToDisconnectedIsland_ReachesGate2AndRequiresMandatoryHardConstraint()
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(Vector2.Zero, 0f, preserveOverlap: false);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            grid.SetCellState(24, gz, DynamicFloorCellState.Blocked, 0f);
        for (var gz = 20; gz <= 28; gz++)
        {
            for (var gx = 18; gx <= 30; gx++)
            {
                if (gx != 24)
                    grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);
            }
        }
        grid.RecomputeConnectivity(new Vector2(-5f, 0f), isArenaUnbounded: false);

        var islandPoint = new Vector2(5f, 0f);
        var domain = new WalkableDomain(ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f, 0f), corridorPatch: null, floorGrid: grid);

        // P1-B #10：Blink 使用 ContainsLandingFloor，即使目标位于 DisconnectedIsland 也通过落点物理地面检查，从而真正进入 Gate 2。
        Assert.False(domain.ContainsWalkable(islandPoint, nowSec: 0f));
        Assert.True(WorldHintsAndEdgeLogSystem.IsLandingWalkable(in domain, islandPoint, timeSec: 0f, isBlink: true));

        var noMandatory = default(CombatObjectiveFrameOutput);
        Assert.False(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in noMandatory,
            ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            new Vector2(-5f, 0f), islandPoint,
            isBlink: true, isAnchorReturn: false, isSurvivalMandatory: false,
            nowSec: 0f, safetyMargin: 0.25f));

        var mandatoryGoal = GoalSpec.CreatePointAnchor(islandPoint, deadbandYalms: 2.0f);
        var hc = HardConstraintBuffer.Empty;
        hc.TryAddGoal(in mandatoryGoal, HardConstraintPriority.Critical, id: 1u);
        var withMandatory = new CombatObjectiveFrameOutput
        {
            GoalIsMandatory = true,
            EffectiveGoal = mandatoryGoal,
            HardConstraints = hc
        };
        Assert.True(MobilityFsmSystem.IsMobilityExecutionSafeNow(
            in domain, in withMandatory,
            ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<HazardPrimitive>.Empty,
            new Vector2(-5f, 0f), islandPoint,
            isBlink: true, isAnchorReturn: false, isSurvivalMandatory: true,
            nowSec: 0f, safetyMargin: 0.25f));
    }

    [Fact]
    public void InvincibleEnemy_BlocksDamagingMobilityDashInBuilderAndScheduler_AllowsPureUtility()
    {
        var actionStub = new ReadyActionStub(charges: 2u);
        var invincibleBoss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, new Vector3(12f, 0f, 0f),
            1.0f, 0f, false, false, 0u, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
        {
            IsInvincible = true
        };

        var warFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 100u, InCombat = true },
            Player = new PlayerSnapshot(PlayerId, JobId.Warrior, 100, Vector3.Zero, 0f, 50_000u, 50_000u, 10_000u, 10_000u, true),
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { invincibleBoss }
        };
        var warOptions = CombatObjectiveBuilder.BuildMobilityOptions(
            in warFrame, Vector2.Zero, WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f)),
            ReadOnlySpan<HazardPrimitive>.Empty, 10f, 0.25f, MobilityExecutionPolicy.Aggressive,
            hasAvoidanceContext: true, default, actionStub);
        Assert.True(warOptions.IsEmpty);

        var mnkFrame = warFrame with
        {
            Player = warFrame.Player with { JobId = JobId.Monk }
        };
        var mnkOptions = CombatObjectiveBuilder.BuildMobilityOptions(
            in mnkFrame, Vector2.Zero, WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f)),
            ReadOnlySpan<HazardPrimitive>.Empty, 10f, 0.25f, MobilityExecutionPolicy.Conservative,
            hasAvoidanceContext: true, default, actionStub);
        Assert.False(mnkOptions.IsEmpty);

        var openOgcd = new ExecutionHostState(
            NowMs: 10_000L,
            ActorId: PlayerId,
            GcdRemainingMs: 1_500f,
            GcdDurationMs: 2_500f,
            AnimationLockMs: 0f,
            IsCasting: false,
            GcdCycle: 1);
        var host = new RecordingExecutionHost();

        var warScheduler = new CombatScheduler(new CombatRoutineSettings { IsEnabled = true }, aoeActions: null, diagnosticsEnabled: true, actions: actionStub);
        var warReq = new MobilityScheduleRequest(
            ActionId: WarriorOnslaughtId,
            Tier: MobilityTier.Tier2Damaging,
            Usage: MobilityUsageFlags.ReEngage,
            Policy: MobilityExecutionPolicy.Aggressive,
            EarliestMs: 10_000L, PonrMs: 10_800L, DeadlineMs: 12_000L,
            TargetObjectId: BossId);
        Assert.True(warScheduler.RequestMobilityActionScheduled(in warReq).Succeeded);
        warScheduler.ExecuteFrame(in warFrame, openOgcd, host, rotation: null, enabled: true, paused: false);
        Assert.Empty(host.Submitted);

        var mnkScheduler = new CombatScheduler(new CombatRoutineSettings { IsEnabled = true }, aoeActions: null, diagnosticsEnabled: true, actions: actionStub);
        var mnkReq = new MobilityScheduleRequest(
            ActionId: MonkThunderclapId,
            Tier: MobilityTier.Tier0PureUtility,
            Usage: MobilityUsageFlags.ReEngage,
            Policy: MobilityExecutionPolicy.Conservative,
            EarliestMs: 10_000L, PonrMs: 10_800L, DeadlineMs: 12_000L,
            TargetObjectId: BossId);
        Assert.True(mnkScheduler.RequestMobilityActionScheduled(in mnkReq).Succeeded);
        mnkScheduler.ExecuteFrame(in mnkFrame, openOgcd, host, rotation: null, enabled: true, paused: false);
        Assert.Single(host.Submitted);
        Assert.Equal(MonkThunderclapId, host.Submitted[0].ActionId);
    }

    [Fact]
    public void MobilityFsmSystem_SelfForward_RecomputesLandingOnExecutionCheck()
    {
        var settings = new MechanicsSettings { MobilityPolicy = MobilityExecutionPolicy.Conservative };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var state = MobilitySessionState.CreateDefault();
        var facingEast = MechanicsMath.FacingFromDirection(new Vector2(1f, 0f));

        // 计划向东前冲 10y：原计划落点 (10, 0) 安全；若玩家执行前东移至 (6, 0)，实际落点变为 (16, 0) 踏入危险区。
        var hazardAtNewLanding = HazardPrimitive.CreateCircle(new Vector2(16f, 0f), 2.5f, startSec: 10.0f, endSec: 12.0f, id: 7020u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazardAtNewLanding];
        var plan = new PlannedMobilityAction
        {
            HasAction = true,
            ActionId = DancerEnAvantId,
            EdgeKind = PlannedMobilityEdgeKind.Evade,
            IsSurvivalMandatory = true,
            LandingPosXZ = new Vector2(10f, 0f),
            RequiresPreFacing = true,
            RequiredPreFacingRad = facingEast,
            ExecuteAtSec = 10.0f
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 100u, InCombat = true },
            Player = new PlayerSnapshot(PlayerId, JobId.Dancer, 100, new Vector3(6f, 0f, 0f), facingEast, 50_000u, 50_000u, 10_000u, 10_000u, true)
        };
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = 10_000L,
            NowSec = 10.0f,
            PlayerPos3D = new Vector3(6f, 0f, 0f),
            PlayerXZ = new Vector2(6f, 0f),
            SelfFacingRad = facingEast,
            Arena = domain.Arena,
            Domain = domain,
            InCombat = true
        };
        var objective = default(CombatObjectiveFrameOutput);
        var result = new SolverResult { PlanNeedsMove = true, PlannedMobility = plan };
        float? lockedFacing = null;

        MobilityFsmSystem.Process(
            ref state, in frame, in perception, in objective, in result, in domain,
            hazards, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<ForbiddenFacingArc>.Empty,
            LatencyBudgetModel.Default, default, settings,
            controlMove: true, isCombatStopped: false, sinkSuppressActions: false,
            actuationCoordinator: null, combatScheduler: null,
            ref lockedFacing, out _, out _);

        Assert.Null(state.LastRequest);

        // 若原落点 (10, 0) 危险，但玩家已移至 (10, 0) 且重算落点 (20, 0) 安全，则应放行。
        var hazardAtStaleLanding = HazardPrimitive.CreateCircle(new Vector2(10f, 0f), 2.0f, startSec: 10.0f, endSec: 12.0f, id: 7021u);
        ReadOnlySpan<HazardPrimitive> staleHazards = [hazardAtStaleLanding];
        var movedPerception = perception with { PlayerPos3D = new Vector3(10f, 0f, 0f), PlayerXZ = new Vector2(10f, 0f) };
        var movedFrame = frame with { Player = frame.Player with { PositionYalms = new Vector3(10f, 0f, 0f) } };
        state = MobilitySessionState.CreateDefault();
        lockedFacing = null;

        MobilityFsmSystem.Process(
            ref state, in movedFrame, in movedPerception, in objective, in result, in domain,
            staleHazards, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<ForbiddenFacingArc>.Empty,
            LatencyBudgetModel.Default, default, settings,
            controlMove: true, isCombatStopped: false, sinkSuppressActions: false,
            actuationCoordinator: null, combatScheduler: null,
            ref lockedFacing, out _, out _);

        Assert.NotNull(state.LastRequest);
        Assert.Equal(DancerEnAvantId, state.LastRequest?.ActionId);
    }
}

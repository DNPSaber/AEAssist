using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;
using ContractActionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.Wave2;

/// <summary>
/// 战斗超距自动贴近死锁修复、活跃威胁边界死区收紧、DutyFlow 非活跃期无缝贴近、
/// 读条近战（武士居合）紧急断条逃生、预转向紧迫余量中止与无 TTI 疾跑防抖回归测试。
/// </summary>
public sealed class Wave2ApproachAndActuationRegressionTests : IDisposable
{
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;
    private const uint SamuraiGyotenId = 7492u;
    private const uint PaladinInterveneId = 16461u;
    private const uint MonkThunderclapId = 25762u;
    private const uint ReaperHellsIngressId = 24401u;

    private readonly string _rootDir = Path.Combine(Path.GetTempPath(), "ae4-wave2-app-" + Guid.NewGuid().ToString("N"));
    private readonly string _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-wave2-app-cache-" + Guid.NewGuid().ToString("N"));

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

    private sealed class ReadyActionStub(uint charges = 2u) : IMemApiAction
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

    private sealed class StubCombatRoutineService : ICombatRoutineService
    {
        public List<SprintScheduleRequest> SubmittedRequests { get; } = [];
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
            return new(true, ErrorCode.None, null);
        }
        public bool CancelScheduledSprint(string? source = null) => true;
        public SprintScheduleRequest? PendingScheduledSprint => SubmittedRequests.Count > 0 ? SubmittedRequests[^1] : null;
        public bool TryExecutePausedSprintDirect(in SprintScheduleRequest request, bool actionsSuppressed, bool imminentSpecialBlocksAction) => false;
    }

    [Theory]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, SamuraiGyotenId, "gyoten", 3.5f, true)]
    [InlineData(JobId.Paladin, JobRole.Tank, PaladinInterveneId, "intervene", 4.5f, true)]
    [InlineData(JobId.Monk, JobRole.MeleeDps, MonkThunderclapId, "thunderclap", 3.5f, false)]
    [InlineData(JobId.Reaper, JobRole.MeleeDps, ReaperHellsIngressId, "hells-ingress", 4.5f, false)]
    public void MeleeOrTank_At3_5yOr4_5y_WithAuthorizedReEngageGapCloser_WalksIntoMeleeRangeInsteadOfFreezing(
        JobId jobId,
        JobRole role,
        uint gapCloserActionId,
        string actionKey,
        float hitboxDistYalms,
        bool grantLease)
    {
        var territoryId = 9950u + (uint)jobId;
        var dutyKey = $"w2_reengage_walk_{jobId.ToString().ToLowerInvariant()}";
        WriteBoundedBossDuty(territoryId, dutyKey, includeDistantHazard: false);

        const float bossHitbox = 3.0f;
        const float playerHitbox = 0.5f;
        var startZ = bossHitbox + playerHitbox + hitboxDistYalms;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = jobId,
            Role = role,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, startZ),
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation, new MacroNavexController(navigation), new MacroNavexController(navigation));
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var duty = new MockMemApiDuty(world);
        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(encounterHost.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
        using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
        var actionsStub = new ReadyActionStub(charges: 2u);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            solveDispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            actions: actionsStub,
            movementArbiter: arbiter);

        if (grantLease)
        {
            mechanics.SetMobilityLease(MobilityLease.Grant(
                actionId: gapCloserActionId,
                allowedUsage: MobilityUsageFlags.ReEngage,
                validWindowMs: 60_000,
                issuedAtMs: 0,
                maxChargesToConsume: 1,
                minChargesToReserve: 0,
                maxAllowedTier: MobilityTier.Tier2Damaging,
                allowLastCharge: true));
        }

        var positioning = new CombatPositioningController();
        var dutyCtxSource = new StubDutyContextSource();
        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            duty,
            new MacroNavexController(navigation),
            host.ObjectTable,
            world.Clock,
            combatPositioning: positioning,
            dutyContextSource: dutyCtxSource,
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        var actionStates = new[] { MakeReadyActionState(actionKey, gapCloserActionId, charges: 2) };
        var walkedIntoMelee = false;
        for (var tick = 0; tick < 60; tick++)
        {
            var frame = MakeCombatFrame(
                sampledAtMs: 10_000L + (tick * 50L),
                territoryId: territoryId,
                jobId: jobId,
                role: role,
                playerPos: world.Player.PositionYalms,
                bossHitboxRadius: bossHitbox,
                inBossBattle: true,
                actionStates: actionStates);

            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            positioning.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            service.OnFrameworkUpdate();

            if (tick == 0)
            {
                Assert.True(mechanics.LastTakeoverActive,
                    $"Expected {jobId} at hitboxDist={hitboxDistYalms}y with authorized gap-closer to take over movement instead of deadlocking.");
                Assert.True(mechanics.LatestMicroRequest.IsActive);
            }

            world.Advance(50);

            var curHitboxDist = Vector2.Distance(new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z), Vector2.Zero) - bossHitbox - playerHitbox;
            if (curHitboxDist <= 2.85f)
            {
                walkedIntoMelee = true;
                break;
            }
        }

        Assert.True(walkedIntoMelee,
            $"Expected {jobId} starting at hitboxDist={hitboxDistYalms}y to walk inside <=2.85y melee range, ended at {world.Player.PositionYalms}");
    }

    [Fact]
    public void ActiveDistantHazard_MeleeAt3_05y_WalksInsideMeleeRangeWithoutStoppingOutside3y()
    {
        const uint territoryId = 9961u;
        WriteBoundedBossDuty(territoryId, "w2_distant_haz_deadband", includeDistantHazard: true);

        const float bossHitbox = 6.0f;
        const float playerHitbox = 0.5f;
        // Reproduces Eliminator 3.05y boundary freeze (hitboxDist = 3.05y -> centerDist = 9.55y).
        var startPos = new Vector3(0f, 0f, bossHitbox + playerHitbox + 3.05f);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Paladin,
            Role = JobRole.Tank,
            Level = 100,
            PositionYalms = startPos,
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation, new MacroNavexController(navigation), new MacroNavexController(navigation));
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

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            duty,
            new MacroNavexController(navigation),
            host.ObjectTable,
            world.Clock,
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        var enteredMelee = false;
        for (var tick = 0; tick < 40; tick++)
        {
            var frame = MakeCombatFrame(
                sampledAtMs: 10_000L + (tick * 50L),
                territoryId: territoryId,
                jobId: JobId.Paladin,
                role: JobRole.Tank,
                playerPos: world.Player.PositionYalms,
                bossHitboxRadius: bossHitbox,
                inBossBattle: true);

            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            service.OnFrameworkUpdate();

            if (tick == 0)
            {
                Assert.True(mechanics.LastHazardCount > 0, "Expected distant wall hazard to be active.");
                Assert.True(mechanics.LastTakeoverActive, "Player at 3.05y with active distant hazard must step inside melee range.");
            }

            world.Advance(50);

            var curHitboxDist = Vector2.Distance(new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z), Vector2.Zero) - bossHitbox - playerHitbox;
            if (curHitboxDist <= 2.86f)
            {
                enteredMelee = true;
                break;
            }
        }

        Assert.True(enteredMelee, $"Expected tank at 3.05y with distant hazard to enter <=2.86y melee range, ended at {world.Player.PositionYalms}");
    }

    [Fact]
    public void DutyFlowEnabled_Inactive_UnboundedCombat_StillAutoApproachesTarget()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, 9.0f),
            FacingRadians = MathF.PI,
            IsDead = false
        });

        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;

        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
        var inactiveDutyCtx = new StubDutyContextSource
        {
            CurrentDutyContext = new CombatPositioningDutyContext(
                IsDutyFlowEnabled: true,
                IsActive: false,
                IsNonBossCombatHold: false,
                IsBossArena: false,
                IsInsideBossArena: false,
                AnchorPosition: Vector3.Zero,
                LeashRadiusYalms: 0f)
        };
        var objectiveBuilder = new CombatObjectiveBuilder(config, encounterHost);
        objectiveBuilder.SetDutyContextSourceForTest(inactiveDutyCtx);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            solveDispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            objectiveBuilder: objectiveBuilder);

        var frame = MakeCombatFrame(
            sampledAtMs: 10_000L,
            territoryId: 9962u,
            jobId: JobId.Samurai,
            role: JobRole.MeleeDps,
            playerPos: world.Player.PositionYalms,
            bossHitboxRadius: 2.0f,
            inBossBattle: false,
            isBoss: false);

        mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(mechanics.LastArenaBounds.IsUnbounded);
        Assert.True(mechanics.LastTakeoverActive, "Unbounded combat with DutyFlow.Enabled=true but IsActive=false must still auto-approach.");
        Assert.True(mechanics.LatestMicroRequest.IsActive);
    }

    [Fact]
    public void DutyFlowEnabled_ActiveMacroMovement_UnboundedCombat_SuppressesPlanarCombatApproach()
    {
        // 复现 T1039 Wait 节点（HoldPositionDuringWait=true）或走廊拉怪行进期进战：
        // DutyFlow 正主动发布宏观移动/驻点请求时，非首领平面 CombatApproach 不得抢锁跑向敌群，
        // 避免到位释放后又被宏观 SetPos/Navex 拉回锚点形成反复拉扯。
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;

        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
        var activeMacroDutyCtx = new StubDutyContextSource
        {
            CurrentDutyContext = new CombatPositioningDutyContext(
                IsDutyFlowEnabled: true,
                IsActive: false,
                IsNonBossCombatHold: false,
                IsBossArena: false,
                IsInsideBossArena: false,
                AnchorPosition: Vector3.Zero,
                LeashRadiusYalms: 0f)
            {
                IsMacroMovementActive = true
            }
        };
        var objectiveBuilder = new CombatObjectiveBuilder(config, encounterHost);
        objectiveBuilder.SetDutyContextSourceForTest(activeMacroDutyCtx);
        using var mechanics = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(new EmptyGeometryData()),
            solveDispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            objectiveBuilder: objectiveBuilder);

        var frame = MakeCombatFrame(
            sampledAtMs: 10_000L,
            territoryId: 1039u,
            jobId: JobId.Gunbreaker,
            role: JobRole.Tank,
            playerPos: new Vector3(0f, 0f, 12.5f),
            bossHitboxRadius: 1.0f,
            inBossBattle: false,
            isBoss: false);

        mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(mechanics.LastArenaBounds.IsUnbounded);
        Assert.False(mechanics.LastTakeoverActive, "Active DutyFlow macro movement must not be hijacked by planar CombatApproach.");
        Assert.False(mechanics.LatestMicroRequest.IsActive);
    }

    [Theory]
    [InlineData(25.71f, true, false, true)]
    [InlineData(25.71f, false, false, false)]
    [InlineData(25.71f, true, true, false)]
    [InlineData(14f, true, false, false)]
    public void RangedApproachRecoversSightOnlyForBlockedDungeonTrash(
        float distance, bool autoApproach, bool boss, bool expectApproach)
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = autoApproach;
        config.Mechanics.AsyncSolverEnabled = false;
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var mechanics = new MechanicsCoordinator(config, host, new AutoHazardSensor(new EmptyGeometryData()),
            dispatcher, new MechanicsWorldHintsChannel(), new MechanicsUnplannedHitTracker());

        Assert.False(Approach(10_000, BossId + 1, 10_400));
        Assert.Equal(expectApproach, Approach(10_020, BossId, 10_420));
        Assert.False(Approach(10_420, BossId, 10_420));

        bool Approach(long now, ulong blocked, long expires)
        {
            var frame = MakeCombatFrame(now, 9962u, JobId.BlackMage, JobRole.MagicDps,
                new Vector3(0f, 0f, distance), 1.2f, inBossBattle: boss, isBoss: boss) with
            {
                BlockedTargets = new[] { new BlockedTarget(blocked, expires) }
            };
            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            return mechanics.LatestMicroRequest.IsActive;
        }
    }

    [Fact]
    public void BuildResultFromPlan_CastingSamuraiIaijutsuInsideImminentHazard_TriggersEmergencyCastCancel()
    {
        var plan = new CommittedTrajectoryPlan();
        plan.Clear();
        plan.IsValid = true;
        plan.SolvedAtSec = 100.0f;
        plan.PlanNeedsMove = true;
        plan.NeedsMove = true;
        plan.MovePermittedNow = true;
        plan.Regime = CasterMovementRegime.PlannedInstant;
        plan.TimeUntilMandatoryMoveSec = 0.25f;
        plan.EarliestThreatSec = 101.20f;
        plan.SlackToDeadlineSec = 0.25f;
        plan.TargetPointXZ = new Vector2(106.0f, 100.0f);
        plan.RequiredMoveDistanceYalms = 6.0f;
        plan.Tier = SolveTier.L0Analytic;

        var guard = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = true,
            ForceCancelCast = false,
            TargetPointXZ = plan.TargetPointXZ
        };

        // Samurai started 1.3s Iaijutsu cast (1.1s remaining, outside 0.45s slidecast -> castWaitSec = 0.65s > live slackSec = 0.20s).
        var castingSamurai = new SolverPlayerState
        {
            Position = new Vector2(100.0f, 100.0f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.10f,
            SlidecastWindowActive = false
        };

        var res = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in castingSamurai, nowSec: 100.05f);

        Assert.True(res.MustInterruptCast, "Casting melee with castWaitSec > live slack must force emergency cast cancel.");
        Assert.True(res.NeedsMove, "Emergency cast cancel must unblock movement immediately.");
        Assert.Equal(CasterMovementRegime.EmergencyBreak, res.Regime);
        Assert.Equal(0f, res.TimeUntilMandatoryMoveSec);
    }

    [Fact]
    public void MobilityFsmSystem_PreFacingHold_AbortsWhenSlackBelowEmergencyThreshold()
    {
        var state = MobilitySessionState.CreateDefault();
        var frame = MakeCombatFrame(10_000L, 9963u, JobId.Reaper, JobRole.MeleeDps, Vector3.Zero, bossHitboxRadius: 2.0f, inBossBattle: true);
        var perception = new PerceptionFrameSnapshot
        {
            IsActive = true,
            IsFrameExecutable = true,
            InCombat = true,
            ControlMovement = true,
            NowSec = 10.0f,
            NowMs = 10_000L,
            PlayerPos3D = Vector3.Zero,
            PlayerXZ = Vector2.Zero,
            SelfFacingRad = MathF.PI // Facing opposite of required pre-facing (0 rad).
        };
        var objective = new CombatObjectiveFrameOutput
        {
            EffectiveCombatValue = CombatValueField.None
        };
        var planned = new PlannedMobilityAction
        {
            ActionId = ReaperHellsIngressId,
            EdgeKind = PlannedMobilityEdgeKind.Evade,
            LandingPosXZ = new Vector2(0f, 15f),
            ExecuteAtSec = 10.0f,
            RequiresPreFacing = true,
            RequiredPreFacingRad = 0f,
            IsSurvivalMandatory = true
        };
        var result = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            SlackToDeadlineSec = 0.15f, // Below EmergencyPreFacingAbortSlackSec (0.25f)
            PlannedMobility = planned
        };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f));
        var settings = new MechanicsSettings { MobilityPolicy = MobilityExecutionPolicy.Conservative };
        float? lockedFacing = null;

        MobilityFsmSystem.Process(
            ref state,
            in frame,
            in perception,
            in objective,
            in result,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            LatencyBudgetModel.Default,
            default,
            settings,
            controlMove: true,
            isCombatStopped: false,
            sinkSuppressActions: false,
            actuationCoordinator: null,
            combatScheduler: null,
            ref lockedFacing,
            out var mobilityRequestedPreFacing,
            out var holdPositionForPreFacing);

        Assert.False(holdPositionForPreFacing, "Tight survival slack (<0.25s) must abort pre-facing hold and fall back to walking.");
        Assert.False(mobilityRequestedPreFacing);
        Assert.False(state.IsAwaitingPreFacing);
    }

    [Fact]
    public void SprintReservationSystem_NoTtiUptimeCandidate_Requires100msSustainedPlan()
    {
        var state = default(SprintSessionState);
        var stubRoutine = new StubCombatRoutineService();
        var frame = MakeCombatFrame(10_000L, 9964u, JobId.Samurai, JobRole.MeleeDps, Vector3.Zero, bossHitboxRadius: 2.0f, inBossBattle: true);
        var meleeGoal = GoalSpec.CreateMeleeTargetRing(Vector2.Zero, 1.0f, 5.35f);
        var noTtiUptimeResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            WantSprint = false,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            EarliestThreatSec = float.PositiveInfinity,
            SlackToDeadlineSec = float.PositiveInfinity,
            TimeUntilMandatoryMoveSec = float.PositiveInfinity,
            RequiredMoveDistanceYalms = 9.4f,
            TargetPoint = new Vector2(9.4f, 0f)
        };

        // 0. 无有限 TTI（ttiSec=-1/+Inf）近战输出疾跑即使持续 300ms 也必须被拦截（防 T1345 0020 误交疾跑）。
        SprintReservationSystem.Update(
            ref state, in frame, in noTtiUptimeResult, in meleeGoal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.0f, nowMs: 10_000L,
            inCombat: true, isTurretMode: false, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: Vector2.Zero, combatRoutine: stubRoutine);
        SprintReservationSystem.Update(
            ref state, in frame, in noTtiUptimeResult, in meleeGoal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.30f, nowMs: 10_300L,
            inCombat: true, isTurretMode: false, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: Vector2.Zero, combatRoutine: stubRoutine);
        Assert.Empty(stubRoutine.SubmittedRequests);

        // 1. 有限迫近威胁的 UptimeOptimization 需要 250ms 稳定落点才提交疾跑。
        var finiteUptimeResult = noTtiUptimeResult with
        {
            EarliestThreatSec = 13.0f,
            SlackToDeadlineSec = 1.5f,
            TimeUntilMandatoryMoveSec = 2.5f
        };
        SprintReservationSystem.Update(
            ref state, in frame, in finiteUptimeResult, in meleeGoal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.40f, nowMs: 10_400L,
            inCombat: true, isTurretMode: false, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: Vector2.Zero, combatRoutine: stubRoutine);
        Assert.Empty(stubRoutine.SubmittedRequests);

        // Frame 2 (120ms elapsed < 250ms): still debounced.
        SprintReservationSystem.Update(
            ref state, in frame, in finiteUptimeResult, in meleeGoal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.52f, nowMs: 10_520L,
            inCombat: true, isTurretMode: false, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: Vector2.Zero, combatRoutine: stubRoutine);
        Assert.Empty(stubRoutine.SubmittedRequests);

        // Frame 3 (260ms >= 250ms sustained): submits UptimeOptimization Sprint.
        SprintReservationSystem.Update(
            ref state, in frame, in finiteUptimeResult, in meleeGoal,
            goalIsMandatory: false, sinkWantSprint: false, sinkSuppressActions: false,
            ReadOnlySpan<TrajectorySegment>.Empty, nowSec: 10.66f, nowMs: 10_660L,
            inCombat: true, isTurretMode: false, isCombatPaused: false,
            autoSprintEnabled: true, sprintAllowed: true, takeoverActive: true,
            isDelayingMobility: false, isMobilityReEngageOnly: false, isCombatRangeApproach: false,
            isSoftChoreographyDrift: false, hasTimelineOrStrategySprintReserve: false,
            playerXZ: Vector2.Zero, combatRoutine: stubRoutine);
        Assert.Single(stubRoutine.SubmittedRequests);
        Assert.Equal(SprintSchedulePriority.UptimeOptimization, stubRoutine.SubmittedRequests[0].Priority);
    }

    public void Dispose()
    {
        TryDeleteDir(_rootDir);
        TryDeleteDir(_scriptCacheDir);
    }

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

    private static CombatFrame MakeCombatFrame(
        long sampledAtMs,
        uint territoryId,
        JobId jobId,
        JobRole role,
        Vector3 playerPos,
        float bossHitboxRadius,
        bool inBossBattle,
        bool isBoss = true,
        ActionStateSnapshot[]? actionStates = null)
    {
        var enemy = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, bossHitboxRadius, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = isBoss
        };
        var gauge = jobId == JobId.Samurai
            ? new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None) }
            : default;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                DutyState = DutyState.InProgress,
                InCombat = true,
                InBossBattle = inBossBattle,
                IsDutyStarted = true,
                IsDungeon = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot(
                PlayerId, jobId, 100, playerPos, MathF.PI,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            {
                Role = role,
                HitboxRadiusYalms = 0.5f,
                CurrentTargetObjectId = BossId
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { enemy },
            ActionStates = actionStates ?? Array.Empty<ActionStateSnapshot>(),
            JobGauge = gauge
        };
    }

    private void WriteBoundedBossDuty(uint territoryId, string dutyKey, bool includeDistantHazard)
    {
        var emitBody = includeDistantHazard
            ? "sink.SubmitHazard(HazardSpec.Circle(new Vector2(0f, -14f), 2.5f, world.NowSec, world.NowSec + 5.0f, id: 8801u));"
            : string.Empty;
        WriteBoundedBossDutyWithBody(territoryId, dutyKey, emitBody);
    }

    private void WriteBoundedBossDutyWithBody(uint territoryId, string dutyKey, string emitBody, string? arenaBoundsExpr = null)
    {
        var arenaExpr = arenaBoundsExpr ?? "ArenaBoundsSpec.Rect(Vector2.Zero, 16f, 16f)";
        var scriptDir = Path.Combine(_rootDir, "scripts", dutyKey);
        Directory.CreateDirectory(scriptDir);
        var manifestDir = Path.Combine(_rootDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        var manifestPath = Path.Combine(manifestDir, "manifest.json");
        var entries = new List<DutyManifestEntry>();
        if (File.Exists(manifestPath))
        {
            var existing = JsonSerializer.Deserialize<DutyManifest>(File.ReadAllText(manifestPath));
            if (existing?.Entries is not null)
                entries.AddRange(existing.Entries);
        }
        entries.Add(new DutyManifestEntry
        {
            DutyKey = dutyKey,
            TerritoryId = territoryId,
            HasCustomScript = true,
            ScriptDirectory = $"scripts/{dutyKey}"
        });
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(new DutyManifest { Entries = entries }));

        var className = "TestDuty_" + territoryId;
        File.WriteAllText(Path.Combine(scriptDir, $"{className}.cs"), $$"""
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace TestWave2ApproachScripts;

            public sealed class {{className}} : EncounterModule, IEncounterScript
            {
                public string DutyKey => "{{dutyKey}}";
                public uint TerritoryId => {{territoryId}}u;

                public {{className}}() : base({{arenaExpr}}) => RegisterComponents();
                protected override void OnInitializeComponents() => RegisterComponents();
                private void RegisterComponents() => ActivatePersistentComponent(new Emitter(this));

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class Emitter(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset() { }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        {{emitBody}}
                    }
                }
            }
            """);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MeleeReEngage_TucksPastOuterEdgeIntoComfortDepthAndStopsCleanly(bool includeDistantHazard)
    {
        var territoryId = includeDistantHazard ? 9982u : 9981u;
        var dutyKey = includeDistantHazard ? "w2_issue399_tuck_avoidance" : "w2_issue399_tuck_calm";
        WriteBoundedBossDuty(territoryId, dutyKey, includeDistantHazard);

        const float bossHitbox = 2.85f;
        const float playerHitbox = 0.5f;
        var startZ = bossHitbox + playerHitbox + 10.0f;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, startZ),
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation, new MacroNavexController(navigation), new MacroNavexController(navigation));
        var sampler = new RollingPatchSampler(navigation, new RollingWalkablePatch());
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
        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            new MockMemApiDuty(world),
            new MacroNavexController(navigation),
            host.ObjectTable,
            world.Clock,
            combatPositioning: new CombatPositioningController(),
            dutyContextSource: new StubDutyContextSource(),
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        var minHitboxDist = float.PositiveInfinity;
        for (var tick = 0; tick < 80; tick++)
        {
            var frame = MakeCombatFrame(
                sampledAtMs: 20_000L + (tick * 50L),
                territoryId: territoryId,
                jobId: JobId.Ninja,
                role: JobRole.MeleeDps,
                playerPos: world.Player.PositionYalms,
                bossHitboxRadius: bossHitbox,
                inBossBattle: true,
                actionStates: []);

            mechanics.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            service.OnFrameworkUpdate();
            world.Advance(50);

            var hd = Vector2.Distance(new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z), Vector2.Zero) - bossHitbox - playerHitbox;
            if (hd < minHitboxDist)
                minHitboxDist = hd;
        }

        Assert.True(minHitboxDist <= 2.50f, $"Expected melee re-engage (hazard={includeDistantHazard}) to tuck <= 2.50y, reached {minHitboxDist:F3}y.");
        Assert.False(mechanics.LatestMicroRequest.IsActive, $"Expected movement to settle cleanly after tucking in, ended at {world.Player.PositionYalms}.");
    }

    [Fact]
    public void MeleeReEngage_ReleasesTuckLatchWhenBossCenteredHazardBlocksInnerRing()
    {
        const uint territoryId = 9983u;
        const string dutyKey = "w2_issue399_tuck_safety_release";
        // Boss hitbox 2.85 + player hitbox 0.50 = 3.35; 危险圆半径 5.55f（距 2.40y 内收点 5.75f 仅 0.20y < 0.25y SafetyMarginYalms）。
        WriteBoundedBossDutyWithBody(
            territoryId,
            dutyKey,
            "sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5.55f, world.NowSec, world.NowSec + 10.0f, id: 8899u));");

        const float bossHitbox = 2.85f;
        const float playerHitbox = 0.5f;
        var startZ = bossHitbox + playerHitbox + 2.80f;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, startZ),
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation, new MacroNavexController(navigation), new MacroNavexController(navigation));
        var sampler = new RollingPatchSampler(navigation, new RollingWalkablePatch());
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
        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            new MockMemApiDuty(world),
            new MacroNavexController(navigation),
            host.ObjectTable,
            world.Clock,
            combatPositioning: new CombatPositioningController(),
            dutyContextSource: new StubDutyContextSource(),
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        // 先在攻击环外（3.20y）一帧触发内收锁存，再移至 2.80y 安全边缘验证危险阻挡内收点时立即解除锁存。
        var outerFrame = MakeCombatFrame(
            sampledAtMs: 30_000L,
            territoryId: territoryId,
            jobId: JobId.Ninja,
            role: JobRole.MeleeDps,
            playerPos: new Vector3(0f, 0f, bossHitbox + playerHitbox + 3.20f),
            bossHitboxRadius: bossHitbox,
            inBossBattle: true,
            actionStates: []);
        mechanics.OnCombatFrame(in outerFrame, isCombatPaused: false, isCombatStopped: false);

        var edgeFrame = MakeCombatFrame(
            sampledAtMs: 30_050L,
            territoryId: territoryId,
            jobId: JobId.Ninja,
            role: JobRole.MeleeDps,
            playerPos: world.Player.PositionYalms,
            bossHitboxRadius: bossHitbox,
            inBossBattle: true,
            actionStates: []);
        mechanics.OnCombatFrame(in edgeFrame, isCombatPaused: false, isCombatStopped: false);
        service.OnFrameworkUpdate();

        Assert.False(mechanics.LatestMicroRequest.IsActive && mechanics.LatestMicroRequest.TargetPoint3D.Z < bossHitbox + playerHitbox + 2.65f,
            $"Expected tuck latch to release when hazard blocks inner ring, got microReq={mechanics.LatestMicroRequest.IsActive} target={mechanics.LatestMicroRequest.TargetPoint3D}");
    }

    [Fact]
    public void MeleeReEngage_ReleasesTuckLatchWhenCenterHoleBlocksInnerRingWithoutHazards()
    {
        const uint territoryId = 9984u;
        const string dutyKey = "w2_tuck_unwalkable_release";
        // Boss hitbox 2.85 + player hitbox 0.50 = 3.35；中心洞半径 5.45f（加 0.50f 边缘内缩 => 阻断半径 5.95f）。
        // 玩家在 2.80y（6.15f）可通行，而 2.40y 内收点（5.75f）落在洞内不可通行；且无任何活跃危险。
        WriteBoundedBossDutyWithBody(
            territoryId,
            dutyKey,
            string.Empty,
            arenaBoundsExpr: "ArenaBoundsSpec.CustomDiff(Vector2.Zero, 16f, 0f, Vector2.Zero, 5.45f)");

        const float bossHitbox = 2.85f;
        const float playerHitbox = 0.5f;
        var startZ = bossHitbox + playerHitbox + 2.80f;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 0f, startZ),
            FacingRadians = MathF.PI,
            IsDead = false
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.AutoSprintEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _rootDir;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation, new MacroNavexController(navigation), new MacroNavexController(navigation));
        var sampler = new RollingPatchSampler(navigation, new RollingWalkablePatch());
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
        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            mechanics,
            new StubMacroSource(),
            new MockMemApiDuty(world),
            new MacroNavexController(navigation),
            host.ObjectTable,
            world.Clock,
            combatPositioning: new CombatPositioningController(),
            dutyContextSource: new StubDutyContextSource(),
            mechanicsCoordinator: mechanics,
            navigation: navigation);

        // 先在攻击环外（3.20y）一帧触发内收锁存，再移至 2.80y 安全边缘验证无危险时因内收点不可通行立即解除锁存。
        var outerFrame = MakeCombatFrame(
            sampledAtMs: 40_000L,
            territoryId: territoryId,
            jobId: JobId.Ninja,
            role: JobRole.MeleeDps,
            playerPos: new Vector3(0f, 0f, bossHitbox + playerHitbox + 3.20f),
            bossHitboxRadius: bossHitbox,
            inBossBattle: true,
            actionStates: []);
        mechanics.OnCombatFrame(in outerFrame, isCombatPaused: false, isCombatStopped: false);

        var edgeFrame = MakeCombatFrame(
            sampledAtMs: 40_050L,
            territoryId: territoryId,
            jobId: JobId.Ninja,
            role: JobRole.MeleeDps,
            playerPos: world.Player.PositionYalms,
            bossHitboxRadius: bossHitbox,
            inBossBattle: true,
            actionStates: []);
        mechanics.OnCombatFrame(in edgeFrame, isCombatPaused: false, isCombatStopped: false);
        service.OnFrameworkUpdate();

        Assert.False(mechanics.LatestMicroRequest.IsActive && mechanics.LatestMicroRequest.TargetPoint3D.Z < bossHitbox + playerHitbox + 2.65f,
            $"Expected tuck latch to release when center hole blocks inner ring, got microReq={mechanics.LatestMicroRequest.IsActive} target={mechanics.LatestMicroRequest.TargetPoint3D}");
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
            // Ignore transient temp cleanup failures.
        }
    }
}

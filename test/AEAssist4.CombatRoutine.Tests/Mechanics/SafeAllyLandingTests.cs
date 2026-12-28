using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Viper;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Landing on a safe ally completes the current escape without masking the next mechanic.</summary>
public sealed class SafeAllyLandingTests
{
    private const uint Territory = 1292;
    private const ulong Player = 1;
    private const ulong Ally = 2;
    private const ulong Boss = 3;
    private const ulong Sphere = 4;
    private static readonly Vector3 AllyPosition = new(273.671f, 0f, 12.314f);

    [Theory]
    [InlineData(false, JobId.BlackMage)]
    [InlineData(true, JobId.BlackMage)]
    [InlineData(false, JobId.Viper)]
    [InlineData(true, JobId.Viper)]
    public void MesoTerminal_AllyLandingReleasesWalkAndTheNextSprayRestartsAvoidance(bool asyncSolver, JobId job)
    {
        var viper = job == JobId.Viper;
        var role = viper ? JobRole.MeleeDps : JobRole.MagicDps;
        var action = viper ? 34646u : 155u;
        var landingMs = viper ? 80_347 : 79_321;
        var landing = viper ? new Vector3(273.357f, 0f, 12.703f) : new Vector3(273.257f, 0f, 12.595f);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = asyncSolver;
        config.Mechanics.CustomDutiesDirectory = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties");
        var clock = new FixedClock();
        using var host = new EncounterHost(config, computeClock: clock);
        Assert.True(host.PrewarmTerritoryForReplay(Territory, TimeSpan.FromSeconds(30)));
        var channel = new MechanicsWorldHintsChannel();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config, host, new AutoHazardSensor(new MockMemApiData()), dispatcher, channel, new MechanicsUnplannedHitTracker());

        // Shrink the arena and place the two large western and two small eastern spheres.
        var approach = new Vector3(255.405f, 0f, 24.728f);
        Tick(78_521, approach,
            new(CombatEventKind.MapEffect, 0, 0x00020001, 78_521, 1, 1, AuxiliaryValue: 0x04),
            new(CombatEventKind.MapEffect, 0, 0x00020001, 78_521, 1, 2, AuxiliaryValue: 0x0B),
            new(CombatEventKind.MapEffect, 0, 0x00020001, 78_521, 1, 3, AuxiliaryValue: 0x0D),
            new(CombatEventKind.MapEffect, 0, 0x00020001, 78_521, 1, 4, AuxiliaryValue: 0x10),
            new(CombatEventKind.MapEffect, 0, 0x00020001, 78_521, 1, 5, AuxiliaryValue: 0x12),
            new(CombatEventKind.CastStarted, Sphere, 43806, 78_521, 1, 6));

        var hints = channel.LatestOutput.WorldHints;
        var mobility = hints.CasterMobility;
        Assert.Equal(4, coordinator.LastHazardCount);
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Assert.Equal(MechanicsTakeoverReason.HazardAvoidance, coordinator.LastTakeoverReason);
        if (viper)
        {
            Assert.Null(coordinator.LastMobilityRequest);
            Tick(79_547, new Vector3(261.699f, 0f, 27.125f));
            Assert.True(coordinator.LatestMicroRequest.IsActive);
            var request = coordinator.LastMobilityRequest;
            Assert.NotNull(request);
            Assert.Equal(action, request.Value.ActionId);
            Assert.Equal(Ally, request.Value.TargetObjectId);
            Assert.False(request.Value.IsSurvivalMandatory);
            Assert.True(request.Value.RequiresFreeWeave);
            Assert.Equal(1, request.Value.MinChargesToReserve);
            Assert.True(Vector2.Distance(new(landing.X, landing.Z), coordinator.LastPlannedMobility.LandingPosXZ) < 0.01f);
        }
        else
        {
            Assert.True(hints.MovementPlan.SegmentCount > 0);
            Assert.Equal(CasterMovementRegime.PlannedInstant, mobility.Regime);
            Assert.True((hints.MovementPlan.GetSegment(0).Flags & MovementSegmentFlags.ContinuousRequired) != 0);
            var walkTarget = coordinator.PlannerRuntime.LastResult.TargetPoint;
            Assert.True(Vector2.Distance(walkTarget, new Vector2(AllyPosition.X, AllyPosition.Z)) > 12f);
            Assert.True(mobility.IsTeleportLandingSafe);
            Assert.Equal(Ally, mobility.RecommendedTeleportAllyObjectId);
            Assert.True(mobility.TeleportGainYalms >= 8f);
        }

        // Keep a live walking plan within the guard's 150 ms window at landing.
        Tick(landingMs - 100, viper ? new Vector3(266.76f, 0f, 29.05f) : new Vector3(259.331f, 0f, 26.223f));
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Tick(landingMs, landing, new CombatEvent(CombatEventKind.ActionEffect, Player, action, landingMs, 1, 7, Ally));
        AssertReleased();
        Tick(landingMs + 100, landing);
        AssertReleased();

        Tick(83_208, landing, new CombatEvent(CombatEventKind.CastFinished, Sphere, 43806, 83_208, 1, 8));
        Tick(93_305, landing, new CombatEvent(CombatEventKind.CastStarted, Boss, 43802, 93_305, 1, 9));
        Assert.Equal(MechanicsTakeoverReason.HazardAvoidance, coordinator.LastTakeoverReason);
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Assert.True(coordinator.LatestMicroRequest.TargetPoint3D.Z < 12f);

        void AssertReleased()
        {
            Assert.Equal(4, coordinator.LastHazardCount);
            Assert.False(coordinator.LastTakeoverActive);
            Assert.False(coordinator.LatestMicroRequest.IsActive);
            Assert.Null(coordinator.LastMobilityRequest);
            Assert.Equal(0UL, channel.LatestOutput.WorldHints.CasterMobility.RecommendedTeleportAllyObjectId);
        }

        void Tick(long now, Vector3 position, params CombatEvent[] events)
        {
            var boss = new EntitySnapshot(Boss, 18575, CombatEntityCategory.Hostile, new Vector3(270f, 0f, 12f), 2.72f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, Player) { IsBoss = true };
            if (now >= 93_305)
                boss = boss with { IsCasting = true, CastActionId = 43802, CastRemainingMs = 4970, CastLocation = boss.PositionYalms };
            var sphere = new EntitySnapshot(Sphere, 0, CombatEntityCategory.Hostile, new Vector3(280f, 0f, 2f), 0f, 0f,
                false, true, 43806, 83_208 - now, false, true, false, true, 1, 1, 0, 0, null);
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(now, Territory, 1),
                Encounter = new EncounterSnapshot { TerritoryId = Territory, DutyState = DutyState.InProgress, InCombat = true },
                Player = new PlayerSnapshot(Player, job, 100, position, 0f, 100_000, 100_000, 10_000, 10_000, InCombat: true, IsDead: false)
                    { Role = role },
                Party = new PartyMemberSnapshot[]
                {
                    new(1, Player, job, 100, 100_000, 100_000, 10_000, 10_000, false)
                        { Role = role, PositionYalms = position, IsTargetable = true },
                    new(2, Ally, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, false)
                        { Role = JobRole.Healer, PositionYalms = AllyPosition, IsTargetable = true, HitboxRadiusYalms = 0.5f }
                },
                ActionStates = viper ? new ActionStateSnapshot[]
                {
                    new(ViperActions.Slither.Key, Availability.Available, action, action, true, true,
                        30_000, 0, 3, 3, 0, 0, 800, null, 20f, ActionTargetCompatibility.Hostile, true, true)
                } : Array.Empty<ActionStateSnapshot>(),
                CurrentTarget = new CurrentTargetSnapshot(Boss),
                Entities = now < 83_208 ? new[] { boss, sphere } : new[] { boss },
                Events = new CombatEventBatch(now - 16, now, new EventLoss(EventLossKind.Complete, null), events)
            };
            coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        }
    }

    [Theory]
    [InlineData(JobId.BlackMage, 155u)]
    [InlineData(JobId.Viper, 34646u)]
    public void Thordan_LiveValidationAllowsExitingIceOnlyTowardASafePartyMember(JobId job, uint action)
    {
        var start = new Vector3(21.298f, 0f, -2.147f);
        var safe = new Vector3(4.501f, 0f, -8.560f);
        var covered = new Vector3(22.661f, 0f, 5.355f);
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = job, Level = 60, PositionYalms = start,
            Role = job == JobId.Viper ? JobRole.MeleeDps : JobRole.MagicDps
        });
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 437, InCombat = true, DutyState = DutyState.InProgress, IsPvp = false
        });
        world.DeclareRange([SimulatedActionSpec.Ogcd(action, recastMs: 30_000, rangeYalms: job == JobId.Viper ? 20 : 25)]);
        world.SetParty([Member(2, 60, safe), Member(3, 61, covered), Member(4, 62, new(5.081f, 0f, -14.633f))]);
        world.SetEntities([
            new(CombatRoutineServiceFixture.Enemy(90, 4211) with
                { IsBoss = true, IsTargetable = false, PositionYalms = new(-0.015f, 0f, -19.028f) }, "Thordan"),
            new(CombatRoutineServiceFixture.Enemy(91, 100) with { PositionYalms = safe }, "Enemy"),
            new(CombatRoutineServiceFixture.Member(60, 0) with { PositionYalms = safe, HitboxRadiusYalms = 0.5f }, "Ally"),
            Ice(100, start), Ice(101, new(22.803f, 0f, 5.362f)),
            Ice(102, new(-10.611f, 0f, 18.009f)), Ice(103, new(-16.573f, 0f, 7.695f))
        ]);

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties");
        var clock = new FixedClock();
        using var host = new EncounterHost(config, computeClock: clock);
        Assert.True(host.PrewarmTerritoryForReplay(437, TimeSpan.FromSeconds(30)));
        var channel = new MechanicsWorldHintsChannel();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config, host, new AutoHazardSensor(new MockMemApiData()), dispatcher, channel, new MechanicsUnplannedHitTracker());
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(world, auras, CombatRoutineServiceStubs.Client(), world, config,
            CombatRoutineServiceStubs.PluginInterface(), new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras),
            worldHintsProvider: new CompositeWorldHintsProvider(channel, fallbackProvider: null), frameConsumers: [coordinator]);
        service.IsEnabled = true;
        var bindings = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), bindings, new RecordingInput(), new HotkeyCapture());
        world.Advance(100);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), bindings);

        Assert.Equal(4, coordinator.LastHazardCount);
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Assert.Equal(Contracts.ErrorCode.None, Validate(60));
        Assert.Equal(Contracts.ErrorCode.None, Validate(62));
        Assert.Equal(Contracts.ErrorCode.ActionUnavailable, Validate(61));
        if (job == JobId.BlackMage)
        {
            // ACR-emitted Aetherial Manipulation (non-mechanic ActionKey) must also allow exiting ice toward a safe party member.
            InstallFriendlyOgcdRotation(service, JobId.BlackMage, new("aetherial-manipulation"), action);
            world.Advance(16);
            service.ProcessFrame(hotkeys, new TimelineInterpreter(), bindings);
            var acrSafe = new ActionIntent(new("aetherial-manipulation"), Contracts.ActionKind.Ogcd, ActionLane.Ogcd,
                ActionTarget.ForObjectId(60));
            Assert.Equal(Contracts.ErrorCode.None, ValidateRaw(acrSafe, 60));
            Assert.Equal(Contracts.ErrorCode.ActionUnavailable, ValidateRaw(acrSafe with { Target = ActionTarget.ForObjectId(61) }, 61));
        }
        if (job == JobId.Viper)
            Assert.Equal(Contracts.ErrorCode.ActionUnavailable, Validate(91));

        Contracts.ErrorCode Validate(ulong targetId)
        {
            var intent = new ActionIntent(new($"host.mechanic-action.{action}"), Contracts.ActionKind.Ogcd, ActionLane.Ogcd,
                ActionTarget.ForObjectId(targetId), Source: MobilityScheduleRequest.DefaultMechanicsSource);
            return ((IActionExecutionHost)service).ValidateLive(intent, action, ResolvedActionTarget.ForObjectId(targetId));
        }

        Contracts.ErrorCode ValidateRaw(ActionIntent intent, ulong targetId)
        {
            var resolved = ResolvedActionTarget.ForObjectId(targetId);
            return ((IActionExecutionHost)service).ValidateLive(intent, action, resolved);
        }

        static PartyMemberSnapshot Member(byte slot, ulong id, Vector3 position) =>
            new(slot, id, JobId.WhiteMage, 60, 10_000, 10_000, 10_000, 10_000, false)
                { Role = JobRole.Healer, PositionYalms = position, IsTargetable = true, HitboxRadiusYalms = 0.5f };

        static SimEntity Ice(ulong id, Vector3 position) =>
            new(CombatRoutineServiceFixture.Friendly(id, 2004777) with
                { PositionYalms = position, IsTargetable = false, ObjectKind = EntityObjectKind.EventObj, EventState = 0 }, "Ice");
    }

    [Fact]
    public void AsyncLandingOnSafeAllyAlongCommittedWalkLineReleasesWalkImmediately()
    {
        var guard = new SyncRealtimeGuard();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 22f, 22f));
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 8f, 14f, 15f);
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = 10_000L,
            SolvedAtSec = 10f,
            CommitAtSec = 10f,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            TargetPointXZ = new Vector2(18f, 0f),
            NextWaypointXZ = new Vector2(18f, 0f),
            SegmentCount = 1
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(18f, 0f),
            ArriveAtSec = 13f,
            DepartAtSec = 13f,
            MoveMode = TrajectoryMoveMode.Run
        };
        Assert.True(guard.AdoptSyncPlan(plan, currentEpoch: 1UL));

        // 100 ms later (within the 150 ms staleness window), the player dashed directly onto a safe ally at (12, 0)
        // lying right along the walk segment (0,0) -> (18,0). Forward jump > 1.4y must trigger TrackingDeviationFallback.
        var input = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 10_100L,
            NowSec = 10.1f,
            SelfPositionXZ = new Vector2(12f, 0f),
            MoveSpeedYalmsPerSec = 6f,
            LatencyBudget = LatencyBudgetModel.Default,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SolverConfig = SolverConfig.CasterTurret,
            SkipReflexSolve = true
        };
        var decision = guard.Evaluate(in input, [hazard], []);
        Assert.Equal(RealtimeGuardReason.TrackingDeviationFallback, decision.Reason);
        Assert.True(decision.GuardFallbackActive);
        Assert.False(decision.NeedsMove);
    }

    private static void InstallFriendlyOgcdRotation(CombatRoutineService service, JobId job, ActionCatalogKey key, uint actionId)
    {
        var sessionKey = PackageSessionKey.Create("ally-escape-live-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(key, Contracts.ActionKind.Ogcd, actionId, ActionTargetCompatibility.Friendly, false)
        ]);
        ResolverCallback resolve = (_, _) => ResolverResult.NoDecision;
        var frozen = Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Ogcd, "noop", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("ally.escape.test"), new RotationId("ally.escape.test.rot")),
            "ally-escape-test", "test", [job], 1, 100, "Combat",
            ResolverRegistrations: frozen.Resolvers, ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
                { ["Ogcd:noop"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var emptyUi = new RotationUi([], [], []);
        IReadOnlyDictionary<string, SettingValue> emptySettings = new Dictionary<string, SettingValue>();
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => method.Name switch
        {
            $"get_{nameof(IRotationUiSession.Definition)}" => emptyUi,
            $"get_{nameof(IRotationUiSession.ContractSettings)}" => emptySettings,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("ally-escape-test", "ally-escape-test.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private sealed class FixedClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0;
    }
}

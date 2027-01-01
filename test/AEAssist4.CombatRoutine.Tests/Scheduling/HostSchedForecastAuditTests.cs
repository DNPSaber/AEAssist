using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.Jobs;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>宿主调度、预报缓存/时基、候选退避与起步锁存回归测试（4.1.1 / 4.1.5 / 4.2.1–4.2.3 / 4.2.5）。</summary>
public sealed class HostSchedForecastAuditTests
{
    private const ulong EnemyId = 23UL;

    // 4.1.1：生产路径 CombatRoutineService.ProcessFrame 传入真实 GCD 排队延迟，100ms 放行、101ms 拦截。
    [Theory]
    [InlineData(100f, 100L, true)]
    [InlineData(101f, 101L, false)]
    public void StartDelayMs_ProductionPathApplies100And101msGcdQueueBoundary(
        float gcdRemainingMs,
        long expectedStartDelayMs,
        bool expectSubmitted)
    {
        const uint castSpellId = 16507u;
        var spellKey = new ActionCatalogKey("audit.cast");
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            IsMoving = false
        });
        world.SetEntities([
            new SimEntity(
                new EntitySnapshot(
                    ObjectId: EnemyId,
                    DataId: 1001u,
                    Category: CombatEntityCategory.Hostile,
                    PositionYalms: new Vector3(10f, 0f, 0f),
                    HitboxRadiusYalms: 1f,
                    FacingRadians: MathF.PI,
                    IsMoving: false,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsTargetable: true,
                    IsHostile: true,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: 1000,
                    MaxHp: 1000,
                    CurrentMp: null,
                    MaxMp: null,
                    CurrentTargetObjectId: world.Player.ObjectId)
                { IsBoss = true },
                "Boss")
        ]);
        world.SetCurrentTarget(EnemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(castSpellId, castMs: 1_350, rangeYalms: 25f) with { Level = 1 }]);

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.GetCooldownMs) => gcdRemainingMs,
            nameof(IMemApiAction.GetRemainingGCDMs) => gcdRemainingMs,
            nameof(IMemApiAction.CanQueueGcd) => true,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.GetCastTimeMs) => 1_350L,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.TryUseAction) => ActionUseResult.Success,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        var hints = new FixedWorldHintsProvider(new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, MaxStationaryMs = 1_000L, MaxCastTimeMs = 1_500L }));
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras),
            worldHintsProvider: hints);
        service.IsEnabled = true;

        var catalog = new ActionCatalog([
            new ActionCatalogEntry(spellKey, ContractActionKind.Gcd, castSpellId, ActionTargetCompatibility.Hostile, false)
        ]);
        var sessionKey = PackageSessionKey.Create("audit-start-delay-" + Guid.NewGuid().ToString("N"));
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, static () => { });
        ResolverCallback resolveGcd = (_, _) => ResolverResult.Execute(
            new ActionIntent(spellKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "audit"));
        var frozen = Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "gcd", resolveGcd)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("test.audit.delay"), new RotationId("main")),
            "AuditDelay",
            "Tests",
            [JobId.BlackMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:gcd"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolveGcd)
            },
            Commands = new(StringComparer.Ordinal),
            Plans = new(StringComparer.Ordinal)
        };
        using var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => method.Name switch
        {
            "get_Definition" => RotationUi.Empty,
            "get_ContractSettings" => new Dictionary<string, SettingValue>(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("audit-delay", "audit-delay.dll", proxy, ui, metadata.Identity, sessionKey));

        var dispatcher = new NoOpDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        var snapshot = service.Snapshot;
        Assert.Equal(expectedStartDelayMs, snapshot.HostState.StartDelayMs);
        if (expectSubmitted)
            Assert.NotEmpty(snapshot.Attempts);
        else
            Assert.Empty(snapshot.Attempts);
    }

    [Fact]
    public void JobDashPreservesScheduledMobilityAndForwardsItsOwnTerminal()
    {
        const uint dashId = 7386u;
        var future = new MobilityScheduleRequest(dashId, MobilityTier.Tier1Conditional,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Aggressive,
            EarliestMs: 900L, PonrMs: 1_000L, DeadlineMs: 2_000L, TargetObjectId: EnemyId);
        var (scheduler, _, rotation, source) = StartMobilityFrame(dashId, future);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(attempt.Id, source.Tracked);
        Assert.Equal(future, scheduler.PendingScheduledMobility);
        Assert.Empty(source.Confirmed);
        scheduler.Stop(rotation, scheduler.LastFrame with { Header = new CombatFrameHeader(150, scheduler.LastFrame.Header.TerritoryId, 1UL) });
        var terminal = Assert.Single(source.Terminals);
        Assert.Equal(attempt.Id, terminal.Attempt);
        Assert.Equal(ActionAttemptState.Cancelled, terminal.State);
    }

    private static (CombatScheduler Scheduler, SimpleExecutionHost Host, StubRotation Rotation, FakeMobilitySource Source) StartMobilityFrame(
        uint dashId, MobilityScheduleRequest? future = null)
    {
        var source = new FakeMobilitySource(future ?? new MobilityScheduleRequest(
            ActionId: dashId,
            Tier: MobilityTier.Tier1Conditional,
            Usage: MobilityUsageFlags.ReEngage,
            Policy: MobilityExecutionPolicy.Aggressive,
            EarliestMs: 0L,
            PonrMs: 1_000L,
            DeadlineMs: 2_000L,
            TargetObjectId: EnemyId,
            IsSurvivalMandatory: true,
            AnimationLockMs: 600));
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings(),
            aoeActions: null,
            onMechanicActionSubmitted: new FakeMobilitySource(null).RejectDutyAction,
            mobilitySource: source);
        var host = new SimpleExecutionHost();
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(new ActionCatalogKey($"action-{dashId}"), ContractActionKind.Ogcd, dashId, ActionTargetCompatibility.Hostile, false)
        ]);
        var rotation = new StubRotation(catalog);

        if (future is not null)
            Assert.True(scheduler.RequestUtility(Intent(dashId)).Succeeded);
        WithFrame(frame =>
        {
            var combatFrame = frame with
            {
                Header = new CombatFrameHeader(100, frame.Header.TerritoryId, 1UL),
                CurrentTarget = new(EnemyId),
                Entities = new[] { MakeEnemyEntity() },
                EntityIndex = default
            };
            scheduler.ExecuteFrame(combatFrame, State(100), host, rotation, true, false);
        }, [], 100);
        return (scheduler, host, rotation, source);
    }

    // 4.1.5（调度挂钩）：已提交的离散位移尝试进入 Rejected/TimedOut/Cancelled 时回调 NotifyMobilityAttemptTerminal 并清除去重锁。
    [Theory]
    [InlineData(ActionAttemptState.Confirmed)]
    [InlineData(ActionAttemptState.Rejected)]
    [InlineData(ActionAttemptState.TimedOut)]
    [InlineData(ActionAttemptState.Cancelled)]
    public void MobilityAttemptTerminal_NotifiesMobilitySourceAndClearsDedupLock(ActionAttemptState terminalState)
    {
        const uint dashId = 25762u;
        var (scheduler, host, rotation, source) = StartMobilityFrame(dashId);

        Assert.Single(source.Confirmed);
        var submittedAttempt = source.Confirmed[0].Attempt;
        var playerActorId = scheduler.Attempts[0].ActorId;
        source.PendingMobilityRequest = null;

        if (terminalState == ActionAttemptState.Cancelled)
        {
            scheduler.Stop(rotation, scheduler.LastFrame with { Header = new CombatFrameHeader(150, scheduler.LastFrame.Header.TerritoryId, 1UL) });
        }
        else
        {
            var settleMs = terminalState == ActionAttemptState.TimedOut ? 4_000L : 150L;
            CombatEvent[] terminalEvents = terminalState switch
            {
                ActionAttemptState.Rejected => [new(CombatEventKind.ActionRejected, playerActorId, dashId, 150L, 1, 1UL, ErrorCode: ContractErrorCode.ActionUnavailable)],
                ActionAttemptState.Confirmed => [new(CombatEventKind.ActionEffect, playerActorId, dashId, 150L, 1, 1UL, EnemyId)],
                _ => []
            };
            WithFrame(frame =>
            {
                var combatFrame = frame with
                {
                    Header = new CombatFrameHeader(settleMs, frame.Header.TerritoryId, 1UL),
                    CurrentTarget = new(EnemyId),
                    Entities = new[] { MakeEnemyEntity() },
                    EntityIndex = default
                };
                scheduler.ExecuteFrame(combatFrame, State(settleMs), host, rotation, true, false);
            }, terminalEvents, settleMs);
        }

        var terminal = Assert.Single(source.Terminals);
        Assert.Equal(submittedAttempt, terminal.Attempt);
        Assert.Equal(terminalState, terminal.State);
    }

    // 4.2.1：DowntimeAtMs 使用 CombatElapsedMs 时基，不受单调时钟 sampledAtMs 偏移影响。
    [Fact]
    public void EncounterForecastSourceCollector_UsesCombatElapsedMsNotSampledAtMsForDowntimeForecast()
    {
        var schedule = MinimalSchedule("p1");
        var phaseState = new TimelinePhaseState("p1", 15_000, 0);
        var downtime = new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = 60_000L,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = "p2"
        };

        // 单调时钟 500s，战斗时间 15s，停手在战斗时间 60s（45s 后）：不得误判为立即停手。
        var farFrame = MakeForecastFrame(sampledAtMs: 500_000L, combatElapsedMs: 15_000L);
        var farInput = EncounterForecastSourceCollector.Collect(
            farFrame, schedule, phaseState, 1, downtime, annotation: null, contentRevision: 1, dutyKey: "audit");
        var farView = EncounterForecastProjector.Project(in farInput).View;
        Assert.DoesNotContain(farInput.Windows, w => w.Source == ForecastSourceKind.HpExit);
        Assert.NotEqual(ForecastAnswer.Blocked, farView.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = 0 }).Answer);

        // 单调时钟仍为 500s，战斗时间推进到 57.5s（2.5s 后停手）：正确产生 StartOffsetMs = 2500 的 HpExit 窗。
        var nearFrame = MakeForecastFrame(sampledAtMs: 500_000L, combatElapsedMs: 57_500L);
        var nearInput = EncounterForecastSourceCollector.Collect(
            nearFrame, schedule, new TimelinePhaseState("p1", 57_500, 0), 1, downtime, annotation: null, contentRevision: 1, dutyKey: "audit");
        var hpExit = Assert.Single(nearInput.Windows, w => w.Source == ForecastSourceKind.HpExit);
        Assert.Equal(2_500L, hpExit.StartOffsetMs);
    }

    // 4.2.2：TTL 内现场输入（HoldCasts / downtimeForecast / MaxStationaryMs / 目标可选中）变化必须立即使缓存失效。
    [Fact]
    public void EncounterForecastRuntime_InvalidatesCacheImmediatelyOnLiveFrameOrDowntimeChange()
    {
        var schedule = MinimalSchedule("p1");
        var phaseState = new TimelinePhaseState("p1", 0, 0);
        var runtime = new EncounterForecastRuntime();

        var baseFrame = MakeForecastFrame(sampledAtMs: 1_000L, combatElapsedMs: 1_000L);
        runtime.Resolve(baseFrame, schedule, phaseState, 1, default, null, 1, out _, out _);
        Assert.Equal(1, runtime.BuildCount);
        Assert.Equal(0, runtime.HitCount);

        // 相同输入：命中缓存。
        runtime.Resolve(baseFrame, schedule, phaseState, 1, default, null, 1, out _, out _);
        Assert.Equal(1, runtime.BuildCount);
        Assert.Equal(1, runtime.HitCount);

        // HoldCasts 变化：立即重建并反映 CastHold。
        var holdFrame = baseFrame with { HoldCasts = true };
        runtime.Resolve(holdFrame, schedule, phaseState, 1, default, null, 1, out var holdView, out _);
        Assert.Equal(2, runtime.BuildCount);
        Assert.Equal(ForecastAnswer.Blocked, holdView.CanHardcastAt(holdFrame.Header.SampledAtMs, 1_300));

        // downtimeForecast 变化：立即重建并反映 HpExit。
        var downtime = new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = 3_000L,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = "p2"
        };
        runtime.Resolve(baseFrame, schedule, phaseState, 1, downtime, null, 1, out var dtView, out _);
        Assert.Equal(3, runtime.BuildCount);
        Assert.Equal(ForecastAnswer.Blocked, dtView.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = 3_500 }).Answer);

        // WorldHints.MaxStationaryMs 变化：立即重建。
        var hintsFrame = baseFrame with { WorldHints = new WorldHints { IsAvailable = true, MaxStationaryMs = 500L } };
        runtime.Resolve(hintsFrame, schedule, phaseState, 1, default, null, 1, out _, out _);
        Assert.Equal(4, runtime.BuildCount);

        // 目标 IsTargetable 变化：立即重建。
        var untargetableEntity = baseFrame.Entities.Span[0] with { IsTargetable = false };
        var targetFrame = baseFrame with { Entities = new[] { untargetableEntity } };
        runtime.Resolve(targetFrame, schedule, phaseState, 1, default, null, 1, out _, out _);
        Assert.Equal(5, runtime.BuildCount);

        // CasterMobility 变化：立即重建。
        var casterFrame = baseFrame with
        {
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                CasterMobility = new CasterMobilityHints { Flags = CasterMobilityFlags.IsAvailable, UpcomingMoveDeadlineMs = 2_000 }
            }
        };
        runtime.Resolve(casterFrame, schedule, phaseState, 1, default, null, 1, out _, out _);
        Assert.Equal(6, runtime.BuildCount);
    }

    // 4.2.3：候选路径也须遵循 GCD 拒绝退避，跳过被退避的首选候选并回退到备选候选或后续 resolver。
    [Fact]
    public void ResolverLaneRunner_CandidatePathSkipsDeferredGcdAndFallsBack()
    {
        const uint firstId = 16507u;
        const uint fallbackId = 25797u;
        var catalog = new ActionCatalog([
            new(new("action-16507"), ContractActionKind.Gcd, firstId, ActionTargetCompatibility.Hostile, false),
            new(new("action-25797"), ContractActionKind.Gcd, fallbackId, ActionTargetCompatibility.Hostile, false)
        ]);

        // 场景 A：同一候选键给出 [first, fallback]；first 被拒 3 次（跨 ≥40ms）后跳过 first，选出 fallback。
        var sawGuardDuringBuild = false;
        var proxyTwo = CreateCandidateProxy(catalog, withFallbackResolver: false, (ICombatFrame frame, in DecisionView _, ref CandidateWriter writer) =>
        {
            sawGuardDuringBuild = frame is FrameView { GcdRejections: not null };
            writer.TryAdd(1, new ActionIntent(new("action-16507"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "cand"));
            writer.TryAdd(2, new ActionIntent(new("action-25797"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "cand"));
        }, out var regTwo, out var sesTwo);
        try
        {
            var scheduler = new CombatScheduler();
            var host = new RejectFirstHost(firstId, fallbackId);
            RunCandidateFrame(scheduler, host, proxyTwo, firstId, fallbackId, 100);
            RunCandidateFrame(scheduler, host, proxyTwo, firstId, fallbackId, 125);
            RunCandidateFrame(scheduler, host, proxyTwo, firstId, fallbackId, 150);
            host.RejectFirst = true;
            RunCandidateFrame(scheduler, host, proxyTwo, firstId, fallbackId, 160);

            Assert.True(sawGuardDuringBuild);
            Assert.Equal(fallbackId, Assert.Single(scheduler.Attempts).ActualId);
        }
        finally
        {
            regTwo.Close(sesTwo);
        }

        // 场景 B：候选键只有 [first] 且全部被退避，应继续扫描后续 legacy resolver（fallback）。
        var proxyFallback = CreateCandidateProxy(catalog, withFallbackResolver: true, (ICombatFrame _, in DecisionView _, ref CandidateWriter writer) =>
        {
            writer.TryAdd(1, new ActionIntent(new("action-16507"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "cand"));
        }, out var regFb, out var sesFb);
        try
        {
            var scheduler = new CombatScheduler();
            var host = new RejectFirstHost(firstId, fallbackId);
            RunCandidateFrame(scheduler, host, proxyFallback, firstId, fallbackId, 100);
            RunCandidateFrame(scheduler, host, proxyFallback, firstId, fallbackId, 125);
            RunCandidateFrame(scheduler, host, proxyFallback, firstId, fallbackId, 150);
            RunCandidateFrame(scheduler, host, proxyFallback, firstId, fallbackId, 160);

            Assert.Equal(fallbackId, Assert.Single(scheduler.Attempts).ActualId);
        }
        finally
        {
            regFb.Close(sesFb);
        }
    }

    // 4.2.5：读条 700ms 期间不得消耗 800ms 起步锁存；读条结束后才起算完整 800ms。
    [Fact]
    public void StartLatch_Casting700msDoesNotConsume800msWindow()
    {
        var latch = new MovementStartLatch();
        for (var t = 1_000L; t < 1_700L; t += 100L)
        {
            Assert.False(latch.Evaluate(
                t, active: true, starvationRising: true, movementRequestActive: true,
                requestKey: 7, sessionKey: 1, targetKey: 2,
                manualTakeover: false, arrivedAndReleased: false, isCasting: true));
            Assert.False(latch.IsActive);
            Assert.Equal(0, latch.ArmCount);
        }

        // 读条结束：在 t=1700ms 起算完整 800ms（到期 2500ms）。
        Assert.True(latch.Evaluate(
            1_700L, active: true, starvationRising: true, movementRequestActive: true,
            requestKey: 7, sessionKey: 1, targetKey: 2,
            manualTakeover: false, arrivedAndReleased: false, isCasting: false));
        Assert.True(latch.IsActive);
        Assert.Equal(1_700L, latch.ArmedAtMs);
        Assert.Equal(2_500L, latch.DeadlineMs);
        Assert.Equal(1, latch.ArmCount);

        Assert.True(latch.Evaluate(2_499L, true, true, true, 7, 1, 2, false, false, isCasting: false));
        Assert.False(latch.Evaluate(2_500L, true, true, true, 7, 1, 2, false, false, isCasting: false));
        Assert.Equal(MovementStartLatchRelease.Expired, latch.ReleaseReason);
        Assert.Equal(1, latch.ArmCount);
    }

    private static TimelineSchedule MinimalSchedule(string phaseId) => new(
        lengthMs: 120_000,
        segments: [],
        dotBlacklist: [],
        targets: [],
        burstWindows: [],
        events: [],
        phaseGraph: new TimelinePhaseGraph(
            phaseId,
            [new TimelinePhase(phaseId, null, null, [], [], [], [], false)]));

    private static CombatFrame MakeForecastFrame(long sampledAtMs, long combatElapsedMs) => new()
    {
        Header = new CombatFrameHeader(sampledAtMs, 1323u, 1UL, 0),
        Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, null, null, 10_000, 10_000, 10_000, 10_000)
        {
            PartyPosition = PartyPosition.D4
        },
        CurrentTarget = new CurrentTargetSnapshot(EnemyId),
        Entities = new[]
        {
            new EntitySnapshot(
                ObjectId: EnemyId,
                DataId: 2000u,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(10f, 0f, 0f),
                HitboxRadiusYalms: 1f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 100,
                MaxHp: 100,
                CurrentMp: null,
                MaxMp: null,
                CurrentTargetObjectId: null)
            { IsBoss = true }
        },
        Encounter = new EncounterSnapshot { InCombat = true, CombatElapsedMs = combatElapsedMs, IsPvp = false }
    };

    private static PackageRotationProxy CreateCandidateProxy(
        ActionCatalog catalog,
        bool withFallbackResolver,
        CandidateBuildCallback build,
        out PackageInvocationRegistry registry,
        out PackageSessionKey session)
    {
        registry = new PackageInvocationRegistry();
        session = PackageSessionKey.Create("audit-cand-" + Guid.NewGuid().ToString("N"));
        registry.RegisterSession(session, static () => { });
        var regs = new List<ResolverRegistration> { new("Gcd:main", ResolverLane.Gcd) };
        var resolverIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        {
            ["Gcd:main"] = registry.Register(session, PackageCallbackKind.Resolve, (ResolverCallback)((_, _) => ResolverResult.NoDecision))
        };
        if (withFallbackResolver)
        {
            regs.Add(new("Gcd:fallback", ResolverLane.Gcd));
            resolverIds["Gcd:fallback"] = registry.Register(session, PackageCallbackKind.Resolve,
                (ResolverCallback)((_, _) => ResolverResult.Execute(
                    new ActionIntent(new("action-25797"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "fallback"))));
        }
        var buildIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        {
            ["Gcd:main"] = registry.Register(session, PackageCallbackKind.CandidateBuild, build)
        };
        var acceptedIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        {
            ["Gcd:main"] = registry.Register(session, PackageCallbackKind.CandidateAccepted, (CandidateAcceptedCallback)((in AcceptedCandidate _) => { }))
        };
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("test.audit.cand"), new RotationId("main")),
            "AuditCand",
            "Tests",
            [JobId.BlackMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: regs,
            ActionCatalog: catalog)
        {
            ContractVersion = 3
        };
        var callbacks = new PackageCallbackMap
        {
            Resolvers = resolverIds,
            Commands = new(StringComparer.Ordinal),
            Plans = new(StringComparer.Ordinal),
            CandidateBuilds = buildIds,
            CandidateAccepted = acceptedIds
        };
        return new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
    }

    private static EntitySnapshot MakeEnemyEntity() => new(
        ObjectId: EnemyId,
        DataId: 2000u,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(10f, 0f, 0f),
        HitboxRadiusYalms: 1f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 100,
        MaxHp: 100,
        CurrentMp: null,
        MaxMp: null,
        CurrentTargetObjectId: null)
    { IsBoss = true };

    private static void RunCandidateFrame(
        CombatScheduler scheduler,
        IActionExecutionHost host,
        IRotationCallbackHost rotation,
        uint firstId,
        uint fallbackId,
        long nowMs)
    {
        WithFrame(frame =>
        {
            var combatFrame = frame with
            {
                Header = new CombatFrameHeader(nowMs, frame.Header.TerritoryId, 1UL),
                CurrentTarget = new(EnemyId),
                Entities = new[] { MakeEnemyEntity() },
                EntityIndex = default,
                ActionStates = new[]
                {
                    ReadyAction("action-16507", firstId),
                    ReadyAction("action-25797", fallbackId)
                }
            };
            scheduler.ExecuteFrame(combatFrame, State(nowMs, gcd: 0), host, rotation, true, false);
        }, [], nowMs);
    }

    private static ActionStateSnapshot ReadyAction(string key, uint id) => new(
        new ActionCatalogKey(key), Availability.Available, id, id, true, true, 1_000, 0, 1, 1, 0, 0, 0, 0, 25f,
        ActionTargetCompatibility.Hostile, true, true);

    private sealed class FixedWorldHintsProvider(WorldHintsFrameOutput output) : IWorldHintsProvider
    {
        public bool IsActiveFor(in CombatFrame frame) => true;
        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options) => output;
        public void Reset() { }
    }

    private sealed class NoOpDispatcher : IBindingDispatcher
    {
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null) =>
            new(BindingDispatchOutcome.Unavailable);
    }

    private sealed class FakeMobilitySource(MobilityScheduleRequest? initial) : IMobilityScheduleSource
    {
        public MobilityScheduleRequest? PendingMobilityRequest { get; set; } = initial;
        public bool ShouldCancelPendingMobility => false;
        public List<(uint ActionId, long NowMs, AttemptId Attempt)> Confirmed { get; } = [];
        public List<(AttemptId Attempt, ActionAttemptState State, long NowMs)> Terminals { get; } = [];
        public void RejectDutyAction(uint actionId, long nowMs)
            => Assert.Fail($"Mobility action {actionId} was routed to the duty callback at {nowMs}.");
        public void ConfirmMobilityActionSubmitted(uint actionId, long nowMs, AttemptId attempt) => Confirmed.Add((actionId, nowMs, attempt));
        public void NotifyMobilityAttemptTerminal(AttemptId attempt, ActionAttemptState state, long nowMs) => Terminals.Add((attempt, state, nowMs));
        public AttemptId? Tracked { get; private set; }
        public void ConfirmUnscheduledMovement(in ActionAttempt attempt, long session, Vector2 origin, Vector2 landing, bool isBlink)
            => Tracked = attempt.Id;
    }

    private sealed class SimpleExecutionHost : IActionExecutionHost
    {
        bool IActionExecutionHost.TrackSubmittedMovement(
            in CombatFrame frame, in ActionAttempt attempt, in ResolvedActionTarget target, IMobilityScheduleSource source)
        {
            source.ConfirmUnscheduledMovement(in attempt, unchecked((long)frame.Header.RuntimeSessionId), default, default, false);
            return true;
        }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) =>
            new(ContractErrorCode.None, uint.Parse(intent.ActionKey.Value.AsSpan(7)), ResolvedActionTarget.ForObjectId(EnemyId));
        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ContractErrorCode.None;
        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target) => true;
    }

    private sealed class RejectFirstHost(uint firstId, uint fallbackId) : IActionExecutionHost
    {
        public bool RejectFirst { get; set; } = true;
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) =>
            new(ContractErrorCode.None, intent.ActionKey.Value == "action-16507" ? firstId : fallbackId, ResolvedActionTarget.ForObjectId(EnemyId));
        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ContractErrorCode.None;
        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target) => !(actualId == firstId && RejectFirst);
    }

    private sealed class StubRotation(ActionCatalog catalog) : IRotationCallbackHost
    {
        public string Name => "Stub";
        public string Author => "Tests";
        public ActionCatalog ActionCatalog => catalog;
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }
}

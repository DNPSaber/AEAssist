using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Dalamud.Game.DutyState;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>治疗职业硬读条复活让位、安全门控、重复复活规避与主动断条回归测试。</summary>
public sealed class HealerRaisePriorityTests
{
    private const ulong PlayerId = 1UL;
    private const ulong TankId = 20UL;
    private const ulong Dps1Id = 21UL;
    private const ulong Dps2Id = 22UL;
    private const ulong DeadAlly1Id = 30UL;
    private const ulong DeadAlly2Id = 31UL;
    private const ulong BossId = 90UL;
    private const ulong CoHealerId = 40UL;

    private const uint WhmRaiseId = 125u;
    private const uint SchRaiseId = 173u;
    private const uint AstRaiseId = 3603u;
    private const uint SgeRaiseId = 24287u;
    private const uint SwiftcastId = 7561u;
    private const uint ThinAirId = 7430u;
    private const uint CureIIId = 135u;
    private const uint MedicaId = 124u;
    private const uint GlareId = 25859u;
    private const uint EukrasiaId = 24290u;

    private const uint SwiftcastStatus = 167u;
    private const uint ThinAirStatus = 1217u;
    private const uint RaisePendingStatus = 148u;
    private const uint RaisePendingSpecialStatus = 1140u;
    private const uint LivingDeadStatus = 810u;
    private const uint WalkingDeadStatus = 811u;
    private const uint DoomHealToFullStatus = 1769u;
    private const uint CollectiveUnconsciousStatus = 848u;

    [Fact]
    public void HardcastRaiseYieldsToHealerFriendlyHealWhenTankAt60Percent()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var rotation = new StubHealerRotation(
            new ActionCatalogEntry(new("cure-ii"), ContractActionKind.Gcd, CureIIId, ActionTargetCompatibility.Friendly, false),
            new ActionIntent(new("cure-ii"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(TankId)));
        var frame = BuildFrame(JobId.WhiteMage, tankHp: 60, dps1Hp: 100, dps2Hp: 100, selfHp: 100);
        var host = new StubHost();

        scheduler.ExecuteFrame(in frame, State(1_000, gcd: 0, cycle: 1), host, rotation, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(CureIIId, attempt.ActualId);
        Assert.Equal(TankId, attempt.TargetObjectId);
    }

    [Fact]
    public void HardcastRaiseYieldsToHealerAoeHealWhenPartyIsHurt()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var rotation = new StubHealerRotation(
            new ActionCatalogEntry(new("medica"), ContractActionKind.Gcd, MedicaId, ActionTargetCompatibility.Self, false),
            new ActionIntent(new("medica"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self));
        var frame = BuildFrame(JobId.WhiteMage, tankHp: 62, dps1Hp: 62, dps2Hp: 62, selfHp: 100);
        var host = new StubHost();

        scheduler.ExecuteFrame(in frame, State(1_000, gcd: 0, cycle: 1), host, rotation, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(MedicaId, attempt.ActualId);
    }

    [Fact]
    public void HardcastRaiseBlockedBySafetyGateWhenTankAt60PercentEvenIfAcrCastsDps()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var rotation = new StubHealerRotation(
            new ActionCatalogEntry(new("glare"), ContractActionKind.Gcd, GlareId, ActionTargetCompatibility.Hostile, false),
            new ActionIntent(new("glare"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(BossId)));
        var frame = BuildFrame(JobId.WhiteMage, tankHp: 60, dps1Hp: 100, dps2Hp: 100, selfHp: 100);
        var host = new StubHost();

        scheduler.ExecuteFrame(in frame, State(1_000, gcd: 0, cycle: 1), host, rotation, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(GlareId, attempt.ActualId);
    }

    [Fact]
    public void HardcastRaisePreemptsHealerDpsWhenPartyAndTankAreHealthy()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var rotation = new StubHealerRotation(
            new ActionCatalogEntry(new("glare"), ContractActionKind.Gcd, GlareId, ActionTargetCompatibility.Hostile, false),
            new ActionIntent(new("glare"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(BossId)));
        var frame = BuildFrame(JobId.WhiteMage, tankHp: 85, dps1Hp: 85, dps2Hp: 85, selfHp: 85);
        var host = new StubHost();

        scheduler.ExecuteFrame(in frame, State(1_000, gcd: 0, cycle: 1), host, rotation, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(WhmRaiseId, attempt.ActualId);
        Assert.Equal(DeadAlly1Id, attempt.TargetObjectId);
    }

    [Fact]
    public void HardcastRaisePreemptsSageEukrasiaWithoutImminentRaidwideButProtectsItWithRaidwide()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };

        // 无迫近团伤：均衡视为 DoT 输出准备，硬读条复活可抢占。
        var schedulerNoRaidwide = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var rotation = new StubHealerRotation(
            new ActionCatalogEntry(new("eukrasia"), ContractActionKind.Gcd, EukrasiaId, ActionTargetCompatibility.Self, false),
            new ActionIntent(new("eukrasia"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self));
        var healthyFrame = BuildFrame(JobId.Sage, tankHp: 90, dps1Hp: 90, dps2Hp: 90, selfHp: 90);
        schedulerNoRaidwide.ExecuteFrame(in healthyFrame, State(1_000, gcd: 0, cycle: 1), new StubHost(), rotation, true, false);
        Assert.Equal(SgeRaiseId, Assert.Single(schedulerNoRaidwide.Attempts).ActualId);

        // 4s 内有团伤：均衡视为预铺群盾，硬读条复活必须让位。
        var schedulerWithRaidwide = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        schedulerWithRaidwide.ExecuteFrame(in healthyFrame, State(1_000, gcd: 0, cycle: 1) with { RaidwideAtMs = 5_000 }, new StubHost(), rotation, true, false);
        Assert.Equal(EukrasiaId, Assert.Single(schedulerWithRaidwide.Attempts).ActualId);
    }

    [Fact]
    public void WhmHardcastThinAirPrepYieldsToHealAndWeavesBeforeRaiseWhenAcrDps()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: true);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };

        // 坦克 75% 且 ACR 需要加血：无中生有准备也必须让位给 ACR 治疗。
        var healScheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var healRotation = new StubHealerRotation(
            new ActionCatalogEntry(new("cure-ii"), ContractActionKind.Gcd, CureIIId, ActionTargetCompatibility.Friendly, false),
            new ActionIntent(new("cure-ii"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(TankId)));
        var hurtFrame = BuildFrame(JobId.WhiteMage, tankHp: 75, dps1Hp: 100, dps2Hp: 100, selfHp: 100);
        healScheduler.ExecuteFrame(in hurtFrame, State(1_000, gcd: 0, cycle: 1), new StubHost(), healRotation, true, false);
        Assert.Equal(CureIIId, Assert.Single(healScheduler.Attempts).ActualId);

        // 全队健康且 ACR 输出：先穿插无中生有，挂上 ThinAir 后硬读条复活。
        var dpsScheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actions), actions: actions);
        using var dpsRotation = new StubHealerRotation(
            new ActionCatalogEntry(new("glare"), ContractActionKind.Gcd, GlareId, ActionTargetCompatibility.Hostile, false),
            new ActionIntent(new("glare"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(BossId)));
        var healthyFrame = BuildFrame(JobId.WhiteMage, tankHp: 90, dps1Hp: 90, dps2Hp: 90, selfHp: 90);
        dpsScheduler.ExecuteFrame(in healthyFrame, State(1_000, gcd: 0, cycle: 1), new StubHost(), dpsRotation, true, false);
        Assert.Equal(ThinAirId, Assert.Single(dpsScheduler.Attempts).ActualId);

        var actionsNoThinAir = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var raiseScheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, actionsNoThinAir), actions: actionsNoThinAir);
        var thinAirFrame = BuildFrame(JobId.WhiteMage, tankHp: 90, dps1Hp: 90, dps2Hp: 90, selfHp: 90,
            statuses: [new(PlayerId, ThinAirStatus, PlayerId, 10_000, 0)]);
        raiseScheduler.ExecuteFrame(in thinAirFrame, State(1_200, gcd: 0, cycle: 2), new StubHost(), dpsRotation, true, false);
        Assert.Equal(WhmRaiseId, Assert.Single(raiseScheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(WalkingDeadStatus, 100u, 100u, 100u)]
    [InlineData(DoomHealToFullStatus, 100u, 100u, 100u)]
    [InlineData(0u, 40u, 100u, 100u)]
    [InlineData(0u, 42u, 42u, 42u)]
    public void InstantRaiseBlockedDuringHealerEmergency(uint tankStatus, uint tankHp, uint dps1Hp, uint dps2Hp)
    {
        var actions = CreateActionsStub(swiftReady: true, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);
        StatusSnapshot[] statuses = tankStatus != 0
            ? [new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0), new(TankId, tankStatus, TankId, 8_000, 0)]
            : [new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0)];
        var frame = BuildFrame(JobId.Scholar, tankHp, dps1Hp, dps2Hp, selfHp: 100, statuses: statuses);

        Assert.Null(decision.Select(frame, canUseOgcd: true, out _, mode: RaiseSelectionMode.InstantOnly));
    }

    [Fact]
    public void PendingLivingDeadAllowsInstantRaiseButBlocksHardcastRaise()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);

        // 待触发行尸走肉（810）期间坦克 25% 血：瞬发复活允许，硬读条复活禁止。
        var instantFrame = BuildFrame(JobId.Scholar, tankHp: 25, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            statuses: [new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0), new(TankId, LivingDeadStatus, TankId, 8_000, 0)]);
        var instantChoice = decision.Select(instantFrame, canUseOgcd: true, out _, mode: RaiseSelectionMode.InstantOnly);
        Assert.NotNull(instantChoice);
        Assert.Equal(SchRaiseId, instantChoice!.Value.ActionId);

        var hardcastFrame = BuildFrame(JobId.Scholar, tankHp: 80, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            statuses: [new(TankId, LivingDeadStatus, TankId, 8_000, 0)]);
        Assert.Null(decision.Select(hardcastFrame, canUseOgcd: true, out _, mode: RaiseSelectionMode.HardcastOnly));
    }

    [Fact]
    public void AstrologianCollectiveUnconsciousSkipsRaise()
    {
        var actions = CreateActionsStub(swiftReady: true, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);
        var frame = BuildFrame(JobId.Astrologian, tankHp: 100, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            statuses: [new(PlayerId, CollectiveUnconsciousStatus, PlayerId, 10_000, 0), new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0)]);

        Assert.Null(decision.Select(frame, canUseOgcd: true, out _));
    }

    [Theory]
    [InlineData(75u, false)]
    [InlineData(95u, true)]
    public void HardcastRaiseChecksImminentTankBusterHealth(uint tankHp, bool expectedAllowed)
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);
        var frame = BuildFrame(JobId.Scholar, tankHp, dps1Hp: 100, dps2Hp: 100, selfHp: 100);

        var choice = decision.Select(frame, canUseOgcd: true, out _, mode: RaiseSelectionMode.HardcastOnly, tankBusterAtMs: 5_000);
        Assert.Equal(expectedAllowed, choice is not null);
    }

    [Theory]
    [InlineData(70u, 100u, false)]
    [InlineData(80u, 80u, false)]
    [InlineData(80u, 95u, true)]
    public void HardcastRaiseChecksImminentRaidwideHealth(uint dps1Hp, uint dps2Hp, bool expectedAllowed)
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);
        var frame = BuildFrame(JobId.Scholar, tankHp: 100, dps1Hp: dps1Hp, dps2Hp: dps2Hp, selfHp: 100);

        var choice = decision.Select(frame, canUseOgcd: true, out _, mode: RaiseSelectionMode.HardcastOnly, raidwideAtMs: 5_000);
        Assert.Equal(expectedAllowed, choice is not null);
    }

    [Fact]
    public void CoHealerInFlightRaiseSkipsHardcastAndDeprioritizesOrSkipsInstant()
    {
        var actions = CreateActionsStub(swiftReady: false, thinAirReady: false);
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true };
        var decision = new FrameworkRaiseDecision(settings, actions);

        // 搭档正在硬读条复活 DeadAlly1（剩余 6s）：硬读条直接改选 DeadAlly2。
        var frameWithTwoDead = BuildFrame(JobId.WhiteMage, tankHp: 100, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            includeSecondDead: true,
            coHealerCastingTarget: DeadAlly1Id,
            coHealerCastRemainingMs: 6_000);
        var hardcastChoice = decision.Select(frameWithTwoDead, canUseOgcd: true, out _, mode: RaiseSelectionMode.HardcastOnly);
        Assert.NotNull(hardcastChoice);
        Assert.Equal(DeadAlly2Id, hardcastChoice!.Value.Intent.Target.Value);

        // 瞬发优先选无人竞争的 DeadAlly2。
        var instantTwoDead = BuildFrame(JobId.WhiteMage, tankHp: 100, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            includeSecondDead: true,
            statuses: [new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0)],
            coHealerCastingTarget: DeadAlly1Id,
            coHealerCastRemainingMs: 6_000);
        var instantChoice = decision.Select(instantTwoDead, canUseOgcd: true, out _, mode: RaiseSelectionMode.InstantOnly);
        Assert.NotNull(instantChoice);
        Assert.Equal(DeadAlly2Id, instantChoice!.Value.Intent.Target.Value);

        // 仅 DeadAlly1 倒地且搭档剩余 <= 2.5s：瞬发也跳过。
        var instantFinishing = BuildFrame(JobId.WhiteMage, tankHp: 100, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            statuses: [new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0)],
            coHealerCastingTarget: DeadAlly1Id,
            coHealerCastRemainingMs: 2_000);
        Assert.Null(decision.Select(instantFinishing, canUseOgcd: true, out _, mode: RaiseSelectionMode.InstantOnly));

        // 仅 DeadAlly1 倒地但搭档剩余 6s：瞬发仍可抢救。
        var instantSlowCoHealer = BuildFrame(JobId.WhiteMage, tankHp: 100, dps1Hp: 100, dps2Hp: 100, selfHp: 100,
            statuses: [new(PlayerId, SwiftcastStatus, PlayerId, 10_000, 0)],
            coHealerCastingTarget: DeadAlly1Id,
            coHealerCastRemainingMs: 6_000);
        var fallbackChoice = decision.Select(instantSlowCoHealer, canUseOgcd: true, out _, mode: RaiseSelectionMode.InstantOnly);
        Assert.NotNull(fallbackChoice);
        Assert.Equal(DeadAlly1Id, fallbackChoice!.Value.Intent.Target.Value);
    }

    [Theory]
    [InlineData(RaisePendingStatus)]
    [InlineData(RaisePendingSpecialStatus)]
    public void ValidateLiveRejectsRaiseWhenTargetHasPendingRaiseStatus(uint pendingStatus)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100, CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        var deadMember = new PartyMemberSnapshot(2, DeadAlly1Id, JobId.Samurai, 100, 0, 100, 0, 0, true)
        {
            Role = JobRole.MeleeDps, PositionYalms = new Vector3(2, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty([deadMember]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        Assert.True(world.TryReadLiveEntity(DeadAlly1Id, out var deadEntity));
        world.SetEntities([new(self, "Player"), new(deadEntity, "Dead")]);
        world.SetStatuses([new(DeadAlly1Id, pendingStatus, CoHealerId, 60_000, 0)]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(WhmRaiseId, castMs: 8_000, recastMs: 2_500, rangeYalms: 30) with { Level = 12, ResourceCost = 2_400, RequiresDeadPlayer = true }]);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras));
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        var intent = new ActionIntent(new("host.action.raise"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(DeadAlly1Id));
        var error = ((IActionExecutionHost)service).ValidateLive(intent, WhmRaiseId, ResolvedActionTarget.ForObjectId(DeadAlly1Id));
        Assert.Equal(ContractErrorCode.TargetUnavailable, error);
    }

    [Fact]
    public void DuplicateRaiseCancelsEvenWhenCancelCastOnDeadTargetIsFalseIfAutoRaiseEnabled()
    {
        var world = new SimulatedCombatWorld();
        var cancelCalls = new List<ulong>();
        BattleCastRead? activeCast = new BattleCastRead(WhmRaiseId, 1, DeadAlly1Id, false);
        var actions = WrapActions(world, () => activeCast, () => null, id => { cancelCalls.Add(id); return true; });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, CancelCastOnDeadTarget = false }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var deadAlly = CombatRoutineServiceFixture.Member(DeadAlly1Id, 0) with { IsDead = true, CurrentHp = 0 };
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        world.SetEntities([new(self, "Player"), new(deadAlly, "Dead")]);
        world.SetStatuses([new(DeadAlly1Id, RaisePendingStatus, CoHealerId, 60_000, 0)]);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Single(cancelCalls);
        Assert.Equal(CastCancelReason.DuplicateRaise, service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Fact]
    public void QueuedDuplicateRaiseIsSuppressedBeforeCastStarts()
    {
        var world = new SimulatedCombatWorld();
        var suppressPendingCalls = 0;
        var queued = new ActionQueueRead(WhmRaiseId, DeadAlly1Id, 1);
        var actions = WrapActions(
            world,
            () => null,
            () => queued,
            _ => true,
            onSuppressPending: () => suppressPendingCalls++);
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, CancelCastOnDeadTarget = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var deadAlly = CombatRoutineServiceFixture.Member(DeadAlly1Id, 0) with { IsDead = true, CurrentHp = 0 };
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        world.SetEntities([new(self, "Player"), new(deadAlly, "Dead")]);
        world.SetStatuses([new(DeadAlly1Id, RaisePendingStatus, CoHealerId, 60_000, 0)]);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Equal(1, suppressPendingCalls);
        Assert.Equal(CastCancelReason.DuplicateRaise, service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Fact]
    public void HostHardcastRaiseAbortsOnHealingEmergencyOnlyWhenRemainingAboveThresholdAndHostOwned()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100,
            CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000,
            PositionYalms = Vector3.Zero, IsMoving = false
        });
        var tank = new PartyMemberSnapshot(2, TankId, JobId.Warrior, 100, 100, 100, 0, 0, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var deadMember = new PartyMemberSnapshot(3, DeadAlly1Id, JobId.Samurai, 100, 0, 100, 0, 0, true)
        {
            Role = JobRole.MeleeDps, PositionYalms = new Vector3(3, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty([tank, deadMember]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        Assert.True(world.TryReadLiveEntity(TankId, out var tankEntity));
        Assert.True(world.TryReadLiveEntity(DeadAlly1Id, out var deadEntity));
        world.SetEntities([new(self, "Player"), new(tankEntity, "Tank"), new(deadEntity, "Dead")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(WhmRaiseId, castMs: 8_000, recastMs: 2_500, rangeYalms: 30) with { Level = 12, ResourceCost = 2_400, RequiresDeadPlayer = true }]);

        var cancelCalls = new List<ulong>();
        var actions = WrapActions(world, () => world.ReadCurrentCast(), () => world.ReadActionQueue(), id =>
        {
            cancelCalls.Add(id);
            return world.TryCancelCast(id);
        });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 第 1 帧：宿主发起硬读条复活。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.NotNull(world.ReadCurrentCast());

        // 第 2 帧：坦克跌至 30%（急救），读条剩余 > 1200ms -> 主动中断。
        world.SetParty([tank with { CurrentHp = 30 }, deadMember]);
        world.Advance(500);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Single(cancelCalls);
        Assert.Equal(CastCancelReason.HealingEmergency, service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Fact]
    public void HostHardcastRaiseDoesNotAbortWhenRemainingIsBelow1200Ms()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100,
            CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000,
            PositionYalms = Vector3.Zero, IsMoving = false
        });
        var tank = new PartyMemberSnapshot(2, TankId, JobId.Warrior, 100, 100, 100, 0, 0, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var deadMember = new PartyMemberSnapshot(3, DeadAlly1Id, JobId.Samurai, 100, 0, 100, 0, 0, true)
        {
            Role = JobRole.MeleeDps, PositionYalms = new Vector3(3, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty([tank, deadMember]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        Assert.True(world.TryReadLiveEntity(TankId, out var tankEntity));
        Assert.True(world.TryReadLiveEntity(DeadAlly1Id, out var deadEntity));
        world.SetEntities([new(self, "Player"), new(tankEntity, "Tank"), new(deadEntity, "Dead")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(WhmRaiseId, castMs: 8_000, recastMs: 2_500, rangeYalms: 30) with { Level = 12, ResourceCost = 2_400, RequiresDeadPlayer = true }]);

        var cancelCalls = 0;
        var actions = WrapActions(world, () => world.ReadCurrentCast(), () => world.ReadActionQueue(), id =>
        {
            cancelCalls++;
            return world.TryCancelCast(id);
        });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.NotNull(world.ReadCurrentCast());

        // 推进到剩 800ms（<= 1200ms），坦克跌至 30% 不应再断条。
        world.Advance(7_200);
        world.SetParty([tank with { CurrentHp = 30 }, deadMember]);
        world.Advance(1);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);
    }

    [Fact]
    public void ManualRaiseCastDoesNotAbortOnHealingEmergency()
    {
        var world = new SimulatedCombatWorld();
        var source = new EventOverrideSource(world) { CastRemainingMsOverride = 5_000 };
        var cancelCalls = 0;
        var activeCast = new BattleCastRead(WhmRaiseId, 1, DeadAlly1Id, false);
        var actions = WrapActions(world, () => activeCast, () => null, _ => { cancelCalls++; return true; });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), source, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100,
            CurrentHp = 100, MaxHp = 100
        });
        var tank = CombatRoutineServiceFixture.Member(TankId, 2) with { Role = JobRole.Tank, CurrentHp = 20, MaxHp = 100, IsDead = false };
        var deadAlly = CombatRoutineServiceFixture.Member(DeadAlly1Id, 3) with { IsDead = true, CurrentHp = 0 };
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        world.SetParty([new(2, TankId, JobId.Warrior, 100, 20, 100, 0, 0, false) { Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), IsTargetable = true }]);
        world.SetEntities([new(self, "Player"), new(tank, "Tank"), new(deadAlly, "Dead")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Equal(0, cancelCalls);
    }

    [Fact]
    public void DuplicateRaiseFallbackTargetFromSubmittedAttemptStillCancels()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100,
            CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000,
            PositionYalms = Vector3.Zero, IsMoving = false
        });
        var tank = new PartyMemberSnapshot(2, TankId, JobId.Warrior, 100, 100, 100, 0, 0, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var deadMember = new PartyMemberSnapshot(3, DeadAlly1Id, JobId.Samurai, 100, 0, 100, 0, 0, true)
        {
            Role = JobRole.MeleeDps, PositionYalms = new Vector3(3, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty([tank, deadMember]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        Assert.True(world.TryReadLiveEntity(TankId, out var tankEntity));
        Assert.True(world.TryReadLiveEntity(DeadAlly1Id, out var deadEntity));
        world.SetEntities([new(self, "Player"), new(tankEntity, "Tank"), new(deadEntity, "Dead")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(WhmRaiseId, castMs: 8_000, recastMs: 2_500, rangeYalms: 30) with { Level = 12, ResourceCost = 2_400, RequiresDeadPlayer = true }]);

        var cancelCalls = 0;
        var stripTarget = false;
        var actions = WrapActions(
            world,
            () => world.ReadCurrentCast() is { } c ? (stripTarget ? c with { TargetObjectId = 0 } : c) : null,
            () => world.ReadActionQueue(),
            id => { cancelCalls++; return world.TryCancelCast(id); });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 第 1 帧：正常提交复活并建立 in-flight Submitted attempt。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.NotNull(world.ReadCurrentCast());

        // 第 2 帧：隐藏 ReadCurrentCast.TargetObjectId，给目标挂上 148，仍须通过 Submitted attempt 回退目标并断条。
        stripTarget = true;
        world.SetStatuses([new(DeadAlly1Id, RaisePendingStatus, CoHealerId, 60_000, 0)]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, cancelCalls);
        Assert.Equal(CastCancelReason.DuplicateRaise, service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Fact]
    public void AlreadyConfirmedOwnRaiseVisualTailDoesNotTriggerDuplicateRaiseCancel()
    {
        var world = new SimulatedCombatWorld();
        var source = new EventOverrideSource(world) { CastRemainingMsOverride = 120 };
        var cancelCalls = 0;
        var activeCast = new BattleCastRead(WhmRaiseId, 1, DeadAlly1Id, false);
        var actions = WrapActions(world, () => activeCast, () => null, _ => { cancelCalls++; return true; });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, CancelCastOnDeadTarget = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), source, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100,
            CurrentHp = 100, MaxHp = 100
        });
        var deadAlly = CombatRoutineServiceFixture.Member(DeadAlly1Id, 0) with { IsDead = true, CurrentHp = 0 };
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        world.SetEntities([new(self, "Player"), new(deadAlly, "Dead")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 自身复活已收到服务器 ActionEffect 且进入 <=500ms 视觉尾段，即便同帧目标挂上 148 也不得误断。
        world.Advance(10);
        source.PendingEvents.Add(new CombatEvent(CombatEventKind.ActionEffect, world.Player.ObjectId, WhmRaiseId, world.MonotonicTimeMs, 1, 1UL, TargetObjectId: DeadAlly1Id));
        world.SetStatuses([new(DeadAlly1Id, RaisePendingStatus, world.Player.ObjectId, 60_000, 0)]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Equal(0, cancelCalls);
    }

    private static CombatFrame BuildFrame(
        JobId job,
        uint tankHp,
        uint dps1Hp,
        uint dps2Hp,
        uint selfHp,
        bool includeSecondDead = false,
        StatusSnapshot[]? statuses = null,
        ulong coHealerCastingTarget = 0,
        long coHealerCastRemainingMs = 0)
    {
        var self = new PlayerSnapshot(PlayerId, job, 100, Vector3.Zero, 0, selfHp, 100, 10_000, 10_000,
            IsMoving: false, IsDead: false, InCombat: true)
        {
            Role = JobRole.Healer,
            HitboxRadiusYalms = 0.5f
        };
        var selfEntity = CombatRoutineServiceFixture.Friendly(PlayerId, 0) with
        {
            PositionYalms = Vector3.Zero, IsTargetable = true, CurrentHp = selfHp, MaxHp = 100, Role = JobRole.Healer
        };
        var tankEntity = CombatRoutineServiceFixture.Member(TankId, 2) with
        {
            PositionYalms = new Vector3(2, 0, 0), IsTargetable = true, CurrentHp = tankHp, MaxHp = 100, Role = JobRole.Tank
        };
        var dps1Entity = CombatRoutineServiceFixture.Member(Dps1Id, 3) with
        {
            PositionYalms = new Vector3(3, 0, 0), IsTargetable = true, CurrentHp = dps1Hp, MaxHp = 100, Role = JobRole.MeleeDps
        };
        var dps2Entity = CombatRoutineServiceFixture.Member(Dps2Id, 4) with
        {
            PositionYalms = new Vector3(4, 0, 0), IsTargetable = true, CurrentHp = dps2Hp, MaxHp = 100, Role = JobRole.RangedDps
        };
        var dead1Entity = CombatRoutineServiceFixture.Member(DeadAlly1Id, 5) with
        {
            PositionYalms = new Vector3(5, 0, 0), IsTargetable = true, IsDead = true, CurrentHp = 0, MaxHp = 100, Role = JobRole.MagicDps
        };
        var bossEntity = CombatRoutineServiceFixture.Enemy(BossId, 100) with
        {
            PositionYalms = new Vector3(0, 0, 5), IsTargetable = true, InCombat = true
        };

        var entities = new List<EntitySnapshot> { selfEntity, tankEntity, dps1Entity, dps2Entity, dead1Entity, bossEntity };
        var party = new List<PartyMemberSnapshot>
        {
            new(1, PlayerId, job, 100, selfHp, 100, 10_000, 10_000, false) { Role = JobRole.Healer, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f, IsTargetable = true },
            new(2, TankId, JobId.Warrior, 100, tankHp, 100, 0, 0, false) { Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true },
            new(3, Dps1Id, JobId.Samurai, 100, dps1Hp, 100, 0, 0, false) { Role = JobRole.MeleeDps, PositionYalms = new Vector3(3, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true },
            new(4, Dps2Id, JobId.Bard, 100, dps2Hp, 100, 0, 0, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(4, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true },
            new(5, DeadAlly1Id, JobId.BlackMage, 100, 0, 100, 0, 0, true) { Role = JobRole.MagicDps, PositionYalms = new Vector3(5, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true }
        };

        if (includeSecondDead)
        {
            var dead2Entity = CombatRoutineServiceFixture.Member(DeadAlly2Id, 6) with
            {
                PositionYalms = new Vector3(6, 0, 0), IsTargetable = true, IsDead = true, CurrentHp = 0, MaxHp = 100, Role = JobRole.MagicDps
            };
            entities.Add(dead2Entity);
            party.Add(new(6, DeadAlly2Id, JobId.Summoner, 100, 0, 100, 0, 0, true)
            {
                Role = JobRole.MagicDps, PositionYalms = new Vector3(6, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
            });
        }

        if (coHealerCastingTarget != 0)
        {
            var coHealer = CombatRoutineServiceFixture.Member(CoHealerId, 7) with
            {
                PositionYalms = new Vector3(1, 0, 1), IsTargetable = true, IsDead = false, CurrentHp = 100, MaxHp = 100,
                Role = JobRole.Healer, IsCasting = true, CastActionId = AstRaiseId,
                CastTargetObjectId = coHealerCastingTarget, CastRemainingMs = coHealerCastRemainingMs
            };
            entities.Add(coHealer);
            party.Add(new(7, CoHealerId, JobId.Astrologian, 100, 100, 100, 10_000, 10_000, false)
            {
                Role = JobRole.Healer, PositionYalms = new Vector3(1, 0, 1), HitboxRadiusYalms = 0.5f, IsTargetable = true
            });
        }

        return new CombatFrame
        {
            Header = new(1_000, 100u, 1UL),
            Player = self,
            Party = party.ToArray(),
            Entities = entities.ToArray(),
            Statuses = statuses ?? [],
            CurrentTarget = new(BossId),
            Encounter = new() { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 0,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 0,
                SafetyMarginMs: 0,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 2,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: true,
                ClosedForCycle: false)
        };
    }

    private static ExecutionHostState State(long nowMs, float gcd = 0, long cycle = 1) =>
        new(nowMs, PlayerId, gcd, 2_500, 0, false, SafetyMarginMs: 0, GcdCycle: cycle, MaxWeaves: 2, AllowTripleWeave: false);

    private static IMemApiAction CreateActionsStub(bool swiftReady, bool thinAirReady) =>
        DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => default(PhantomActionSlots),
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => (uint)args![0]! switch
            {
                SwiftcastId => swiftReady,
                ThinAirId => thinAirReady,
                _ => true
            },
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CanQueueGcd) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetCastTimeMs) => (uint)args![0]! switch
            {
                WhmRaiseId or SchRaiseId or AstRaiseId or SgeRaiseId => 8_000L,
                CureIIId or MedicaId => 2_000L,
                GlareId => 1_500L,
                _ => 0L
            },
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static IMemApiAction WrapActions(
        IMemApiAction inner,
        Func<BattleCastRead?> readCast,
        Func<ActionQueueRead?> readQueue,
        Func<ulong, bool> onTryCancel,
        Action? onSuppressPending = null) =>
        DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => readCast(),
            nameof(IMemApiAction.CurrentCastingActionId) => readCast()?.ActionId ?? 0u,
            nameof(IMemApiAction.ReadActionQueue) => readQueue(),
            nameof(IMemApiAction.TryCancelCast) => onTryCancel((ulong)args![0]!),
            nameof(IMemApiAction.SuppressPendingCombatActions) => Void(() => onSuppressPending?.Invoke()),
            nameof(IMemApiAction.SuppressCombatActions) => Void(() => inner.SuppressCombatActions((ulong)args![0]!)),
            nameof(IMemApiAction.IsUnlocked) => inner.IsUnlocked((uint)args![0]!),
            nameof(IMemApiAction.IsLevelEnough) => inner.IsLevelEnough((uint)args![0]!),
            nameof(IMemApiAction.IsReady) => inner.IsReady((uint)args![0]!),
            nameof(IMemApiAction.IsReadyOnTarget) => inner.IsReadyOnTarget((uint)args![0]!, (ulong)args[1]!),
            nameof(IMemApiAction.CanQueueGcd) => inner.CanQueueGcd((uint)args![0]!, (float)args[1]!, (ulong)args[2]!),
            nameof(IMemApiAction.IsActionOffCooldown) => inner.IsActionOffCooldown((uint)args![0]!),
            nameof(IMemApiAction.IsResourceSufficient) => inner.IsResourceSufficient((uint)args![0]!),
            nameof(IMemApiAction.GetGCDDurationMs) => inner.GetGCDDurationMs(),
            nameof(IMemApiAction.GetRemainingGCDMs) => inner.GetRemainingGCDMs(),
            "get_AnimationLock" => inner.AnimationLock,
            nameof(IMemApiAction.GetCooldownMs) => inner.GetCooldownMs((uint)args![0]!),
            nameof(IMemApiAction.GetCastTimeMs) => inner.GetCastTimeMs((uint)args![0]!),
            nameof(IMemApiAction.GetActionRange) => inner.GetActionRange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionChange) => inner.CheckActionChange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionRange) => inner.CheckActionRange((uint)args![0]!, (ResolvedActionTarget)args[1]!),
            nameof(IMemApiAction.RecastGroup) => inner.RecastGroup((uint)args![0]!),
            nameof(IMemApiAction.TryUseAction) => inner.TryUseAction((uint)args![0]!, (NativeActionKind)args[1]!, (ResolvedActionTarget)args[2]!),
            nameof(IMemApiAction.ReadActionSequence) => inner.ReadActionSequence(),
            nameof(IMemApiAction.ReadCombo) => inner.ReadCombo(),
            nameof(IMemApiAction.ReadPhantomActions) => inner.ReadPhantomActions(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static object? Void(Action action) { action(); return null; }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());

    private sealed class StubHealerRotation(ActionCatalogEntry entry, ActionIntent intent) : IRotationCallbackHost
    {
        public string Name => "healer-test";
        public string Author => "test";
        public ActionCatalog ActionCatalog { get; } = new([entry]);
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new("main", ResolverLane.Gcd)];
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) =>
            resolverKey == "main" ? ResolverResult.Execute(intent) : ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class EventOverrideSource(SimulatedCombatWorld inner) : ICombatFrameSnapshotSource
    {
        public List<CombatEvent> PendingEvents { get; } = [];
        public long? CastRemainingMsOverride { get; set; }

        public long MonotonicTimeMs => inner.MonotonicTimeMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => inner.ReadHeader(sampledAtMs);
        public PlayerSnapshot? ReadPlayer() =>
            inner.ReadPlayer() is { } p && CastRemainingMsOverride is { } rem
                ? p with { CastRemainingMs = rem }
                : inner.ReadPlayer();
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) => inner.TryReadCurrentTarget(out target);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) => inner.TryCopyEntities(destination, out count);
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) => inner.TryCopyParty(destination, out count);
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) => inner.TryCopyStatuses(destination, out count);
        public bool TryReadGauge(out JobGaugePayload gauge) => inner.TryReadGauge(out gauge);
        public bool TryReadEncounter(out EncounterSnapshot encounter) => inner.TryReadEncounter(out encounter);
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
            => inner.TryCopyActionStates(entries, destination, out count);
        public bool SupportsEnemyList => inner.SupportsEnemyList;
        public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) => inner.TryCopyEnemyList(destination, out count);
        public void OnPublished() => inner.OnPublished();
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity) => inner.TryReadLiveEntity(objectId, out entity);

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new EventLoss(EventLossKind.Complete, null);
            var count = Math.Min(PendingEvents.Count, destination.Length);
            for (var i = 0; i < count; i++)
                destination[i] = PendingEvents[i];
            PendingEvents.Clear();
            return count;
        }
    }

    private sealed class StubHost : IActionExecutionHost
    {
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            var actionId = intent.ActionKey.Value switch
            {
                "cure-ii" => CureIIId,
                "medica" => MedicaId,
                "glare" => GlareId,
                "eukrasia" => EukrasiaId,
                _ => 0u
            };
            var target = intent.Target.Kind == ActionTargetKind.Self
                ? ResolvedActionTarget.ForObjectId(frame.Player.ObjectId)
                : ResolvedActionTarget.ForObjectId(intent.Target.Value);
            return new(ContractErrorCode.None, actionId, target);
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualActionId, ResolvedActionTarget target) => ContractErrorCode.None;
        public bool Request(ActionIntent intent, uint actualActionId, ResolvedActionTarget target) => true;
    }
}

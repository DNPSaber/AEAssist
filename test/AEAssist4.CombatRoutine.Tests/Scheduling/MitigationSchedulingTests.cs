using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using Xunit;
using ActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ActionTarget = AEAssist4.CombatRoutine.Contracts.ActionTarget;
using ErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// 验证从敌方读条或伤害标记，经包回调，到常规能力技提交的完整调度路径。
public sealed class MitigationSchedulingTests
{
    private static readonly ActionCatalogKey MitigationKey = new("action-10");
    private static readonly ActionCatalogKey PreparationKey = new("action-11");
    private const string MultiHitPath = "vfx/lockon/eff/com_share4a1.avfx";
    private const string SpreadPath = "vfx/lockon/eff/x6r9_loc01_t0a1.avfx";
    private const string TankPath = "vfx/lockon/eff/tank_lockon.avfx";

    [Theory]
    [InlineData(7ul, false, false, true)]
    [InlineData(0ul, false, false, false)]
    [InlineData(8ul, false, false, false)]
    [InlineData(7ul, true, false, false)]
    [InlineData(7ul, false, true, false)]
    public void WorldTankBusterRequiresOneMatchingCastWithAConfirmedTarget(ulong target, bool ambiguous, bool mismatchedTime, bool expected)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null);
        using var rotation = new MitigationRotation(tankBuster: true);
        var enemy = Enemy(30, 26153, 1_800) with { CastTargetObjectId = target == 0 ? null : target };
        var frame = Frame(1_000, ambiguous ? [enemy, Enemy(31, 44, 1_850)] : [enemy]);
        frame = frame with { Player = frame.Player with { Role = JobRole.Tank } };
        var state = State(1_000, gcd: 0) with { TankBusterAtMs = mismatchedTime ? 2_100 : 2_750 };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, state, new Host(), rotation, true, false).Succeeded);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        if (expected)
        {
            Assert.Equal(new MitigationRequest(30, 26153, 2_800) { TargetObjectId = 7 }, rotation.LastRequest);
            var verdict = Assert.IsType<MitigationVerdict>(scheduler.Verdicts.LastMitigation);
            Assert.Equal(MitigationHintSource.WorldTankBuster, verdict.Incoming.Source);
        }
    }

    [Fact]
    public void WorldTankBusterPlayersMaskResolvesCastlessSelfAndAllyTankBuster()
    {
        // 无敌方读条时，依据 TankBusterPlayersMask（bit 0 = 自己，bit 2 = 3 号位坦克）精确锁定死刑目标且不误触发团减。
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null);
        using var rotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        var allyTank = new PartyMemberSnapshot(3, 77UL, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            IsTargetable = true
        };
        var frame = Frame(1_000, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Paladin, Role = JobRole.Tank, IsDead = false },
            Party = new[] { allyTank }
        };
        var state = State(1_000, gcd: 0) with
        {
            TankBusterAtMs = 3_000,
            RaidwideAtMs = 3_000,
            TankBusterPlayersMask = 0b0001UL
        };

        Assert.True(scheduler.ExecuteFrame(frame, state, new Host(), rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.TankBusterCalls);
        Assert.Equal(0, rotation.Calls);
        Assert.Equal(7UL, rotation.LastRequest.TargetObjectId);
        Assert.Equal(MitigationHintSource.WorldTankBuster, Assert.IsType<MitigationVerdict>(scheduler.Verdicts.LastMitigation).Incoming.Source);

        // 仅点名 3 号位搭档坦克时，由己方触发对队友 77 的单减保护。
        var allyScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null);
        using var allyRotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        var allyState = State(1_000, gcd: 0) with
        {
            TankBusterAtMs = 3_000,
            TankBusterPlayersMask = 0b0100UL
        };
        Assert.True(allyScheduler.ExecuteFrame(frame, allyState, new Host(), allyRotation, true, false).Succeeded);
        Assert.Equal(1, allyRotation.TankBusterCalls);
        Assert.Equal(77UL, allyRotation.LastRequest.TargetObjectId);
    }

    [Fact]
    public void AListedTankBusterKeepsItsNativeSourceAndIsHandledOnlyOnce()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null,
            tankBusterActions: static () => new HashSet<uint> { 26153 });
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true);
        var enemy = Enemy(30, 26153, 1_800) with { CastTargetObjectId = 7 };
        var frame = Frame(1_000, [enemy]);
        frame = frame with { Player = frame.Player with { Role = JobRole.Tank } };
        Assert.True(scheduler.ExecuteFrame(frame, State(1_000, gcd: 0) with { TankBusterAtMs = 2_750 },
            host, rotation, true, false).Succeeded);
        Assert.Equal(MitigationHintSource.EnemyCast, scheduler.Verdicts.LastMitigation?.Incoming.Source);

        frame = frame with { Header = new(1_200, 1, 1), Entities = new[] { enemy with { CastRemainingMs = 1_600 } } };
        Assert.False(scheduler.ExecuteFrame(frame, State(1_200, gcd: 0, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.TankBusterCalls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WorldRaidwideUsesTheExistingMitigationSwitchAndActionPath(bool enabled)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = enabled },
            aoeActions: null, diagnosticsEnabled: false);
        using var rotation = new MitigationRotation();
        var state = State(1_000) with { RaidwideAtMs = 2_800, HoldCasts = true };

        Assert.Equal(enabled, scheduler.ExecuteFrame(Frame(1_000, []), state, new Host(), rotation, true, false).Succeeded);
        Assert.Equal(enabled ? 1 : 0, rotation.Calls);
        if (enabled)
        {
            Assert.Equal(new MitigationRequest(0, 0, 2_800), rotation.LastRequest);
            Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALocalCastAndWorldPredictionOnlyMitigateTheSameHitOnce(bool predictionFirst)
    {
        var scheduler = Scheduler();
        var host = new Host();
        using var rotation = new MitigationRotation();
        var first = Frame(1_000, predictionFirst ? [] : [Enemy(30, 42, 1_900)]);
        var firstState = State(1_000) with { RaidwideAtMs = 2_700 };
        Assert.True(scheduler.ExecuteFrame(first, firstState, host, rotation, true, false).Succeeded);
        Assert.Equal(predictionFirst ? new MitigationRequest(0, 0, 2_700) : new MitigationRequest(30, 42, 2_900),
            rotation.LastRequest);

        var second = Frame(1_200, predictionFirst ? [Enemy(30, 42, 1_700)] : []);
        var secondState = State(1_200, cycle: 2) with { RaidwideAtMs = predictionFirst ? null : 2_800 };
        Assert.False(scheduler.ExecuteFrame(second, secondState, host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);

        var later = Frame(4_000, [Enemy(30, 42, 1_400)]);
        Assert.True(scheduler.ExecuteFrame(later, State(4_000, cycle: 3), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 42, 5_400), rotation.LastRequest);
    }

    [Theory]
    [InlineData("VFX/LOCKON/EFF/COM_SHARE4A1.AVFX", DamageMarkerKind.MultiHitStack)]
    [InlineData("vfx/lockon/eff/com_share.avfx", DamageMarkerKind.Stack)]
    public void RecognizedPartyMarkerCanMitigateWithoutAListedCast(string path, DamageMarkerKind kind)
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: false, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation();
        tracker.Observe(Frame(100, []), active: true);
        var frame = Frame(300, []) with { Party = new[] { default(PartyMemberSnapshot) with { ObjectId = 8, IsDead = false } } };
        source.Pending.Enqueue(new(9, path, 110)); // 邻队成员，即使路径在名单中也忽略。
        source.Pending.Enqueue(new(8, "vfx/lockon/eff/unknown.avfx", 120));
        source.Pending.Enqueue(new(8, path, 150));
        tracker.Observe(frame, active: true);

        Assert.True(scheduler.ExecuteFrame(frame, State(300), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(0, 0, 3_150) { MarkerKind = kind, MarkerTargetObjectId = 8 }, rotation.LastRequest);

        frame = frame with { Header = new(400, 1, 1) };
        source.Pending.Enqueue(new(7, path, 360)); // 同一波的另一个标记。
        tracker.Observe(frame, active: true);
        Assert.False(scheduler.ExecuteFrame(frame, State(400, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
    }

    [Fact]
    public void MarkerReactionFollowedByMergedEnemyCastDeduplicatesWithinSameWave()
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: false, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation();
        tracker.Observe(Frame(100, []), active: true);
        var markerFrame = Frame(200, []) with
        {
            Party = new[] { default(PartyMemberSnapshot) with { ObjectId = 8, IsDead = false } }
        };
        source.Pending.Enqueue(new(8, MultiHitPath, 150));
        tracker.Observe(markerFrame, active: true);

        Assert.True(scheduler.ExecuteFrame(markerFrame, State(200), host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);

        // 下一帧出现同波合并读条与同目标标记，不应因 MarkerOnly 判定与 Cast+Marker 字段差异而重复触发。
        var castFrame = markerFrame with
        {
            Header = new(400, 1, 1),
            Entities = new[] { Enemy(30, 42, 2_800) }
        };
        tracker.Observe(castFrame, active: true);
        Assert.False(scheduler.ExecuteFrame(castFrame, State(400, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
    }

    [Theory]
    [InlineData(7ul, JobRole.Tank, true)]
    [InlineData(8ul, JobRole.Tank, false)]
    [InlineData(7ul, JobRole.Healer, true)]
    public void TankMarkerUsesTankBusterMitigationOnlyForTheMarkedLocalPlayer(ulong target, JobRole role, bool expected)
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: false, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true);
        var frame = Frame(100, []);
        frame = frame with { Player = frame.Player with { Role = role },
            Party = new[] { default(PartyMemberSnapshot) with { ObjectId = 8, IsDead = false } } };
        tracker.Observe(frame, active: true);
        source.Pending.Enqueue(new(target, TankPath, 150));
        frame = frame with { Header = new(200, 1, 1) };
        tracker.Observe(frame, active: true);

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(200, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        Assert.Equal(0, rotation.Calls);
        if (expected)
            Assert.Equal(new MitigationRequest(0, 0, 3_150)
                { MarkerKind = DamageMarkerKind.TankBuster, MarkerTargetObjectId = 7, TargetObjectId = 7 }, rotation.LastRequest);
    }

    [Theory]
    [InlineData(4_000L, 1u)] // 标记已过期。
    [InlineData(500L, 2u)] // 切换区域，清除旧标记。
    public void UnusedPartyMarkerDoesNotFireAfterExpiryOrScopeChange(long now, uint territory)
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: false, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation();
        tracker.Observe(Frame(100, []), active: true);
        source.Pending.Enqueue(new(7, MultiHitPath, 150));
        var frame = Frame(200, []);
        tracker.Observe(frame, active: true);
        Assert.False(scheduler.ExecuteFrame(frame, State(200, animationLock: 500), host, rotation, true, false).Succeeded);

        frame = frame with { Header = new(now, territory, 1) };
        tracker.Observe(frame, active: true);
        Assert.False(scheduler.ExecuteFrame(frame, State(now, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(0, rotation.Calls);
    }

    [Fact]
    public void MatchingCastAndMarkerUseTheRealImpactAndSubmitOnce()
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            static () => new HashSet<uint> { 42 }, diagnosticsEnabled: false, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation();
        tracker.Observe(Frame(100, []), active: true);
        source.Pending.Enqueue(new(7, MultiHitPath, 150));
        var enemy = Enemy(30, 42, 2_700) with { CastTargetObjectId = 7 };
        var frame = Frame(300, [enemy]);
        tracker.Observe(frame, active: true);

        Assert.True(scheduler.ExecuteFrame(frame, State(300), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 42, 3_000) { MarkerKind = DamageMarkerKind.MultiHitStack, MarkerTargetObjectId = 7 }, rotation.LastRequest);

        frame = Frame(500, []);
        tracker.Observe(frame, active: true);
        Assert.False(scheduler.ExecuteFrame(frame, State(500, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
    }

    [Fact]
    public void EarliestWideCastIsSubmittedOnceWhileStillCasting()
    {
        var scheduler = Scheduler();
        var host = new Host();
        using var rotation = new MitigationRotation();
        var frame = Frame(100, [Enemy(20, 41, 1_700), Enemy(30, 42, 1_500), Enemy(40, 43, 900)]);

        Assert.True(scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 42, 1_600), rotation.LastRequest);
        Assert.Equal("mitigation", Assert.Single(scheduler.Attempts).Source);

        frame = Frame(400, [Enemy(30, 42, 1_200)]);
        scheduler.ExecuteFrame(frame, State(400, cycle: 2), host, rotation, true, false);
        Assert.Equal(1, host.Requests);
        Assert.Equal(1, rotation.Calls);

        frame = Frame(1_900, [Enemy(30, 42, 1_500)]);
        Assert.True(scheduler.ExecuteFrame(frame, State(1_900, cycle: 3), host, rotation, true, false).Succeeded);
        Assert.Equal(2, host.Requests);
    }

    [Fact]
    public void MitigationPreparationWaitsForConfirmationBeforeAllowingOneFollowUp()
    {
        var scheduler = Scheduler();
        var host = new Host();
        using var rotation = new MitigationRotation(prepareFirst: true);

        CombatFrame CastFrame(long now) => Frame(now, [Enemy(20, 41, 2_700 - now)]) with
        {
            ActionStates = new[] { ItemState(MitigationKey, 0), ItemState(PreparationKey, 0) }
        };

        Assert.True(scheduler.ExecuteFrame(CastFrame(100), State(100), host, rotation, true, false).Succeeded);
        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
        scheduler.ExecuteFrame(CastFrame(450), State(450, cycle: 2), host, rotation, true, false);
        Assert.Equal(1, rotation.Calls);

        var confirmed = CastFrame(500) with
        {
            Events = new CombatEventBatch(450, 500, new(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, 7, 11, 480, 0, 1, 7) })
        };
        scheduler.ExecuteFrame(confirmed, State(500, cycle: 2), host, rotation, true, false);
        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Equal(1, rotation.Calls);

        Assert.True(scheduler.ExecuteFrame(CastFrame(800), State(800, cycle: 3), host, rotation, true, false).Succeeded);
        Assert.Equal(10u, scheduler.Attempts.Last().ActualId);
        scheduler.ExecuteFrame(CastFrame(1_100), State(1_100, cycle: 4), host, rotation, true, false);
        Assert.Equal(2, rotation.Calls);
        Assert.Equal(2, host.Requests);
    }

    [Fact]
    public void OnlyCastsOnTheCurrentOnlineListTriggerMitigation()
    {
        IReadOnlySet<uint>? list = null;
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, () => list, diagnosticsEnabled: false);
        var host = new Host();
        using var rotation = new MitigationRotation();
        var frame = Frame(100, [Enemy(20, 41, 1_300), Enemy(30, 43, 1_500)]);

        Assert.False(scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false).Succeeded);
        Assert.Equal(0, rotation.Calls);

        list = new HashSet<uint> { 43 };
        frame = Frame(2_100, [Enemy(20, 41, 1_300), Enemy(30, 43, 1_500)]);
        Assert.True(scheduler.ExecuteFrame(frame, State(2_100, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(43u, rotation.LastRequest.EnemyActionId);
    }

    [Theory]
    [InlineData(7ul, 42u, JobRole.Tank, true, true, true)]
    [InlineData(8ul, 42u, JobRole.Tank, true, true, false)]
    [InlineData(null, 42u, JobRole.Tank, true, true, false)]
    [InlineData(7ul, 43u, JobRole.Tank, true, true, false)]
    [InlineData(7ul, 42u, JobRole.Healer, true, true, true)]
    [InlineData(7ul, 42u, JobRole.Healer, false, true, false)]
    [InlineData(7ul, 42u, JobRole.Tank, false, true, false)]
    [InlineData(7ul, 42u, JobRole.Tank, true, false, false)]
    public void TankBusterUsesTheCastTargetAndCanMitigateWithIdleGcd(
        ulong? target, uint actionId, JobRole role, bool supports, bool enabled, bool expected)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = enabled },
            aoeActions: null, diagnosticsEnabled: false,
            tankBusterActions: static () => new HashSet<uint> { 42 });
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: supports);
        var cast = Enemy(30, actionId, 1_500) with { CastTargetObjectId = target, CurrentTargetObjectId = 7 };
        var frame = Frame(100, [cast]);
        frame = frame with { Player = frame.Player with { Role = role } };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false).Succeeded);
        if (expected)
        {
            Assert.Equal(new MitigationRequest(30, 42, 1_600) { TargetObjectId = 7 }, rotation.LastRequest);
            Assert.Equal("tank-buster-mitigation", Assert.Single(scheduler.Attempts).Source);
        }

        frame = frame with { Header = new(400, 1, 1), Entities = new[] { cast with { CastRemainingMs = 1_200 } } };
        scheduler.ExecuteFrame(frame, State(400, gcd: 0, cycle: 2), host, rotation, true, false);
        Assert.Equal(expected ? 1 : 0, host.Requests);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        Assert.Equal(0, rotation.Calls);
    }

    [Theory]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, true, false, false)]
    public void AllyTankBustersRequireOptInAndAValidPartyTarget(bool marker, bool optedIn, bool inParty, bool expected)
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: false, tankBusterActions: static () => new HashSet<uint> { 42 }, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true, includePartyTargets: optedIn);
        var frame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false },
            Party = inParty
                ? new[] { new PartyMemberSnapshot(2, 8, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true } }
                : [],
            ActionStates = new[] { ItemState(MitigationKey, 0) with { IsUsable = false, IsOffCooldown = true } }
        };
        tracker.Observe(frame, active: true);
        if (marker)
            source.Pending.Enqueue(new(8, TankPath, 150));
        frame = frame with
        {
            Header = new(200, 1, 1),
            Entities = marker ? [] : new[] { Enemy(30, 42, 1_400) with { CastTargetObjectId = 8 } }
        };
        tracker.Observe(frame, active: true);

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(200, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        if (expected)
        {
            Assert.Equal(8ul, rotation.LastRequest.TargetObjectId);
            Assert.Equal(marker ? 3_150 : 1_600, rotation.LastRequest.ImpactAtMs);
        }
    }

    [Theory]
    [InlineData(JobRole.Healer, false)]
    [InlineData(JobRole.MeleeDps, false)]
    [InlineData(JobRole.Tank, true)]
    public void TankBusterMarkerAllyMitigationOnlyTargetsPartyTanks(JobRole role, bool expected)
    {
        // 4 人本里单体圆 AoE 的锁定特效也会命中 TankBuster 特效名单，非坦克队友不应因此被判定为死刑点名。
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: false, damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        var job = role == JobRole.Tank ? JobId.Warrior : role == JobRole.Healer ? JobId.WhiteMage : JobId.Dragoon;
        var frame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false },
            Party = new[]
            {
                new PartyMemberSnapshot(2, 8, job, 100, 100, 100, 10_000, 10_000, false)
                {
                    Role = role,
                    IsTargetable = true
                }
            },
            ActionStates = new[] { ItemState(MitigationKey, 0) with { IsUsable = false, IsOffCooldown = true } }
        };
        tracker.Observe(frame, active: true);
        source.Pending.Enqueue(new(8, TankPath, 150));
        frame = frame with { Header = new(200, 1, 1), Entities = Array.Empty<EntitySnapshot>() };
        tracker.Observe(frame, active: true);

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(200, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        if (expected)
            Assert.Equal(8ul, rotation.LastRequest.TargetObjectId);
    }

    [Theory]
    [InlineData(JobRole.Healer, false)]
    [InlineData(JobRole.MeleeDps, false)]
    [InlineData(JobRole.Tank, true)]
    public void WorldTankBusterCastFallbackOnlyProtectsPartyTanks(JobRole role, bool expected)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null);
        using var rotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        var enemy = Enemy(30, 26153, 1_800) with { CastTargetObjectId = 8 };
        var job = role == JobRole.Tank ? JobId.Warrior : role == JobRole.Healer ? JobId.WhiteMage : JobId.Dragoon;
        var frame = Frame(1_000, [enemy]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false },
            Party = new[]
            {
                new PartyMemberSnapshot(2, 8, job, 100, 100, 100, 10_000, 10_000, false)
                {
                    Role = role,
                    IsTargetable = true
                }
            }
        };
        var state = State(1_000, gcd: 0) with { TankBusterAtMs = 2_750 };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, state, new Host(), rotation, true, false).Succeeded);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        if (expected)
            Assert.Equal(new MitigationRequest(30, 26153, 2_800) { TargetObjectId = 8 }, rotation.LastRequest);
    }

    [Fact]
    public void ASpellOnBothListsTargetingATankTriggersOnlyTankBusterMitigationAndDoesNotBroadcastToDps()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: static () => new HashSet<uint> { 42 }, diagnosticsEnabled: false,
            tankBusterActions: static () => new HashSet<uint> { 42 });
        var host = new Host();
        using var tankRotation = new MitigationRotation(tankBuster: true);
        var cast = Enemy(30, 42, 2_000) with { CastTargetObjectId = 7 };
        var tankFrame = Frame(100, [cast]) with { Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false } };

        Assert.True(scheduler.ExecuteFrame(tankFrame, State(100), host, tankRotation, true, false).Succeeded);
        tankFrame = tankFrame with { Header = new(800, 1, 1), Entities = new[] { cast with { CastRemainingMs = 1_300 } } };
        Assert.False(scheduler.ExecuteFrame(tankFrame, State(800, cycle: 2), host, tankRotation, true, false).Succeeded);
        Assert.Equal(new[] { "tank-buster-mitigation" }, scheduler.Attempts.Select(attempt => attempt.Source));
        Assert.Equal(1, tankRotation.TankBusterCalls);
        Assert.Equal(0, tankRotation.Calls);

        var dpsScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: static () => new HashSet<uint> { 42 }, diagnosticsEnabled: false,
            tankBusterActions: static () => new HashSet<uint> { 42 });
        using var dpsRotation = new MitigationRotation(tankBuster: false);
        var dpsFrame = Frame(100, [cast with { CastTargetObjectId = 8 }]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Bard, Role = JobRole.RangedDps, IsDead = false },
            Party = new[] { default(PartyMemberSnapshot) with { ObjectId = 8, Role = JobRole.Tank, IsDead = false } }
        };
        Assert.False(dpsScheduler.ExecuteFrame(dpsFrame, State(100), new Host(), dpsRotation, true, false).Succeeded);
        Assert.Equal(0, dpsRotation.Calls);
        Assert.Equal(0, dpsRotation.TankBusterCalls);
    }

    [Theory]
    [InlineData(false, true, false, true, 1_500, 1_000, 0)]
    [InlineData(true, false, false, true, 1_500, 1_000, 0)]
    [InlineData(true, true, true, true, 1_500, 1_000, 0)]
    [InlineData(true, true, false, false, 1_500, 1_000, 0)]
    [InlineData(true, true, false, true, 3_001, 1_000, 0)]
    [InlineData(true, true, false, true, 650, 1_000, 0)]
    [InlineData(true, true, false, true, 1_500, 0, 500)]
    public void GuardsLeaveTheMitigationCallbackIdle(bool auto, bool enabled, bool paused, bool inCombat, long remaining, float gcd, float animationLock)
    {
        var scheduler = Scheduler(auto);
        var host = new Host();
        using var rotation = new MitigationRotation();
        var frame = Frame(100, [Enemy(20, 41, remaining)]);
        frame = frame with { Encounter = frame.Encounter with { InCombat = inCombat } };

        scheduler.ExecuteFrame(frame, State(100, gcd, animationLock), host, rotation, enabled, paused);

        Assert.Equal(0, rotation.Calls);
        Assert.Equal(0, host.Requests);
    }

    [Fact]
    public void LiveValidationFailureCanRetryBeforeImpact()
    {
        var scheduler = Scheduler();
        var host = new Host { Validation = ErrorCode.ActionUnavailable };
        using var rotation = new MitigationRotation();

        var rejected = scheduler.ExecuteFrame(Frame(100, [Enemy(20, 41, 1_900)]), State(100), host, rotation, true, false);
        Assert.Equal(ErrorCode.ActionUnavailable, rejected.ErrorCode);

        host.Validation = ErrorCode.None;
        scheduler.ExecuteFrame(Frame(200, [Enemy(20, 41, 1_800)]), State(200), host, rotation, true, false);
        Assert.Equal(1, rotation.Calls);
        Assert.Equal(0, host.Requests);

        var retried = scheduler.ExecuteFrame(Frame(350, [Enemy(20, 41, 1_650)]), State(350), host, rotation, true, false);
        Assert.True(retried.Succeeded);
        Assert.Equal(2, rotation.Calls);
        Assert.Equal(1, host.Requests);
    }

    [Theory]
    [InlineData(ActionKind.Gcd, true)]
    [InlineData(ActionKind.Ogcd, false)]
    public void OnlyReadyCatalogAbilitiesCanBeSubmitted(ActionKind kind, bool ready)
    {
        var scheduler = Scheduler();
        var host = new Host();
        using var rotation = new MitigationRotation(kind);
        var frame = Frame(100, [Enemy(20, 41, 1_500)]);
        frame = frame with { ActionStates = new[] { frame.ActionStates.Span[0] with { IsUsable = ready } } };

        scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false);

        Assert.Equal(1, rotation.Calls);
        Assert.Equal(0, host.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackageCallbackRespectsSessionAndIsolatesFailures(bool throws)
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        registry.RegisterSession(session, () => { });
        var request = new MitigationRequest(20, 41, 1_600);
        var calls = 0;
        MitigationCallback handler = (frame, context, incoming) =>
        {
            calls++;
            Assert.Equal(request, incoming);
            Assert.Equal(1, context.ExecutionEpoch);
            if (throws)
                throw new InvalidOperationException("Mitigation resolution failed.");
            return new(MitigationKey, ActionTarget.Self);
        };
        var frozen = Rotation.Create().Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .Mitigation(handler).Freeze();
        var callback = registry.Register(session, PackageCallbackKind.Mitigation, Assert.IsType<MitigationCallback>(frozen.Mitigation));
        var identity = new RotationIdentity(new PackageId("pkg"), new RotationId("rot"));
        var metadata = new RotationMetadata(identity, "Test", "Author", [JobId.Bard], 1, 100, "Combat");
        var callbacks = new PackageCallbackMap { Resolvers = [], Commands = [], Plans = [], Mitigation = callback };
        using var proxy = new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));

        Assert.Equal(!throws, proxy.ResolveMitigation(Frame(100, []), request, 1).HasValue);
        Assert.False(proxy.Faulted);
        registry.Close(session);
        frozen.ClearDelegates();
        Assert.Null(frozen.Mitigation);
        Assert.Null(proxy.ResolveMitigation(Frame(100, []), request, 1));
        Assert.Equal(0, registry.CallbackCount);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(true, false, false, false, 7ul, true)]
    [InlineData(true, true, false, false, 7ul, false)]
    [InlineData(true, false, true, false, 7ul, false)]
    [InlineData(false, false, false, false, 7ul, false)]
    [InlineData(true, false, false, true, 7ul, true)]
    [InlineData(true, false, false, false, 8ul, true)]
    [InlineData(true, false, false, false, 9ul, false)]
    public void UnlistedBossCastTriggersTankBusterOnlyForNonInterruptibleBossHitsOnTanks(
        bool isBoss, bool interruptible, bool dummy, bool listedAsAoe, ulong target, bool expected)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            listedAsAoe ? static () => new HashSet<uint> { 999 } : null,
            diagnosticsEnabled: true);
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        var boss = Enemy(30, 999, 4_000) with
        {
            IsBoss = isBoss,
            IsCastInterruptible = interruptible,
            IsDummy = dummy,
            InCombat = true,
            CastTargetObjectId = target
        };
        var frame = Frame(100, [boss]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false },
            Party = new[]
            {
                default(PartyMemberSnapshot) with { ObjectId = 8, Role = JobRole.Tank, IsDead = false },
                default(PartyMemberSnapshot) with { ObjectId = 9, Role = JobRole.MeleeDps, IsDead = false }
            }
        };

        var result = scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false);

        Assert.Equal(expected, result.Succeeded);
        Assert.Equal(expected ? 1 : 0, rotation.TankBusterCalls);
        Assert.Equal(0, rotation.Calls);
        if (expected)
        {
            Assert.Equal(new MitigationRequest(30, 999, 4_100) { TargetObjectId = target }, rotation.LastRequest);
            var verdict = Assert.IsType<MitigationVerdict>(scheduler.Verdicts.LastMitigation);
            Assert.Equal(MitigationHintSource.BossCast, verdict.Incoming.Source);
        }
    }

    [Fact]
    public void AoeListedBossCastTargetingPartyTankDoesNotBroadcastMitigationToDps()
    {
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: static () => new HashSet<uint> { 42 },
            diagnosticsEnabled: false,
            damageMarkers: tracker);
        var host = new Host();
        using var rotation = new MitigationRotation();
        var boss = Enemy(30, 42, 2_000) with { IsBoss = true, InCombat = true, CastTargetObjectId = 8 };
        var frame = Frame(100, [boss]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Bard, Role = JobRole.RangedDps, IsDead = false },
            Party = new[] { default(PartyMemberSnapshot) with { ObjectId = 8, Role = JobRole.Tank, IsDead = false } }
        };
        tracker.Observe(frame, active: true);

        Assert.False(scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false).Succeeded);
        Assert.Equal(0, rotation.Calls);

        // 当同波次对点名坦克附带明确分摊标记时，允许全队按分摊处理。
        source.Pending.Enqueue(new(8, "vfx/lockon/eff/com_share.avfx", 150));
        frame = frame with { Header = new(200, 1, 1), Entities = new[] { boss with { CastRemainingMs = 1_900 } } };
        tracker.Observe(frame, active: true);
        Assert.True(scheduler.ExecuteFrame(frame, State(200, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
        Assert.Equal(DamageMarkerKind.Stack, rotation.LastRequest.MarkerKind);
    }

    [Fact]
    public void TankOnlyOrDualVfxSpreadMarkersRouteToTankBusterWithoutBroadcastingPartyMitigation()
    {
        // 1. 单/双坦克点名小范围 AoE（Spread 标记）或同坦克叠加死刑+分散标记时，不向 DPS 广播团减，仅走坦克死刑。
        var dpsSource = new MarkerSource();
        var dpsTracker = new DamageMarkerTracker(dpsSource, ClassifyMarker);
        var dpsScheduler = new CombatScheduler(
            new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null,
            diagnosticsEnabled: false,
            damageMarkers: dpsTracker);
        using var dpsRotation = new MitigationRotation();
        var dpsFrame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Bard, Role = JobRole.RangedDps, IsDead = false },
            Party = new[]
            {
                default(PartyMemberSnapshot) with { ObjectId = 8, Role = JobRole.Tank, IsDead = false },
                default(PartyMemberSnapshot) with { ObjectId = 9, Role = JobRole.Tank, IsDead = false }
            }
        };
        dpsTracker.Observe(dpsFrame, active: true);
        dpsSource.Pending.Enqueue(new(8, SpreadPath, 150));
        dpsSource.Pending.Enqueue(new(9, SpreadPath, 160));
        dpsSource.Pending.Enqueue(new(8, TankPath, 170));
        dpsFrame = dpsFrame with { Header = new(200, 1, 1) };
        dpsTracker.Observe(dpsFrame, active: true);

        Assert.False(dpsScheduler.ExecuteFrame(dpsFrame, State(200), new Host(), dpsRotation, true, false).Succeeded);
        Assert.Equal(0, dpsRotation.Calls);

        // 坦克本地观察同一对标记时，触发死刑减伤且同样不触发团减。
        var tankSource = new MarkerSource();
        var tankTracker = new DamageMarkerTracker(tankSource, ClassifyMarker);
        var tankScheduler = new CombatScheduler(
            new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null,
            diagnosticsEnabled: false,
            damageMarkers: tankTracker);
        using var tankRotation = new MitigationRotation(tankBuster: true);
        var tankFrame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 8, JobId = JobId.Warrior, Role = JobRole.Tank, IsDead = false },
            Party = new[]
            {
                default(PartyMemberSnapshot) with { ObjectId = 7, JobId = JobId.Bard, Role = JobRole.RangedDps, IsDead = false },
                default(PartyMemberSnapshot) with { ObjectId = 9, JobId = JobId.Paladin, Role = JobRole.Tank, IsDead = false }
            }
        };
        tankTracker.Observe(tankFrame, active: true);
        tankSource.Pending.Enqueue(new(8, SpreadPath, 150));
        tankSource.Pending.Enqueue(new(8, TankPath, 170));
        tankFrame = tankFrame with { Header = new(200, 1, 1) };
        tankTracker.Observe(tankFrame, active: true);

        Assert.True(tankScheduler.ExecuteFrame(tankFrame, State(200, gcd: 0), new Host(), tankRotation, true, false).Succeeded);
        Assert.Equal(1, tankRotation.TankBusterCalls);
        Assert.Equal(0, tankRotation.Calls);

        // 2. 包含非坦克在内的多成员分散波次升级为团伤，保留自身为 MarkerTargetObjectId 且波内后续标记去重。
        dpsFrame = dpsFrame with { Header = new(4_000, 1, 1) };
        dpsTracker.Observe(dpsFrame, active: true);
        dpsSource.Pending.Enqueue(new(8, SpreadPath, 3_950));
        dpsSource.Pending.Enqueue(new(7, SpreadPath, 3_960));
        dpsFrame = dpsFrame with { Header = new(4_050, 1, 1) };
        dpsTracker.Observe(dpsFrame, active: true);

        Assert.True(dpsScheduler.ExecuteFrame(dpsFrame, State(4_050, cycle: 2), new Host(), dpsRotation, true, false).Succeeded);
        Assert.Equal(1, dpsRotation.Calls);
        Assert.Equal(DamageMarkerKind.Spread, dpsRotation.LastRequest.MarkerKind);
        Assert.Equal(7ul, dpsRotation.LastRequest.MarkerTargetObjectId);

        dpsSource.Pending.Enqueue(new(9, SpreadPath, 4_080));
        dpsFrame = dpsFrame with { Header = new(4_100, 1, 1) };
        dpsTracker.Observe(dpsFrame, active: true);
        Assert.False(dpsScheduler.ExecuteFrame(dpsFrame, State(4_100, cycle: 3), new Host(), dpsRotation, true, false).Succeeded);
        Assert.Equal(1, dpsRotation.Calls);
    }

    [Fact]
    public void WorldRaidwideCollidingWithConfirmedTankBusterIsSuppressedWhileDistinctRaidwideFires()
    {
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null,
            diagnosticsEnabled: false,
            tankBusterActions: static () => new HashSet<uint> { 42 });
        var host = new Host();
        using var rotation = new MitigationRotation();
        var cast = Enemy(30, 42, 1_800) with { IsBoss = true, InCombat = true, CastTargetObjectId = 8 };
        var frame = Frame(1_000, [cast]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Bard, Role = JobRole.RangedDps, IsDead = false },
            Party = new[] { default(PartyMemberSnapshot) with { ObjectId = 8, Role = JobRole.Tank, IsDead = false } }
        };

        // 与死刑同一落地时刻冲突的 Raidwide 预测被抑制，不广播给 DPS。
        Assert.False(scheduler.ExecuteFrame(frame, State(1_000) with { RaidwideAtMs = 2_750 }, host, rotation, true, false).Succeeded);
        Assert.Equal(0, rotation.Calls);

        // 落地时刻明显不同的真全屏 AOEs 仍正常触发。
        Assert.True(scheduler.ExecuteFrame(frame, State(1_000, cycle: 2) with { RaidwideAtMs = 3_600 }, host, rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
        Assert.Equal(new MitigationRequest(0, 0, 3_600), rotation.LastRequest);
    }

    [Fact]
    public void TimelineEventsTriggerAndEnrichTankBusterAndRaidwideRequestsWithoutOnlineLists()
    {
        TimelineEncounterEvent[] events =
        [
            new("tb-1", 10_000, 5001, "Heavy Buster", 4_000, 14_000,
                TimelineEncounterEventKind.TankBuster, TimelineDamageType.Magical, TimelineEventSeverity.Lethal),
            new("rw-1", 20_000, 5002, "Multi Raidwide", 3_000, 23_000,
                TimelineEncounterEventKind.MultiHit, TimelineDamageType.Magical, TimelineEventSeverity.High)
        ];
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null, diagnosticsEnabled: true, timelineEvents: () => events);
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true);

        var busterEnemy = Enemy(30, 5001, 4_200) with { IsBoss = true, CastTargetObjectId = 7 };
        var busterFrame = Frame(100, [busterEnemy]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false }
        };
        Assert.True(scheduler.ExecuteFrame(busterFrame, State(100, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 5001, 4_300)
        {
            TargetObjectId = 7,
            DamageType = TimelineDamageType.Magical,
            Severity = TimelineEventSeverity.Lethal
        }, rotation.LastRequest);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);

        var aoeEnemy = Enemy(30, 5002, 2_500);
        var aoeFrame = Frame(5_000, [aoeEnemy]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false }
        };
        Assert.True(scheduler.ExecuteFrame(aoeFrame, State(5_000, cycle: 2), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 5002, 7_500)
        {
            DamageType = TimelineDamageType.Magical,
            Severity = TimelineEventSeverity.High,
            IsMultiHit = true
        }, rotation.LastRequest);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);
    }

    [Fact]
    public void PhaseEventsEnrichCastAliasesAndTriggerInstantMitigationPreAlert()
    {
        var phaseEvents = new TimelineEncounterEvent[]
        {
            new("alias-aoe", 5_000, 6001, "Cast Alias", 2_500, 2_500,
                TimelineEncounterEventKind.Raidwide, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1")
            {
                ActionIds = [6002]
            },
            new("instant-aoe", 10_000, 7001, "Instant Raidwide", 0, 0,
                TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.Medium, "p1"),
            new("instant-tb", 15_000, 7002, "Instant Buster", 0, 0,
                TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1"),
            new("low-mech", 20_000, 7003, "Low Mechanic", 0, 0,
                TimelineEncounterEventKind.Mechanic, TimelineDamageType.Unknown, TimelineEventSeverity.Low, "p1"),
        };
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], new TimelinePhaseGraph("p1",
        [
            new("p1", "Phase 1", null, [], phaseEvents, [], []),
        ]));

        var phaseState = new TimelinePhaseState("p1", 1_000, 0);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            timelineContext: () => (schedule, phaseState));
        var host = new Host();
        using var rotation = new MitigationRotation(tankBuster: true);

        // 1. Alias match on active enemy cast enriches DamageType and Severity from phase-local event.
        var aliasEnemy = Enemy(30, 6002, 2_000) with { IsBoss = true, CurrentTargetObjectId = 7 };
        var aliasFrame = Frame(1_000, [aliasEnemy]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false }
        };
        Assert.True(scheduler.ExecuteFrame(aliasFrame, State(1_000, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 6002, 3_000)
        {
            DamageType = TimelineDamageType.Physical,
            Severity = TimelineEventSeverity.High
        }, rotation.LastRequest);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);

        // 2. Instant Raidwide (CastMs=0, Severity=Medium) at remaining=2500ms triggers TimelineEvent pre-mitigation once.
        phaseState = new TimelinePhaseState("p1", 7_500, 0);
        var boss = Enemy(30, 0, 0) with { IsCasting = false, CastActionId = null, CastRemainingMs = null, IsBoss = true, CurrentTargetObjectId = 7 };
        var instantAoeFrame = Frame(7_500, [boss]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false }
        };
        Assert.True(scheduler.ExecuteFrame(instantAoeFrame, State(7_500, cycle: 2, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 7001, 10_000)
        {
            DamageType = TimelineDamageType.Magical,
            Severity = TimelineEventSeverity.Medium
        }, rotation.LastRequest);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);

        // Same instant Raidwide on next frame must deduplicate.
        phaseState = new TimelinePhaseState("p1", 7_700, 0);
        Assert.False(scheduler.ExecuteFrame(instantAoeFrame with { Header = new(7_700, 1, 1) }, State(7_700, cycle: 3, gcd: 0), host, rotation, true, false).Succeeded);

        // 3. Instant TankBuster resolves boss aggro target and triggers TankBuster mitigation.
        phaseState = new TimelinePhaseState("p1", 11_500, 0);
        var instantTbFrame = Frame(11_500, [boss]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false }
        };
        Assert.True(scheduler.ExecuteFrame(instantTbFrame, State(11_500, cycle: 4, gcd: 0), host, rotation, true, false).Succeeded);
        Assert.Equal(new MitigationRequest(30, 7002, 15_000)
        {
            TargetObjectId = 7,
            DamageType = TimelineDamageType.Physical,
            Severity = TimelineEventSeverity.High
        }, rotation.LastRequest);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);

        // 4. Low-severity Mechanic does not trigger pre-mitigation.
        phaseState = new TimelinePhaseState("p1", 18_000, 0);
        var lowMechFrame = Frame(18_000, [boss]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, Role = JobRole.Tank, IsDead = false }
        };
        Assert.False(scheduler.ExecuteFrame(lowMechFrame, State(18_000, cycle: 5, gcd: 0), host, rotation, true, false).Succeeded);
    }

    [Fact]
    public void TimelineKnockbackDrivesAntiKnockbackWithoutExternalHints()
    {
        const uint armsLengthId = 7548;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Ogcd(armsLengthId, recastMs: 120_000, rangeYalms: 0) with { Level = 32 }]);

        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], new TimelinePhaseGraph("p1",
        [
            new("p1", "Phase 1", null, [],
            [
                new("kb-1", 10_000, 8001, "Knockback", 3_000, 3_000,
                    TimelineEncounterEventKind.Knockback, TimelineDamageType.Unknown, TimelineEventSeverity.High, "p1")
            ], [], []),
        ]));

        var timelineService = new CombatTimelineService();
        timelineService.Set(schedule);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoAntiKnockback = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config,
            CombatRoutineServiceStubs.PluginInterface(), new EncounterTimelineLoader(), timelineService,
            new WorldProbe(config, world, auras));
        service.IsEnabled = true;

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        // At remaining = 4500ms (inside KnockbackLeadMs + 1000, outside DefaultKnockbackLeadMs=4200ms): HostState populated, action held.
        timelineService.SetPhaseState(new TimelinePhaseState("p1", 8_500, 0));
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.NotNull(service.Snapshot.HostState.KnockbackAtMs);
        Assert.Equal(0, world.ActionRequests);

        // At remaining = 3500ms (inside DefaultKnockbackLeadMs=4200ms): Arm's Length is submitted once.
        timelineService.SetPhaseState(new TimelinePhaseState("p1", 9_500, 0));
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(armsLengthId, Assert.Single(service.Snapshot.Attempts).ActualId);
    }

    [Fact]
    public void PlannerAntiKnockbackWindowWidensLeadWithoutAlteringInactiveDefaultGate()
    {
        const uint armsLengthId = 7548;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        world.DeclareRange([SimulatedActionSpec.Ogcd(armsLengthId, recastMs: 120_000, rangeYalms: 0) with { Level = 32 }]);

        var decision = new FrameworkActionDecision(
            new CombatRoutineSettings { IsEnabled = true, AutoAntiKnockback = true },
            world);

        var solverResult = new SolverResult
        {
            Tier = SolveTier.L0Stay,
            TimeUntilMandatoryMoveSec = float.PositiveInfinity
        };

        // 未激活规划窗口（默认）：4500ms 超过 4200ms 默认阈值，不触发亲疏自行且适配器不放宽 KnockbackAtMs。
        var inactiveCtx = new MechanicsSolverHintsContext
        {
            SampledAtMs = 1_000L,
            NextKnockbackInSec = 4.5f,
            KnockbackLeadMs = FrameworkActionDecision.DefaultKnockbackLeadMs,
            HasActiveModule = true,
            AntiKnockbackPlan = AntiKnockbackPlanMode.None
        };
        var inactiveOutput = MechanicsSolverHintsAdapter.Convert(in solverResult, in inactiveCtx);
        Assert.Null(inactiveOutput.KnockbackAtMs);
        Assert.False(inactiveOutput.WorldHints.AntiKnockbackWindow.IsActive);

        var inactiveFrame = Frame(1_000L, []) with
        {
            Encounter = default(EncounterSnapshot) with { DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Bard, Role = JobRole.RangedDps, InCombat = true, IsDead = false },
            WorldHints = inactiveOutput.WorldHints
        };
        Assert.Null(decision.Select(in inactiveFrame, canUseOgcd: true, out _, knockbackAtMs: 5_500L));

        // 激活规划窗口 [400, 5000]：4600ms 落入窗口，适配器发布 KnockbackAtMs 且 Select 提交亲疏自行。
        var activeWindow = new AntiKnockbackWindow(400L, 5_000L, 3_700L);
        var activeCtx = inactiveCtx with
        {
            NextKnockbackInSec = 4.6f,
            AntiKnockbackPlan = AntiKnockbackPlanMode.PlanAUseAntiKnockback,
            AntiKnockbackWindow = activeWindow
        };
        var activeOutput = MechanicsSolverHintsAdapter.Convert(in solverResult, in activeCtx);
        Assert.Equal(5_600L, activeOutput.KnockbackAtMs);
        Assert.Equal(activeWindow, activeOutput.WorldHints.AntiKnockbackWindow);

        var activeFrame = inactiveFrame with { WorldHints = activeOutput.WorldHints };
        var choice = decision.Select(in activeFrame, canUseOgcd: true, out _, knockbackAtMs: activeOutput.KnockbackAtMs);
        Assert.NotNull(choice);
        Assert.Equal(armsLengthId, choice!.Value.ActionId);
    }

    [Fact]
    public void WorldTankBusterMaskResolvesLocalPlayerByPartySlotAndFallsBackOnlyWhenPlayerOmitted()
    {
        // 1. 本地玩家（治疗）在 3 号位、队友坦克在 1 号位，仅标记 1 号位（mask = 1UL）：
        //    不得把 bit 0 误认为本地玩家；开启队友保护时只对 1 号位队友释放死刑减伤，关闭队友保护时不触发。
        var nonTankFrame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.WhiteMage, Role = JobRole.Healer, IsDead = false },
            Party = new[]
            {
                new PartyMemberSnapshot(1, 8, JobId.Warrior, 100, 100, 100, 0, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
                new PartyMemberSnapshot(3, 7, JobId.WhiteMage, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Healer, IsTargetable = true }
            }
        };

        var selfOnlyScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false);
        using var selfOnlyRotation = new MitigationRotation(tankBuster: true, includePartyTargets: false);
        Assert.False(selfOnlyScheduler.ExecuteFrame(
            nonTankFrame,
            State(100, gcd: 0) with { TankBusterAtMs = 2_000, TankBusterPlayersMask = 1UL },
            new Host(),
            selfOnlyRotation,
            true,
            false).Succeeded);
        Assert.Equal(0, selfOnlyRotation.TankBusterCalls);

        var allyScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false);
        using var allyRotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        Assert.True(allyScheduler.ExecuteFrame(
            nonTankFrame,
            State(100, gcd: 0) with { TankBusterAtMs = 2_000, TankBusterPlayersMask = 1UL },
            new Host(),
            allyRotation,
            true,
            false).Succeeded);
        Assert.Equal(1, allyRotation.TankBusterCalls);
        Assert.Equal(8ul, allyRotation.LastRequest.TargetObjectId);

        // 2. 本地玩家在 2 号位且 mask 置位第 2 位（1UL << 1）：正确识别自身受击。
        var slotTwoFrame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Paladin, Role = JobRole.Tank, IsDead = false },
            Party = new[]
            {
                new PartyMemberSnapshot(1, 8, JobId.Warrior, 100, 100, 100, 0, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
                new PartyMemberSnapshot(2, 7, JobId.Paladin, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true }
            }
        };
        var slotTwoScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false);
        using var slotTwoRotation = new MitigationRotation(tankBuster: true, includePartyTargets: false);
        Assert.True(slotTwoScheduler.ExecuteFrame(
            slotTwoFrame,
            State(100, gcd: 0) with { TankBusterAtMs = 2_000, TankBusterPlayersMask = 1UL << 1 },
            new Host(),
            slotTwoRotation,
            true,
            false).Succeeded);
        Assert.Equal(1, slotTwoRotation.TankBusterCalls);
        Assert.Equal(7ul, slotTwoRotation.LastRequest.TargetObjectId);

        // 3. Party 快照未包含本地玩家（单人/旧快照形态）时，才回退到 (mask & 1UL) != 0。
        var omittedPlayerFrame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Warrior, Role = JobRole.Tank, IsDead = false },
            Party = ReadOnlyMemory<PartyMemberSnapshot>.Empty
        };
        var fallbackScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false);
        using var fallbackRotation = new MitigationRotation(tankBuster: true, includePartyTargets: false);
        Assert.True(fallbackScheduler.ExecuteFrame(
            omittedPlayerFrame,
            State(100, gcd: 0) with { TankBusterAtMs = 2_000, TankBusterPlayersMask = 1UL },
            new Host(),
            fallbackRotation,
            true,
            false).Succeeded);
        Assert.Equal(1, fallbackRotation.TankBusterCalls);
        Assert.Equal(7ul, fallbackRotation.LastRequest.TargetObjectId);
    }

    [Fact]
    public void WorldTankBusterPlayersMaskOnlyProtectsAllyTanksAndIgnoresNonTankAllies()
    {
        // 4 人本：Slot 1 为非坦克 DPS（8），Slot 2 为本地玩家战士（7）；即使掩码置位 bit 0 或 bit 0|1，也不得向 DPS 触发支援减。
        var dungeonFrame = Frame(1_000, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7UL, JobId = JobId.Warrior, Role = JobRole.Tank, IsDead = false },
            Party = new[]
            {
                new PartyMemberSnapshot(1, 8UL, JobId.Pictomancer, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.MagicDps, IsTargetable = true },
                new PartyMemberSnapshot(2, 7UL, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true }
            }
        };

        var dpsOnlyScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false);
        using var dpsOnlyRotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        Assert.False(dpsOnlyScheduler.ExecuteFrame(
            dungeonFrame,
            State(1_000, gcd: 0) with { TankBusterAtMs = 3_000, TankBusterPlayersMask = 0b0001UL },
            new Host(),
            dpsOnlyRotation,
            true,
            false).Succeeded);
        Assert.Equal(0, dpsOnlyRotation.TankBusterCalls);

        // 8 人本：置位非坦克与搭档坦克时，仅保护搭档坦克（9），忽略非坦克队友（8）。
        var raidFrame = dungeonFrame with
        {
            Party = new[]
            {
                new PartyMemberSnapshot(1, 8UL, JobId.Pictomancer, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.MagicDps, IsTargetable = true },
                new PartyMemberSnapshot(2, 7UL, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
                new PartyMemberSnapshot(3, 9UL, JobId.Paladin, 100, 100, 100, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true }
            }
        };
        var raidScheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false);
        using var raidRotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);
        Assert.True(raidScheduler.ExecuteFrame(
            raidFrame,
            State(1_000, gcd: 0) with { TankBusterAtMs = 3_000, TankBusterPlayersMask = (1UL << 0) | (1UL << 2) },
            new Host(),
            raidRotation,
            true,
            false).Succeeded);
        Assert.Equal(1, raidRotation.TankBusterCalls);
        Assert.Equal(9UL, raidRotation.LastRequest.TargetObjectId);
    }

    [Fact]
    public void HostPublishesSurvivalForecastOnMitigationRequest()
    {
        var effects = new FakeEnemyActionEffects();
        using var tracker = new IncomingDamageForecastTracker(effects);
        var scheduler = new CombatScheduler(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null,
            diagnosticsEnabled: false, damageForecast: tracker);
        using var rotation = new MitigationRotation(tankBuster: true);
        var host = new Host();
        var enemy = Enemy(30, 42, 1_800) with { CastTargetObjectId = 7 };
        var frame = Frame(1_000, [enemy]) with
        {
            Player = default(PlayerSnapshot) with
            {
                ObjectId = 7,
                JobId = JobId.Paladin,
                Role = JobRole.Tank,
                IsDead = false,
                CurrentHp = 6_000,
                MaxHp = 10_000
            }
        };
        tracker.Observe(frame);
        effects.EnqueueDamage(new EnemyActionDamage(30, 42, 0, 7, 8_000, false, false, false, 0));
        tracker.Observe(frame with { Header = new(1_100, 1, 1) });

        Assert.True(scheduler.ExecuteFrame(frame, State(1_000, gcd: 0) with { TankBusterAtMs = 2_800 },
            host, rotation, true, false).Succeeded);
        var request = rotation.LastRequest;
        Assert.NotNull(request.Forecast);
        Assert.Equal(8_000u, request.Forecast!.Value.PredictedDamage);
        Assert.Equal(6_000u, request.Forecast.Value.EffectiveHp);
        Assert.True(request.Forecast.Value.Lethal);
    }

    private static CombatScheduler Scheduler(bool enabled = true) =>
        new(new CombatRoutineSettings { AutoMitigation = enabled }, static () => new HashSet<uint> { 41, 42 }, diagnosticsEnabled: false);

    private static DamageMarkerKind ClassifyMarker(string path) => OnlineDataCenter.ClassifyDamageVfx(path,
        new HashSet<string> { "vfx/lockon/eff/com_share4a1" },
        new HashSet<string> { "vfx/lockon/eff/com_share", "vfx/lockon/eff/x6r9_loc01_t0a1" },
        new HashSet<string> { "vfx/lockon/eff/x6r9_loc01_t0a1" },
        new HashSet<string> { "vfx/lockon/eff/tank_lockon" });

    // 时间轴脚本 mit.* 监听已接管的机制事件：自动减伤不再重复响应，未接管事件照常由自动减伤兜底。
    [Fact]
    public void TimelineScriptCoveredEventSuppressesAutoMitigation()
    {
        var ev = Hit("p1_hit1", 4_000, actionId: 9001);
        var schedule = Timeline(ev);
        using var covered = new MitigationRotation();
        var coveredScheduler = MitigationScheduler(schedule, (phase, id) => phase == "p1" && id == "p1_hit1");
        Assert.False(coveredScheduler.ExecuteFrame(Frame(1_000, []), State(1_000, gcd: 0), new Host(), covered, true, false).Succeeded);
        Assert.Equal(0, covered.Calls);

        using var uncovered = new MitigationRotation();
        var uncoveredScheduler = MitigationScheduler(schedule, static (_, _) => false);
        Assert.True(uncoveredScheduler.ExecuteFrame(Frame(1_000, []), State(1_000, gcd: 0), new Host(), uncovered, true, false).Succeeded);
        Assert.Equal(1, uncovered.Calls);
        Assert.Equal(new MitigationRequest(0, 9001, 4_000) { DamageType = ev.DamageType, Severity = ev.Severity }, uncovered.LastRequest);
    }

    // 已接管的较早事件不能让同窗口内更晚的未接管事件饿死：过滤在候选入池前逐条判定。
    [Fact]
    public void ScriptCoveredEarlierEventDoesNotStarveLaterUncoveredEvent()
    {
        var first = Hit("p1_hit1", 3_500, actionId: 9001);
        var second = Hit("p1_hit2", 4_000, actionId: 9002);
        var schedule = Timeline(first, second);
        using var rotation = new MitigationRotation();
        var scheduler = MitigationScheduler(schedule, (_, id) => id == "p1_hit1");

        Assert.True(scheduler.ExecuteFrame(Frame(1_000, []), State(1_000, gcd: 0), new Host(), rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
        Assert.Equal(new MitigationRequest(0, 9002, 4_000) { DamageType = second.DamageType, Severity = second.Severity }, rotation.LastRequest);
    }

    // 读条技能 ID 命中时间轴事件别名时同样视为脚本接管；命中时刻按 ±1.2 秒容差比对。
    [Fact]
    public void ScriptCoverageMatchesTimelineActionAliasAndImpactTolerance()
    {
        var ev = Hit("p1_hit", 2_800, actionId: 9001, aliases: [9101]);
        var schedule = Timeline(ev);
        var frame = Frame(1_000, [Enemy(30, 9101, 1_800)]);
        using var covered = new MitigationRotation();
        var coveredScheduler = MitigationScheduler(schedule, (_, id) => id == "p1_hit");
        Assert.False(coveredScheduler.ExecuteFrame(frame, State(1_000, gcd: 0), new Host(), covered, true, false).Succeeded);
        Assert.Equal(0, covered.Calls);

        using var uncovered = new MitigationRotation();
        var uncoveredScheduler = MitigationScheduler(schedule, static (_, _) => false);
        Assert.True(uncoveredScheduler.ExecuteFrame(frame, State(1_000, gcd: 0), new Host(), uncovered, true, false).Succeeded);
        Assert.Equal(1, uncovered.Calls);
        Assert.Equal(new MitigationRequest(30, 9101, 2_800) { DamageType = ev.DamageType, Severity = ev.Severity }, uncovered.LastRequest);

        // 事件命中 4000、阶段已流逝 1000 -> 期望剩余 3000；读条剩余 1800 差 1200（边界内）判为已接管，1750 差 1250 则放行。
        var toleranceSchedule = Timeline(Hit("p1_hit", 4_000, actionId: 9001));
        using var atBoundary = new MitigationRotation();
        var atBoundaryScheduler = MitigationScheduler(toleranceSchedule, (_, id) => id == "p1_hit");
        Assert.False(atBoundaryScheduler.ExecuteFrame(Frame(1_000, [Enemy(30, 9001, 1_800)]), State(1_000, gcd: 0), new Host(), atBoundary, true, false).Succeeded);
        Assert.Equal(0, atBoundary.Calls);

        using var beyondBoundary = new MitigationRotation();
        var beyondBoundaryScheduler = MitigationScheduler(toleranceSchedule, (_, id) => id == "p1_hit");
        Assert.True(beyondBoundaryScheduler.ExecuteFrame(Frame(1_000, [Enemy(30, 9001, 1_750)]), State(1_000, gcd: 0), new Host(), beyondBoundary, true, false).Succeeded);
        Assert.Equal(1, beyondBoundary.Calls);
    }

    // 无技能 ID 的团伤/死刑提示：脚本接管的死刑事件不能误杀团伤通道，反之亦然。
    [Fact]
    public void ScriptCoverageDoesNotCrossChannelsWhenEnemyActionIdIsUnknown()
    {
        var tankBusterSchedule = Timeline(Hit("p1_tb", 3_000, actionId: 9200, kind: TimelineEncounterEventKind.TankBuster));
        using var aoeRotation = new MitigationRotation();
        var aoeScheduler = MitigationScheduler(tankBusterSchedule, (_, id) => id == "p1_tb");
        var raidwideState = State(1_000, gcd: 0) with { RaidwideAtMs = 3_500 };
        Assert.True(aoeScheduler.ExecuteFrame(Frame(1_000, []), raidwideState, new Host(), aoeRotation, true, false).Succeeded);
        Assert.Equal(1, aoeRotation.Calls);
        Assert.Equal(new MitigationRequest(0, 0, 3_500), aoeRotation.LastRequest);

        var raidwideSchedule = Timeline(Hit("p1_aoe", 3_000, actionId: 9001));
        using var busterRotation = new MitigationRotation(tankBuster: true);
        var busterScheduler = MitigationScheduler(raidwideSchedule, (_, id) => id == "p1_aoe");
        var busterFrame = Frame(1_000, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Paladin, Role = JobRole.Tank, IsDead = false }
        };
        var busterState = State(1_000, gcd: 0) with { TankBusterAtMs = 3_500, TankBusterPlayersMask = 1UL };
        Assert.True(busterScheduler.ExecuteFrame(busterFrame, busterState, new Host(), busterRotation, true, false).Succeeded);
        Assert.Equal(1, busterRotation.TankBusterCalls);
    }

    // 全局事件带阶段时只匹配当前阶段：别的阶段事件不参与本阶段的接管判定。
    [Fact]
    public void ScriptCoverageIgnoresGlobalEventsFromAnotherPhase()
    {
        var globalEvent = Hit("p2_hit", 3_000, phaseId: "p2");
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [globalEvent],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var rotation = new MitigationRotation();
        var scheduler = MitigationScheduler(schedule, (_, id) => id == "p2_hit");

        Assert.True(scheduler.ExecuteFrame(Frame(1_000, []), State(1_000, gcd: 0) with { RaidwideAtMs = 3_000 }, new Host(), rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.Calls);
    }

    [Fact]
    public void TankBusterMarkersExceedingStackThresholdStayBoundedAndDoNotOverflow()
    {
        const int markerCount = 1_000;
        var source = new MarkerSource();
        var tracker = new DamageMarkerTracker(source, ClassifyMarker);
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { AutoMitigation = true },
            aoeActions: null,
            diagnosticsEnabled: false,
            damageMarkers: tracker);
        using var rotation = new MitigationRotation(tankBuster: true, includePartyTargets: true);

        var party = new PartyMemberSnapshot[markerCount];
        for (var i = 0; i < markerCount; i++)
        {
            var id = 1_000UL + (ulong)i;
            party[i] = default(PartyMemberSnapshot) with
            {
                Slot = (byte)(1 + (i % 8)),
                ObjectId = id,
                JobId = JobId.Warrior,
                Role = JobRole.Tank,
                CurrentHp = 100,
                MaxHp = 100,
                IsDead = false,
                IsTargetable = true
            };
        }

        var frame = Frame(100, []) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 1_000UL, JobId = JobId.Paladin, Role = JobRole.Tank, IsDead = false },
            Party = party
        };
        tracker.Observe(frame, active: true);
        for (var i = 0; i < markerCount; i++)
            source.Pending.Enqueue(new(1_000UL + (ulong)i, TankPath, 150 + (i % 10)));

        frame = frame with { Header = new(200, 1, 1) };
        tracker.Observe(frame, active: true);
        Assert.InRange(tracker.TankBusters.Length, 1, 32);

        Assert.True(scheduler.ExecuteFrame(frame, State(200, gcd: 0), new Host(), rotation, true, false).Succeeded);
        Assert.Equal(1, rotation.TankBusterCalls);
    }

    // 只替换原生特效输入，识别和减伤提交都走生产路径。
    private sealed class MarkerSource : IMemApiDamageVfx
    {
        public Queue<DamageVfxObservation> Pending { get; } = new();
        public void SetCaptureActive(bool active)
        {
            if (!active)
                Pending.Clear();
        }
        public bool TryRead(out DamageVfxObservation observation) => Pending.TryDequeue(out observation);
    }

    private static CombatFrame Frame(long now, EntitySnapshot[] enemies) => default(CombatFrame) with
    {
        Header = new(now, 1, 1),
        Player = default(PlayerSnapshot) with { ObjectId = 7, JobId = JobId.Bard, IsDead = false },
        Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress },
        Entities = enemies,
        ActionStates = new[] { ItemState(MitigationKey, 0) }
    };

    private static EntitySnapshot Enemy(ulong id, uint actionId, long remaining) => default(EntitySnapshot) with
    {
        ObjectId = id, Category = CombatEntityCategory.Hostile, IsHostile = true, IsDead = false,
        IsCasting = true, CastActionId = actionId, CastRemainingMs = remaining
    };

    private static TimelineSchedule Timeline(params TimelineEncounterEvent[] phaseEvents) =>
        new(60_000, [], [], [], [], [], new TimelinePhaseGraph("p1",
            [new TimelinePhase("p1", "P1", null, [], phaseEvents, [], [])]));

    private static TimelineEncounterEvent Hit(string id, long impactAtMs, uint actionId = 0,
        TimelineEncounterEventKind kind = TimelineEncounterEventKind.Raidwide,
        TimelineEventSeverity severity = TimelineEventSeverity.High,
        string phaseId = "p1",
        IReadOnlyList<uint>? aliases = null) =>
        new(id, 0, actionId, null, 0, impactAtMs, kind, TimelineDamageType.Magical, severity, phaseId)
        {
            ActionIds = aliases ?? []
        };

    private static CombatScheduler MitigationScheduler(TimelineSchedule schedule, Func<string?, string, bool> coverage) =>
        new(new CombatRoutineSettings { AutoMitigation = true }, aoeActions: null, diagnosticsEnabled: false,
            timelineContext: () => (schedule, new TimelinePhaseState("p1", 1_000, 0)),
            timelineMitigationCoverage: coverage);

    // 包回调给出能力技建议，宿主独立校验动作键与能力技窗口。
    private sealed class MitigationRotation(ActionKind kind = ActionKind.Ogcd, bool tankBuster = false,
        bool includePartyTargets = false, bool prepareFirst = false) : IRotationCallbackHost
    {
        public string Name => "test";
        public string Author => "test";
        public bool SupportsMitigation => true;
        public bool SupportsTankBusterMitigation => tankBuster;
        public bool IncludePartyTankBusterTargets { get; } = includePartyTargets;
        public ActionCatalog ActionCatalog { get; } = new([
            new(MitigationKey, kind, 10, includePartyTargets ? ActionTargetCompatibility.Friendly : ActionTargetCompatibility.Self, false),
            new(PreparationKey, ActionKind.Ogcd, 11, ActionTargetCompatibility.Self, false)
        ]);
        public int Calls { get; private set; }
        public int TankBusterCalls { get; private set; }
        public MitigationRequest LastRequest { get; private set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public MitigationAction? ResolveMitigation(ICombatFrame frame, MitigationRequest request, long epoch)
        {
            Calls++;
            LastRequest = request;
            return prepareFirst && Calls == 1
                ? new(PreparationKey, ActionTarget.Self) { IsPreparation = true }
                : new(MitigationKey, ActionTarget.Self);
        }
        public MitigationAction? ResolveTankBusterMitigation(ICombatFrame frame, MitigationRequest request, long epoch)
        {
            TankBusterCalls++;
            LastRequest = request;
            return new(MitigationKey, IncludePartyTankBusterTargets && request.TargetObjectId != frame.Player.ObjectId
                ? ActionTarget.ForObjectId(request.TargetObjectId) : ActionTarget.Self);
        }
        public void Dispose() { }
    }
}

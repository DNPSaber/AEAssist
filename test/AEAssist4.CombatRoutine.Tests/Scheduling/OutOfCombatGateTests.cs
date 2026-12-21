using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// 脱战优先准备；主动攻击获准后才进入常规队列，倒计时仍按预拉规则处理。
public sealed class OutOfCombatGateTests
{
    // 真机脱战时游戏明确报 InCombat=false；帧来源不覆写遭遇快照时是 Unknown，走不到这条 gate。
    private static readonly EncounterSnapshot OutOfCombat =
        new(false, null, null, 1, null, DutyState.None, 0, false, false, null, null);

    [Fact]
    public void OutOfCombatFramesSkipRegularResolvers()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings(), null);
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));

        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, rotation.Calls);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void RegularLanesRequireAnAuthorizedTargetAndKeepRealCombatState(bool enabled, bool ignored)
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { ProactiveAttackEnabled = enabled }, null);
        var rotation = new LaneProbe();
        var enemy = CombatRoutineServiceFixture.Enemy(8, 100) with
        {
            InCombat = false, IsDead = false, IsTargetable = true, HasIgnoreMarker = ignored, CurrentHp = 100, MaxHp = 100
        };
        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame with
        {
            CurrentTarget = new(8), Entities = new[] { enemy }, EntityIndex = default
        }, State(100, gcd: 0), new Host(), rotation, true, false));

        Assert.Equal(("pull", false, (bool?)false), rotation.Seen[0]);
        if (!enabled || ignored)
            Assert.Single(rotation.Seen);
        else
        {
            Assert.Equal(("always", true, (bool?)false), rotation.Seen[1]);
            Assert.Equal(("gcd", true, (bool?)false), rotation.Seen[2]);
        }
    }

    // 在回调内记录帧状态，不持有宿主复用的帧视图。
    private sealed class LaneProbe() : TestRotation(Intent(10))
    {
        public List<(string Key, bool Proactive, bool? InCombat)> Seen { get; } = [];
        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations =>
            [new("pull", ResolverLane.Pull), new("always", ResolverLane.Always), new("gcd", ResolverLane.Gcd)];

        public override ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            Seen.Add((resolverKey, frame.IsProactiveAttack, frame.Encounter.InCombat));
            return ResolverResult.NoDecision;
        }
    }

    [Fact]
    public void SelfPreparationRunsWithProactiveAttackOff()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings(), null);
        var rotation = new PullRotation();
        var host = new Host();

        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));

        Assert.Single(scheduler.Attempts);
        Assert.Equal(1, rotation.Calls);
    }

    [Fact]
    public void BlockedAttackStillAllowsTheNextResolverToPrepareOnSelfByObjectId()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings(), null);
        var rotation = new AttackThenPrepareRotation();
        var host = new Host();

        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));

        Assert.Equal(Intent(11).ActionKey, Assert.Single(scheduler.Attempts).ActionKey);
    }

    [Theory]
    [InlineData(ActionTargetKind.CurrentTarget)]
    [InlineData(ActionTargetKind.ObjectId)]
    [InlineData(ActionTargetKind.Self)]
    public void ProactiveAttackGatesBothTargetedAttacksAndSelfCenteredDamage(ActionTargetKind target)
    {
        var settings = new CombatRoutineSettings();
        var scheduler = new CombatScheduler(settings, null);
        var rotation = new PullRotation(target, aoe: target == ActionTargetKind.Self);
        var host = new Host();

        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));
        Assert.Equal(0, host.Requests);
        settings.ProactiveAttackEnabled = true;
        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), 200);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void PreparationThatResolvesToAnOffensiveAoeIsBlockedBeforeSubmission()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings(), null);
        var host = new Host();
        var rotation = new PullRotation(aoeReplacementId: 10);
        WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void DealsAreaDamageBlocksOutOfCombatPreparationButAllowsInCombatWhenAoeDisabled()
    {
        var pureAoe = new ActionCatalogEntry(new("fire-ii-in-red"), ActionKind.Gcd, 34656, ActionTargetCompatibility.Hostile, false)
        {
            IsOffensiveAoe = true
        };
        var selfSplash = new ActionCatalogEntry(new("standard-finish"), ActionKind.Gcd, 16003, ActionTargetCompatibility.Self, false)
        {
            DealsAreaDamage = true
        };
        var selfMorph = new ActionCatalogEntry(new("soulsow"), ActionKind.Gcd, 24387, ActionTargetCompatibility.Self, true)
        {
            AreaDamageReplacementId = 24388
        };
        var catalog = new ActionCatalog([pureAoe, selfSplash, selfMorph]);
        Assert.True(pureAoe.HasAreaDamage);
        Assert.True(selfSplash.HasAreaDamage);
        Assert.False(selfSplash.HasOffensiveAoe());
        Assert.False(selfMorph.HasAreaDamage);
        Assert.True(selfMorph.HasAreaDamageAt(24388));
        Assert.False(selfMorph.HasOffensiveAoe(24388));

        var pureIntent = new ActionIntent(pureAoe.Key, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test");
        var splashIntent = new ActionIntent(selfSplash.Key, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "test");
        var morphIntent = new ActionIntent(selfMorph.Key, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "test");

        WithOutOfCombatFrame(baseFrame =>
        {
            var aoeOffCombat = baseFrame with { AoeDisabled = true };
            // 战中 AoeDisabled：拦截纯多目标 AoE，放行单体必打带溅射技能及替换形态。
            Assert.Equal(ErrorCode.AoeDisabled, CombatActionToggleGate.RejectionReason(aoeOffCombat, pureIntent, catalog, 34656, preparationOnly: false));
            Assert.Equal(ErrorCode.None, CombatActionToggleGate.RejectionReason(aoeOffCombat, splashIntent, catalog, 16003, preparationOnly: false));
            Assert.Equal(ErrorCode.None, CombatActionToggleGate.RejectionReason(aoeOffCombat, morphIntent, catalog, 24388, preparationOnly: false));

            // 脱战 preparationOnly：仍拦截自身中心 DealsAreaDamage 技能与变形为范围伤害的替换形态，防误开怪。
            Assert.Equal(ErrorCode.CapabilityDenied, CombatActionToggleGate.RejectionReason(baseFrame, splashIntent, catalog, 16003, preparationOnly: true));
            Assert.Equal(ErrorCode.CapabilityDenied, CombatActionToggleGate.RejectionReason(baseFrame, morphIntent, catalog, 24388, preparationOnly: true));
            Assert.Equal(ErrorCode.None, CombatActionToggleGate.RejectionReason(baseFrame, morphIntent, catalog, 24387, preparationOnly: true));
        });
    }

    [Fact]
    public void ProactiveAttackDoesNotBypassDisabledPausedOrStoppedStates()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings { ProactiveAttackEnabled = true }, null);
        var rotation = new PullRotation(ActionTargetKind.CurrentTarget);
        var host = new Host();
        void Tick(long now, bool enabled = true, bool paused = false) =>
            WithOutOfCombatFrame(frame => scheduler.ExecuteFrame(frame, State(now), host, rotation, enabled, paused), now);

        Tick(100, enabled: false);
        Tick(200, paused: true);
        scheduler.Stop();
        Tick(300);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, rotation.Calls);
        scheduler.Resume();
        Tick(400);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void CountdownRunsRegularResolversButRejectsPlainActions()
    {
        var scheduler = new CombatScheduler(new CombatRoutineSettings(), null);
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false),
            countdownMs: 13_000, nowMs: 100);

        Assert.True(rotation.Calls > 0);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void DutyModeOverrideUpdatesEncounterFactsOnExecuteFrame()
    {
        var baseEncounter = new EncounterSnapshot(
            InCombat: true, CombatElapsedMs: 1_000, CountdownRemainingMs: null, TerritoryId: 100, ContentId: 10,
            DutyState: DutyState.InProgress, WeatherId: 0, IsPvp: false, IsHighEndDuty: false,
            IsLevelSynced: false, SyncedLevel: null)
        {
            IsDungeon = true,
            InBossBattle = false
        };

        var settings = new CombatRoutineSettings { DutyMode = CombatDutyMode.HighEnd };
        var highEndScheduler = new CombatScheduler(settings, null);
        WithOutOfCombatFrame(frame => highEndScheduler.ExecuteFrame(
            frame with { Encounter = baseEncounter },
            State(100), new Host(), null, true, false));
        Assert.Equal(CombatDutyMode.HighEnd, highEndScheduler.LastFrame.Encounter.DutyMode);
        Assert.True(highEndScheduler.LastFrame.Encounter.IsHighEndDuty);
        Assert.False(highEndScheduler.LastFrame.Encounter.IsDungeon);
        Assert.True(highEndScheduler.LastFrame.Encounter.InBossBattle);

        // 脱战时强制高难不伪造 InBossBattle。
        WithOutOfCombatFrame(frame => highEndScheduler.ExecuteFrame(
            frame with { Encounter = baseEncounter with { InCombat = false, CombatElapsedMs = null } },
            State(200), new Host(), null, true, false), 200);
        Assert.True(highEndScheduler.LastFrame.Encounter.IsHighEndDuty);
        Assert.False(highEndScheduler.LastFrame.Encounter.InBossBattle);

        // 强制日常：IsHighEndDuty 覆写为 false。
        settings.DutyMode = CombatDutyMode.Casual;
        WithOutOfCombatFrame(frame => highEndScheduler.ExecuteFrame(
            frame with { Encounter = baseEncounter with { IsHighEndDuty = true } },
            State(300), new Host(), null, true, false), 300);
        Assert.Equal(CombatDutyMode.Casual, highEndScheduler.LastFrame.Encounter.DutyMode);
        Assert.False(highEndScheduler.LastFrame.Encounter.IsHighEndDuty);

        // 自动模式：保留帧来源原始高难/迷宫/Boss 战事实。
        settings.DutyMode = CombatDutyMode.Auto;
        WithOutOfCombatFrame(frame => highEndScheduler.ExecuteFrame(
            frame with { Encounter = baseEncounter with { IsHighEndDuty = true } },
            State(400), new Host(), null, true, false), 400);
        Assert.Equal(CombatDutyMode.Auto, highEndScheduler.LastFrame.Encounter.DutyMode);
        Assert.True(highEndScheduler.LastFrame.Encounter.IsHighEndDuty);
        Assert.True(highEndScheduler.LastFrame.Encounter.IsDungeon);
        Assert.False(highEndScheduler.LastFrame.Encounter.InBossBattle);
    }

    private static void WithOutOfCombatFrame(Action<CombatFrame> callback, long nowMs = 100) =>
        new CombatFramePublisher(new Source([], nowMs, OutOfCombat), new TargetMemory(), eventCapacity: 16)
            .TryPublish(callback);

    // 两个任意目标类动作分别指向外部对象和玩家，验证拦截不会吞掉后续准备。
    private sealed class AttackThenPrepareRotation() : TestRotation(Intent(10)), IRotationCallbackHost
    {
        public ActionCatalog ActionCatalog { get; } = new([
            new ActionCatalogEntry(Intent(10).ActionKey, ActionKind.Ogcd, 10, ActionTargetCompatibility.Any, false),
            new ActionCatalogEntry(Intent(11).ActionKey, ActionKind.Ogcd, 11, ActionTargetCompatibility.Any, false)
        ]);

        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations =>
            [new("attack", ResolverLane.Pull), new("prepare", ResolverLane.Pull)];

        public override ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) =>
            ResolverResult.Execute(resolverKey == "attack"
                ? Intent(10) with { Target = ActionTarget.ForObjectId(8) }
                : Intent(11) with { Target = ActionTarget.ForObjectId(frame.Player.ObjectId) });
    }

    // 只注册 Pull lane 的 rotation 替身：用来观察脱战时整条链是否被调用。
    private sealed class PullRotation(ActionTargetKind target = ActionTargetKind.Self, bool aoe = false, uint aoeReplacementId = 0)
        : TestRotation(Intent(10) with { Target = target == ActionTargetKind.ObjectId ? ActionTarget.ForObjectId(8) : new(target) }), IRotationCallbackHost
    {
        public ActionCatalog ActionCatalog { get; } = new([
            new ActionCatalogEntry(Intent(10).ActionKey, ActionKind.Ogcd, 10,
                target == ActionTargetKind.Self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile,
                aoeReplacementId != 0) { IsOffensiveAoe = aoe, AoeReplacementId = aoeReplacementId }
        ]);

        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations =>
            [new("pull", ResolverLane.Pull)];
    }
}

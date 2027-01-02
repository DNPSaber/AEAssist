using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 通过战斗调度器验证新月岛动作的槽位、目标、开关和提交窗口。
public sealed class DutyActionSchedulingTests
{
    private const int South = 1252;
    private const int North = 1346;
    private const ulong Player = 1;
    private const ulong Enemy = 9;
    private const uint Shuriken = 49062;
    private const uint FireScroll = 49065;
    private const uint Dance = 46598;
    private const uint SwordDance = 46599;

    [Fact]
    public void PhantomActionSnapshotsCompareAllFiveSlots()
    {
        PhantomActionSlots slots = default;
        slots[0] = Shuriken;
        var copy = slots;
        var snapshots = new HashSet<PhantomActionSlots> { slots };
        Assert.Contains(copy, snapshots);
        copy[^1] = FireScroll;
        Assert.DoesNotContain(copy, snapshots);
    }

    [Fact]
    public void NewConfigurationAutomaticallyUsesEquippedAttacks()
    {
        var scheduler = CreateScheduler(new Configuration(), [Shuriken]);
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(Frame(North), State(), executor, null, true, false);

        Assert.Equal(Shuriken, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData("{}", true)]
    [InlineData("{\"DisabledOccultCrescentActions\":[46599]}", false)]
    [InlineData("{\"AutoUseOccultCrescentActions\":false}", false)]
    public void FollowUpsAreEnabledUnlessDisabledInTheSavedConfiguration(string save, bool expected)
    {
        var config = new Configuration
        {
            DutyActions = System.Text.Json.JsonSerializer.Deserialize<DutyActionSettings>(save)!
        };
        var scheduler = CreateScheduler(config, [Dance]);
        var executor = new HarnessExecutionHost();
        var frame = Frame(South) with { Statuses = new[] { new StatusSnapshot(Player, 4794, Player, 10_000, null) } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        Assert.Equal(expected ? 1 : 0, executor.Requests);
        if (expected)
            Assert.Equal(SwordDance, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(South, true, true, true, false, true)]
    [InlineData(North, true, true, true, false, true)]
    [InlineData(1, true, true, true, false, false)]
    [InlineData(South, false, true, true, false, false)]
    [InlineData(South, true, false, true, false, false)]
    [InlineData(South, true, true, false, false, false)]
    [InlineData(South, true, true, true, true, false)]
    public void OnlyEnabledEquippedActionsAreSubmittedThroughTheActiveLoop(
        int territory, bool master, bool equipped, bool enabled, bool paused, bool expected)
    {
        var config = new Configuration { DutyActions = new() { AutoUseOccultCrescentActions = master, DisabledOccultCrescentActions = [FireScroll] } };
        var executor = new HarnessExecutionHost();
        var scheduler = CreateScheduler(config, equipped ? [FireScroll, Shuriken] : [FireScroll]);

        scheduler.ExecuteFrame(Frame((uint)territory), State(), executor, null, enabled, paused);

        if (expected)
        {
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(Shuriken, attempt.ActualId);
            Assert.Equal(Enemy, executor.Target.ObjectId);
            Assert.Equal(ActionLane.Ogcd, attempt.Lane);
            Assert.Equal(1, executor.Requests);
        }
        else
        {
            Assert.Empty(scheduler.Attempts);
            Assert.Equal(0, executor.Requests);
        }
    }

    [Theory]
    [InlineData(Dance, false)]
    [InlineData(SwordDance, true)]
    public void AnActiveDanceFollowUpHasItsOwnSwitch(uint enabledAction, bool expected)
    {
        var config = Enabled(enabledAction);
        var executor = new HarnessExecutionHost();
        var scheduler = CreateScheduler(config, [Dance]);
        var frame = Frame(South) with { Statuses = new[] { new StatusSnapshot(Player, 4794, Player, 10_000, null) } };
        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        if (expected)
        {
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(SwordDance, attempt.ActualId);
            Assert.Equal(ActionLane.Gcd, attempt.Lane);
        }
        else
        {
            Assert.Equal(0, executor.Requests);
        }
    }

    [Theory]
    [InlineData(41601u, 8, false)] // 魔猎鹰
    [InlineData(41621u, 8, false)] // 魔强减速
    [InlineData(49075u, 8, false)] // 魔蛙变
    [InlineData(41592u, 3, false)] // 狂怒，敌人在近战范围内
    [InlineData(49078u, 15, true)] // 前踏步，玩家面向目标移动
    public void RemovedActionsAreIgnoredEvenIfStillEnabledAndEquipped(uint action, float distance, bool moving)
    {
        var scheduler = CreateScheduler(Enabled(action), [action]);
        var executor = new HarnessExecutionHost();
        var frame = Frame(South);
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { PositionYalms = new(0, 0, distance) };
        frame = frame with { Entities = entities, Player = frame.Player with { IsMoving = moving, FacingRadians = 0 } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, executor.Requests);
    }

    [Fact]
    public void AnUnengagedCurrentEnemyIsNotAttacked()
    {
        var scheduler = CreateScheduler(Enabled(Shuriken), [Shuriken]);
        var executor = new HarnessExecutionHost();
        var frame = Frame(South);
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { InCombat = false };
        scheduler.ExecuteFrame(frame with { Entities = entities }, State(), executor, null, true, false);
        Assert.Equal(0, executor.Requests);
    }

    [Theory]
    [InlineData(29732u)]
    [InlineData(46942u)]
    [InlineData(Shuriken)]
    [InlineData(49086u)]
    [InlineData(49094u)]
    [InlineData(49098u)]
    [InlineData(46593u)]
    [InlineData(41599u)]
    [InlineData(46597u)]
    [InlineData(41640u)]
    [InlineData(41636u)]
    [InlineData(Dance)]
    public void InvincibilityBlocksDutyOffenseAtSelectionAndSubmission(uint id)
    {
        var variant = VariantActionCatalog.TryGet(id, out var rule);
        var config = variant ? VariantEnabled(rule.SettingsId) : Enabled(id, 41637, SwordDance);
        var automation = CreateAutomation(config, [id], variant ? VariantDuty() : null);
        var frame = Frame(North);
        var enemy = frame.Entities.Span[1] with { IsBoss = false, CurrentHp = 100, MaxHp = 100, PositionYalms = new(4, 0, 0) };
        frame = frame with { Entities = new[] { frame.Entities.Span[0], enemy } };
        var choice = Select(frame);
        Assert.NotNull(choice);
        var attack = choice!.Value;
        Assert.Equal(id, attack.ActionId);
        Assert.True(TargetSelection.TryFindEntity(frame, attack.Target.ObjectId, out var live));
        var source = LiveTarget(live);

        var immune = frame with { Entities = new[] { frame.Entities.Span[0], enemy with { IsInvincible = true } } };
        Assert.Null(Select(immune));
        Assert.Equal(ErrorCode.TargetUnavailable, automation.Validate(immune, attack.Intent.ActionKey, id, attack.Target, source));
        Assert.Equal(ErrorCode.None, automation.Validate(frame, attack.Intent.ActionKey, id, attack.Target, source));

        DutyActionChoice? Select(CombatFrame value) => automation.Select(value, true, true, 0, static _ => false)
            ?? automation.SelectAfterRotation(value, true, static _ => false, default);
    }

    [Theory]
    [InlineData(41603u, Enemy)]
    [InlineData(41609u, Player)]
    [InlineData(41624u, Enemy)]
    [InlineData(41610u, Player)]
    [InlineData(41650u, Player)]
    [InlineData(41636u, Player)]
    [InlineData(49097u, Enemy)]
    [InlineData(49077u, Enemy)]
    public void InvincibleCasterStillAllowsControlHealingAndDefensiveActions(uint id, ulong expectedTarget)
    {
        var automation = CreateAutomation(Enabled(id, 41639), [id]);
        var frame = DamageFrame(42, 1500, Player);
        frame = frame with
        {
            Player = frame.Player with { CurrentHp = 40 },
            CurrentTarget = new(Enemy),
            Entities = new[] { frame.Entities.Span[0], frame.Entities.Span[1] with { IsBoss = false, IsInvincible = true } }
        };
        MitigationRequest? damage = id == 49077 ? new MitigationRequest(Enemy, 42, 2500) : null;
        var choice = automation.Select(frame, true, true, 0, static _ => false, damage);
        Assert.NotNull(choice);
        var action = choice!.Value;
        Assert.Equal(expectedTarget, action.Target.ObjectId);
        Assert.True(TargetSelection.TryFindEntity(frame, expectedTarget, out var live));
        Assert.Equal(ErrorCode.None, automation.Validate(frame, action.Intent.ActionKey, id, action.Target, LiveTarget(live)));
    }

    [Theory]
    [InlineData(5322u, 49072u)] // 魔爆炎
    [InlineData(5323u, 49073u)] // 魔冰封
    [InlineData(5324u, 49074u)] // 魔暴雷
    public void ExposedWeaknessPrioritizesTheMatchingSpellOverOtherOffense(uint weakness, uint expected)
    {
        uint[] equipped = [49076, 49072, 49073, 49074]; // 魔核爆、共享复唱的三个属性法术
        var scheduler = CreateScheduler(Enabled(equipped), equipped);
        var executor = new HarnessExecutionHost();
        var frame = Frame(North) with { Statuses = new[] { new StatusSnapshot(Enemy, weakness, 7, 10_000, null) } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        Assert.Equal(expected, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(Enemy, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(true, true, 49091u)]
    [InlineData(false, true, 49089u)]
    [InlineData(true, false, 49089u)]
    public void WindWeaknessUsesTheStrongestAvailableBlueMagic(bool strongestEnabled, bool strongestReady, uint expected)
    {
        const uint strongest = 49091; // 魔暴风
        uint[] equipped = [49085, 49089, strongest]; // 魔疾风、魔烈风、魔暴风
        var config = strongestEnabled ? Enabled(equipped) : Enabled(49085, 49089);
        var scheduler = CreateScheduler(config, equipped, unavailable: strongestReady ? 0u : strongest);
        var executor = new HarnessExecutionHost();
        var frame = Frame(North) with { Statuses = new[] { new StatusSnapshot(Enemy, 5325, 7, 10_000, null) } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        Assert.Equal(expected, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(Enemy, 2000, 49073u)]
    [InlineData(Enemy, 1700, 49076u)]
    [InlineData(Enemy, 0, 49076u)]
    [InlineData(7ul, 10_000, 49076u)]
    public void OnlyWeaknessOnTheTargetThatLastsThroughTheQueuedCastGainsPriority(ulong target, long remainingMs, uint expected)
    {
        const uint ice = 49073;
        uint[] equipped = [49076, ice];
        var scheduler = CreateScheduler(Enabled(equipped), equipped, queueable: true, castTimeMs: 1500, unavailable: ice);
        var executor = new HarnessExecutionHost();
        var frame = Frame(North) with { Statuses = new[] { new StatusSnapshot(target, 5323, 7, remainingMs, null) } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 300), executor, null, true, false);

        Assert.Equal(expected, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(true, true, 42u, 2400, true)]
    [InlineData(false, true, 42u, 2400, true)]
    [InlineData(true, false, 42u, 2400, false)]
    [InlineData(false, true, 42u, 4200, false)]
    [InlineData(false, true, 43u, 2400, false)]
    public void PartyShieldUsesItsOwnModuleSwitchForListedRaidwides(bool acrMitigation, bool phantomAutomation,
        uint enemyAction, long remainingMs, bool expected)
    {
        const uint shield = 41602; // 魔独角兽
        var config = Enabled(shield);
        config.CombatRoutine.AutoMitigation = acrMitigation;
        config.DutyActions.AutoUseOccultCrescentActions = phantomAutomation;
        var scheduler = CreateScheduler(config, [shield], knownAoe: 42);
        var executor = new HarnessExecutionHost();
        var frame = DamageFrame(enemyAction, remainingMs);

        scheduler.ExecuteFrame(frame, State(), executor, null, true, false);

        Assert.Equal(expected ? 1 : 0, executor.Requests);
        if (expected)
        {
            Assert.Equal(shield, Assert.Single(scheduler.Attempts).ActualId);
            Assert.Equal(Player, executor.Target.ObjectId);
        }
    }

    [Fact]
    public void AnEarlyThreatDoesNotSpendPersonalMitigationBeforeTheListedCastWindow()
    {
        const uint guard = 41588; // 防护
        var config = Enabled(guard);
        var scheduler = CreateScheduler(config, [guard], knownBuster: 42);
        var executor = new HarnessExecutionHost();
        var early = DamageFrame(42, 4200, target: Player);
        Assert.False(scheduler.ExecuteFrame(early, State(), executor, null, true, false).Succeeded);

        var imminent = DamageFrame(42, 2000, target: Player) with { Header = new(3200, North, 1) };
        Assert.True(scheduler.ExecuteFrame(imminent, State(3200), executor, null, true, false).Succeeded);
        Assert.Equal(guard, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(ActionDamageType.Magical, true)]
    [InlineData(ActionDamageType.Physical, false)]
    [InlineData(null, false)]
    public void MagicWardProtectsTheMarkedPartyMemberOnlyForMagicalBusters(ActionDamageType? type, bool expected)
    {
        const ulong ally = 2;
        const uint ward = 49069; // 魔闪躲
        var config = Enabled(ward);
        var scheduler = CreateScheduler(config, [ward], knownBuster: 42, damageType: type);
        var executor = new HarnessExecutionHost();
        var frame = DamageFrame(42, 2000, target: ally);
        EntitySnapshot[] entities = [.. frame.Entities.Span,
            CombatRoutineServiceFixture.Member(ally, 0) with { PositionYalms = new(3, 0, 0) }];
        frame = frame with { Entities = entities, Party = new[] { new PartyMemberSnapshot { ObjectId = ally, IsDead = false } } };

        scheduler.ExecuteFrame(frame, State(), executor, null, true, false);

        Assert.Equal(expected ? 1 : 0, executor.Requests);
        if (expected)
            Assert.Equal(ally, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(3400, true)]
    [InlineData(3000, false)]
    public void CastTimeShieldIsSubmittedOnlyIfItCanApplyBeforeImpact(long remainingMs, bool expected)
    {
        const uint shield = 49082; // 大地之壁
        var config = Enabled(shield);
        var scheduler = CreateScheduler(config, [shield], castTimeMs: 2500, knownAoe: 42);
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(DamageFrame(42, remainingMs), State(gcdRemaining: 0), executor, null, true, false);

        Assert.Equal(expected ? 1 : 0, executor.Requests);
    }

    [Fact]
    public void NewMoonIslandDamageMarkerCanMitigateOnceWithoutARotationOrListedCast()
    {
        const uint shield = 41602;
        const string stack = "vfx/lockon/eff/com_share.avfx";
        var config = Enabled(shield);
        var markerSource = new DamageVfxSource();
        var tracker = new DamageMarkerTracker(markerSource, path => path == stack ? DamageMarkerKind.Stack : DamageMarkerKind.None);
        var scheduler = CreateScheduler(config, [shield], damageMarkers: tracker);
        var executor = new HarnessExecutionHost();
        var frame = Frame(North);
        tracker.Observe(frame, active: true);
        markerSource.Pending.Enqueue(new(Player, stack, 1000));
        frame = frame with { Header = new(1100, North, 1) };
        tracker.Observe(frame, active: true);

        scheduler.ExecuteFrame(frame, State(1100), executor, null, true, false);

        Assert.Equal(shield, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(Player, executor.Target.ObjectId);

        frame = frame with
        {
            Header = new(1500, North, 1),
            Events = new CombatEventBatch(1100, 1500, new(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, Player, shield, 1250, 0, 1, Player) })
        };
        tracker.Observe(frame, active: true);
        scheduler.ExecuteFrame(frame, State(1500) with { GcdCycle = 2 }, executor, null, true, false);
        Assert.Equal(1, executor.Requests);
    }

    // 新月岛辅助技能的敌方范围技不在 ACR 目录里；服务器回包首目标不是提交目标时，仍要靠命中列表确认，
    // 否则 attempt 会一直停在 Submitted，占住在途栅栏与 GCD/插槽，主职业技能和辅助技能一起停摆。
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void HostDutyAreaHitConfirmsThroughHitListOnlyWhenSubmittedTargetWasHit(bool hitSubmittedTarget, int expectedConfirmed)
    {
        const uint comet = 49076; // 魔核爆：敌方目标 GCD 范围技能
        var targets = hitSubmittedTarget ? new HitListTargets(10, Enemy) : new HitListTargets(10, 11);
        var scheduler = CreateScheduler(Enabled(comet), [comet], effectTargets: targets);
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(Frame(North), State(gcdRemaining: 0), executor, null, true, false);
        var submitted = Assert.Single(scheduler.Attempts);
        Assert.Equal(comet, submitted.ActualId);
        Assert.Equal(Enemy, submitted.TargetObjectId);

        var effect = new CombatEvent(CombatEventKind.ActionEffect, Player, comet, 1100, 2, 1, 10);
        var frame = Frame(North) with
        {
            Header = new(1100, North, 1),
            Events = new CombatEventBatch(1000, 1100, new(EventLossKind.Complete, null), new[] { effect })
        };
        scheduler.ExecuteFrame(frame, State(1100) with { GcdCycle = 2 }, executor, null, true, false);

        Assert.Equal(1, executor.Requests);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(expectedConfirmed == 1 ? ActionAttemptState.Confirmed : ActionAttemptState.Submitted, attempt.State);
    }

    // 友方目标的辅助技能不适用敌对范围兜底：动画目标与提交目标不一致时不能套用敌对动画目标约束，仍按精确目标确认。
    [Fact]
    public void HostDutyAllyHealKeepsExactTargetConfirmationWhenAnimationTargetIsAnotherAlly()
    {
        const uint heal = 41590;
        var targets = new HitListTargets(3, 2) { AnimationTarget = 2 };
        var scheduler = CreateScheduler(Enabled(heal), [heal], effectTargets: targets);
        var executor = new HarnessExecutionHost();
        var ally = CombatRoutineServiceFixture.Member(3, 0) with
        {
            PositionYalms = new Vector3(3, 0, 0),
            CurrentHp = 30,
            MaxHp = 100
        };
        var frame = Frame(South);
        EntitySnapshot[] entities = [.. frame.Entities.Span, ally];
        frame = frame with { Entities = entities };
        scheduler.ExecuteFrame(frame, State(), executor, null, true, false);
        Assert.Equal(3ul, Assert.Single(scheduler.Attempts).TargetObjectId);

        var healedEntities = frame.Entities.ToArray();
        healedEntities[^1] = ally with { CurrentHp = 100 };
        var healFrame = frame with
        {
            Header = new(1100, South, 1),
            Entities = healedEntities,
            Events = new CombatEventBatch(1000, 1100, new(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, Player, heal, 1100, 2, 1, 3) })
        };
        scheduler.ExecuteFrame(healFrame, State(1100) with { GcdCycle = 2 }, executor, null, true, false);

        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
    }

    [Fact]
    public void AHealingActionTargetsTheLowestHealthNearbyAlly()
    {
        const uint heal = 41590;
        var scheduler = CreateScheduler(Enabled(heal), [heal]);
        var executor = new HarnessExecutionHost();
        var frame = Frame(South);
        var allies = new[]
        {
            CombatRoutineServiceFixture.Member(2, 0) with { PositionYalms = new(3, 0, 0), CurrentHp = 45, MaxHp = 100 },
            CombatRoutineServiceFixture.Member(3, 0) with { PositionYalms = new(4, 0, 0), CurrentHp = 30, MaxHp = 100 },
            CombatRoutineServiceFixture.Member(4, 0) with { PositionYalms = new(60, 0, 0), CurrentHp = 10, MaxHp = 100 }
        };

        EntitySnapshot[] entities = [.. frame.Entities.Span, .. allies];
        scheduler.ExecuteFrame(frame with { Entities = entities },
            State(), executor, null, true, false);

        Assert.Equal(heal, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(3ul, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(35, false, 0ul)]
    [InlineData(45, false, 2ul)]
    [InlineData(45, true, Player)]
    public void SavedHealOptionsChangeBothThresholdAndEligibleTargets(int threshold, bool selfOnly, ulong expected)
    {
        const uint heal = 41631;
        var config = Enabled(heal);
        config.DutyActions.OccultCrescentConditions[heal] = new()
        {
            [PhantomActionOption.HpAtMost] = threshold,
            [PhantomActionOption.SelfOnly] = selfOnly ? 1 : 0
        };
        var saved = System.Text.Json.JsonSerializer.Serialize(config.DutyActions);
        config.DutyActions = System.Text.Json.JsonSerializer.Deserialize<DutyActionSettings>(saved)!;
        var scheduler = CreateScheduler(config, [heal]);
        var executor = new HarnessExecutionHost();
        var frame = Frame(South);
        EntitySnapshot[] entities = [.. frame.Entities.Span, CombatRoutineServiceFixture.Member(2, 0) with
            { PositionYalms = new(3, 0, 0), CurrentHp = 40, MaxHp = 100 }];
        entities[0] = entities[0] with { CurrentHp = 44, MaxHp = 100 };
        frame = frame with { Player = frame.Player with { CurrentHp = 44 }, Entities = entities };

        Assert.Equal(expected != 0, scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false).Succeeded);
        if (expected != 0)
            Assert.Equal(expected, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(40, false)]
    [InlineData(70, true)]
    public void PredictUsesTheEnabledCardsConfiguredThreshold(int threshold, bool expected)
    {
        const uint predict = 41636;
        const uint blessing = 41639;
        var config = Enabled(predict, blessing);
        config.DutyActions.OccultCrescentConditions[blessing] = new() { [PhantomActionOption.HpAtMost] = threshold };
        var scheduler = CreateScheduler(config, [predict]);
        var frame = Frame(North);
        frame = frame with { Player = frame.Player with { CurrentHp = 60 } };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(8000, false, false)]
    [InlineData(8000, true, true)]
    public void CometDefaultsToInstantCastsAndAllowsOptingInToHardcasts(long castTime, bool allowHardcast, bool expected)
    {
        const uint comet = 41623;
        var config = Enabled(comet);
        if (allowHardcast)
            config.DutyActions.OccultCrescentConditions[comet] = new() { [PhantomActionOption.OnlyInstant] = 0 };
        var scheduler = CreateScheduler(config, [comet], castTimeMs: castTime);

        Assert.Equal(expected, scheduler.ExecuteFrame(Frame(North), State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public void ZeninageReservesConsumablesForBossesByDefault(bool boss, bool allowTrash, bool expected)
    {
        const uint zeninage = 41606;
        var config = Enabled(zeninage);
        if (allowTrash)
            config.DutyActions.OccultCrescentConditions[zeninage] = new() { [PhantomActionOption.OnlyBoss] = 0 };
        var scheduler = CreateScheduler(config, [zeninage]);
        var frame = Frame(North);
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { IsBoss = boss };
        frame = frame with { Entities = entities };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(30, false)]
    public void NecromancerCanUseEmpoweredSpellsWithoutDroppingItsHpFloor(uint hp, bool expected)
    {
        const uint freeze = 49098;
        var config = Enabled(freeze);
        var scheduler = CreateScheduler(config, [freeze]);
        var frame = Frame(North);
        frame = frame with
        {
            Player = frame.Player with { CurrentHp = hp },
            Statuses = new[] { new StatusSnapshot(Player, 5326, Player, 4000, null) }
        };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void PhaseInstantTimelineRaidwideTriggersOccultCrescentPartyShield()
    {
        const uint shield = 41602;
        var config = Enabled(shield);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], new TimelinePhaseGraph("p1",
        [
            new("p1", "Phase 1", null, [],
            [
                new("rw-instant", 10_000, 8801, "Instant Raidwide", 0, 0,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1")
            ], [], []),
        ]));
        var phaseState = new TimelinePhaseState("p1", 7_500, 0);
        PhantomActionSlots slots = default;
        slots[0] = shield;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CanQueueGcd) => false,
            nameof(IMemApiAction.GetCastTimeMs) => 0L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var data = DispatchProxyStub.Create<IMemApiData>((_, _) => DispatchProxyStub.Default(typeof(ActionDamageType?)));
        var scheduler = new CombatScheduler(
            config.CombatRoutine,
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actions,
            dutyActions: new(config, actions, data),
            timelineContext: () => (schedule, phaseState));
        var executor = new HarnessExecutionHost();

        Assert.True(scheduler.ExecuteFrame(Frame(North), State(), executor, null, true, false).Succeeded);
        Assert.Equal(shield, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);
    }

    [Fact]
    public void VariantCureUsesSelfAtOrBelowThreshold()
    {
        const uint cure = 29729;
        var config = VariantEnabled(cure);
        config.DutyActions.VariantCureHpPercent = 60;
        var scheduler = CreateScheduler(config, [cure], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with { Player = frame.Player with { CurrentHp = 600, MaxHp = 1000 } };
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(cure, attempt.ActualId);
        Assert.Equal(Player, executor.Target.ObjectId);
    }

    [Fact]
    public void VariantCureSkipsAboveThreshold()
    {
        const uint cure = 29729;
        var config = VariantEnabled(cure);
        config.DutyActions.VariantCureHpPercent = 60;
        var scheduler = CreateScheduler(config, [cure], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with { Player = frame.Player with { CurrentHp = 610, MaxHp = 1000 } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false);

        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void VariantCureCanHealAPartyMember()
    {
        const uint cure = 29729;
        const ulong member = 2;
        var config = VariantEnabled(cure);
        config.DutyActions.VariantCureHpPercent = 60;
        config.DutyActions.VariantCureAllowParty = true;
        var scheduler = CreateScheduler(config, [cure], duty: VariantDuty());
        var frame = FrameWithLowPartyMember(member);
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(cure, attempt.ActualId);
        Assert.Equal(member, executor.Target.ObjectId);
    }

    [Fact]
    public void VariantCurePartyOptionCanBeDisabled()
    {
        const uint cure = 29729;
        const ulong member = 2;
        var config = VariantEnabled(cure);
        config.DutyActions.VariantCureHpPercent = 60;
        config.DutyActions.VariantCureAllowParty = false;
        var scheduler = CreateScheduler(config, [cure], duty: VariantDuty());
        var frame = FrameWithLowPartyMember(member);

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false);

        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void VariantActionsRequireSpecialDungeonContent()
    {
        const uint cure = 29729;
        var config = VariantEnabled(cure);
        config.DutyActions.VariantCureHpPercent = 100;
        var scheduler = CreateScheduler(config, [cure]);
        var frame = Frame(North);
        frame = frame with { Player = frame.Player with { CurrentHp = 1, MaxHp = 1000 } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false);

        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void VariantActionsRequireMasterSwitch()
    {
        const uint cure = 29729;
        var config = VariantEnabled(cure);
        config.DutyActions.AutoUseVariantActions = false;
        config.DutyActions.VariantCureHpPercent = 100;
        var scheduler = CreateScheduler(config, [cure], duty: VariantDuty());
        var frame = Frame(North) with { Player = Frame(North).Player with { CurrentHp = 1, MaxHp = 1000 } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false);

        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void DisabledVariantActionIsNotUsed()
    {
        const uint cure = 29729;
        var config = VariantEnabled(cure);
        config.DutyActions.VariantCureHpPercent = 100;
        config.DutyActions.DisabledVariantActions.Add(cure);
        var scheduler = CreateScheduler(config, [cure], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with { Player = frame.Player with { CurrentHp = 1, MaxHp = 1000 } };

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false);

        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void VariantRampartUsesWhenHealthBelowThreshold()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 60;
        var scheduler = CreateScheduler(config, [rampart], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with { Player = frame.Player with { CurrentHp = 400, MaxHp = 1000 } };
        var executor = new HarnessExecutionHost();

        Assert.True(scheduler.ExecuteFrame(frame, State(), executor, null, true, false).Succeeded);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(rampart, attempt.ActualId);
        Assert.Equal(Player, executor.Target.ObjectId);
    }

    [Fact]
    public void VariantRampartUsesHealthTriggerEvenWhileBuffActive()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 60;
        var scheduler = CreateScheduler(config, [rampart], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with
        {
            Player = frame.Player with { CurrentHp = 400, MaxHp = 1000 },
            Statuses = new[] { new StatusSnapshot(Player, 3360, Player, 10_000, 1) }
        };

        scheduler.ExecuteFrame(frame, State(), new HarnessExecutionHost(), null, true, false);

        Assert.Equal(rampart, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Fact]
    public void VariantRampartHealthTriggerStillWorksWithIncomingSwitchOff()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 60;
        config.DutyActions.VariantRampartUseOnAoe = false;
        var scheduler = CreateScheduler(config, [rampart], duty: VariantDuty());
        var frame = Frame(North) with { Player = Frame(North).Player with { CurrentHp = 400, MaxHp = 1000 } };

        scheduler.ExecuteFrame(frame, State(), new HarnessExecutionHost(), null, true, false);

        Assert.Equal(rampart, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Fact]
    public void VariantRampartTankUsesOnTrashOnCooldown()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 0;
        config.DutyActions.VariantRampartUseOnAoe = false;
        var scheduler = CreateScheduler(config, [rampart], duty: VariantDuty());
        var frame = Frame(North);
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { IsBoss = false };
        frame = frame with
        {
            Player = frame.Player with { Role = JobRole.Tank },
            Entities = entities
        };

        scheduler.ExecuteFrame(frame, State(), new HarnessExecutionHost(), null, true, false);

        Assert.Equal(rampart, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(1_000, true)]
    [InlineData(5_000, false)]
    public void VariantRampartTankReappliesOnBossNearBuffExpiry(long remainingMs, bool expected)
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 0;
        config.DutyActions.VariantRampartUseOnAoe = false;
        var scheduler = CreateScheduler(config, [rampart], duty: VariantDuty());
        var frame = Frame(North);
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { IsBoss = true };
        frame = frame with
        {
            Player = frame.Player with { Role = JobRole.Tank },
            Entities = entities,
            Statuses = new[] { new StatusSnapshot(Player, 3360, Player, remainingMs, 1) }
        };

        scheduler.ExecuteFrame(frame, State(), new HarnessExecutionHost(), null, true, false);

        Assert.Equal(expected ? 1 : 0, scheduler.Attempts.Count);
    }

    [Theory]
    [InlineData(JobRole.Tank, 0UL, true)]
    [InlineData(JobRole.Tank, Player, true)]
    [InlineData(JobRole.Tank, 2UL, false)]
    [InlineData(JobRole.MeleeDps, 0UL, true)]
    [InlineData(JobRole.MeleeDps, Player, true)]
    [InlineData(JobRole.MeleeDps, 2UL, false)]
    public void VariantRampartIncomingTriggerOnlyCoversPartyAoeAndSelf(JobRole role, ulong target, bool expected)
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 0;
        config.DutyActions.VariantRampartUseOnAoe = true;
        var automation = CreateAutomation(config, [rampart], VariantDuty());
        var baseFrame = Frame(North);
        var frame = baseFrame with { Player = baseFrame.Player with { Role = role } };
        var request = new MitigationRequest(30, 42, 2_800) { TargetObjectId = target };

        var choice = automation.Select(frame, true, true, 0, static _ => false, request);

        Assert.Equal(expected, choice is not null);
        if (expected)
        {
            Assert.Equal(rampart, choice!.Value.ActionId);
            Assert.Equal(IncomingDamageMitigation.Deadline(request), choice.Value.Intent.DeadlineMs);
        }
    }

    [Fact]
    public void VariantRampartHealthTriggerDoesNotClaimAllyTankBuster()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 60;
        config.DutyActions.VariantRampartUseOnAoe = true;
        var automation = CreateAutomation(config, [rampart], VariantDuty());
        var baseFrame = Frame(North);
        var frame = baseFrame with
        {
            Player = baseFrame.Player with { CurrentHp = 400, MaxHp = 1000, Role = JobRole.MeleeDps }
        };
        var request = new MitigationRequest(30, 42, 2_800) { TargetObjectId = 2 };

        Assert.Null(automation.Select(frame, true, true, 0, static _ => false, request));
    }

    [Fact]
    public void VariantRampartIncomingTriggerHonorsIncomingSwitch()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        config.DutyActions.VariantRampartHpPercent = 0;
        config.DutyActions.VariantRampartUseOnAoe = false;
        var automation = CreateAutomation(config, [rampart], VariantDuty());
        var request = new MitigationRequest(30, 42, 2_800);

        Assert.Null(automation.Select(Frame(North), true, true, 0, static _ => false, request));
    }

    [Fact]
    public void VariantRampartUsesIncomingRaidwideHint()
    {
        const uint rampart = 29733;
        var config = VariantEnabled(rampart);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], new TimelinePhaseGraph("p1",
        [
            new("p1", "Phase 1", null, [],
            [
                new("rw-instant", 10_000, 8801, "Instant Raidwide", 0, 0,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1")
            ], [], []),
        ]));
        var phaseState = new TimelinePhaseState("p1", 7_500, 0);
        PhantomActionSlots slots = default;
        slots[0] = rampart;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CanQueueGcd) => false,
            nameof(IMemApiAction.GetCastTimeMs) => 0L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var data = DispatchProxyStub.Create<IMemApiData>((_, _) => DispatchProxyStub.Default(typeof(ActionDamageType?)));
        var scheduler = new CombatScheduler(
            config.CombatRoutine,
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actions,
            dutyActions: new(config, actions, data, VariantDuty()),
            timelineContext: () => (schedule, phaseState));
        var executor = new HarnessExecutionHost();

        Assert.True(scheduler.ExecuteFrame(Frame(North), State(), executor, null, true, false).Succeeded);
        Assert.Equal(rampart, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(MitigationHintSource.TimelineEvent, scheduler.Verdicts.LastMitigation?.Incoming.Source);
    }

    [Fact]
    public void VariantSpiritDartRefreshesWhenTargetBuffLow()
    {
        const uint spiritDart = 29732;
        var config = VariantEnabled(spiritDart);
        config.DutyActions.VariantSpiritDartRemainingMs = 2000;
        var scheduler = CreateScheduler(config, [spiritDart], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with
        {
            Statuses = new[] { new StatusSnapshot(Enemy, 3359, Player, 1500, 1) }
        };
        var executor = new HarnessExecutionHost();

        Assert.True(scheduler.ExecuteFrame(frame, State(), executor, null, true, false).Succeeded);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(spiritDart, attempt.ActualId);
        Assert.Equal(Enemy, executor.Target.ObjectId);
    }

    [Fact]
    public void VariantSpiritDartSkipsWhenTargetBuffEnough()
    {
        const uint spiritDart = 29732;
        var config = VariantEnabled(spiritDart);
        config.DutyActions.VariantSpiritDartRemainingMs = 2000;
        var scheduler = CreateScheduler(config, [spiritDart], duty: VariantDuty());
        var frame = Frame(North);
        frame = frame with
        {
            Statuses = new[] { new StatusSnapshot(Enemy, 3359, Player, 2500, 1) }
        };

        scheduler.ExecuteFrame(frame, State(), new HarnessExecutionHost(), null, true, false);

        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void VariantEagleEyeRunsAfterAnEmptyRotation()
    {
        const uint eagleEyeShot = 46942;
        var config = VariantEnabled(eagleEyeShot);
        var scheduler = CreateScheduler(config, [eagleEyeShot], duty: VariantDuty());
        var rotation = new WaitOnlyRotation();
        var executor = new HarnessExecutionHost();

        Assert.True(scheduler.ExecuteFrame(Frame(North), State(), executor, rotation, true, false).Succeeded);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(eagleEyeShot, attempt.ActualId);
        Assert.Equal(Enemy, executor.Target.ObjectId);
    }

    [Fact]
    public void VariantEagleEyeRunsWithoutAnAcr()
    {
        const uint eagleEyeShot = 46942;
        var config = VariantEnabled(eagleEyeShot);
        var scheduler = CreateScheduler(config, [eagleEyeShot], duty: VariantDuty());
        var executor = new HarnessExecutionHost();

        Assert.True(scheduler.ExecuteFrame(Frame(North), State(), executor, null, true, false).Succeeded);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(eagleEyeShot, attempt.ActualId);
        Assert.Equal(Enemy, executor.Target.ObjectId);
    }

    [Fact]
    public void VariantEagleEyeDoesNotPreemptTheRotation()
    {
        const uint eagleEyeShot = 46942;
        var config = VariantEnabled(eagleEyeShot);
        var scheduler = CreateScheduler(config, [eagleEyeShot], duty: VariantDuty());
        var rotation = new TestRotation(SchedulerScaffold.Intent(10));
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(Frame(North), State(), executor, rotation, true, false);

        Assert.DoesNotContain(scheduler.Attempts, attempt => attempt.ActualId == eagleEyeShot);
        Assert.Single(scheduler.Attempts);
    }

    [Theory]
    [InlineData(49070u, RaiseTargetScope.PartyOnly, JobRole.Healer, 20UL)]
    [InlineData(49070u, RaiseTargetScope.PartyAndAlliance, JobRole.Healer, 31UL)]
    [InlineData(49070u, RaiseTargetScope.AllPlayers, JobRole.Healer, 31UL)]
    [InlineData(49070u, RaiseTargetScope.PartyAndAlliance, JobRole.Tank, 20UL)]
    [InlineData(49070u, RaiseTargetScope.AllPlayers, JobRole.Tank, 30UL)]
    [InlineData(49070u, (RaiseTargetScope)100, JobRole.Healer, 20UL)]
    [InlineData(41634u, RaiseTargetScope.PartyOnly, JobRole.Healer, 20UL)]
    [InlineData(41634u, RaiseTargetScope.PartyAndAlliance, JobRole.Healer, 31UL)]
    [InlineData(41634u, RaiseTargetScope.AllPlayers, JobRole.Healer, 31UL)]
    [InlineData(41634u, RaiseTargetScope.PartyAndAlliance, JobRole.Tank, 20UL)]
    [InlineData(41634u, RaiseTargetScope.AllPlayers, JobRole.Tank, 30UL)]
    [InlineData(41634u, (RaiseTargetScope)100, JobRole.Healer, 20UL)]
    public void PhantomRaiseSelectsConfiguredScopeAndPreservesRoleAndGroupPriority(
        uint actionId, RaiseTargetScope scope, JobRole allianceRole, ulong expectedTarget)
    {
        var config = Enabled(actionId);
        config.CombatRoutine.RaiseScope = scope;
        var scheduler = CreateScheduler(config, [actionId]);
        var executor = new HarnessExecutionHost();
        var partyTank = DeadPartyMember(20, 2, JobRole.Tank);
        var partyHealerWithPending = DeadPartyMember(21, 3, JobRole.Healer);
        var partyDpsWithCannotRaise = DeadPartyMember(22, 4, JobRole.MagicDps);
        var alliancePlayer = DeadOtherPlayer(31, allianceRole, isAlliance: true);
        var outsiderHealer = DeadOtherPlayer(30, JobRole.Healer, isAlliance: false);
        var frame = RaiseFrame(
            [partyTank.Member, partyHealerWithPending.Member, partyDpsWithCannotRaise.Member],
            [partyTank.Entity, partyHealerWithPending.Entity, partyDpsWithCannotRaise.Entity, outsiderHealer, alliancePlayer],
            [
                new StatusSnapshot(21, 148, 22, 10_000, 1),
                new StatusSnapshot(22, 4263, 9, 10_000, 1)
            ]);

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(actionId, attempt.ActualId);
        Assert.Equal(expectedTarget, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(49070u, RaiseTargetScope.AllPlayers, JobRole.Healer)]
    [InlineData(41634u, RaiseTargetScope.AllPlayers, JobRole.Healer)]
    public void PhantomRaiseAllPlayersPrefersPartyThenAllianceThenOtherForSameRole(
        uint actionId, RaiseTargetScope scope, JobRole role)
    {
        var config = Enabled(actionId);
        config.CombatRoutine.RaiseScope = scope;
        var scheduler = CreateScheduler(config, [actionId]);
        var executor = new HarnessExecutionHost();
        var party = DeadPartyMember(20, 2, role);
        var alliance = DeadOtherPlayer(31, role, isAlliance: true);
        var outsider = DeadOtherPlayer(32, role, isAlliance: false);
        var frame = RaiseFrame(
            [party.Member],
            [party.Entity, alliance, outsider]);

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);
        Assert.Equal(20UL, executor.Target.ObjectId);

        scheduler = CreateScheduler(config, [actionId]);
        executor = new HarnessExecutionHost();
        frame = RaiseFrame([], [outsider, alliance]);
        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);
        Assert.Equal(31UL, executor.Target.ObjectId);

        scheduler = CreateScheduler(config, [actionId]);
        executor = new HarnessExecutionHost();
        frame = RaiseFrame([], [outsider]);
        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);
        Assert.Equal(32UL, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(49070u, RaiseTargetScope.PartyOnly, false)]
    [InlineData(49070u, RaiseTargetScope.PartyAndAlliance, false)]
    [InlineData(49070u, RaiseTargetScope.AllPlayers, true)]
    [InlineData(41634u, RaiseTargetScope.PartyOnly, false)]
    [InlineData(41634u, RaiseTargetScope.PartyAndAlliance, false)]
    [InlineData(41634u, RaiseTargetScope.AllPlayers, true)]
    public void PhantomRaiseAllPlayersRaisesUngroupedPlayerAndSkipsIneligibleEntities(
        uint actionId, RaiseTargetScope scope, bool expected)
    {
        var config = Enabled(actionId);
        config.CombatRoutine.RaiseScope = scope;
        var scheduler = CreateScheduler(config, [actionId]);
        var executor = new HarnessExecutionHost();
        var npc = DeadOtherPlayer(29, JobRole.Healer) with { IsPlayerCharacter = false };
        var hostile = DeadOtherPlayer(28, JobRole.Healer) with { IsHostile = true };
        var alive = DeadOtherPlayer(27, JobRole.Healer) with { IsDead = false, CurrentHp = 100 };
        var pendingSpecial = DeadOtherPlayer(26, JobRole.Healer);
        var pendingNormal = DeadOtherPlayer(25, JobRole.Healer);
        var cannotRaise = DeadOtherPlayer(24, JobRole.Healer);
        var outOfRange = DeadOtherPlayer(23, JobRole.Healer) with { PositionYalms = new Vector3(32, 0, 0) };
        var selfDead = CombatRoutineServiceFixture.Friendly(Player, 0) with { IsDead = true, IsPlayerCharacter = true };
        var validOutsider = DeadOtherPlayer(30, JobRole.MagicDps);
        var frame = RaiseFrame(
            [],
            [selfDead, npc, hostile, alive, pendingSpecial, pendingNormal, cannotRaise, outOfRange, validOutsider],
            [
                new StatusSnapshot(26, 1140, 22, 10_000, 1),
                new StatusSnapshot(25, 148, 22, 10_000, 1),
                new StatusSnapshot(24, 4263, 9, 10_000, 1)
            ]);

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        if (expected)
        {
            Assert.Equal(actionId, Assert.Single(scheduler.Attempts).ActualId);
            Assert.Equal(30UL, executor.Target.ObjectId);
        }
        else
        {
            Assert.Empty(scheduler.Attempts);
            Assert.Equal(0, executor.Requests);
        }
    }

    [Theory]
    [InlineData(49070u, true)]
    [InlineData(49070u, false)]
    [InlineData(41634u, true)]
    [InlineData(41634u, false)]
    public void PhantomRaiseFallsThroughWhenTopPriorityTargetIsBlockedOrNotReady(uint actionId, bool blockedByLoS)
    {
        var config = Enabled(actionId);
        config.CombatRoutine.RaiseScope = RaiseTargetScope.AllPlayers;
        var partyHealer = DeadPartyMember(20, 2, JobRole.Healer);
        var outsiderDps = DeadOtherPlayer(30, JobRole.MagicDps);
        var frame = RaiseFrame([partyHealer.Member], [partyHealer.Entity, outsiderDps]);
        PhantomActionSlots slots = default;
        slots[0] = actionId;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => blockedByLoS && ((ResolvedActionTarget)args![1]!).ObjectId == 20UL
                ? ActionRangeCheck.LineOfSightBlocked : ActionRangeCheck.Ok,
            nameof(IMemApiAction.IsReadyOnTarget) => blockedByLoS || (ulong)args![1]! != 20UL,
            nameof(IMemApiAction.CanQueueGcd) => false,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetCastTimeMs) => 0L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var scheduler = new CombatScheduler(config.CombatRoutine, aoeActions: null, diagnosticsEnabled: false,
            frameworkActionDecision: new(config.CombatRoutine, actions, null, config.DutyActions),
            actions: actions, dutyActions: new(config, actions, null));
        var executor = new HarnessExecutionHost();

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        Assert.Equal(actionId, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(30UL, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(49070u)]
    [InlineData(41634u)]
    public void PhantomRaiseHonorsAutoRaiseToggleWithoutDisablingOtherPhantomActions(uint raiseId)
    {
        var config = Enabled(raiseId, Shuriken);
        config.CombatRoutine.AutoRaise = false;
        var scheduler = CreateScheduler(config, [raiseId, Shuriken]);
        var executor = new HarnessExecutionHost();
        var partyHealer = DeadPartyMember(20, 2, JobRole.Healer);
        var frame = RaiseFrame([partyHealer.Member], [partyHealer.Entity]);

        scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), executor, null, true, false);

        Assert.Equal(Shuriken, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(49070u, true, RaiseTargetScope.PartyOnly, 20UL, ErrorCode.None)]
    [InlineData(49070u, true, RaiseTargetScope.PartyOnly, 31UL, ErrorCode.TargetUnavailable)]
    [InlineData(49070u, true, RaiseTargetScope.PartyAndAlliance, 31UL, ErrorCode.None)]
    [InlineData(49070u, true, RaiseTargetScope.PartyAndAlliance, 30UL, ErrorCode.TargetUnavailable)]
    [InlineData(49070u, true, RaiseTargetScope.AllPlayers, 30UL, ErrorCode.None)]
    [InlineData(49070u, true, RaiseTargetScope.AllPlayers, 29UL, ErrorCode.TargetUnavailable)]
    [InlineData(49070u, true, RaiseTargetScope.AllPlayers, 28UL, ErrorCode.TargetUnavailable)]
    [InlineData(49070u, false, RaiseTargetScope.AllPlayers, 20UL, ErrorCode.ActionUnavailable)]
    [InlineData(41634u, true, RaiseTargetScope.PartyOnly, 31UL, ErrorCode.TargetUnavailable)]
    [InlineData(41634u, true, RaiseTargetScope.PartyAndAlliance, 31UL, ErrorCode.None)]
    [InlineData(41634u, true, RaiseTargetScope.AllPlayers, 30UL, ErrorCode.None)]
    [InlineData(41634u, false, RaiseTargetScope.AllPlayers, 30UL, ErrorCode.ActionUnavailable)]
    public void ValidateOccultEnforcesAutoRaiseAndRaiseScope(
        uint actionId, bool autoRaise, RaiseTargetScope scope, ulong targetId, ErrorCode expected)
    {
        var config = Enabled(actionId);
        config.CombatRoutine.AutoRaise = autoRaise;
        config.CombatRoutine.RaiseScope = scope;
        var partyMember = DeadPartyMember(20, 2, JobRole.Healer);
        var allianceMember = DeadOtherPlayer(31, JobRole.Healer, isAlliance: true);
        var outsider = DeadOtherPlayer(30, JobRole.MagicDps);
        var npc = DeadOtherPlayer(29, JobRole.Healer) with { IsPlayerCharacter = false };
        var hostile = DeadOtherPlayer(28, JobRole.Healer) with { IsHostile = true };
        var frame = RaiseFrame([partyMember.Member], [partyMember.Entity, allianceMember, outsider, npc, hostile]);
        var targetEntity = frame.Entities.Span.ToArray().Single(entity => entity.ObjectId == targetId);
        var frozen = ActionTargetResolver.FreezeEntity(targetEntity);
        PhantomActionSlots slots = default;
        slots[0] = actionId;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CanQueueGcd) => false,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var source = LiveTarget(targetEntity);
        var automation = new DutyActionAutomation(config, actions, null);

        var code = automation.Validate(frame, new ActionCatalogKey($"{DutyActionAutomation.KeyPrefix}{actionId}"), actionId, frozen, source);
        var raiseCode = automation.ValidateOccultRaise(frame, actionId, frozen, source);

        Assert.Equal(expected, code);
        Assert.Equal(expected, raiseCode);
    }

    [Theory]
    [InlineData(9u, false)]      // 先锋剑：连击仍可续，插入会打断
    [InlineData(15u, false)]     // 暴乱剑：连击仍可续，插入会打断
    [InlineData(3539u, true)]    // 王权剑：连击收尾，可安全插入
    [InlineData(16457u, true)]   // 日珥斩：AoE 连击收尾，可安全插入
    [InlineData(41605u, false)]  // 幻影技本身不是主职连击收尾，不能连续抢占 GCD
    public void PhantomGcdAttackInsertsOnlyAtComboBoundaryOrWithoutCombo(uint comboActionId, bool expected)
    {
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(Enabled(iainuki), [iainuki]);
        var frame = Frame(South);
        frame = frame with
        {
            Player = frame.Player with { JobId = JobId.Paladin, Combo = new ComboSnapshot(comboActionId, 20_000) }
        };

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    private const uint FightOrFlightStatusId = 76;   // 骑士战逃反应（真机 Status 表）
    private const uint NoMercyStatusId = 1831;       // 枪刃血怒（真机 Status 表）
    private const long FirstFrameSampledAtMs = 1000; // Frame() 的默认 SampledAtMs
    private const long BurstReadyGraceMs = 6_000;    // 与 OccultCrescentActionRules.BurstReadyGraceMs 一致

    private static CombatFrame BurstAlignFrame(JobId job, StatusSnapshot? status, long? elapsedMs = null, long sampledAtMs = FirstFrameSampledAtMs, ComboSnapshot? combo = null)
    {
        var frame = Frame(South);
        frame = frame with
        {
            // combo 默认 null：跨职业用例只测对齐判定；骑士用例传连击收尾技验证放行前提。
            Player = frame.Player with { JobId = job, Combo = combo },
            Statuses = status is null ? System.Array.Empty<StatusSnapshot>() : new StatusSnapshot[] { status.Value }
        };
        if (elapsedMs is { } elapsed)
            frame = frame with { Encounter = frame.Encounter with { CombatElapsedMs = elapsed } };
        if (sampledAtMs != FirstFrameSampledAtMs)
            frame = frame with { Header = frame.Header with { SampledAtMs = sampledAtMs } };
        return frame;
    }

    private static Configuration BurstAligned(params uint[] actions)
    {
        var config = Enabled(actions);
        foreach (var action in actions)
            config.DutyActions.OccultCrescentConditions[action] = new() { [PhantomActionOption.OwnBuffOnly] = 1 };
        return config;
    }

    [Fact]
    public void BurstAlignUsesPhantomGcdAttackInsideJobBurstStatus()
    {
        // 战逃反应生效：直接放行（窗口内优先于主职 GCD）。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki]);
        var frame = BurstAlignFrame(JobId.Paladin, new StatusSnapshot(Player, FightOrFlightStatusId, Player, 10_000, null), combo: new ComboSnapshot(3539, 20_000));

        Assert.True(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Theory]
    [InlineData(15000f, false)]  // 增伤 15s 后回来：留到增伤里
    [InlineData(45000f, true)]   // 增伤还很远：冷却好了就用
    public void BurstAlignHoldsPhantomGcdAttackWhileJobBurstApproaches(float cooldownMs, bool expected)
    {
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: cooldownMs);
        var frame = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 45_000);

        Assert.Equal(expected, scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void BurstAlignGrantsShortGraceAfterJobBurstReadiesThenFallsBack()
    {
        // 后续循环：战逃反应已转好但尚未生效——宽限期内不放行，宽限一过兜底放行，不再出现"憋 20s 后在增伤前一帧抢跑"。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: 0f);
        var first = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 60_000);
        Assert.False(scheduler.ExecuteFrame(first, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
        var second = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 60_000, sampledAtMs: FirstFrameSampledAtMs + BurstReadyGraceMs);
        Assert.True(scheduler.ExecuteFrame(second, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void BurstAlignOpenerWaitsOpenerWindowThenFallsBack()
    {
        // 起手：战逃反应还没开，等 OpenerAlignMs；超时（没按增伤）兜底放行。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: 0f);
        var first = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 5_000);
        Assert.False(scheduler.ExecuteFrame(first, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
        var second = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 5_000, sampledAtMs: FirstFrameSampledAtMs + 5_000);
        Assert.False(scheduler.ExecuteFrame(second, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
        var third = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 5_000, sampledAtMs: FirstFrameSampledAtMs + 30_000);
        Assert.True(scheduler.ExecuteFrame(third, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void BurstAlignFallsBackWhenBurstCooldownIsUnreadable()
    {
        // 爆发技冷却读不到（未知哨兵）：不做对齐假设，直接放行。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: float.PositiveInfinity);
        var frame = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 60_000);

        Assert.True(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void BurstAlignTracksAnyJobBurstWindowNotJustPaladin()
    {
        // 枪刃：血怒生效直接放行；未生效且爆发技已转好时先等宽限——事实表按职业生效，不是骑士专属。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: 0f);
        var buffed = BurstAlignFrame(JobId.Gunbreaker, new StatusSnapshot(Player, NoMercyStatusId, Player, 10_000, null), elapsedMs: 60_000);
        Assert.True(scheduler.ExecuteFrame(buffed, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
        var waiting = BurstAlignFrame(JobId.Gunbreaker, null, elapsedMs: 60_000);
        Assert.False(scheduler.ExecuteFrame(waiting, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void BurstAlignResetsReadyTimerAtCombatBoundaryForBackToBackFates()
    {
        // 同图连续 FATE：第一战就绪态留下计时后脱战，下一战起手仍须完整等待增伤先开。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: 0f);
        var combo = new ComboSnapshot(3539, 20_000);
        var first = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 60_000, combo: combo);
        Assert.False(scheduler.ExecuteFrame(first, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
        // 同图脱战（战斗结束）：调度器清空自动化层战斗内状态（含辅助技就绪计时）。
        var outOfCombat = first with
        {
            Encounter = first.Encounter with { InCombat = false },
            Player = first.Player with { InCombat = false }
        };
        scheduler.ExecuteFrame(outOfCombat, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false);
        // 30 秒后第二战开打（战斗时长重置）：若残留计时未清，起手等待会被立即截短跳过。
        var second = BurstAlignFrame(JobId.Paladin, null, elapsedMs: 5_000, sampledAtMs: FirstFrameSampledAtMs + 30_000, combo: combo);
        Assert.False(scheduler.ExecuteFrame(second, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    private static EnemyListSnapshot ThreatList(params ulong[] ids) => new(
        Availability.Available,
        ids.Select(id => new EnemyListEntry(id, 10)).ToArray());

    private static CombatFrame UntargetedFrame() => Frame(South) with
    {
        CurrentTarget = default,
        // 测试帧不模拟来源支持时必须显式声明"表不可用"：default 是 Available 空表，会误过滤回退。
        EnemyList = new EnemyListSnapshot(Availability.Unavailable, ReadOnlyMemory<EnemyListEntry>.Empty)
    };

    [Fact]
    public void PhantomGcdAttackWithoutTargetFallsBackToNearestEngagedEnemyWhileInCombat()
    {
        // 战斗中未锁定目标（FATE 群怪）：回退最近的交战敌人。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(Enabled(iainuki), [iainuki]);
        var frame = UntargetedFrame();

        Assert.True(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void PhantomGcdAttackWithoutTargetDoesNotFallBackWhileOutOfCombat()
    {
        // 脱战路过他人交战的野怪：无目标回退不生效，PreEngage 类技能仍只认当前目标。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(Enabled(iainuki), [iainuki]);
        var frame = UntargetedFrame();
        frame = frame with
        {
            Player = frame.Player with { InCombat = false },
            Encounter = frame.Encounter with { InCombat = false }
        };

        Assert.False(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void PhantomGcdAttackFallbackSkipsEnemiesOutsideActiveFate()
    {
        // 处于 FATE 时只回退本 FATE 的怪，避免打到别人拉的野怪。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(Enabled(iainuki), [iainuki]);
        var frame = UntargetedFrame();
        frame = frame with { Encounter = frame.Encounter with { ActiveFateId = 9 } };
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { FateId = 8 };
        frame = frame with { Entities = entities };
        Assert.False(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);

        entities[1] = entities[1] with { FateId = 9 };
        frame = frame with { Entities = entities };
        Assert.True(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void PhantomGcdAttackFallbackRestrictsToThreatListWhenAvailable()
    {
        // 仇恨列表可用时只在已进列表的敌人里选。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(Enabled(iainuki), [iainuki]);
        var frame = UntargetedFrame();
        frame = frame with { EnemyList = ThreatList(101) };
        Assert.False(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);

        frame = frame with { EnemyList = ThreatList(Enemy) };
        Assert.True(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void PhantomGcdAttackFallbackSkipsInvincibleEnemies()
    {
        // 回退扫描跳过无敌目标，无敌整体拦截不再白白浪费出手窗口。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(Enabled(iainuki), [iainuki]);
        var frame = UntargetedFrame();
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { IsInvincible = true };
        frame = frame with { Entities = entities };

        Assert.False(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    [Fact]
    public void BurstAlignIgnoresJobsWithoutBurstWindowFacts()
    {
        // 黑骑等没有定时爆发增伤窗的职业：条件不适用，不拦截（UI 也不展示该选项）。
        const uint iainuki = 41605;
        var scheduler = CreateScheduler(BurstAligned(iainuki), [iainuki], burstCooldownMs: 0f);
        var frame = BurstAlignFrame(JobId.DarkKnight, null, elapsedMs: 60_000);

        Assert.True(scheduler.ExecuteFrame(frame, State(gcdRemaining: 0), new HarnessExecutionHost(), null, true, false).Succeeded);
    }

    private static (PartyMemberSnapshot Member, EntitySnapshot Entity) DeadPartyMember(ulong id, byte slot, JobRole role)
    {
        var position = new Vector3(slot, 0, 0);
        var member = new PartyMemberSnapshot(slot, id, null, 100, 0, 100, 0, 10_000, true)
        {
            Role = role,
            PositionYalms = position,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        };
        var entity = CombatRoutineServiceFixture.Member(id, (uint)id) with
        {
            PositionYalms = position,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
            IsDead = true,
            CurrentHp = 0,
            MaxHp = 100,
            IsPlayerCharacter = true,
            Role = role
        };
        return (member, entity);
    }

    private static EntitySnapshot DeadOtherPlayer(ulong id, JobRole role, bool isAlliance = false) =>
        CombatRoutineServiceFixture.Friendly(id, (uint)id) with
        {
            PositionYalms = new Vector3(5, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
            IsDead = true,
            IsHostile = false,
            CurrentHp = 0,
            MaxHp = 100,
            IsPlayerCharacter = true,
            IsAllianceMember = isAlliance,
            Role = role
        };

    private static CombatFrame RaiseFrame(PartyMemberSnapshot[] party, EntitySnapshot[] extraEntities, StatusSnapshot[]? statuses = null)
    {
        var baseFrame = Frame(South);
        EntitySnapshot[] entities = [.. baseFrame.Entities.Span, .. extraEntities];
        return baseFrame with
        {
            Party = party,
            Entities = entities,
            Statuses = statuses ?? []
        };
    }

    private static Configuration Enabled(params uint[] actions) => new()
    {
        DutyActions = new() { DisabledOccultCrescentActions = [.. OccultCrescentCatalog.Actions.Keys.Except(actions)] }
    };

    private static Configuration VariantEnabled(params uint[] settingsIds) => new()
    {
        DutyActions = new()
        {
            AutoUseVariantActions = true,
            DisabledVariantActions = [.. VariantActionCatalog.UiActions.Select(action => action.SettingsId).Except(settingsIds)]
        }
    };

    private static IMemApiDuty VariantDuty() => DispatchProxyStub.Create<IMemApiDuty>((method, _) =>
        method.Name == nameof(IMemApiDuty.InVariantCriterionDungeon)
            ? true
            : DispatchProxyStub.Default(method.ReturnType));

    private static CombatFrame FrameWithLowPartyMember(ulong member)
    {
        var frame = Frame(North);
        var memberEntity = CombatRoutineServiceFixture.Member(member, 2) with
        {
            CurrentHp = 500,
            MaxHp = 1000,
            IsDead = false,
            IsTargetable = true,
            PositionYalms = new Vector3(2, 0, 0)
        };
        var partyMember = new PartyMemberSnapshot(2, member, JobId.WhiteMage, 100, 500, 1000, 0, 0, false)
        {
            IsTargetable = true,
            Role = JobRole.Healer,
            PositionYalms = new Vector3(2, 0, 0)
        };
        return frame with
        {
            Party = new[] { partyMember },
            Entities = frame.Entities.ToArray().Append(memberEntity).ToArray()
        };
    }

    private static CombatScheduler CreateScheduler(Configuration config, uint[] equipped, bool queueable = false,
        long castTimeMs = 0, uint unavailable = 0, uint? knownAoe = null, uint? knownBuster = null,
        ActionDamageType? damageType = null, DamageMarkerTracker? damageMarkers = null, IMemApiDuty? duty = null,
        IActionEffectTargetSource? effectTargets = null, float? burstCooldownMs = null)
    {
        PhantomActionSlots slots = default;
        for (var index = 0; index < equipped.Length; index++)
            slots[index] = equipped[index];
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.IsReadyOnTarget) => (uint)args![0]! != unavailable,
            nameof(IMemApiAction.CanQueueGcd) => queueable,
            nameof(IMemApiAction.GetCastTimeMs) => castTimeMs,
            nameof(IMemApiAction.GetCooldownMs) => burstCooldownMs ?? DispatchProxyStub.Default(method.ReturnType),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var data = DispatchProxyStub.Create<IMemApiData>((method, _) => method.Name == nameof(IMemApiData.GetActionDamageType)
            ? damageType : DispatchProxyStub.Default(method.ReturnType));
        return new(config.CombatRoutine, knownAoe is { } aoe ? () => new HashSet<uint> { aoe } : null,
            frameworkActionDecision: new(config.CombatRoutine, actions, data, config.DutyActions, duty),
            diagnosticsEnabled: false, tankBusterActions: knownBuster is { } buster ? () => new HashSet<uint> { buster } : null,
            damageMarkers: damageMarkers, actions: actions, dutyActions: new(config, actions, data, duty))
        {
            ActionEffectTargetSource = effectTargets
        };
    }

    // 命中列表替身：动画目标固定缺失，专门走「命中列表包含提交目标」的兜底匹配。
    private sealed class HitListTargets(params ulong[] targets) : IActionEffectTargetSource
    {
        public ulong AnimationTarget { get; init; }

        public ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId)
        {
            animationTargetId = AnimationTarget;
            return targets;
        }
    }

    private static ICombatFrameSnapshotSource LiveTarget(EntitySnapshot target) =>
        DispatchProxyStub.Create<ICombatFrameSnapshotSource>((method, args) =>
        {
            if (method.Name == nameof(ICombatFrameSnapshotSource.TryReadLiveEntity) && (ulong)args![0]! == target.ObjectId)
            {
                args[1] = target;
                return true;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static DutyActionAutomation CreateAutomation(Configuration config, uint[] equipped, IMemApiDuty? duty = null)
    {
        PhantomActionSlots slots = default;
        for (var index = 0; index < equipped.Length; index++)
            slots[index] = equipped[index];
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CanQueueGcd) => false,
            nameof(IMemApiAction.GetCastTimeMs) => 0L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        return new(config, actions, null, duty);
    }

    private static ExecutionHostState State(long now = 1000, float gcdRemaining = 1200) =>
        new(now, Player, gcdRemaining, 2500, 0, false);

    private static CombatFrame Frame(uint territory) => new()
    {
        Header = new(1000, territory, 1),
        Player = new(Player, JobId.Bard, 100, Vector3.Zero, 0, 100, 100, 10_000, 10_000,
            IsMoving: false, IsDead: false, InCombat: true)
        {
            HitboxRadiusYalms = 0.5f
        },
        CurrentTarget = new(Enemy),
        Encounter = new() { InCombat = true, IsPvp = false },
        Entities = new[]
        {
            CombatRoutineServiceFixture.Friendly(Player, 0) with { PositionYalms = Vector3.Zero },
            CombatRoutineServiceFixture.Enemy(Enemy, 100) with { PositionYalms = new(8, 0, 3), InCombat = true }
        }
    };

    private static CombatFrame DamageFrame(uint actionId, long remainingMs, ulong? target = null)
    {
        var frame = Frame(North);
        var entities = frame.Entities.ToArray();
        entities[1] = entities[1] with { IsCasting = true, CastActionId = actionId, CastRemainingMs = remainingMs, CastTargetObjectId = target };
        return frame with { CurrentTarget = default, Entities = entities };
    }

    // 为宿主提供本帧原生伤害标记的观察值。
    private sealed class DamageVfxSource : IMemApiDamageVfx
    {
        public Queue<DamageVfxObservation> Pending { get; } = new();
        public void SetCaptureActive(bool active) { }
        public bool TryRead(out DamageVfxObservation observation) => Pending.TryDequeue(out observation);
    }
}

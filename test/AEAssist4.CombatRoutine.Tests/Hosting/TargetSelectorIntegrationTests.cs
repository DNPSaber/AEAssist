using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Objects.Enums;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 使用真实的目标适配器、DI 和发布回调验证框架内切换。
public sealed class TargetSelectorIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeathDisablesTargetingOnlyWhenConfiguredAndRevivalRespectsTheSwitch(bool disableOnDeath)
    {
        var world = World();
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.DisableOnDeath = disableOnDeath;
        var player = world.Player;
        world.SetPlayer(player with { CurrentHp = 0 });
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        Assert.Equal(!disableOnDeath, settings.Enabled);

        world.SetPlayer(player);
        Publish(provider, routine);
        Assert.Equal(disableOnDeath ? (ulong?)null : 11UL, world.CurrentTargetObjectId);
        Assert.Equal(disableOnDeath, settings.DisableOnDeath);
    }

    [Fact]
    public void SelectorRunsWithSchedulerDisabledAndPublishesConfirmedTargetInTheSameFrame()
    {
        var world = World();
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        Assert.Contains(provider.GetServices<IModule>(), module => module.Info.Id == "targetselector");
        // 本用例只验证选敌与帧发布：调度默认已启用，这里显式停用调度。
        routine.IsEnabled = false;
        Assert.False(routine.IsEnabled);

        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        settings.Enabled = true;
        var encounter = world.Encounter;
        world.SetEncounter(encounter with { CountdownRemainingMs = 0 });
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.SetEncounter(encounter with { IsBetweenAreas = true });
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.SetEncounter(encounter);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        var frame = routine.Snapshot.LastFrame;
        Assert.Equal(world.CurrentTargetObjectId, frame.CurrentTarget.ObjectId);
        Assert.Equal(world.CurrentTargetObjectId, frame.Player.CurrentTargetObjectId);

        world.SetCurrentTarget(12);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        world.Advance(1_250);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void SelectorWaitsForDutyStartAndRecommencementBeforeAcquiringOrSwitchingTargets()
    {
        var world = World(inCombat: false);
        var waiting = world.Encounter with { DutyState = DutyState.InProgress, IsDutyStarted = false };
        var started = waiting with { IsDutyStarted = true };
        world.SetEncounter(waiting);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;

        Publish(provider, routine);
        world.Advance(1_500);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.SetEncounter(started);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetEncounter(waiting);
        settings.Priority = TargetSelectorPriority.HighestCurrentHp;
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.SetEncounter(started);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, null)]
    [InlineData(true, true)]
    public void BoundTreasureCanBypassTheOrdinaryFieldEnemyList(bool inCombat, bool? dutyStarted)
    {
        var world = World(inCombat: inCombat);
        world.SetEncounter(world.Encounter with
        {
            ContentId = 0,
            DutyState = dutyStarted.HasValue ? DutyState.InProgress : DutyState.None,
            IsDutyStarted = dutyStarted
        });
        var treasureEnemy = EnemyTargetRankerTests.Enemy(12, 8) with { IsTreasureHuntEnemy = true, InCombat = false };
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 2), "Ambient"),
            new(treasureEnemy, "Treasure enemy"),
            new(treasureEnemy with { ObjectId = 13, PositionYalms = new Vector3(3, 0, 0), CurrentHp = 1 }, "Protected treasure enemy"),
        ]);
        world.SetEnemyList(dutyStarted == false ? [11] : []);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        ulong? expectedTarget = dutyStarted.HasValue ? 12UL : null;

        Publish(provider, routine);
        Assert.Equal(expectedTarget, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(expectedTarget, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(558u, 5090u)]
    [InlineData(1000u, 10835u)]
    [InlineData(1209u, 13242u)]
    public void MandragoraCrewWaitsForTheFirstLivingMemberThenReturnsToRegularTargets(
        uint territoryId, uint onionNameId)
    {
        var world = World();
        world.SetHeader(territoryId, 1);
        world.SetEncounter(world.Encounter with { DutyState = DutyState.InProgress, IsDutyStarted = true });
        var ambient = new SimEntity(EnemyTargetRankerTests.Enemy(11, 1, hp: 10) with { AttackMarkerNumber = 1 }, "Regular enemy");
        var crew = Enumerable.Range(0, 5).Select(i => new SimEntity(EnemyTargetRankerTests.Enemy(25UL - (ulong)i, 20 - i) with
        {
            BattleNpcNameId = onionNameId + (uint)i,
            AttackMarkerNumber = (byte)(6 - i)
        }, $"Crew member {i + 1}")).ToArray();
        world.SetEnemyList([11]);
        world.SetEntities([ambient]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.PrioritizeAttackMarkers = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        var first = crew[0];
        crew[0] = first with { Snapshot = first.Snapshot with { IsTargetable = false } };
        PublishCrew();
        Assert.Null(world.CurrentTargetObjectId);

        crew[0] = first;
        for (var index = 0; index < crew.Length; index++)
        {
            var member = crew[index];
            PublishCrew();
            Assert.Equal(member.Snapshot.ObjectId, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
            PublishCrew();
            Assert.Equal(member.Snapshot.ObjectId, world.CurrentTargetObjectId);
            crew[index] = member with { Snapshot = member.Snapshot with { IsDead = true, CurrentHp = 0 } };
        }

        PublishCrew();
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        void PublishCrew()
        {
            world.SetEntities([ambient, .. crew.Reverse()]);
            world.Advance(160);
            Publish(provider, routine);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectorAcquiresOrSwitchesHardTargetWhileCasting(bool previousTargetCleared)
    {
        const uint spellId = 1;
        var world = World();
        world.Declare(SimulatedActionSpec.Gcd(spellId, castMs: 1_500));
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        Assert.True(world.TryUseAction(spellId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(11)).Succeeded);

        world.SetEnemyList([12]);
        if (previousTargetCleared)
            world.SetCurrentTarget(null);

        world.Advance(previousTargetCleared ? 16 : 160);
        Publish(provider, routine);

        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.True(routine.Snapshot.LastFrame.Player.IsCasting);
        Assert.Equal(spellId, world.CastingActionId);
    }

    [Fact]
    public void MasterSwitchEnablesAcquisitionAndPriorityChangesOutsideCombat()
    {
        var world = World(inCombat: false);
        world.SetEncounter(world.Encounter with { ContentId = 1, DutyState = DutyState.InProgress, IsDutyStarted = true });
        world.SetEnemyList([]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        settings.Enabled = true;
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        settings.Priority = TargetSelectorPriority.HighestCurrentHp;
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        settings.Enabled = false;
        world.SetCurrentTarget(null);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Fact]
    public void FateAutomaticallyUsesScenePriorityWhenTheEnemyListIsEmpty()
    {
        var world = World(inCombat: false);
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5, hp: 40) with { FateId = 400 }, "Nearest"),
            new(EnemyTargetRankerTests.Enemy(12, 8, hp: 90) with { FateId = 400 }, "Stronger"),
            new(EnemyTargetRankerTests.Enemy(13, 7, hp: 20) with { FateId = 400 }, "Weaker")
        ]);
        world.SetEnemyList([]);
        var outsideFate = world.Encounter;
        var insideFate = outsideFate with { ActiveFateId = 400 };
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.Priority = TargetSelectorPriority.HighestCurrentHp;

        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.SetEncounter(insideFate);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(13UL, world.CurrentTargetObjectId);

        settings.Priority = TargetSelectorPriority.Nearest;
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(13UL, world.CurrentTargetObjectId);

        world.SetEncounter(outsideFate);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.SetEncounter(insideFate);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(13UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void LegacyConfigRetainsSupportedSettingsWhenSceneOptionsAreRemoved()
    {
        using var directory = new TemporaryDirectory();
        var plugin = new MockPluginInterface(new MockUiBuilder(), directory.Path);
        File.WriteAllText(plugin.ConfigFile.FullName, """
            {"TargetSelector":{"Enabled":true,"SmartMode":true,"Scenes":{"Field":false},"Priority":"HighestMaxHp","SmartPriority":"LowestCurrentHp"}}
            """);

        var configuration = Assert.IsType<Configuration>(plugin.GetPluginConfig());
        configuration.Save(plugin);

        var reopened = new MockPluginInterface(new MockUiBuilder(), directory.Path);
        var restored = Assert.IsType<Configuration>(reopened.GetPluginConfig()).TargetSelector;
        Assert.True(restored.Enabled);
        Assert.Equal(TargetSelectorPriority.HighestMaxHp, restored.Priority);
        using var saved = JsonDocument.Parse(File.ReadAllText(plugin.ConfigFile.FullName));
        var targetSelector = saved.RootElement.GetProperty("TargetSelector");
        Assert.False(targetSelector.TryGetProperty("SmartMode", out _));
        Assert.False(targetSelector.TryGetProperty("Scenes", out _));
        Assert.False(targetSelector.TryGetProperty("SmartPriority", out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AttackMarkerPreferenceRanksEligibleMarksByNumber(bool inDeepDungeon)
    {
        var world = World();
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 2, hp: 200, maxHp: 200), "Unmarked"),
            new(EnemyTargetRankerTests.Enemy(12, 5) with { AttackMarkerNumber = 8 }, "Attack 8"),
            new(EnemyTargetRankerTests.Enemy(13, 8) with { AttackMarkerNumber = 6 }, "Attack 6"),
            new(EnemyTargetRankerTests.Enemy(14, 1) with { AttackMarkerNumber = 1, InCombat = false }, "Unengaged attack 1")
        ]);
        world.SetEncounter(world.Encounter with { InDeepDungeon = inDeepDungeon, DutyState = DutyState.InProgress });
        world.SetEnemyList([11, 12, 13]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        settings.PrioritizeAttackMarkers = true;
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(13UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetEnemyList([11, 12]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(inDeepDungeon ? 13UL : 12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void IgnoreMarkerExclusionRespondsToSettingsAndMarkerChanges()
    {
        var world = World();
        var near = EnemyTargetRankerTests.Enemy(11, 5) with { HasIgnoreMarker = true };
        var far = EnemyTargetRankerTests.Enemy(12, 8);
        world.SetEntities([new(near, "Near"), new(far, "Far")]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        settings.ExcludeIgnoreMarkedTargets = true;
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        far = far with { HasIgnoreMarker = true };
        world.SetEntities([new(near, "Near"), new(far, "Far")]);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetEntities([new(near with { HasIgnoreMarker = false }, "Near"), new(far, "Far")]);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void OneHpTargetsAreReleasedAndBecomeEligibleAgainAtTwoHp()
    {
        var world = World();
        var marked = EnemyTargetRankerTests.Enemy(11, 5, hp: 1) with { AttackMarkerNumber = 1 };
        var other = EnemyTargetRankerTests.Enemy(12, 8);
        world.SetEntities([new(marked, "Marked"), new(other, "Unmarked")]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.PrioritizeAttackMarkers = true;

        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        other = other with { CurrentHp = 1 };
        world.SetEntities([new(marked, "Marked"), new(other, "Unmarked")]);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetEntities([new(marked with { CurrentHp = 2 }, "Marked"), new(other, "Unmarked")]);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void InvincibilityKeepsTheSelectedTargetUntilAnotherEnemyCanTakeDamage()
    {
        var world = World();
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5) with { AttackMarkerNumber = 1 }, "Marked"),
            new(EnemyTargetRankerTests.Enemy(12, 8), "Unmarked")
        ]);
        using var provider = Services(world, new HashSet<uint> { 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.PrioritizeAttackMarkers = true;

        var markedInvincible = new StatusSnapshot(11, 325, null, 0, null) { IsPermanent = true };
        var otherInvincible = new StatusSnapshot(12, 325, null, null, null);
        world.SetStatuses([markedInvincible]);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(16);
        world.SetStatuses([markedInvincible, otherInvincible]);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.Equal(0, TargetSelection.Collect(routine.Snapshot.LastFrame, new ulong[2]));

        world.Advance(16);
        world.SetStatuses([otherInvincible]);
        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetCurrentTarget(12);
        world.Advance(16);
        world.SetStatuses([markedInvincible, otherInvincible]);
        Publish(provider, routine);

        world.Advance(1_250);
        world.SetStatuses([markedInvincible, otherInvincible]);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.Equal(0, TargetSelection.Collect(routine.Snapshot.LastFrame, new ulong[2]));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void VortexBarrierStopsDamageWithoutClearingTheHardTarget(bool autoSelect, bool keepCurrent)
    {
        const uint fire = 141;
        var barrier = new StatusSnapshot(11, 3012, 11, 0, null) { IsPermanent = true };
        var world = World();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 50 });
        world.Declare(SimulatedActionSpec.Gcd(fire, rangeYalms: 25));
        if (!autoSelect)
            world.SetCurrentTarget(11);
        using var provider = Services(world, new HashSet<uint> { 3012 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = autoSelect;
        settings.KeepCurrentTarget = keepCurrent;
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        InstallCastRotation(routine, new ActionCatalogKey("test.fire"), fire);
        world.Advance(16);
        world.SetStatuses([barrier]);
        Publish(provider, routine);
        var frame = routine.Snapshot.LastFrame;
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        Assert.Equal(11UL, frame.CurrentTarget.ObjectId);
        Assert.Equal(11UL, frame.Player.CurrentTargetObjectId);
        Assert.True(TargetSelection.TryFindEntity(frame, 11, out var boss));
        Assert.True(boss.IsTargetable);
        Assert.True(boss.IsInvincible);
        Assert.True(frame.BlockedTargets.IsEmpty);
        var attackable = new ulong[2];
        Assert.Equal(1, TargetSelection.Collect(frame, attackable));
        Assert.Equal(12UL, attackable[0]);

        var barrierEnd = world.MonotonicTimeMs + 22_300;
        while (world.MonotonicTimeMs + 500 < barrierEnd)
        {
            world.Advance(500);
            world.SetStatuses([barrier]);
            Publish(provider, routine);
            Assert.Equal(11UL, world.CurrentTargetObjectId);
            Assert.False(world.HasQueuedGcd);
        }
        Assert.Equal(0, world.ActionRequests);
        Assert.Equal(0u, world.LastFailureActionId);

        world.Advance(barrierEnd - world.MonotonicTimeMs);
        world.SetStatuses([]);
        Publish(provider, routine);
        frame = routine.Snapshot.LastFrame;
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        Assert.Equal(2, TargetSelection.Collect(frame, attackable));
        Assert.Equal(11UL, attackable[0]);
        Assert.Equal((barrierEnd, fire, 11UL), Assert.Single(world.UseTargetLog));
    }

    [Fact]
    public void OneHpStillReleasesAnInvincibleAutomaticTarget()
    {
        var world = World();
        var enemy = EnemyTargetRankerTests.Enemy(11, 5);
        world.SetEntities([new(enemy, "Boss")]);
        using var provider = Services(world, new HashSet<uint> { 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.Advance(16);
        world.SetEntities([new(enemy with { CurrentHp = 1 }, "Boss")]);
        world.SetStatuses([new StatusSnapshot(11, 325, null, null, null)]);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void DeepDungeonFallbackTracksTheToggleAndGivesWayToCombatWithoutClearingManualTargets()
    {
        var world = World(inCombat: false);
        var idle = new SimEntity(EnemyTargetRankerTests.Enemy(11, 4) with { InCombat = false }, "Idle");
        var other = new SimEntity(EnemyTargetRankerTests.Enemy(12, 10) with { InCombat = true }, "Engaged");
        world.SetEntities([idle]);
        world.SetEnemyList([]);
        world.SetEncounter(world.Encounter with { InDeepDungeon = true, DutyState = DutyState.InProgress, IsDutyStarted = false });
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;

        void Tick(ulong? expected, int ms = 160)
        {
            world.Advance(ms);
            Publish(provider, routine);
            Assert.Equal(expected, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        }

        Tick(null);
        settings.AllowUnengagedInDeepDungeon = true;
        Tick(11, 16);
        Tick(11);
        world.SetEntities([idle, other]);
        Tick(12);
        // 原目标仍在视野内但已脱战，应重新选择最近的未进战敌人。
        world.SetEntities([idle, new(other.Snapshot with { InCombat = false }, "Disengaged")]);
        Tick(11);
        settings.AllowUnengagedInDeepDungeon = false;
        Tick(null, 16);

        world.SetCurrentTarget(11);
        Tick(11);
        Tick(11, 1_300);
    }

    [Fact]
    public void DeepDungeonUnengagedTargetRespectsExclusionsAndReleasesWhenOutOfRange()
    {
        var world = World(inCombat: false);
        var near = EnemyTargetRankerTests.Enemy(11, 2) with { InCombat = false, HasIgnoreMarker = true };
        var far = EnemyTargetRankerTests.Enemy(12, 8) with { InCombat = false };
        world.SetEntities([new(near, "Ignored"), new(far, "Eligible")]);
        world.SetEnemyList([]);
        world.SetEncounter(world.Encounter with { InDeepDungeon = true, DutyState = DutyState.InProgress });
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.AllowUnengagedInDeepDungeon = true;
        settings.ExcludeIgnoreMarkedTargets = true;
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        settings.Enabled = true;
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        world.SetEntities([new(near, "Ignored"), new(far with { PositionYalms = new Vector3(31, 0, 0) }, "Out of range")]);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Fact]
    public void DeepDungeonTargetsOtherPlayersPullsAndReleasesTheTargetWhenItDisengages()
    {
        var world = World(inCombat: false);
        var nearby = new SimEntity(EnemyTargetRankerTests.Enemy(11, 5) with { InCombat = false }, "Unengaged");
        var distant = EnemyTargetRankerTests.Enemy(12, 12) with { InCombat = false };
        world.SetEntities([nearby, new(distant, "Distant enemy")]);
        var idle = world.Encounter with { InDeepDungeon = true, DutyState = DutyState.InProgress, IsDutyStarted = false };
        world.SetEncounter(idle);
        world.SetEnemyList([]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;

        Publish(provider, routine);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(160);
        world.SetEntities([nearby, new(distant with { InCombat = true, CurrentTargetObjectId = 99 }, "Distant enemy")]);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(16);
        world.SetEncounter(idle with { InCombat = true });
        world.SetEnemyList([12]);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(16);
        world.SetEntities([nearby, new(distant, "Distant enemy")]);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(160);
        world.SetEncounter(idle);
        Publish(provider, routine);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void SmartFateUsesOnlyTheCurrentEventAndReleasesItsOwnOutOfScopeTarget()
    {
        var world = World();
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 2, hp: 1), "Ambient"),
            new(EnemyTargetRankerTests.Enemy(12, 5, hp: 30) with { FateId = 400 }, "Fate A"),
            new(EnemyTargetRankerTests.Enemy(13, 4, hp: 10) with { FateId = 401 }, "Fate B"),
            new(EnemyTargetRankerTests.Enemy(14, 6) with { IsHuntMark = true }, "Elite Mark")
        ]);
        world.SetEnemyList([11, 13]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;

        world.SetEncounter(world.Encounter with { ActiveFateId = 400 });
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(16);
        world.SetEncounter(world.Encounter with { ActiveFateId = 401 });
        Publish(provider, routine);
        Assert.Equal(13UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(16);
        world.SetEncounter(world.Encounter with { ActiveFateId = 402 });
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
        Assert.Null(routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.Null(routine.Snapshot.LastFrame.Player.CurrentTargetObjectId);

        world.Advance(16);
        world.SetEncounter(world.Encounter with { ActiveFateId = null });
        Publish(provider, routine);
        Assert.Equal(14UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void SmartFateRespectsManualSelectionAndKeepCurrentTarget()
    {
        var world = World();
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 2), "Manual"),
            new(EnemyTargetRankerTests.Enemy(12, 7) with { FateId = 400 }, "Fate")
        ]);
        world.SetEncounter(world.Encounter with { ActiveFateId = 400 });
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        settings.Enabled = true;
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        world.SetCurrentTarget(11);
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        settings.KeepCurrentTarget = true;
        world.Advance(1_250);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        settings.KeepCurrentTarget = false;
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void EliteHuntAutomaticallyUsesNearMarksAndKeepsTheCurrentMarkAtTheBoundary()
    {
        var world = World(inCombat: false);
        var ambient = new SimEntity(EnemyTargetRankerTests.Enemy(11, 2) with { InCombat = false }, "Ambient");
        var mark = EnemyTargetRankerTests.Enemy(12, 22) with { IsHuntMark = true, InCombat = false };
        var highMark = EnemyTargetRankerTests.Enemy(13, 6) with { IsHuntMark = true, PositionYalms = new Vector3(6, 30, 0) };
        var fateMark = EnemyTargetRankerTests.Enemy(14, 4) with { IsHuntMark = true, FateId = 400 };
        world.SetEnemyList([]);
        world.SetEntities([ambient, new(mark, "Elite Mark"), new(highMark, "Upper Mark"), new(fateMark, "Fate Mark")]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.SetEntities([ambient, new(mark with { PositionYalms = new Vector3(18, 0, 0) }, "Elite Mark")]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        world.SetEntities([ambient, new(mark, "Elite Mark")]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        world.SetEntities([ambient, new(mark with { PositionYalms = new Vector3(27, 0, 0) }, "Elite Mark")]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(1290u, 1041u, 18666u, 18667u, 18668u)]
    [InlineData(1333u, 1065u, 18666u, 18667u, 18668u)]
    [InlineData(1333u, 1065u, 18670u, 18671u, 18672u)]
    [InlineData(1311u, 1063u, 18670u, 18671u, 18672u)]
    public void VengeanceDutiesSwitchBossesWhenThePlayersVengeanceChanges(
        uint territoryId, uint contentId, uint griefDataId, uint eaterDataId, uint minionDataId)
    {
        const ulong griefId = 1073754281;
        const ulong eaterId = 1073754285;
        var grief = EnemyTargetRankerTests.Enemy(griefId, 5) with { DataId = griefDataId };
        var eater = EnemyTargetRankerTests.Enemy(eaterId, 10) with { DataId = eaterDataId };
        var world = World();
        world.SetHeader(territoryId, 1);
        world.SetEncounter(world.Encounter with { ContentId = contentId });
        world.SetEntities([new(grief, "Eminent Grief"), new(eater, "Devoured Eater")]);
        world.SetEnemyList([griefId, eaterId]);
        world.SetStatuses([new(2, 4560, null, 180_000, null)]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        world.Advance(2_358);
        world.SetStatuses([new(world.Player.ObjectId, 4560, null, 180_000, null)]);
        Publish(provider, routine);
        Assert.Equal(griefId, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(21_092 - 2_358);
        world.SetStatuses([new(world.Player.ObjectId, 4559, null, 180_000, null)]);
        Publish(provider, routine);
        Assert.Equal(eaterId, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(70_607 - 21_092);
        world.SetStatuses([new(world.Player.ObjectId, 4560, null, 180_000, null)]);
        Publish(provider, routine);
        Assert.Equal(griefId, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        var minion = EnemyTargetRankerTests.Enemy(13, 15) with { DataId = minionDataId };
        world.SetEntities([new(grief with { CurrentHp = 1 }, "Eminent Grief"),
            new(eater, "Devoured Eater"), new(minion, "Vodoriga Minion")]);
        world.SetEnemyList([griefId, eaterId, minion.ObjectId]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(minion.ObjectId, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Theory]
    [InlineData(4542u, 11UL)]
    [InlineData(4543u, 12UL)]
    [InlineData(4544u, 13UL)]
    [InlineData(4545u, 14UL)]
    public void MesoTerminalSelectsTheAssignedHeadsmanUntilTheLocalPlayerEscapes(uint assignment, ulong expectedTarget)
    {
        var world = World();
        world.SetHeader(1292, 1);
        world.SetEncounter(world.Encounter with { ContentId = 1028 });
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5) with { DataId = 18576 }, "Bloody Headsman"),
            new(EnemyTargetRankerTests.Enemy(12, 6) with { DataId = 18577 }, "Pale Headsman"),
            new(EnemyTargetRankerTests.Enemy(13, 7) with { DataId = 18578 }, "Ravenous Headsman"),
            new(EnemyTargetRankerTests.Enemy(14, 8) with { DataId = 18579 }, "Pestilent Headsman")
        ]);
        world.SetEnemyList([11, 12, 13, 14]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        StatusSnapshot[] captors = [new(11, 4546, null, 0, null) { IsPermanent = true }, new(12, 4547, null, 0, null) { IsPermanent = true },
            new(13, 4548, null, 0, null) { IsPermanent = true }, new(14, 4549, null, 0, null) { IsPermanent = true }];
        world.SetCurrentTarget(null);
        world.Advance(160);
        world.SetStatuses(captors);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        var playerId = world.Player.ObjectId;
        world.Advance(160);
        world.SetStatuses([.. captors, new(playerId, assignment, null, 0, null) { IsPermanent = true }, new(2, 4550, null, 0, null) { IsPermanent = true }]);
        Publish(provider, routine);
        Assert.Equal(expectedTarget, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetEnemyList(expectedTarget == 11 ? [12, 13, 14] : [11, 12, 13, 14]);
        world.SetCurrentTarget(null);
        world.Advance(160);
        world.SetStatuses([.. captors, new(playerId, 4550, null, 0, null) { IsPermanent = true }]);
        Publish(provider, routine);
        Assert.Equal(expectedTarget == 11 ? 12UL : 11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Theory]
    [InlineData(4542u, 18576u, true)]
    [InlineData(4543u, 18577u, false)]
    [InlineData(4544u, 18578u, true)]
    [InlineData(4545u, 18579u, false)]
    public void MesoTerminalOverridesKeepCurrentOnlyForTheAssignedHellmakerAfterManualGrace(
        uint assignment, uint headsmanId, bool hostile)
    {
        var world = World();
        world.SetHeader(1292, 1);
        world.SetEncounter(world.Encounter with { ContentId = 1028 });
        var boss = new SimEntity(EnemyTargetRankerTests.Enemy(11, 10) with { DataId = headsmanId }, "Headsman");
        var add = EnemyTargetRankerTests.Enemy(12, 20) with
        {
            DataId = 18642, Category = hostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
            IsHostile = hostile, InCombat = false
        };
        var own = new SimEntity(add, "Own Hellmaker") { ObjectKind = SimObjectKind.BattleNpc };
        var other = own with { Snapshot = add with { ObjectId = 13, PositionYalms = new(-4, 0, 0) } };
        world.SetEntities([boss, other]);
        world.SetEnemyList([11]);
        world.SetStatuses([new(world.Player.ObjectId, assignment, null, null, null)]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = settings.KeepCurrentTarget = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        world.SetEntities([boss, other, own]);
        AssertTarget(160, 12);

        world.SetCurrentTarget(13);
        AssertTarget(500, 13);
        AssertTarget(1_500, 13);
        world.SetCurrentTarget(11);
        AssertTarget(160, 11);
        AssertTarget(1_199, 11);
        AssertTarget(160, 12);

        void AssertTarget(int elapsed, ulong expected)
        {
            world.Advance(elapsed);
            Publish(provider, routine);
            Assert.Equal(expected, world.CurrentTargetObjectId);
            Assert.Equal(expected, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        }
    }

    [Fact]
    public void MesoTerminalKeepsTheHeadsmanWithoutAnEligibleHellmaker()
    {
        var world = World();
        world.SetHeader(1292, 1);
        world.SetEncounter(world.Encounter with { ContentId = 1028 });
        var boss = new SimEntity(EnemyTargetRankerTests.Enemy(11, 10) with { DataId = 18579 }, "Pestilent Headsman");
        var add = EnemyTargetRankerTests.Enemy(12, 20) with { DataId = 18642 };
        var fallback = new SimEntity(EnemyTargetRankerTests.Enemy(13, 1) with { DataId = 18576 }, "Bloody Headsman");
        var player = world.Player.ObjectId;
        var assigned = new StatusSnapshot(player, 4545, null, null, null);
        world.SetCurrentTarget(11);
        world.SetEnemyList([11, 12, 13]);
        using var provider = Services(world, new HashSet<uint> { 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.KeepCurrentTarget = settings.ExcludeIgnoreMarkedTargets = true;

        AssertKept(add, assigned);
        settings.Enabled = true;
        AssertKept(add);
        AssertKept(add with { PositionYalms = new(5, 0, 0) }, new StatusSnapshot(player, 4542, null, null, null));
        AssertKept(add, assigned, new(player, 4542, null, null, null));
        AssertKept(add, assigned, new(player, 4550, null, null, null));
        AssertKept(add, assigned, new(12, 325, null, null, null));
        AssertKept(add with { PositionYalms = new(22.1f, 0, 0) }, assigned);
        AssertKept(add with { IsTargetable = false }, assigned);
        AssertKept(add with { HasIgnoreMarker = true }, assigned);
        AssertKept(add with { CurrentHp = 1 }, assigned);
        AssertKept(add with { CurrentHp = 0, IsDead = true }, assigned);
        world.SetEncounter(world.Encounter with { InCombat = false });
        AssertKept(add, assigned);

        void AssertKept(EntitySnapshot candidate, params StatusSnapshot[] statuses)
        {
            world.SetEntities([boss, new(candidate, "Hellmaker"), fallback]);
            world.SetStatuses(statuses);
            world.Advance(1_500);
            Publish(provider, routine);
            Assert.Equal(11UL, world.CurrentTargetObjectId);
        }
    }

    [Fact]
    public void MesoTerminalSelectsItsNeutralHellmakerOutsideTheEnemyListAndReturnsToTheBossAfterward()
    {
        var world = World();
        world.SetHeader(1292, 1);
        world.SetEncounter(world.Encounter with { ContentId = 1028 });
        var boss = EnemyTargetRankerTests.Enemy(11, 12) with { DataId = 18579 };
        var own = EnemyTargetRankerTests.Enemy(12, 22) with
        {
            DataId = 18642, Category = CombatEntityCategory.Friendly, IsHostile = false, InCombat = false
        };
        var other = own with { ObjectId = 13, PositionYalms = new(-16, 0, 0) };
        var friendly = own with { ObjectId = 14, DataId = 10490, CurrentHp = 1 };
        var bossEntity = new SimEntity(boss, "Pestilent Headsman");
        var ownEntity = new SimEntity(own, "Own Hellmaker") { ObjectKind = SimObjectKind.BattleNpc };
        var otherEntity = new SimEntity(other, "Other Hellmaker") { ObjectKind = SimObjectKind.BattleNpc };
        var friendlyEntity = new SimEntity(friendly, "Friendly NPC") { ObjectKind = SimObjectKind.BattleNpc };
        world.SetEntities([bossEntity, otherEntity, friendlyEntity]);
        world.SetEnemyList([11]);
        world.SetStatuses([new(world.Player.ObjectId, 4545, null, null, null)]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.SetEntities([bossEntity, ownEntity, otherEntity, friendlyEntity]);
        world.SetEnemyList([]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.SetEntities([bossEntity, ownEntity with { Snapshot = own with { CurrentHp = 0, IsDead = true } },
            otherEntity, friendlyEntity]);
        world.SetEnemyList([11]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(11UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Theory]
    [InlineData(17990u, 17991u)]
    [InlineData(17991u, 17990u)]
    public void HalataliRanksBothUnlistedFlamesAndRespectsManualSelection(uint nearerId, uint fartherId)
    {
        var world = World();
        world.SetHeader(1245, 1);
        world.SetEncounter(world.Encounter with { ContentId = 7 });
        var boss = new SimEntity(EnemyTargetRankerTests.Enemy(11, 4) with { DataId = 17989 }, "Tangata");
        var near = new SimEntity(EnemyTargetRankerTests.Enemy(12, 12) with { DataId = nearerId, InCombat = false }, "Near");
        var far = new SimEntity(EnemyTargetRankerTests.Enemy(13, 20) with
        {
            DataId = fartherId, Category = CombatEntityCategory.Friendly, IsHostile = false, InCombat = false
        }, "Far") { ObjectKind = SimObjectKind.BattleNpc };
        var other = new SimEntity(EnemyTargetRankerTests.Enemy(14, 1) with { DataId = 1412 }, "Other");
        world.SetEntities([boss]);
        world.SetEnemyList([11]);
        using var provider = Services(world, new HashSet<uint> { 4175, 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = settings.KeepCurrentTarget = true;
        settings.Priority = TargetSelectorPriority.Nearest;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        world.SetEntities([boss, other, far, near]);
        world.SetEnemyList([11, 14]);
        world.SetStatuses([new(11, 4175, null, null, null)]);
        AssertTarget(160, 12);
        Assert.Equal("target_selector.duty_rules.halatali.name",
            provider.GetRequiredService<ICombatFrameTargetSelector>().LastSwitchDutyRuleNameKey);

        world.SetCurrentTarget(14);
        AssertTarget(160, 14);
        AssertTarget(1_500, 14);
        world.SetCurrentTarget(11);
        AssertTarget(160, 11);
        AssertTarget(1_199, 11);
        world.SetStatuses([new(11, 4175, null, null, null), new(12, 325, null, null, null)]);
        AssertTarget(160, 13);
        world.SetStatuses([new(11, 4175, null, null, null)]);
        AssertTarget(1_500, 13);

        void AssertTarget(int elapsed, ulong expected)
        {
            world.Advance(elapsed);
            Publish(provider, routine);
            Assert.Equal(expected, world.CurrentTargetObjectId);
            Assert.Equal(expected, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        }
    }

    [Fact]
    public void HalataliKeepsTheLockedBossUnlessBurningWardAndAnEligibleFlameArePresent()
    {
        var world = World();
        world.SetHeader(1245, 1);
        world.SetEncounter(world.Encounter with { ContentId = 7 });
        var boss = new SimEntity(EnemyTargetRankerTests.Enemy(11, 4) with { DataId = 17989 }, "Tangata");
        var flame = EnemyTargetRankerTests.Enemy(12, 8) with { DataId = 17990 };
        var other = new SimEntity(EnemyTargetRankerTests.Enemy(13, 1) with { DataId = 1412 }, "Other");
        var ward = new StatusSnapshot(11, 4175, null, null, null);
        world.SetCurrentTarget(11);
        world.SetEnemyList([11, 12, 13]);
        using var provider = Services(world, new HashSet<uint> { 4175, 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.KeepCurrentTarget = settings.ExcludeIgnoreMarkedTargets = true;

        AssertKept(flame, ward);
        settings.Enabled = true;
        AssertKept(flame);
        AssertKept(flame, new StatusSnapshot(13, 4175, null, null, null));
        AssertKept(flame, new StatusSnapshot(11, 325, null, null, null));
        AssertKept(flame with { IsTargetable = false }, ward);
        AssertKept(flame with { CurrentHp = 0, IsDead = true }, ward);
        AssertKept(flame with { CurrentHp = 1 }, ward);
        AssertKept(flame with { HasIgnoreMarker = true }, ward);
        AssertKept(flame with { PositionYalms = new(40, 0, 0) }, ward);
        AssertKept(flame with { DataId = 1412 }, ward);
        var selector = provider.GetRequiredService<ICombatFrameTargetSelector>();
        selector.SetExternalSuspendAutoTarget(true);
        AssertKept(flame, ward);
        selector.SetExternalSuspendAutoTarget(false);
        world.SetEncounter(world.Encounter with { ContentId = 8 });
        AssertKept(flame, ward);
        world.SetEncounter(world.Encounter with { ContentId = 7, InCombat = false });
        AssertKept(flame, ward);

        void AssertKept(EntitySnapshot candidate, params StatusSnapshot[] statuses)
        {
            world.SetEntities([boss, other, new(candidate, "Flame")]);
            world.SetStatuses(statuses);
            world.Advance(1_500);
            Publish(provider, routine);
            Assert.Equal(11UL, world.CurrentTargetObjectId);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TitanPrioritizesTargetableGraniteGaolOutsideTheEnemyList(bool hostile)
    {
        var world = World();
        world.SetHeader(293, 1);
        world.SetEncounter(world.Encounter with { ContentId = 60, DutyState = DutyState.InProgress, IsDutyStarted = true });
        var titan = new SimEntity(EnemyTargetRankerTests.Enemy(11, 4) with { DataId = 247, AttackMarkerNumber = 1 }, "Titan");
        var gaol = EnemyTargetRankerTests.Enemy(12, 15, hp: 3417) with
        {
            DataId = 1505, Category = hostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
            IsHostile = hostile, InCombat = false
        };
        var boulder = new SimEntity(gaol with { ObjectId = 13, DataId = 1443 }, "Bomb Boulder")
        {
            ObjectKind = SimObjectKind.BattleNpc
        };
        world.SetEnemyList([11]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.PrioritizeAttackMarkers = true;
        settings.ExcludeIgnoreMarkedTargets = true;

        AssertTarget(gaol with { IsTargetable = false }, 11);
        AssertTarget(gaol with { HasIgnoreMarker = true }, 11);
        AssertTarget(gaol, 12);
        AssertTarget(gaol with { CurrentHp = 0, IsDead = true }, 11);

        void AssertTarget(EntitySnapshot snapshot, ulong expected)
        {
            var stone = new SimEntity(snapshot, "Granite Gaol") { ObjectKind = SimObjectKind.BattleNpc };
            world.SetEntities([titan, stone, boulder]);
            world.Advance(160);
            Publish(provider, routine);
            Assert.Equal(expected, world.CurrentTargetObjectId);
            Assert.Equal(expected, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        }
    }

    [Fact]
    public void IdleDutySkipsInvincibleGraniteGaolUntilProtectionEnds()
    {
        var world = World(inCombat: false);
        world.SetHeader(293, 1);
        world.SetEncounter(world.Encounter with { ContentId = 60, DutyState = DutyState.InProgress, IsDutyStarted = true });
        var gaol = EnemyTargetRankerTests.Enemy(12, 15) with
        {
            DataId = 1505, Category = CombatEntityCategory.Friendly, IsHostile = false, InCombat = false
        };
        var self = world.Player.ObjectId;
        world.SetParty([new(2, 31, JobId.Warrior, 100, 10_000, 10_000, 10_000, 10_000, false)]);
        world.SetEnemyList([]);
        world.SetEntities([
            new(gaol, "Granite Gaol") { ObjectKind = SimObjectKind.BattleNpc },
            new(gaol with { ObjectId = self, DataId = 1 }, "Self") { ObjectKind = SimObjectKind.Pc },
            new(gaol with { ObjectId = 31, DataId = 2, Category = CombatEntityCategory.PartyMember }, "Party") { ObjectKind = SimObjectKind.BattleNpc }
        ]);
        world.SetStatuses([new(12, 325, null, null, null), new(self, 325, null, null, null), new(31, 325, null, null, null)]);
        using var provider = Services(world, new HashSet<uint> { 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        var frame = routine.Snapshot.LastFrame;
        Assert.Null(world.CurrentTargetObjectId);
        Assert.True(TargetSelection.TryFindEntity(frame, 12, out var stone) && stone.IsInvincible);
        Assert.True(TargetSelection.TryFindEntity(frame, self, out var player) && !player.IsInvincible);
        Assert.True(TargetSelection.TryFindEntity(frame, 31, out var party) && !party.IsInvincible);

        world.Advance(16);
        world.SetStatuses([]);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void OrdinaryDutyCanSelectAnAttackableNeutralBattleNpcWithoutADutyRule()
    {
        var world = World();
        world.SetHeader(70, 1);
        world.SetEncounter(world.Encounter with { ContentId = 1, DutyState = DutyState.InProgress, IsDutyStarted = true });
        var boss = new SimEntity(EnemyTargetRankerTests.Enemy(11, 15), "Boss");
        var neutral = EnemyTargetRankerTests.Enemy(12, 5) with
        {
            Category = CombatEntityCategory.Friendly, IsHostile = false, InCombat = false, BattleNpcNameId = 1804
        };
        var npc = new SimEntity(neutral, "Attackable mechanism") { ObjectKind = SimObjectKind.BattleNpc };
        var ally = npc with { Snapshot = neutral with { ObjectId = 13, PositionYalms = new Vector3(3, 0, 0) } };
        world.SetEnemyList([11]);
        world.SetEntities([boss, npc, ally]);
        world.DeclareActionUsableOnTarget(13, 7411, false);
        using var provider = Services(world, new HashSet<uint> { 325 });
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.DeclareActionUsableOnTarget(12, 7411, true);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(16);
        world.SetStatuses([new StatusSnapshot(12, 325, null, null, null)]);
        Publish(provider, routine);
        Assert.True(TargetSelection.TryFindEntity(routine.Snapshot.LastFrame, 12, out var protectedNpc));
        Assert.True(protectedNpc.IsInvincible);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.Advance(16);
        world.SetStatuses([]);
        Publish(provider, routine);
        Assert.True(TargetSelection.TryFindEntity(routine.Snapshot.LastFrame, 12, out var vulnerableNpc));
        Assert.False(vulnerableNpc.IsInvincible);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        world.SetEntities([boss, npc with { Snapshot = neutral with { CurrentHp = 0, IsDead = true } }, ally]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void FieldTreasureHuntFinishDoesNotSwitchToUnlistedAmbientEnemy()
    {
        var world = World();
        world.SetHeader(1192, 1);
        world.SetEncounter(world.Encounter with { ContentId = 0, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = true });
        var guardian = new SimEntity(EnemyTargetRankerTests.Enemy(11, 8) with { IsTreasureHuntEnemy = true }, "Treasure guardian");
        var ambientPassive = new SimEntity(EnemyTargetRankerTests.Enemy(12, 5) with
        {
            Category = CombatEntityCategory.Friendly,
            IsHostile = false,
            InCombat = false,
            BattleNpcNameId = 13128,
            IsTreasureHuntEnemy = false
        }, "Ambient elemental") { ObjectKind = SimObjectKind.BattleNpc };
        world.SetEnemyList([11]);
        world.SetEntities([guardian, ambientPassive]);
        world.DeclareActionUsableOnTarget(12, 7411, true);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 挖宝收尾：最后一只护领怪倒下且仇恨列表清空，但挖宝绑定与战斗状态尚未结束。
        world.SetEnemyList([]);
        world.SetEntities([guardian with { Snapshot = guardian.Snapshot with { CurrentHp = 0, IsDead = true } }, ambientPassive]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.NotEqual(12UL, world.CurrentTargetObjectId);

        // 清空目标后也不得自动选中周围可攻击的野外被动怪。
        world.SetCurrentTarget(null);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Fact]
    public void OrdinaryDutyAdmitsUnlistedEnemyFightingThePartyAndLeavesOtherPacksAlone()
    {
        var world = World();
        world.SetHeader(70, 1);
        world.SetEncounter(world.Encounter with { DutyState = DutyState.InProgress, IsDutyStarted = true });
        world.SetParty([new(2, 31, JobId.Warrior, 100, 10_000, 10_000, 10_000, 10_000, false)]);
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 20), "Listed"),
            new(EnemyTargetRankerTests.Enemy(12, 10) with { InCombat = true, CurrentTargetObjectId = 31 }, "Fighting teammate"),
            new(EnemyTargetRankerTests.Enemy(13, 2) with { InCombat = false, CurrentTargetObjectId = null }, "Unpulled"),
            new(EnemyTargetRankerTests.Enemy(14, 3) with { InCombat = true, CurrentTargetObjectId = 32 }, "Fighting outsider")
        ]);
        world.SetEnemyList([11]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void AllianceRaidOutOfCombat_PrefersEnemyPulledByAnotherAllianceOverUnpulledPack()
    {
        var world = World(inCombat: false);
        world.SetHeader(1304, 1);
        world.SetEncounter(world.Encounter with { TerritoryId = 1304, ContentId = 1058, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = false });
        world.SetEnemyList([]);
        var allianceTank = new EntitySnapshot
        {
            ObjectId = 901UL,
            DataId = 0u,
            Category = CombatEntityCategory.Friendly,
            PositionYalms = new Vector3(0, 0, 15f),
            HitboxRadiusYalms = 0.5f,
            FacingRadians = 0f,
            IsDead = false,
            IsCasting = false,
            IsTargetable = true,
            IsHostile = false,
            InCombat = true,
            CurrentHp = 250_000,
            MaxHp = 250_000,
            CurrentMp = 10_000,
            MaxMp = 10_000,
            CurrentTargetObjectId = 12UL,
            IsPlayerCharacter = true
        };
        world.SetEntities([
            new(allianceTank, "Alliance B Tank"),
            new(EnemyTargetRankerTests.Enemy(11, 5) with { InCombat = false, CurrentTargetObjectId = null }, "Unpulled nearer"),
            new(EnemyTargetRankerTests.Enemy(12, 15) with { InCombat = true, CurrentTargetObjectId = 901UL }, "Pulled by Alliance B")
        ]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
    }

    [Fact]
    public void Issue482_TrialBossArenaSelectsUnlistedAddsWhenBossLeavesAndChainsToNextAddOnKill()
    {
        var world = World();
        world.SetHeader(779, 1);
        world.SetEncounter(world.Encounter with
        {
            TerritoryId = 779,
            ContentId = 538,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            InCombat = true,
            InBossBattle = true,
            IsDungeon = false,
            IsPvp = false
        });
        var boss = EnemyTargetRankerTests.Enemy(10, 10) with { DataId = 8721, IsBoss = true, IsTargetable = false, InCombat = true };
        var gosetsu = new EntitySnapshot
        {
            ObjectId = 20UL,
            DataId = 8764u,
            Category = CombatEntityCategory.Friendly,
            ObjectKind = EntityObjectKind.BattleNpc,
            IsPlayerCharacter = false,
            IsHostile = false,
            IsTargetable = false,
            IsDead = false,
            CurrentHp = 188_316,
            MaxHp = 188_316,
            PositionYalms = new Vector3(0, 0, 6f),
            HitboxRadiusYalms = 0.6f
        };
        var add1 = EnemyTargetRankerTests.Enemy(31, 6, hp: 24_407) with { DataId = 8766, InCombat = true, CurrentTargetObjectId = 20UL };
        var add2 = EnemyTargetRankerTests.Enemy(32, 9, hp: 24_407) with { DataId = 8765, InCombat = false, CurrentTargetObjectId = null };
        world.SetEntities([new(boss, "Tsukuyomi"), new(gosetsu, "Specter of Gosetsu"), new(add1, "Doman 1"), new(add2, "Doman 2")]);
        world.SetEnemyList([10]);
        world.SetCurrentTarget(null);

        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;

        // 1. Boss 离场不可选，小怪未入仇恨列表：立即自动选中正在攻击豪雪的小怪 add1。
        Publish(provider, routine);
        Assert.Equal(31UL, world.CurrentTargetObjectId);

        // 2. add1 被击杀：立即切到尚未进战且未入表的 add2。
        world.SetEntities([new(boss, "Tsukuyomi"), new(gosetsu, "Specter of Gosetsu"), new(add1 with { IsDead = true, CurrentHp = 0 }, "Doman 1"), new(add2, "Doman 2")]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(32UL, world.CurrentTargetObjectId);

        // 3. 芝诺斯（8762）变为可选中且未入表：add2 击杀后立即自动锁定芝诺斯。
        var zenos = EnemyTargetRankerTests.Enemy(33, 5, hp: 218_545) with { DataId = 8762, InCombat = false, IsTargetable = true };
        world.SetEntities([new(boss, "Tsukuyomi"), new(gosetsu, "Specter of Gosetsu"), new(add1 with { IsDead = true, CurrentHp = 0 }, "Doman 1"), new(add2 with { IsDead = true, CurrentHp = 0 }, "Doman 2"), new(zenos, "Specter of Zenos")]);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(33UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void LiveSetterRejectsChangedCurrentTargetAndRecycledEntityIdentity()
    {
        var world = World();
        using var provider = Services(world);
        var targets = provider.GetRequiredService<IMemApiTarget>();
        world.SetCurrentTarget(12);

        Assert.False(targets.TrySetHostileTarget(11, 11, null));
        Assert.False(targets.TrySetHostileTarget(11, 42, 12));
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.True(targets.TrySetHostileTarget(11, 11, 12));
        Assert.Equal(11UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void HostileTargetSetterUsesAction7411OverTheRawHostileFlag()
    {
        var world = World();
        var mechanic = EnemyTargetRankerTests.Enemy(11, 5) with { Category = CombatEntityCategory.Friendly, IsHostile = false };
        world.SetEntities([
            new SimEntity(mechanic, "Attackable mechanism") { ObjectKind = SimObjectKind.BattleNpc },
            new(EnemyTargetRankerTests.Enemy(12, 8), "Rejected enemy")
        ]);
        world.DeclareActionUsableOnTarget(11, 7, false);
        world.DeclareActionUsableOnTarget(11, 7411, true);
        world.DeclareActionUsableOnTarget(12, 7, true);
        world.DeclareActionUsableOnTarget(12, 7411, false);
        using var provider = Services(world);
        var targets = provider.GetRequiredService<IMemApiTarget>();

        Assert.False(targets.TrySetHostileTarget(12, 12, null));
        Assert.True(targets.TrySetHostileTarget(11, 11, null));
        Assert.Equal(11UL, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(false, 11UL)]
    [InlineData(true, 12UL)]
    public void ExcludeTrainingDummiesUsesThePublishedDummyFlag(bool exclude, ulong expectedTarget)
    {
        var world = World();
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5) with { IsDummy = true }, "Training dummy"),
            new(EnemyTargetRankerTests.Enemy(12, 12) with { IsDummy = false }, "Enemy")
        ]);
        using var provider = Services(world);
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        Assert.False(settings.ExcludeTrainingDummies);
        settings.Enabled = true;
        settings.ExcludeTrainingDummies = exclude;

        Publish(provider, provider.GetRequiredService<CombatRoutineService>());

        Assert.Equal(expectedTarget, world.CurrentTargetObjectId);
    }

    [Fact]
    public void HousingSelectsOnlyAllowedTrainingDummiesWhenTheEnemyListIsEmpty()
    {
        var world = World(inCombat: false);
        world.SetHeader(641, 1);
        world.SetEnemyList([]);
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5) with { InCombat = false }, "Unengaged enemy"),
            new(EnemyTargetRankerTests.Enemy(12, 12) with { InCombat = false, IsDummy = true }, "Training dummy")
        ]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = settings.ExcludeTrainingDummies = true;

        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);

        settings.ExcludeTrainingDummies = false;
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);

        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);

        settings.ExcludeTrainingDummies = true;
        world.Advance(16);
        Publish(provider, routine);
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Fact]
    public void OptionsKeepAManuallySelectedDummyAndSkipItAfterTheTargetIsCleared()
    {
        var world = World();
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5) with { IsDummy = true }, "Training dummy"),
            new(EnemyTargetRankerTests.Enemy(12, 12) with { IsDummy = false }, "Enemy")
        ]);
        world.SetCurrentTarget(11);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = settings.ExcludeTrainingDummies = settings.KeepCurrentTarget = true;

        Publish(provider, routine);
        world.Advance(1_500);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.SetCurrentTarget(null);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(true, 12UL)]
    [InlineData(false, 12UL)]
    [InlineData(true, 999UL)]
    [InlineData(false, 999UL)]
    public void KeepCurrentTargetWaitsForAnEmptySlotAndAlsoKeepsAutomaticTargets(bool inCombat, ulong currentTarget)
    {
        var world = World(inCombat);
        world.SetCurrentTarget(currentTarget);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        Assert.False(settings.KeepCurrentTarget);
        settings.Enabled = true;
        settings.KeepCurrentTarget = true;

        Publish(provider, routine);
        world.Advance(1_500);
        Publish(provider, routine);
        Assert.Equal(currentTarget, world.CurrentTargetObjectId);

        world.SetCurrentTarget(null);
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.SetEnemyList([12]);
        world.Advance(1_500);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        settings.KeepCurrentTarget = false;
        world.Advance(160);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void ProgrammaticTargetDoesNotOverwriteTheLastManualTarget()
    {
        var world = World();
        using var host = new MockDalamudHost(world);
        var combat = new MemApiCombat(host.ObjectTable, host.DataManager);
        var targets = new MemApiTarget(host.TargetManager, host.ObjectTable, new MockTargetFacts(world), combat);
        var source = new MemApiCombatFrameSnapshotSource(
            host.ClientState, host.PlayerState, host.ObjectTable, host.PartyList, host.TargetManager,
            host.Condition, null!, null!, null!, world, combat, targets, null!, world.Clock, null!);
        var header = source.ReadHeader(world.MonotonicTimeMs);
        var memory = new TargetMemory();

        Assert.False(source.TryReadUserTargetObservation(out _));
        world.SetCurrentTarget(12);
        Assert.True(source.TryReadUserTargetObservation(out var user));
        memory.Observe(user, header.TerritoryId, header.RuntimeSessionId);

        Assert.True(targets.TrySetHostileTarget(11, 11, 12));
        source.OnProgrammaticTargetSelected(11);
        Assert.False(source.TryReadUserTargetObservation(out _));
        Assert.Equal(12UL, memory.Snapshot.Hostile?.ObjectId);

        // 再次手动选回同一个敌人仍然是新观察。
        world.SetCurrentTarget(12);
        Assert.True(source.TryReadUserTargetObservation(out var selectedAgain));
        Assert.Equal(TargetObservationOrigin.User, selectedAgain.Origin);
        Assert.Equal(12UL, selectedAgain.ObjectId);
    }

    [Fact]
    public void ReachabilityProbeLineOfSightBlockedRecordsRejectionAndBypassesThrottle()
    {
        const uint spellId = 142;
        var spellKey = new ActionCatalogKey("test.fire");
        var world = World();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        world.Declare(SimulatedActionSpec.Gcd(spellId, rangeYalms: 25));
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;
        InstallReachabilityProbeRotation(routine, spellKey, spellId);

        // 第 0 帧选中最近目标 11，开启 150ms 节流窗。
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 仅推进 16ms（远小于 150ms 节流）并给目标 11 设置视线阻挡：包侧 IsActionTargetReachable 观测到 562 后立即写入拒绝记忆。
        world.Advance(16);
        world.DeclareLineOfSightBlocked(11, true);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 再推进 16ms（累计 32ms < 150ms）：BlockedTargets 上帧并旁路 150ms 节流，立即切离 11 选中 12。
        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        Assert.Contains(routine.Snapshot.LastFrame.BlockedTargets.ToArray(), blocked => blocked.ObjectId == 11UL);
    }

    [Fact]
    public void ReachabilityProbeOutOfRangeDoesNotRecordBlockedTargets()
    {
        const uint shortRangeSpellId = 142;
        var spellKey = new ActionCatalogKey("test.short");
        var world = new SimulatedCombatWorld();
        world.SetCurrentTarget(null);
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 15) with { InCombat = true }, "OutOfRangeTarget"),
            new(EnemyTargetRankerTests.Enemy(12, 20) with { InCombat = true }, "FurtherTarget")
        ]);
        world.SetEnemyList([11, 12]);
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false });
        world.Declare(SimulatedActionSpec.Gcd(shortRangeSpellId, rangeYalms: 5));
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;
        InstallReachabilityProbeRotation(routine, spellKey, shortRangeSpellId);

        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        world.Advance(16);
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        Assert.Empty(routine.Snapshot.LastFrame.BlockedTargets.ToArray());
    }

    [Fact]
    public void ValidateLiveRecordsRangeFeedbackAndAvoidsStarvingLastLineOfSightBlockedHostile()
    {
        const uint spellId = 142;
        var spellKey = new ActionCatalogKey("test.cast");
        var world = new SimulatedCombatWorld();
        world.SetCurrentTarget(null);
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 28) with { InCombat = true }, "OnlyEngaged"),
            new(EnemyTargetRankerTests.Enemy(12, 10) with { InCombat = false }, "IdleOtherPack")
        ]);
        world.SetEnemyList([11]);
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress, IsDutyStarted = true, IsPvp = false });
        world.Declare(SimulatedActionSpec.Gcd(spellId, rangeYalms: 25));
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        provider.GetRequiredService<Configuration>().TargetSelector.Enabled = true;
        InstallCastRotation(routine, spellKey, spellId);

        // 超距提交失败：记录 LatestRangeFeedback.IsOutOfRange，不拉黑目标。
        Publish(provider, routine);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
        Assert.True(routine.LatestRangeFeedback.IsBlocked);
        Assert.Equal(11UL, routine.LatestRangeFeedback.TargetObjectId);
        Assert.True(routine.LatestRangeFeedback.IsOutOfRange);
        Assert.False(routine.LatestRangeFeedback.IsLineOfSightBlocked);
        Assert.Empty(routine.Snapshot.LastFrame.BlockedTargets.ToArray());

        // 唯一在战敌人被拐角遮挡（视野里虽有未开怪的 12，但不属于有效替代目标）：
        // 记录 LatestRangeFeedback.IsLineOfSightBlocked，但绝不写入 BlockedTargets 导致无目标饿死。
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 10) with { InCombat = true }, "OnlyEngaged"),
            new(EnemyTargetRankerTests.Enemy(12, 10) with { InCombat = false }, "IdleOtherPack")
        ]);
        world.DeclareLineOfSightBlocked(11, true);
        world.Advance(16);
        Publish(provider, routine);
        Assert.True(routine.LatestRangeFeedback.IsLineOfSightBlocked);
        Assert.Equal(11UL, routine.LatestRangeFeedback.TargetObjectId);

        world.Advance(16);
        Publish(provider, routine);
        Assert.Empty(routine.Snapshot.LastFrame.BlockedTargets.ToArray());
        Assert.Equal(11UL, world.CurrentTargetObjectId);

        // 解除遮挡并成功出手后，LatestRangeFeedback 清零。
        world.DeclareLineOfSightBlocked(11, false);
        world.Advance(16);
        Publish(provider, routine);
        Assert.False(routine.LatestRangeFeedback.IsBlocked);
        Assert.Equal(CombatRangeFeedback.None, routine.LatestRangeFeedback);
    }

    private static void InstallCastRotation(CombatRoutineService service, ActionCatalogKey spellKey, uint spellId)
    {
        var sessionKey = PackageSessionKey.Create("range-feedback");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(spellKey, ContractActionKind.Gcd, spellId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (frame, _) =>
            frame.CurrentTarget.ObjectId is > 0 ? IntentBuild.Gcd(spellKey) : ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "cast", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("range.fb"), new RotationId("range.fb.rot")),
            "range-feedback",
            "test",
            [JobId.BlackMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Gcd:cast"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("range-feedback", "range-feedback.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private static void InstallReachabilityProbeRotation(CombatRoutineService service, ActionCatalogKey spellKey, uint spellId)
    {
        var sessionKey = PackageSessionKey.Create("los-probe");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(spellKey, ContractActionKind.Gcd, spellId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (frame, _) =>
        {
            if (frame.CurrentTarget.ObjectId is { } targetId)
                frame.IsActionTargetReachable(spellKey, targetId);
            return ResolverResult.NoDecision;
        };
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "probe", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("los.probe"), new RotationId("los.probe.rot")),
            "los-probe",
            "test",
            [JobId.BlackMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Gcd:probe"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("los-probe", "los-probe.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    [Fact]
    public void SkippedSelectionClearsThePreviousForcedTargetHint()
    {
        var world = World();
        world.SetCurrentTarget(11);
        using var provider = Services(world);
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.KeepCurrentTarget = true;
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var selector = provider.GetRequiredService<ICombatFrameTargetSelector>();
        Publish(provider, routine);
        selector.SetTimelineRequestedTarget(12, long.MaxValue);
        world.Advance(50);
        Publish(provider, routine);
        Assert.Equal(12UL, selector.PendingForcedTargetId);
        world.SetEncounter(world.Encounter with { IsBetweenAreas = true });
        world.Advance(50);
        Publish(provider, routine);
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        Assert.Equal(11UL, world.CurrentTargetObjectId);
    }

    [Fact]
    public void HighEndHealingKeepsBothTheActualAllyAndTheRotationEnemy()
    {
        var world = World();
        world.SetHeader(1362, 1);
        world.SetEncounter(world.Encounter with
        {
            IsHighEndDuty = true, DutyState = DutyState.InProgress, IsDutyStarted = true
        });
        world.SetParty([new(2, 31, JobId.Warrior, 100, 10_000, 10_000, 10_000, 10_000, false)]);
        using var provider = Services(world);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var settings = provider.GetRequiredService<Configuration>().TargetSelector;
        settings.Enabled = true;
        settings.AttackEnemiesWhileTargetingAlly = true;
        world.SetCurrentTarget(12);
        Publish(provider, routine);
        Assert.Equal(12UL, world.CurrentTargetObjectId);
        world.Advance(200);
        world.SetCurrentTarget(31);
        Publish(provider, routine);
        Assert.Equal(31UL, world.CurrentTargetObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.Equal(12UL, routine.Snapshot.LastFrame.Player.CurrentTargetObjectId);
    }

    private static SimulatedCombatWorld World(bool inCombat = true)
    {
        var world = new SimulatedCombatWorld();
        world.SetCurrentTarget(null);
        world.SetEntities([
            new(EnemyTargetRankerTests.Enemy(11, 5, hp: 50) with { InCombat = inCombat }, "Near"),
            new(EnemyTargetRankerTests.Enemy(12, 12) with { InCombat = inCombat }, "Far")
        ]);
        world.SetEnemyList([11, 12]);
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = inCombat, IsPvp = false });
        return world;
    }

    private static ServiceProvider Services(SimulatedCombatWorld world, IReadOnlySet<uint>? invincibleStatusIds = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(_ => new MockDalamudHost(world));
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(new Configuration { Probe = new ProbeSettings { Enabled = false } });
        var provider = services.BuildServiceProvider();
        if (invincibleStatusIds is not null)
            provider.GetRequiredService<CombatRoutineService>().InvincibleStatusOverride = () => invincibleStatusIds;
        return provider;
    }

    private static void Publish(ServiceProvider provider, CombatRoutineService routine) =>
        routine.ProcessFrame(provider.GetRequiredService<CombatRoutineHotkeys>(),
            provider.GetRequiredService<TimelineInterpreter>(), provider.GetRequiredService<IBindingDispatcher>());
}

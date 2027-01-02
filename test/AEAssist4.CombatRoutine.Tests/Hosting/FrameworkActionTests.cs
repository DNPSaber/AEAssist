using System.Numerics;
using System.Text.Json;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 通过正式调度入口验证框架能在没有 ACR 时使用共通技能。
public sealed class FrameworkActionTests
{
    private const uint SecondWind = 7541;
    private const uint Bloodbath = 7542;
    private const uint BloodbathStatus = 84;
    private const uint LucidDreaming = 7562;
    private const uint Peloton = 7557;
    private const uint PelotonStatus = 1199;
    private const uint HeadGraze = 7551;
    private const uint Interject = 7538;
    private const uint Esuna = 7568;

    [Theory]
    [InlineData(JobId.Paladin, 28u, 79u, false)]
    [InlineData(JobId.Paladin, 28u, 79u, true)]
    [InlineData(JobId.Warrior, 48u, 91u, false)]
    [InlineData(JobId.Warrior, 48u, 91u, true)]
    [InlineData(JobId.DarkKnight, 3629u, 743u, false)]
    [InlineData(JobId.DarkKnight, 3629u, 743u, true)]
    [InlineData(JobId.Gunbreaker, 16142u, 1833u, false)]
    [InlineData(JobId.Gunbreaker, 16142u, 1833u, true)]
    [InlineData(JobId.Gladiator, 28u, 79u, false)]
    [InlineData(JobId.Marauder, 48u, 91u, false)]
    public void EnablesTankStanceInAndOutOfCombatWithoutARotation(JobId job, uint actionId, uint statusId, bool inCombat)
    {
        var world = TankStanceWorld(job, actionId, statusId, inCombat);
        var attempt = Assert.Single(Run(world, new() { IsEnabled = true, AutoTankStance = true }, frameCount: 45));

        Assert.Equal(actionId, attempt.ActualId);
        Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        Assert.True(world.TryGetStatus(statusId, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void EnablesTankStanceDuringCountdownOnlyAfterCombatSchedulingIsEnabled()
    {
        var world = TankStanceWorld(JobId.Warrior, 48, 91, inCombat: false);
        world.SetEncounter(world.Encounter with { CountdownRemainingMs = 5000 });
        var settings = new CombatRoutineSettings { IsEnabled = false, AutoTankStance = true };

        var attempts = Run(world, settings, beforeFrame: (routine, index) =>
        {
            if (index == 2)
            {
                Assert.Equal(0, world.ActionRequests);
                routine.IsEnabled = true;
            }
        });

        Assert.Equal(48u, Assert.Single(attempts).ActualId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkipsTankStanceWhenStatusIsPresentOrButtonResolvesToCancellation(bool buttonIsCancellation)
    {
        var world = TankStanceWorld(JobId.Warrior, 48, 91, inCombat: true);
        if (buttonIsCancellation)
            world.Declare(SimulatedActionSpec.Ogcd(32066, canonicalId: 48, recastMs: 1000, rangeYalms: 0));

        Assert.Empty(Run(world, new() { IsEnabled = true, AutoTankStance = true }, beforeFrame: (_, _) =>
        {
            if (!buttonIsCancellation)
                world.SetStatuses([new(world.Player.ObjectId, 91, world.Player.ObjectId, 0, 0) { IsPermanent = true }]);
        }));
        Assert.Equal(0, world.ActionRequests);
    }

    [Theory]
    [InlineData(false, true, false, false, false, 100)]
    [InlineData(true, false, false, false, false, 100)]
    [InlineData(true, true, true, false, false, 100)]
    [InlineData(true, true, false, true, false, 100)]
    [InlineData(true, true, false, false, true, 100)]
    [InlineData(true, true, false, false, false, 9)]
    public void TankStanceRespectsTheTogglesAndActionSafetyGates(bool autoTankStance, bool schedulerEnabled, bool paused,
        bool stopped, bool pvp, byte level)
    {
        var world = TankStanceWorld(JobId.Warrior, 48, 91, inCombat: true);
        world.SetEncounter(world.Encounter with { IsPvp = pvp, IsLevelSynced = true, SyncedLevel = level });
        var attempts = Run(world, new() { IsEnabled = schedulerEnabled, AutoTankStance = autoTankStance },
            paused, beforeFrame: (routine, _) => routine.IsStopped = stopped);

        Assert.Empty(attempts);
        Assert.Equal(0, world.ActionRequests);
    }

    [Theory]
    [InlineData(JobRole.MeleeDps, 300u, 30, true, false, 100, true, false, false, true)]
    [InlineData(JobRole.RangedDps, 300u, null, true, false, 100, true, false, false, true)]
    [InlineData(JobRole.RangedDps, 301u, 30, true, false, 100, true, false, false, false)]
    [InlineData(JobRole.RangedDps, 100u, 0, true, false, 100, true, false, false, false)]
    [InlineData(JobRole.Tank, 100u, 30, true, false, 100, true, false, false, false)]
    [InlineData(JobRole.MeleeDps, 100u, 30, false, false, 100, true, false, false, false)]
    [InlineData(JobRole.MeleeDps, 100u, 30, true, true, 100, true, false, false, false)]
    [InlineData(JobRole.MeleeDps, 100u, 30, true, false, 7, true, false, false, false)]
    [InlineData(JobRole.MeleeDps, 100u, 30, true, false, 100, false, false, false, false)]
    [InlineData(JobRole.MeleeDps, 100u, 30, true, false, 100, true, true, false, false)]
    [InlineData(JobRole.MeleeDps, 100u, 30, true, false, 100, true, false, true, false)]
    public void SchedulesSecondWindFromTheFrameworkWithoutARotation(
        JobRole role, uint hp, int? threshold, bool inCombat, bool pvp, byte syncedLevel,
        bool enabled, bool paused, bool cooldown, bool expected)
    {
        var world = new SimulatedCombatWorld();
        var job = role switch { JobRole.MeleeDps => JobId.Monk, JobRole.Tank => JobId.Warrior, _ => JobId.Bard };
        world.SetPlayer(world.Player with { Job = job, Role = role, Level = 100, CurrentHp = hp, MaxHp = 1_000 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(world.Encounter with { InCombat = inCombat, IsPvp = pvp, IsLevelSynced = true, SyncedLevel = syncedLevel });
        world.DeclareRange([SimulatedActionSpec.Ogcd(SecondWind, recastMs: 120_000, rangeYalms: 0) with { Level = 8 }]);
        if (cooldown)
            world.PutOnRecast(SecondWind, 0);

        var attempts = Run(world, new() { IsEnabled = enabled, SecondWindHpThresholdPercent = threshold }, paused);
        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(SecondWind, attempt.ActualId);
            Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
            Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        }
    }

    [Theory]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 8000u, null, true, false, 100, true, false, false, false, true)]
    [InlineData(JobId.RedMage, JobRole.MagicDps, 4000u, 40, true, false, 100, true, false, false, false, true)]
    [InlineData(JobId.BlackMage, JobRole.MagicDps, 1000u, 80, true, false, 100, true, false, false, false, false)]
    [InlineData(JobId.Sage, JobRole.Healer, 0u, 80, true, false, 100, true, false, false, false, true)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 8001u, 80, true, false, 100, true, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 10_000u, 100, true, false, 100, true, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 0, true, false, 100, true, false, false, false, false)]
    [InlineData(JobId.Paladin, JobRole.Tank, 1000u, 80, true, false, 100, true, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, false, false, 100, true, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, true, true, 100, true, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, true, false, 13, true, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, true, false, 100, false, false, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, true, false, 100, true, true, false, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, true, false, 100, true, false, true, false, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1000u, 80, true, false, 100, true, false, false, true, false)]
    public void SchedulesLucidDreamingFromTheFrameworkWithoutARotation(JobId job, JobRole role, uint mp, int? threshold,
        bool inCombat, bool pvp, byte syncedLevel, bool enabled, bool paused, bool cooldown, bool statusActive, bool expected)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = job, Role = role, Level = 100, CurrentMp = mp, MaxMp = 10_000 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(world.Encounter with { InCombat = inCombat, IsPvp = pvp, IsLevelSynced = true, SyncedLevel = syncedLevel });
        world.Declare(SimulatedActionSpec.Ogcd(LucidDreaming, recastMs: 60_000, rangeYalms: 0) with { Level = 14 });
        if (cooldown)
            world.PutOnRecast(LucidDreaming, 0);
        if (statusActive)
            world.SetStatuses([new(world.Player.ObjectId, 1204, world.Player.ObjectId, 8000, 1)]);

        var attempts = Run(world, new() { IsEnabled = enabled, LucidDreamingMpThresholdPercent = threshold }, paused);
        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(LucidDreaming, attempt.ActualId);
            Assert.Equal("host.action.lucid-dreaming", attempt.ActionKey.Value);
            Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
            Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        }
    }

    [Theory]
    [InlineData(JobRole.MeleeDps, 500u, null, true, false, 100, true, false, false, false, true, true)]
    [InlineData(JobRole.MeleeDps, 500u, 50, true, false, 100, true, false, false, false, true, true)]
    [InlineData(JobRole.MeleeDps, 501u, 50, true, false, 100, true, false, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 0, true, false, 100, true, false, false, false, true, false)]
    [InlineData(JobRole.RangedDps, 100u, 50, true, false, 100, true, false, false, false, true, false)]
    [InlineData(JobRole.Tank, 100u, 50, true, false, 100, true, false, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, false, false, 100, true, false, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, true, 100, true, false, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, false, 11, true, false, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, false, 100, false, false, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, false, 100, true, true, false, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, false, 100, true, false, true, false, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, false, 100, true, false, false, true, true, false)]
    [InlineData(JobRole.MeleeDps, 100u, 50, true, false, 100, true, false, false, false, false, false)]
    public void SchedulesBloodbathFromTheFrameworkWithoutARotation(
        JobRole role, uint hp, int? threshold, bool inCombat, bool pvp, byte syncedLevel,
        bool enabled, bool paused, bool cooldown, bool statusActive, bool hasHostile, bool expected)
    {
        var world = new SimulatedCombatWorld();
        var job = role switch { JobRole.MeleeDps => JobId.Monk, JobRole.Tank => JobId.Warrior, _ => JobId.Bard };
        world.SetPlayer(world.Player with { Job = job, Role = role, Level = 100, CurrentHp = hp, MaxHp = 1_000 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        List<SimEntity> entities = [new(player, "Player")];
        if (hasHostile)
        {
            entities.Add(new(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 1f, 0f,
                null, false, null, null, true, true, false, true, 100_000, 100_000, null, null, null), "Boss"));
        }
        world.SetEntities([.. entities]);
        world.SetCurrentTarget(hasHostile ? 50UL : null);
        world.SetEncounter(world.Encounter with { InCombat = inCombat, IsPvp = pvp, IsLevelSynced = true, SyncedLevel = syncedLevel });
        world.DeclareRange([SimulatedActionSpec.Ogcd(Bloodbath, recastMs: 90_000, rangeYalms: 0) with { Level = 12 }]);
        if (cooldown)
            world.PutOnRecast(Bloodbath, 0);
        if (statusActive)
            world.SetStatuses([new(world.Player.ObjectId, BloodbathStatus, world.Player.ObjectId, 20_000, 1)]);

        var attempts = Run(world, new() { IsEnabled = enabled, BloodbathHpThresholdPercent = threshold, SecondWindHpThresholdPercent = 0 }, paused);
        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(Bloodbath, attempt.ActualId);
            Assert.Equal("host.action.bloodbath", attempt.ActionKey.Value);
            Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
            Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BloodbathRequiresAnotherDamageableEnemyWhenSelectedBossIsInvincible(bool hasAdd)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100, CurrentHp = 250, MaxHp = 1_000 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var boss = new EntitySnapshot(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 1f, 0f,
            null, false, null, null, true, true, false, true, 100_000, 100_000, null, null, null) { IsInvincible = true };
        List<SimEntity> entities = [new(player, "Player"), new(boss, "Boss")];
        if (hasAdd)
            entities.Add(new(boss with { ObjectId = 51UL, IsInvincible = false }, "Add"));
        world.SetEntities([.. entities]);
        world.SetCurrentTarget(boss.ObjectId);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false });
        world.DeclareRange([SimulatedActionSpec.Ogcd(Bloodbath, recastMs: 90_000, rangeYalms: 0) with { Level = 12 }]);

        var attempts = Run(world, new() { IsEnabled = true, BloodbathHpThresholdPercent = 50, SecondWindHpThresholdPercent = 0 });
        if (hasAdd)
            Assert.Equal(Bloodbath, Assert.Single(attempts).ActualId);
        else
            Assert.Empty(attempts);
    }

    [Fact]
    public void FrameworkPrefersSecondWindOverBloodbathWhenBothQualify()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100, CurrentHp = 250, MaxHp = 1_000 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = new SimEntity(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 1f, 0f,
            null, false, null, null, true, true, false, true, 100_000, 100_000, null, null, null), "Boss");
        world.SetEntities([new(player, "Player"), enemy]);
        world.SetCurrentTarget(50UL);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, IsLevelSynced = true, SyncedLevel = 100 });
        world.DeclareRange([
            SimulatedActionSpec.Ogcd(SecondWind, recastMs: 120_000, rangeYalms: 0) with { Level = 8 },
            SimulatedActionSpec.Ogcd(Bloodbath, recastMs: 90_000, rangeYalms: 0) with { Level = 12 }
        ]);

        var attempts = Run(world, new() { IsEnabled = true }, frameCount: 1);
        var attempt = Assert.Single(attempts);
        Assert.Equal(SecondWind, attempt.ActualId);
    }

    [Theory]
    [InlineData(true, true, false, false, 20, JobRole.RangedDps, false, null, false, true)]
    [InlineData(false, true, false, false, 20, JobRole.RangedDps, false, null, false, false)]
    [InlineData(true, false, false, false, 20, JobRole.RangedDps, false, null, false, false)]
    [InlineData(true, true, true, false, 20, JobRole.RangedDps, false, null, false, false)]
    [InlineData(true, true, null, false, 20, JobRole.RangedDps, false, null, false, false)]
    [InlineData(true, true, false, true, 20, JobRole.RangedDps, false, null, false, false)]
    [InlineData(true, true, false, false, 19, JobRole.RangedDps, false, null, false, false)]
    [InlineData(true, true, false, false, 20, JobRole.Tank, false, null, false, false)]
    [InlineData(true, true, false, false, 20, JobRole.RangedDps, true, null, false, false)]
    [InlineData(true, true, false, false, 20, JobRole.RangedDps, false, 0L, false, false)]
    [InlineData(true, true, false, false, 20, JobRole.RangedDps, false, null, true, false)]
    public void UsesPelotonWhileMovingOutsideCombatWithoutARotation(bool autoPeloton, bool moving, bool? inCombat,
        bool pvp, byte syncedLevel, JobRole role, bool statusActive, long? countdown, bool paused, bool expected)
    {
        var world = new SimulatedCombatWorld();
        var job = role == JobRole.RangedDps ? JobId.Bard : JobId.Warrior;
        world.SetPlayer(world.Player with { Job = job, Role = role, IsMoving = moving, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(world.Encounter with
        {
            InCombat = inCombat, IsPvp = pvp, IsLevelSynced = true,
            SyncedLevel = syncedLevel, CountdownRemainingMs = countdown
        });
        world.Declare(SimulatedActionSpec.Ogcd(Peloton, recastMs: 5_000, rangeYalms: 0) with
        {
            Level = 20,
            AppliedStatuses = [new(PelotonStatus, 30_000, Side: SimulatedStatusSide.Self)]
        });
        if (statusActive)
            world.SetStatuses([new(world.Player.ObjectId, PelotonStatus, 21, 30_000, 1)]);

        var attempts = Run(world, new() { IsEnabled = true, AutoPeloton = autoPeloton }, paused, frameCount: 70);

        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(Peloton, attempt.ActualId);
            Assert.Equal("host.action.peloton", attempt.ActionKey.Value);
            Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
            Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        }
        else
            Assert.Empty(attempts);
    }

    [Theory]
    [InlineData(PelotonSceneScope.AllPve, DutyState.None, null, null, false, null, true)]
    [InlineData(PelotonSceneScope.AllPve, DutyState.InProgress, true, false, false, null, true)]
    [InlineData(PelotonSceneScope.DutyOnly, DutyState.None, null, null, false, null, false)]
    [InlineData(PelotonSceneScope.DutyOnly, DutyState.None, null, null, false, (ushort)42, false)]
    [InlineData(PelotonSceneScope.DutyOnly, DutyState.InProgress, true, false, false, null, true)]
    [InlineData(PelotonSceneScope.DutyOnly, DutyState.Complete, true, true, false, null, true)]
    [InlineData(PelotonSceneScope.DutyOnly, DutyState.None, true, null, false, null, true)]
    [InlineData(PelotonSceneScope.DutyOnly, DutyState.None, null, null, true, null, true)]
    [InlineData(PelotonSceneScope.DungeonOnly, DutyState.None, null, null, false, null, false)]
    [InlineData(PelotonSceneScope.DungeonOnly, DutyState.InProgress, true, false, false, null, false)]
    [InlineData(PelotonSceneScope.DungeonOnly, DutyState.InProgress, true, true, false, null, true)]
    [InlineData(PelotonSceneScope.DungeonOnly, DutyState.Complete, true, true, false, null, true)]
    [InlineData(PelotonSceneScope.DungeonOnly, DutyState.InProgress, true, false, true, null, true)]
    [InlineData(PelotonSceneScope.DutyAndFate, DutyState.None, null, null, false, null, false)]
    [InlineData(PelotonSceneScope.DutyAndFate, DutyState.None, null, null, false, (ushort)42, true)]
    [InlineData(PelotonSceneScope.DutyAndFate, DutyState.InProgress, true, false, false, null, true)]
    public void AutoPelotonRespectsConfiguredSceneScope(
        PelotonSceneScope scope,
        DutyState dutyState,
        bool? isDutyStarted,
        bool? isDungeon,
        bool inDeepDungeon,
        ushort? activeFateId,
        bool expected)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Bard, Role = JobRole.RangedDps, IsMoving = true, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(world.Encounter with
        {
            InCombat = false,
            IsPvp = false,
            IsLevelSynced = true,
            SyncedLevel = 100,
            CountdownRemainingMs = null,
            DutyState = dutyState,
            IsDutyStarted = isDutyStarted,
            IsDungeon = isDungeon,
            InDeepDungeon = inDeepDungeon,
            ActiveFateId = activeFateId
        });
        world.Declare(SimulatedActionSpec.Ogcd(Peloton, recastMs: 5_000, rangeYalms: 0) with
        {
            Level = 20,
            AppliedStatuses = [new(PelotonStatus, 30_000, Side: SimulatedStatusSide.Self)]
        });

        var attempts = Run(world, new() { IsEnabled = true, AutoPeloton = true, PelotonScope = scope }, frameCount: 70);

        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(Peloton, attempt.ActualId);
        }
        else
            Assert.Empty(attempts);
    }

    [Fact]
    public void PelotonScopeDefaultsAndFallsBackToAllPveForInvalidEnumValues()
    {
        var settings = new CombatRoutineSettings();
        Assert.Equal(PelotonSceneScope.AllPve, settings.PelotonScope);
        Assert.Equal(PelotonSceneScope.AllPve, settings.EffectivePelotonScope);

        settings.PelotonScope = (PelotonSceneScope)99;
        Assert.Equal(PelotonSceneScope.AllPve, settings.EffectivePelotonScope);
    }

    [Theory]
    [InlineData(JobId.BlackMage, 100, false, false)]
    [InlineData(JobId.Warrior, 17, false, false)]
    [InlineData(JobId.Warrior, 18, false, true)]
    [InlineData(JobId.Machinist, 23, false, false)]
    [InlineData(JobId.Machinist, 24, false, true)]
    [InlineData(JobId.Machinist, 100, true, false)]
    public void SoloInterruptReadinessUsesRoleSyncedLevelAndLiveRecast(JobId job, byte syncedLevel, bool coolingDown, bool expected)
    {
        var world = InterruptWorld();
        world.SetPlayer(world.Player with { Job = job, Role = JobRoleFacts.RoleOf(job) });
        world.SetEncounter(world.Encounter with { SyncedLevel = syncedLevel });
        if (coolingDown)
            world.PutOnRecast(HeadGraze, 0);

        Run(world, new() { IsEnabled = true }, frameCount: 2, beforeFrame: (routine, index) =>
        {
            if (index == 1)
                Assert.Equal(expected, routine.Snapshot.LastFrame.AnyPartyInterruptReady);
        });
    }

    [Fact]
    public void PartyInterruptReadinessTracksLivingMembersByIdentityAndExpiresAtThirtySeconds()
    {
        var world = InterruptWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps });
        var tank = new PartyMemberSnapshot(2, 20, JobId.Warrior, 18, 100, 100, 0, 0, false);
        var bard = new PartyMemberSnapshot(3, 21, JobId.Bard, 24, 100, 100, 0, 0, false);
        world.SetParty([tank, bard]);

        Run(world, new() { IsEnabled = true }, frameCount: 8, beforeFrame: (routine, index) =>
        {
            var ready = routine.Snapshot.LastFrame.AnyPartyInterruptReady;
            switch (index)
            {
                case 0:
                    world.EmitNpcActionEffect(tank.ObjectId, Interject);
                    break;
                case 1:
                    Assert.True(ready);
                    world.SetParty([bard with { IsDead = true, CurrentHp = 0 }, tank]);
                    break;
                case 2:
                    Assert.False(ready);
                    world.SetParty([tank, bard with { Level = 23 }]);
                    break;
                case 3:
                    Assert.False(ready);
                    world.SetParty([tank, bard]);
                    world.EmitNpcActionEffect(bard.ObjectId, HeadGraze);
                    break;
                case 4:
                    Assert.False(ready);
                    world.SetParty([tank, bard with { ObjectId = 22 }]);
                    break;
                case 5:
                    Assert.True(ready);
                    world.SetParty([tank]);
                    world.Advance(29_400);
                    break;
                case 6:
                    Assert.False(ready);
                    break;
                case 7:
                    Assert.True(ready);
                    break;
            }
        });
    }

    [Fact]
    public void PartyRaidBuffCountdownUsesEventTimeAndExcludesDeadOrDepartedCasters()
    {
        var world = InterruptWorld();
        var bard = new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 0, 0, false);
        var dancer = new PartyMemberSnapshot(3, 21, JobId.Dancer, 100, 100, 100, 0, 0, false);
        world.SetParty([bard, dancer]);

        Run(world, new() { IsEnabled = true }, frameCount: 6, beforeFrame: (routine, index) =>
        {
            var remaining = routine.Snapshot.LastFrame.NextPartyRaidBuffInMs;
            switch (index)
            {
                case 0:
                    world.EmitNpcActionEffect(bard.ObjectId, 118);
                    world.Advance(250);
                    world.EmitNpcActionEffect(dancer.ObjectId, 16196);
                    break;
                case 1:
                    Assert.Equal(119_750L, remaining);
                    world.SetParty([dancer, bard with { IsDead = true, CurrentHp = 0 }]);
                    break;
                case 2:
                    Assert.Equal(119_900L, remaining);
                    world.SetParty([bard, dancer]);
                    break;
                case 3:
                    Assert.Equal(119_550L, remaining);
                    world.SetParty([dancer]);
                    break;
                case 4:
                    Assert.Equal(119_700L, remaining);
                    world.SetParty([]);
                    break;
                case 5:
                    Assert.Null(remaining);
                    break;
            }
        });
    }

    [Theory]
    [InlineData(JobId.Machinist, JobRole.RangedDps, 24, HeadGraze, "host.action.head-graze")]
    [InlineData(JobId.Warrior, JobRole.Tank, 18, Interject, "host.action.interject")]
    public void UsesTheRoleInterruptOnTheCurrentTargetWithoutARotation(JobId job, JobRole role, byte syncedLevel,
        uint expectedAction, string expectedKey)
    {
        var world = InterruptWorld(CastingEnemy(20, 1_800));
        world.SetPlayer(world.Player with { Job = job, Role = role });
        world.SetEncounter(world.Encounter with { SyncedLevel = syncedLevel });
        world.SetCurrentTarget(20);

        var attempt = Assert.Single(Run(world, new()
        {
            IsEnabled = true, AutoInterrupt = true
        }));

        Assert.Equal(expectedAction, attempt.ActualId);
        Assert.Equal(expectedKey, attempt.ActionKey.Value);
        Assert.Equal(20UL, attempt.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        Assert.Equal(1, world.ActionRequests);
    }

    [Theory]
    [InlineData(false, true, false, 24, true, false, true, true, 1_800L)]
    [InlineData(true, false, false, 24, true, false, true, true, 1_800L)]
    [InlineData(true, true, true, 24, true, false, true, true, 1_800L)]
    [InlineData(true, true, false, 23, true, false, true, true, 1_800L)]
    [InlineData(true, true, false, 24, false, false, true, true, 1_800L)]
    [InlineData(true, true, false, 24, true, true, true, true, 1_800L)]
    [InlineData(true, true, false, 24, true, false, false, true, 1_800L)]
    [InlineData(true, true, false, 24, true, false, true, false, 1_800L)]
    [InlineData(true, true, false, 24, true, false, true, null, 1_800L)]
    [InlineData(true, true, false, 24, true, false, true, true, 699L)]
    [InlineData(true, true, false, 24, true, false, true, true, 0L)]
    public void SkipsInterruptWhenTheActionOrCastIsIneligible(bool autoInterrupt, bool enabled, bool paused,
        byte syncedLevel, bool inCombat, bool pvp, bool ready, bool? interruptible, long remainingMs)
    {
        var enemy = CastingEnemy(20, remainingMs);
        var world = InterruptWorld(enemy with { Snapshot = enemy.Snapshot with { IsCastInterruptible = interruptible } });
        world.SetCurrentTarget(20);
        world.SetEncounter(world.Encounter with { InCombat = inCombat, IsPvp = pvp, SyncedLevel = syncedLevel });
        if (!ready)
            world.PutOnRecast(HeadGraze, 0);

        Assert.Empty(Run(world, new() { IsEnabled = enabled, AutoInterrupt = autoInterrupt }, paused));
        Assert.Equal(0, world.ActionRequests);
    }

    [Fact]
    public void InterruptsAtTheMinimumRemainingCastWindow()
    {
        var world = InterruptWorld(CastingEnemy(20, 700));
        world.SetCurrentTarget(20);

        var attempt = Assert.Single(Run(world, new()
        {
            IsEnabled = true,
            AutoInterrupt = true,
        }));

        Assert.Equal(HeadGraze, attempt.ActualId);
        Assert.Equal(20UL, attempt.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
    }

    [Fact]
    public void InterruptsCurrentTargetFirstThenFallsBackToEarliestReachableEngagedEnemy()
    {
        // 当前目标（20）在射程内且可打断时，即使其余敌人（21）剩余读条更短，也优先打断当前目标。
        var worldPreferCurrent = InterruptWorld(CastingEnemy(20, 2_000, distance: 10), CastingEnemy(21, 1_800, distance: 5));
        worldPreferCurrent.SetCurrentTarget(20);
        worldPreferCurrent.SetEnemyList([20, 21]);

        var currentAttempt = Assert.Single(Run(worldPreferCurrent, new() { IsEnabled = true, AutoInterrupt = true }));
        Assert.Equal(HeadGraze, currentAttempt.ActualId);
        Assert.Equal(20UL, currentAttempt.TargetObjectId);
        Assert.Equal(20UL, worldPreferCurrent.CurrentTargetObjectId);

        // 当前目标超距时回退到射程内、视线可达且剩余读条最短的敌对目标。
        var worldFallback = InterruptWorld(CastingEnemy(20, 1_600, distance: 30), CastingEnemy(21, 1_700),
            CastingEnemy(22, 1_800), CastingEnemy(23, 1_900), CastingEnemy(24, 2_500));
        worldFallback.SetCurrentTarget(20);
        worldFallback.SetEnemyList([21, 23, 24]);
        worldFallback.DeclareLineOfSightBlocked(21, true);

        var attempt = Assert.Single(Run(worldFallback, new() { IsEnabled = true, AutoInterrupt = true }));

        Assert.Equal(HeadGraze, attempt.ActualId);
        Assert.Equal(23UL, attempt.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        Assert.Equal(20UL, worldFallback.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(JobId.Paladin, JobRole.Tank, 1175u, false, Interject)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, 1205u, false, HeadGraze)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, 1818u, false, HeadGraze)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, 1819u, false, HeadGraze)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, 1827u, false, HeadGraze)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, 0u, true, HeadGraze)]
    public void SkipsInterruptDuringJobChannelOrDanceProtectionAndResumesAfterCleared(
        JobId job, JobRole role, uint statusId, bool isDancing, uint expectedActionId)
    {
        var world = InterruptWorld(CastingEnemy(20, 2_000, distance: 2));
        world.SetPlayer(world.Player with { Job = job, Role = role });
        world.SetCurrentTarget(20);
        if (statusId != 0)
            world.SetStatuses([new(world.Player.ObjectId, statusId, world.Player.ObjectId, 5_000, 1)]);
        if (isDancing)
            world.TryWriteCustomGaugeField(3, 1); // DancerGaugeModel.IsDancingSlot

        Assert.Empty(Run(world, new() { IsEnabled = true, AutoInterrupt = true }, frameCount: 3));

        world.SetStatuses([]);
        if (isDancing)
            world.TryWriteCustomGaugeField(3, 0);

        var attempt = Assert.Single(Run(world, new() { IsEnabled = true, AutoInterrupt = true }, frameCount: 3));
        Assert.Equal(expectedActionId, attempt.ActualId);
    }

    [Fact]
    public async Task FrameworkInterruptSupportsTimelineAndBindingDispatcherControl()
    {
        var world = InterruptWorld(CastingEnemy(20, 2_000, distance: 5));
        world.SetCurrentTarget(20);
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4-int-tl-" + Guid.NewGuid().ToString("N"));

        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(DispatchProxyStub.Create<ICombatHotkeyInput>((method, args) =>
            method.Name == nameof(ICombatHotkeyInput.Capture)
                ? new HostInputState(true, false, (bool)args![0]!, (bool)args[1]!, new HashSet<int>(), false, false, false)
                : DispatchProxyStub.Default(method.ReturnType)));
        services.AddSingleton(new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            DataRootOverride = tempRoot,
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoInterrupt = true },
        });
        // 显式覆盖 DI 的 RuntimePathLayout（TryAdd 注册先到先得），让宿主只读取临时官方包。
        services.AddSingleton(TimelinePackTestFixture.CreateLayout(tempRoot));

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<AEAssist4.Framework.Services.FrameworkDispatcher>().MarkFrameworkThread();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var timeline = provider.GetRequiredService<TimelineInterpreter>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
        var ui = provider.GetRequiredService<IRotationUiService>();

        var sessionKey = PackageSessionKey.Create("pkg.int");
        var identity = new RotationIdentity(new PackageId("pkg.int"), new RotationId("rot.int"));
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, static () => { });
        var metadata = new RotationMetadata(identity, "int-test", "test", [JobId.Machinist], 1, 100, "Combat");
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], timeline));
        var tempUiDir = Path.Combine(Path.GetTempPath(), "ae4-int-" + Guid.NewGuid().ToString("N"));
        var uiSession = ui.CreateSession(identity, sessionKey, tempUiDir, RotationUi.Empty, new HashSet<string>());
        var loaded = new LoadedRotation("pkg.int", "pkg.int.dll", proxy, uiSession, identity, sessionKey);
        try
        {
            ui.SetCurrent(uiSession);
            ((ICombatRoutineHost)routine).SetCurrentRotation(loaded);

            Assert.True(dispatcher.Dispatch(new Binding(BindingKind.Mutation, FrameworkInterrupt.Disable), sessionKey).Accepted);
            Assert.False(routine.IsAutoInterruptEnabled);
            world.Advance(100);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Empty(routine.Snapshot.Attempts);

            Assert.True(dispatcher.Dispatch(new Binding(BindingKind.Mutation, FrameworkInterrupt.Enable), sessionKey).Accepted);
            Assert.True(routine.IsAutoInterruptEnabled);

            var encDir = TimelinePackTestFixture.DutyTimelineDir(tempRoot, "interrupt-enc");
            var defaultDir = TimelinePackTestFixture.JobDir(tempRoot, "interrupt-enc", "rot.int");
            var scriptsDir = Path.Combine(defaultDir, "scripts");
            Directory.CreateDirectory(encDir);
            Directory.CreateDirectory(scriptsDir);
            try
            {
                const string encJson = """
                    {
                      "schemaVersion": 4,
                      "kind": "encounter",
                      "id": "interrupt-enc",
                      "schedule": { "lengthMs": 60000 }
                    }
                    """;
                File.WriteAllText(Path.Combine(encDir, "encounter.json"), encJson);
                using var encDoc = JsonDocument.Parse(encJson);
                var encHash = TimelineScheduleHash.Of(
                    TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), "interrupt-enc"));

                // 通过时间轴下发 interrupt.off，本轮内抑制宿主自动打断，且不覆盖用户持久化开关；随后由 interrupt.on 恢复。
                File.WriteAllText(Path.Combine(scriptsDir, "InterruptControl.cs"), """
                    using AEAssist4.CombatRoutine.Contracts;

                    namespace TimelineScripts;

                    public sealed class InterruptControlScript : ITimelineJobScript
                    {
                        public void Configure(ITimelineJobPlan plan)
                        {
                            plan.Phases("*");
                            plan.OnPhaseEnter("*").ApplyMutation("interrupt.off");
                            plan.AtPhaseTime("*", 200, windowMs: 200).ApplyMutation("interrupt.on");
                        }
                    }
                    """);
                var tlPath = Path.Combine(defaultDir, "interrupt.job.json");
                File.WriteAllText(tlPath, $$"""
                    {
                      "schemaVersion": 4,
                      "kind": "job",
                      "acrId": "rot.int",
                      "id": "interrupt-test",
                      "encounterId": "interrupt-enc",
                      "encounterHash": "{{encHash}}",
                      "scripts": [ "scripts/InterruptControl.cs" ]
                    }
                    """);
                TimelinePackTestFixture.EnsureIndex(tempRoot);
                var probeCandidates = new EncounterTimelineLoader(
                    pluginInterface: null,
                    TimelinePackTestFixture.CreateLayout(tempRoot)).FindCandidates(TimelinePackTestFixture.PackRoot(tempRoot), 1, "rot.int");
                Assert.True(probeCandidates.Count > 0, $"probe found no candidates under {TimelinePackTestFixture.PackRoot(tempRoot)}");
                // 新包已落盘：显式请求重载，让协调器重新读取官方包索引（不再通过旧 SetTimelinesDirectory 触发）。
                routine.ReloadTimeline();

                world.Advance(100);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                Assert.True(
                    routine.TimelineStatus.LoadOutcome == EncounterTimelineLoadOutcome.Loaded,
                    $"outcome={routine.TimelineStatus.LoadOutcome} root={routine.TimelineStatus.TimelinesRootDirectory} name={routine.TimelineStatus.ActiveName} diag={routine.TimelineStatus.LastDiagnostic} tempRoot={tempRoot}");
                Assert.True(routine.IsAutoInterruptEnabled);
                Assert.Empty(routine.Snapshot.Attempts);

                world.Advance(250);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                var attempt = Assert.Single(routine.Snapshot.Attempts);
                Assert.Equal(HeadGraze, attempt.ActualId);
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
        }
        finally
        {
            ((ICombatRoutineHost)routine).SetCurrentRotation(null);
            ui.SetCurrent(null);
            await uiSession.DisposeAsync();
            if (Directory.Exists(tempUiDir))
                Directory.Delete(tempUiDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(JobId.Conjurer, 125u, 167u)]
    [InlineData(JobId.WhiteMage, 125u, 167u)]
    [InlineData(JobId.Arcanist, 173u, 167u)]
    [InlineData(JobId.Scholar, 173u, 167u)]
    [InlineData(JobId.Summoner, 173u, 167u)]
    [InlineData(JobId.Astrologian, 3603u, 167u)]
    [InlineData(JobId.Sage, 24287u, 167u)]
    [InlineData(JobId.RedMage, 7523u, 1249u)]
    public void RaisesOutOfCombatWithoutARotationOrEnemyTarget(JobId job, uint raise, uint instantStatus)
    {
        var world = RaiseWorld(job, raise, instantStatus);
        world.SetEncounter(world.Encounter with { InCombat = false });
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, instantStatus, player, 10_000, 1)]);

        var attempt = Assert.Single(Run(world, new() { IsEnabled = true }));
        Assert.Equal(raise, attempt.ActualId);
        Assert.Equal(21UL, attempt.TargetObjectId);
        Assert.Equal(ActionLane.Gcd, attempt.Lane);
        Assert.Equal("host.action.raise", attempt.ActionKey.Value);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(false, true, false, false, true, 100u, false)]
    [InlineData(true, false, false, false, true, 100u, true)]
    [InlineData(true, true, true, false, true, 100u, false)]
    [InlineData(true, true, false, true, true, 100u, false)]
    [InlineData(true, true, false, false, false, 100u, false)]
    [InlineData(true, true, false, false, true, 50u, false)]
    [InlineData(true, true, false, false, true, 100u, true)]
    public void HardcastRequiresPermissionAndStableHp(
        bool enabled, bool inCombat, bool pvp, bool paused, bool hardcast, uint hp, bool expected)
    {
        var world = RaiseWorld(JobId.Scholar, 173, 167);
        world.SetPlayer(world.Player with { CurrentHp = hp });
        world.SetEncounter(world.Encounter with { InCombat = inCombat, IsPvp = pvp });
        var attempts = Run(world, new() { IsEnabled = true, AutoRaise = enabled, AllowHardcastRaise = hardcast }, paused);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(173u, attempt.ActualId);
            Assert.True(attempt.DeadlineMs - attempt.SubmittedAtMs > 8000);
        }
        else
        {
            Assert.Empty(attempts);
            Assert.Equal(0, world.ActionRequests);
        }
    }

    [Fact]
    public void SkipsUnreachableAndAlreadyRaisedPartyMembers()
    {
        var world = RaiseWorld(JobId.Sage, 24287, 167);
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, 167, player, 10_000, 1), new(21, 148, 22, 10_000, 1)]);
        world.DeclareLineOfSightBlocked(20, true);

        Assert.Equal(22UL, Assert.Single(Run(world, new() { IsEnabled = true })).TargetObjectId);
    }

    [Theory]
    [InlineData(RaiseTargetScope.PartyOnly, JobRole.Healer, 20UL)]
    [InlineData(RaiseTargetScope.PartyAndAlliance, JobRole.Healer, 31UL)]
    [InlineData(RaiseTargetScope.AllPlayers, JobRole.Healer, 31UL)]
    [InlineData(RaiseTargetScope.PartyAndAlliance, JobRole.Tank, 20UL)]
    [InlineData(RaiseTargetScope.AllPlayers, JobRole.Tank, 30UL)]
    [InlineData((RaiseTargetScope)100, JobRole.Healer, 20UL)]
    public void SelectsTheConfiguredScopeAndPreservesRolePriority(
        RaiseTargetScope scope, JobRole allianceRole, ulong expectedTarget)
    {
        var world = RaiseWorld(JobId.Sage, 24287, 167,
            OtherPlayer(30, JobRole.Healer),
            OtherPlayer(31, allianceRole, alliance: true));
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, 167, player, 10_000, 1), new(21, 148, 22, 10_000, 1)]);

        var attempt = Assert.Single(Run(world, new() { IsEnabled = true, RaiseScope = scope }));
        Assert.Equal(expectedTarget, attempt.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
    }

    [Theory]
    [InlineData(RaiseTargetScope.PartyOnly, false)]
    [InlineData(RaiseTargetScope.PartyAndAlliance, false)]
    [InlineData(RaiseTargetScope.AllPlayers, true)]
    public void AllPlayersCanRaiseAnUngroupedPlayerButSkipsNpcAndHostileTargets(RaiseTargetScope scope, bool expected)
    {
        var world = RaiseWorld(JobId.Sage, 24287, 167);
        var player = world.Player.ObjectId;
        Assert.True(world.TryReadLiveEntity(player, out var self));
        var outsider = OtherPlayer(30, JobRole.MagicDps);
        var npc = OtherPlayer(29, JobRole.Healer);
        var hostile = OtherPlayer(28, JobRole.Healer);
        world.SetParty([]);
        world.SetEntities([new(self, "Player"), npc with { Snapshot = npc.Snapshot with { IsPlayerCharacter = false } },
            hostile with { Snapshot = hostile.Snapshot with { IsHostile = true } }, outsider]);
        world.SetStatuses([new(player, 167, player, 10_000, 1)]);

        var attempts = Run(world, new() { IsEnabled = true, RaiseScope = scope });
        if (expected)
            Assert.Equal(30UL, Assert.Single(attempts).TargetObjectId);
        else
            Assert.Empty(attempts);
    }

    [Theory]
    [InlineData(JobId.WhiteMage, JobRole.Healer, true, true, false, false, 20UL, true)]
    [InlineData(JobId.Scholar, JobRole.Healer, true, true, false, false, 20UL, true)]
    [InlineData(JobId.Astrologian, JobRole.Healer, true, true, false, false, 20UL, true)]
    [InlineData(JobId.Sage, JobRole.Healer, true, true, false, false, 20UL, true)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, false, true, false, false, 20UL, false)]
    [InlineData(JobId.BlackMage, JobRole.MagicDps, true, true, false, false, 20UL, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, true, true, false, false, 20UL, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, true, false, false, false, 20UL, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, true, true, true, false, 20UL, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, true, true, false, true, 20UL, false)]
    public void AutoCleanseSchedulesEsunaForHealersWhenDispellableDebuffExists(
        JobId job, JobRole role, bool autoCleanse, bool canDispel, bool pvp, bool targetDead, ulong expectedTargetId, bool expected)
    {
        var world = CleanseWorld(job, role, targetDead, canDispel);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = pvp });

        var attempts = Run(world, new() { IsEnabled = true, AutoCleanse = autoCleanse, AutoRaise = false });
        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(attempts);
            Assert.Equal(Esuna, attempt.ActualId);
            Assert.Equal("host.action.esuna", attempt.ActionKey.Value);
            Assert.Equal(expectedTargetId, attempt.TargetObjectId);
            Assert.Equal(ActionLane.Gcd, attempt.Lane);
            Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
        }
        else
        {
            Assert.Empty(attempts);
        }
    }

    [Fact]
    public void AutoCleanseCleansesSelfAndSkipsOutOfRangeOrLineOfSightBlockedTargets()
    {
        var world = CleanseWorld(JobId.WhiteMage, JobRole.Healer, targetDead: false, canDispel: true);
        world.DeclareLineOfSightBlocked(20, true);
        // 队友 20 被视线阻挡但玩家自身也带有可驱散减益，应转而驱散自身。
        world.SetStatuses([
            new(20, 9991, 99, 10_000, 1) { CanDispel = true },
            new(world.Player.ObjectId, 9992, 99, 10_000, 1) { CanDispel = true }
        ]);

        var attempt = Assert.Single(Run(world, new() { IsEnabled = true, AutoCleanse = true }));
        Assert.Equal(Esuna, attempt.ActualId);
        Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
    }

    [Fact]
    public void AutoCleansePrioritizesShouldCleanseMaskMemberOverSelfAndOtherPartyMembers()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100, CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.SetCurrentTarget(null);
        var allySlot2 = new PartyMemberSnapshot(2, 20, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(5, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var allySlot3 = new PartyMemberSnapshot(3, 21, JobId.Samurai, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.MeleeDps, PositionYalms = new Vector3(6, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty([allySlot2, allySlot3]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        Assert.True(world.TryReadLiveEntity(allySlot2.ObjectId, out var ally2Entity));
        Assert.True(world.TryReadLiveEntity(allySlot3.ObjectId, out var ally3Entity));
        world.SetEntities([new(player, "Player"), new(ally2Entity, "Ally2"), new(ally3Entity, "Ally3")]);
        world.SetStatuses([
            new(world.Player.ObjectId, 9990, 99, 10_000, 1) { CanDispel = true },
            new(allySlot2.ObjectId, 9991, 99, 10_000, 1) { CanDispel = true },
            new(allySlot3.ObjectId, 9992, 99, 10_000, 1) { CanDispel = true }
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(Esuna, rangeYalms: 30, castMs: 0) with { Level = 10, ResourceCost = 400 }]);

        // 标记 3 号位（bit 2 = 0b100）：应优先驱散 3 号位而非自己或 2 号位。
        var hints = new StubWorldHintsProvider(shouldCleanseMask: 0b100UL);
        var attempt = Assert.Single(RunWithHints(world, new() { IsEnabled = true, AutoCleanse = true }, hints));
        Assert.Equal(Esuna, attempt.ActualId);
        Assert.Equal(allySlot3.ObjectId, attempt.TargetObjectId);
    }

    [Fact]
    public void AutoCleanseUsesLocalPlayerPartySlotWhenNotInSlotOne()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100, CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.SetCurrentTarget(null);
        var allySlot1 = new PartyMemberSnapshot(1, 20, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(5, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var selfSlot2 = new PartyMemberSnapshot(2, world.Player.ObjectId, JobId.WhiteMage, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.Healer, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty([allySlot1, selfSlot2]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        Assert.True(world.TryReadLiveEntity(allySlot1.ObjectId, out var ally1Entity));
        world.SetEntities([new(player, "Player"), new(ally1Entity, "Ally1")]);
        world.SetStatuses([
            new(world.Player.ObjectId, 9990, 99, 10_000, 1) { CanDispel = true },
            new(allySlot1.ObjectId, 9991, 99, 10_000, 1) { CanDispel = true }
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(Esuna, rangeYalms: 30, castMs: 0) with { Level = 10, ResourceCost = 400 }]);

        // ShouldCleanseMask 直接使用 frame.Party 的 member.Slot - 1 坐标系：Slot 2 本地玩家对应 bit 1 (0b0010UL)。
        var hints = new StubWorldHintsProvider(shouldCleanseMask: 0b0010UL);
        var attempt = Assert.Single(RunWithHints(world, new() { IsEnabled = true, AutoCleanse = true }, hints));
        Assert.Equal(Esuna, attempt.ActualId);
        Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
    }

    [Theory]
    [InlineData(JobId.WhiteMage, null, null, true, false, false, 1UL)]    // 内置默认 H1，含自己：先驱散自己（1 号位）
    [InlineData(JobId.WhiteMage, null, null, true, true, false, 20UL)]    // 内置默认 H1，自己干净：先驱散 2 号位
    [InlineData(JobId.Scholar, null, null, true, false, false, 22UL)]     // 内置默认 H2，含自己：从下到上先驱散 4 号位
    [InlineData(JobId.Scholar, null, null, true, false, true, 21UL)]      // 内置默认 H2，4 号位阻挡：顺延到 3 号位
    [InlineData(JobId.Scholar, PartyPosition.H1, null, true, false, false, 1UL)]    // 偏好覆写 SCH→H1：从上到下先驱散自己
    [InlineData(JobId.WhiteMage, null, PartyPosition.H2, true, false, false, 22UL)] // 运行时覆写 WHM→H2：从下到上先驱散 4 号位
    [InlineData(JobId.WhiteMage, null, null, false, false, false, 1UL)]   // 队伍不含自己 + H1：先驱散自己
    [InlineData(JobId.WhiteMage, null, null, false, true, false, 20UL)]   // 队伍不含自己 + H1，自己干净：先驱散 2 号位
    [InlineData(JobId.Scholar, null, null, false, false, false, 22UL)]    // 队伍不含自己 + H2：先驱散 4 号位
    public void AutoCleanseOrdersTargetsByPartyPosition(
        JobId job,
        PartyPosition? preferredPosition,
        PartyPosition? overridePosition,
        bool includeSelfInParty,
        bool selfClean,
        bool blockSlot4,
        ulong expectedTargetId)
    {
        var world = CleanseOrderWorld(job, includeSelfInParty, out var selfId, out var slot2Id, out var slot3Id, out var slot4Id);
        List<StatusSnapshot> statuses =
        [
            new(slot2Id, 9991, 99, 10_000, 1) { CanDispel = true },
            new(slot3Id, 9992, 99, 10_000, 1) { CanDispel = true },
            new(slot4Id, 9993, 99, 10_000, 1) { CanDispel = true }
        ];
        if (!selfClean)
            statuses.Insert(0, new(selfId, 9990, 99, 10_000, 1) { CanDispel = true });
        world.SetStatuses([.. statuses]);
        if (blockSlot4)
            world.DeclareLineOfSightBlocked(slot4Id, true);

        var settings = new CombatRoutineSettings { IsEnabled = true, AutoCleanse = true };
        if (preferredPosition is { } pref)
            settings.JobPartyPositions[job] = pref;

        var attempt = Assert.Single(Run(world, settings, beforeFrame: (routine, _) =>
        {
            if (overridePosition is { } over)
                routine.PartyPositionOverride = over;
        }));
        Assert.Equal(Esuna, attempt.ActualId);
        Assert.Equal(expectedTargetId, attempt.TargetObjectId);
    }

    [Fact]
    public void AutoCleanseH2FallsBackToSelfWhenOnlySelfIsDispellable()
    {
        var world = CleanseOrderWorld(JobId.Scholar, includeSelfInParty: false, out var selfId, out _, out _, out _);
        world.SetStatuses([new(selfId, 9990, 99, 10_000, 1) { CanDispel = true }]);

        var attempt = Assert.Single(Run(world, new() { IsEnabled = true, AutoCleanse = true }));
        Assert.Equal(Esuna, attempt.ActualId);
        Assert.Equal(selfId, attempt.TargetObjectId);
    }

    [Fact]
    public void AutoCleanseSkipsAstrologianWhileCollectiveUnconsciousIsActive()
    {
        var world = CleanseOrderWorld(JobId.Astrologian, includeSelfInParty: true, out var selfId, out var slot2Id, out _, out _);
        world.SetStatuses([
            new(selfId, 848, selfId, 10_000, 1), // 命运之轮引导中
            new(slot2Id, 9991, 99, 10_000, 1) { CanDispel = true }
        ]);

        var attempts = Run(world, new() { IsEnabled = true, AutoCleanse = true });
        Assert.Empty(attempts);
        Assert.Equal(0, world.ActionRequests);
    }

    [Theory]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, SprintJobGuardrails.SamuraiMeditateStatusId, 10_000L, 0u, SecondWind)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, SprintJobGuardrails.SamuraiMeditateStatusId, 0L, 0u, SecondWind)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, 0u, 0L, SprintJobGuardrails.SamuraiMeditateActionId, SecondWind)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, SprintJobGuardrails.SamuraiMeditateStatusId, 10_000L, 0u, Bloodbath)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, SprintJobGuardrails.SamuraiMeditateStatusId, 10_000L, 0u, FrameworkActionDecision.ArmsLengthId)]
    [InlineData(JobId.Paladin, JobRole.Tank, SprintJobGuardrails.PaladinPassageOfArmsStatusId, 10_000L, 0u, FrameworkActionDecision.ArmsLengthId)]
    [InlineData(JobId.Paladin, JobRole.Tank, SprintJobGuardrails.PaladinPassageOfArmsStatusId, 0L, 0u, FrameworkActionDecision.ArmsLengthId)]
    [InlineData(JobId.Paladin, JobRole.Tank, 0u, 0L, SprintJobGuardrails.PaladinPassageOfArmsActionId, FrameworkActionDecision.ArmsLengthId)]
    [InlineData(JobId.Paladin, JobRole.Tank, SprintJobGuardrails.PaladinPassageOfArmsStatusId, 10_000L, 0u, 28u)] // 钢铁信念
    [InlineData(JobId.Machinist, JobRole.RangedDps, SprintJobGuardrails.MachinistFlamethrowerStatusId, 10_000L, 0u, SecondWind)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, SprintJobGuardrails.MachinistFlamethrowerStatusId, 0L, 0u, SecondWind)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, 0u, 0L, SprintJobGuardrails.MachinistFlamethrowerActionId, SecondWind)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, SprintJobGuardrails.MachinistFlamethrowerStatusId, 10_000L, 0u, FrameworkActionDecision.ArmsLengthId)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, SprintJobGuardrails.MachinistFlamethrowerStatusId, 10_000L, 0u, Peloton)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, SprintJobGuardrails.DancerImprovisationStatusId, 10_000L, 0u, SecondWind)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, SprintJobGuardrails.DancerImprovisationStatusId, 0L, 0u, SecondWind)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, 0u, 0L, SprintJobGuardrails.DancerImprovisationActionId, SecondWind)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, HostActionDisruptionGuard.DancerStandardStepStatusId, 0L, 0u, SecondWind)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, HostActionDisruptionGuard.DancerTechnicalStepStatusId, 0L, 0u, Peloton)]
    [InlineData(JobId.Astrologian, JobRole.Healer, SprintJobGuardrails.AstrologianCollectiveUnconsciousStatusId, 10_000L, 0u, LucidDreaming)]
    [InlineData(JobId.Astrologian, JobRole.Healer, SprintJobGuardrails.AstrologianCollectiveUnconsciousStatusId, 0L, 0u, LucidDreaming)]
    [InlineData(JobId.Astrologian, JobRole.Healer, 0u, 0L, SprintJobGuardrails.AstrologianCollectiveUnconsciousActionId, LucidDreaming)]
    [InlineData(JobId.Astrologian, JobRole.Healer, SprintJobGuardrails.AstrologianCollectiveUnconsciousStatusId, 10_000L, 0u, FrameworkActionDecision.SurecastId)]
    [InlineData(JobId.Astrologian, JobRole.Healer, 0u, 0L, SprintJobGuardrails.AstrologianCollectiveUnconsciousActionId, Esuna)]
    public void UnifiedChannelGuardBlocksHostFrameworkActionsForAllChannelsAndRecentSubmissions(
        JobId job,
        JobRole role,
        uint channelStatusId,
        long channelRemainingMs,
        uint recentChannelActionId,
        uint candidateActionId)
    {
        const ulong playerId = 100UL;
        const ulong enemyId = 200UL;
        var inCombat = candidateActionId != Peloton;
        var isMoving = candidateActionId == Peloton;
        var hp = candidateActionId is SecondWind or Bloodbath ? 200u : 1_000u;
        var mp = candidateActionId == LucidDreaming ? 2_000u : 10_000u;
        var statuses = new List<StatusSnapshot>();
        if (channelStatusId != 0u)
            statuses.Add(new(playerId, channelStatusId, playerId, channelRemainingMs, 1) { IsPermanent = channelRemainingMs == 0L });
        if (candidateActionId == Esuna)
            statuses.Add(new(playerId, 9990u, 99UL, 10_000L, 1) { CanDispel = true });

        var history = recentChannelActionId != 0u
            ? new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(
                    Sequence: 1,
                    AttemptId: new(1, 1),
                    RequestId: null,
                    ActionKey: new("acr.channel"),
                    ActualId: recentChannelActionId,
                    ActorObjectId: playerId,
                    TargetObjectId: playerId,
                    TargetLocationYalms: null,
                    OccurredAtMs: 9_600L,
                    State: ExecutionHistoryState.Submitted,
                    Evidence: ExecutionEvidenceKind.RequestAccepted)
            })
            : default;

        var frame = default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = playerId,
                JobId = job,
                Role = role,
                Level = 100,
                CurrentHp = hp,
                MaxHp = 1_000u,
                CurrentMp = mp,
                MaxMp = 10_000u,
                PositionYalms = Vector3.Zero,
                FacingRadians = 0f,
                IsMoving = isMoving,
                IsCasting = false,
                IsDead = false,
                InCombat = inCombat,
                CurrentTargetObjectId = enemyId,
                HitboxRadiusYalms = 0.5f,
                PartyPosition = PartyPosition.H1
            },
            CurrentTarget = new CurrentTargetSnapshot(enemyId),
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = inCombat,
                CombatElapsedMs = inCombat ? 10_000L : null,
                DutyState = DutyState.InProgress,
                IsPvp = false
            },
            Entities = new[]
            {
                new EntitySnapshot(
                    playerId, 0u, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
                    isMoving, false, null, null, true, false, false, inCombat, hp, 1_000u, mp, 10_000u, enemyId),
                new EntitySnapshot(
                    enemyId, 500u, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 1f, 0f,
                    false, false, null, null, true, true, false, inCombat, 100_000, 100_000, 0, 0, playerId)
            },
            Party = new[]
            {
                new PartyMemberSnapshot(1, playerId, job, 100, hp, 1_000u, mp, 10_000u, false)
                {
                    Role = role,
                    IsTargetable = true,
                    PositionYalms = Vector3.Zero,
                    HitboxRadiusYalms = 0.5f
                }
            },
            Statuses = statuses.ToArray(),
            HasAnyDispellableStatus = candidateActionId == Esuna,
            ExecutionHistory = history,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true, CanSubmitOgcd: true,
                SecondHalfOpen: false, ClosedForCycle: false)
        };

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetCastTimeMs) => 0L,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var settings = new CombatRoutineSettings
        {
            IsEnabled = true,
            AutoTankStance = candidateActionId == 28u,
            AutoAntiKnockback = candidateActionId is FrameworkActionDecision.ArmsLengthId or FrameworkActionDecision.SurecastId,
            AutoCleanse = candidateActionId == Esuna,
            AutoPeloton = candidateActionId == Peloton,
            SecondWindHpThresholdPercent = candidateActionId == SecondWind ? 50 : 0,
            BloodbathHpThresholdPercent = candidateActionId == Bloodbath ? 50 : 0,
            LucidDreamingMpThresholdPercent = candidateActionId == LucidDreaming ? 80 : 0
        };
        var decision = new FrameworkActionDecision(settings, actions);
        long? kbAtMs = candidateActionId is FrameworkActionDecision.ArmsLengthId or FrameworkActionDecision.SurecastId
            ? 12_000L
            : null;

        FrameworkActionChoice? Eval(in CombatFrame targetFrame) => candidateActionId == 28u
            ? decision.SelectTankStance(in targetFrame)
            : decision.Select(in targetFrame, canUseOgcd: true, out _, knockbackAtMs: kbAtMs);

        Assert.Null(Eval(in frame));
        if (candidateActionId is SecondWind or Bloodbath or LucidDreaming or Peloton)
            Assert.Null(decision.SelectDeferredUtility(in frame, canUseOgcd: true));

        // 清除引导状态并退出宽限期后，宿主共通技能应立即恢复可用。
        var clearedFrame = frame with
        {
            Statuses = candidateActionId == Esuna
                ? new StatusSnapshot[] { new(playerId, 9990u, 99UL, 10_000L, 1) { CanDispel = true } }
                : [],
            ExecutionHistory = default
        };
        var resumed = Eval(in clearedFrame);
        Assert.NotNull(resumed);
        Assert.Equal(candidateActionId, resumed!.Value.ActionId);
    }

    [Fact]
    public void UnifiedChannelGuardBlocksSamuraiTrueNorthDuringMeditateStatusAndGraceWindow()
    {
        const ulong playerId = 100UL;
        const ulong enemyId = 200UL;
        var baseFrame = default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = playerId,
                JobId = JobId.Samurai,
                Role = JobRole.MeleeDps,
                Level = 100,
                CurrentHp = 1_000u,
                MaxHp = 1_000u,
                CurrentMp = 10_000u,
                MaxMp = 10_000u,
                PositionYalms = new Vector3(0f, 0f, 2f),
                FacingRadians = 0f,
                IsMoving = false,
                IsCasting = false,
                IsDead = false,
                InCombat = true,
                CurrentTargetObjectId = enemyId,
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget = new CurrentTargetSnapshot(enemyId),
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = true,
                CombatElapsedMs = 10_000L,
                DutyState = DutyState.InProgress,
                IsPvp = false
            },
            Entities = new[]
            {
                new EntitySnapshot(
                    enemyId, 500u, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f,
                    false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, playerId)
            },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 700, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 2, CanSubmitGcd: false, OgcdQueueOpen: true, CanSubmitOgcd: true,
                SecondHalfOpen: false, ClosedForCycle: false)
        };
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var decision = new FrameworkActionDecision(new CombatRoutineSettings { IsEnabled = true, AutoTrueNorth = true }, actions);

        var activeMeditate = baseFrame with
        {
            Statuses = new StatusSnapshot[] { new(playerId, SprintJobGuardrails.SamuraiMeditateStatusId, playerId, 0L, 1) { IsPermanent = true } }
        };
        Assert.Null(decision.SelectTrueNorth(in activeMeditate, JobActionPositional.Rear, trustPlannerDirective: true));

        var recentMeditate = baseFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new(1, 1), null, new("sam.meditate"), SprintJobGuardrails.SamuraiMeditateActionId,
                    playerId, playerId, null, 9_700L, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        Assert.Null(decision.SelectTrueNorth(in recentMeditate, JobActionPositional.Rear, trustPlannerDirective: true));

        var normalChoice = decision.SelectTrueNorth(in baseFrame, JobActionPositional.Rear, trustPlannerDirective: true);
        Assert.NotNull(normalChoice);
        Assert.Equal(JobActionPositional.TrueNorthActionId, normalChoice!.Value.ActionId);
    }

    [Theory]
    [InlineData(JobId.Astrologian, JobRole.Healer, SprintJobGuardrails.AstrologianCollectiveUnconsciousStatusId, 0L, 0u, false)]
    [InlineData(JobId.Astrologian, JobRole.Healer, 0u, 0L, SprintJobGuardrails.AstrologianCollectiveUnconsciousActionId, false)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, SprintJobGuardrails.SamuraiMeditateStatusId, 10_000L, 0u, false)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, 0u, 0L, SprintJobGuardrails.SamuraiMeditateActionId, false)]
    [InlineData(JobId.Paladin, JobRole.Tank, SprintJobGuardrails.PaladinPassageOfArmsStatusId, 10_000L, 0u, false)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, SprintJobGuardrails.MachinistFlamethrowerStatusId, 10_000L, 0u, false)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, SprintJobGuardrails.DancerImprovisationStatusId, 0L, 0u, false)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, 0u, 0L, 0u, true)]
    [InlineData(JobId.Ninja, JobRole.MeleeDps, SprintJobGuardrails.NinjaMudraStatusId, 4_000L, 0u, false)]
    [InlineData(JobId.Ninja, JobRole.MeleeDps, SprintJobGuardrails.NinjaTenChiJinStatusId, 0L, 0u, false)]
    public void UnifiedChannelGuardBlocksHostRaiseAndVariantRaiseIIAcrossAllJobs(
        JobId job,
        JobRole role,
        uint statusId,
        long statusRemainingMs,
        uint recentChannelActionId,
        bool isDancing)
    {
        const ulong playerId = 100UL;
        const ulong deadAllyId = 200UL;
        const uint variantRaiseII = 29734u;
        PhantomActionSlots variantSlots = default;
        variantSlots[0] = variantRaiseII;

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => variantSlots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetCastTimeMs) => 8_000L,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) =>
            method.Name == nameof(IMemApiDuty.InVariantCriterionDungeon)
                ? true
                : DispatchProxyStub.Default(method.ReturnType));
        var decision = new FrameworkRaiseDecision(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true },
            actions,
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false,
                VariantRaiseUseLimitedRaiseII = true
            },
            duty);

        var baseFrame = default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = playerId,
                JobId = job,
                Role = role,
                Level = 100,
                CurrentHp = 1_000u,
                MaxHp = 1_000u,
                CurrentMp = 10_000u,
                MaxMp = 10_000u,
                PositionYalms = Vector3.Zero,
                FacingRadians = 0f,
                IsMoving = false,
                IsCasting = false,
                IsDead = false,
                InCombat = true,
                HitboxRadiusYalms = 0.5f
            },
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = true,
                CombatElapsedMs = 10_000L,
                DutyState = DutyState.InProgress,
                IsPvp = false
            },
            Party = new[]
            {
                new PartyMemberSnapshot(1, playerId, job, 100, 1_000u, 1_000u, 10_000u, 10_000u, false)
                {
                    Role = role, IsTargetable = true, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                new PartyMemberSnapshot(2, deadAllyId, JobId.WhiteMage, 100, 0u, 1_000u, 0u, 10_000u, true)
                {
                    Role = JobRole.Healer, IsTargetable = true, PositionYalms = new Vector3(4f, 0f, 0f), HitboxRadiusYalms = 0.5f
                }
            },
            Entities = new[]
            {
                new EntitySnapshot(deadAllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(4f, 0f, 0f), 0.5f, 0f,
                    false, false, null, null, true, false, true, true, 0u, 1_000u, 0u, 10_000u, null)
            },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true, CanSubmitOgcd: true,
                SecondHalfOpen: false, ClosedForCycle: false)
        };

        var guardedFrame = baseFrame with
        {
            Statuses = statusId != 0u
                ? new StatusSnapshot[] { new(playerId, statusId, playerId, statusRemainingMs, 1) { IsPermanent = statusRemainingMs == 0L } }
                : [],
            JobGauge = isDancing
                ? new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new DancerGauge(0, 0, 0, true, 15999) }
                : null,
            ExecutionHistory = recentChannelActionId != 0u
                ? new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new(1, 1), null, new("acr.channel"), recentChannelActionId,
                        playerId, playerId, null, 9_650L, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
                : default
        };

        Assert.Null(decision.Select(in guardedFrame, canUseOgcd: true, out var holdBlocked));
        Assert.False(holdBlocked);

        var resumed = decision.Select(in baseFrame, canUseOgcd: true, out _);
        Assert.NotNull(resumed);
        Assert.Equal(variantRaiseII, resumed!.Value.ActionId);
    }

    [Fact]
    public void UnifiedChannelGuardDoesNotBlockRedMageDualcastRaiseOrLucidDreaming()
    {
        const ulong playerId = 100UL;
        const ulong deadAllyId = 200UL;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => default(PhantomActionSlots),
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetCastTimeMs) => 10_000L,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var frame = default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = playerId,
                JobId = JobId.RedMage,
                Role = JobRole.MagicDps,
                Level = 100,
                CurrentHp = 1_000u,
                MaxHp = 1_000u,
                CurrentMp = 5_000u,
                MaxMp = 10_000u,
                PositionYalms = Vector3.Zero,
                FacingRadians = 0f,
                IsMoving = true,
                IsCasting = false,
                IsDead = false,
                InCombat = true,
                HitboxRadiusYalms = 0.5f
            },
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = true,
                CombatElapsedMs = 10_000L,
                DutyState = DutyState.InProgress,
                IsPvp = false
            },
            Party = new[]
            {
                new PartyMemberSnapshot(1, playerId, JobId.RedMage, 100, 1_000u, 1_000u, 5_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps, IsTargetable = true, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                new PartyMemberSnapshot(2, deadAllyId, JobId.WhiteMage, 100, 0u, 1_000u, 0u, 10_000u, true)
                {
                    Role = JobRole.Healer, IsTargetable = true, PositionYalms = new Vector3(4f, 0f, 0f), HitboxRadiusYalms = 0.5f
                }
            },
            Entities = new[]
            {
                new EntitySnapshot(deadAllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(4f, 0f, 0f), 0.5f, 0f,
                    false, false, null, null, true, false, true, true, 0u, 1_000u, 0u, 10_000u, null)
            },
            Statuses = new StatusSnapshot[]
            {
                new(playerId, SprintJobGuardrails.RedMageDualcastStatusId, playerId, 12_000L, 1)
            },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true, CanSubmitOgcd: true,
                SecondHalfOpen: false, ClosedForCycle: false)
        };

        Assert.False(HostActionDisruptionGuard.IsActionDisruptive(in frame));
        var decision = new FrameworkActionDecision(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = false, LucidDreamingMpThresholdPercent = 80 },
            actions);
        var raiseChoice = decision.Select(in frame, canUseOgcd: true, out _);
        Assert.NotNull(raiseChoice);
        Assert.Equal(7523u, raiseChoice!.Value.ActionId); // 赤复活（利用连咏瞬发）
        Assert.Equal(0L, raiseChoice.Value.CastTimeMs);
    }

    [Fact]
    public void TightSingleWeaveBurstAndViperLegacyDeferNonUrgentHostUtilityToAfterRotation()
    {
        var tightWindow = new ExecutionWindow(
            GcdCycle: 1, GcdDurationMs: 1_500, GcdRemainingMs: 1_000, GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600, WeavesThatFit: 1, AllowedWeaves: 1,
            ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
            RemainingWeaveCapacity: 1, CanSubmitGcd: false, OgcdQueueOpen: true, CanSubmitOgcd: true,
            SecondHalfOpen: false, ClosedForCycle: false);
        var normalWindow = tightWindow with { GcdDurationMs = 2_500, GcdRemainingMs = 1_800, WeavesThatFit = 2, AllowedWeaves = 2, RemainingWeaveCapacity = 2 };

        var rprFrame = default(CombatFrame) with { Player = default(PlayerSnapshot) with { JobId = JobId.Reaper, Role = JobRole.MeleeDps } };
        var vprLegacyFrame = default(CombatFrame) with
        {
            Player = default(PlayerSnapshot) with { JobId = JobId.Viper, Role = JobRole.MeleeDps },
            JobGauge = new JobGaugePayload { Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.FirstLegacy) }
        };
        var vprNormalFrame = default(CombatFrame) with
        {
            Player = default(PlayerSnapshot) with { JobId = JobId.Viper, Role = JobRole.MeleeDps },
            JobGauge = new JobGaugePayload { Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None) }
        };

        Assert.True(HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in rprFrame, in tightWindow));
        Assert.False(HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in rprFrame, in normalWindow));
        Assert.True(HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in vprLegacyFrame, in normalWindow));
        Assert.False(HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in vprNormalFrame, in normalWindow));

        // 1.5s 单插紧爆发窗（如附体）：ACR 有能力技时优先放行 ACR，内丹让位不抢槽。
        var settings = new CombatRoutineSettings { IsEnabled = true, SecondWindHpThresholdPercent = 50, BloodbathHpThresholdPercent = 0 };
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Reaper, Role = JobRole.MeleeDps, Level = 100, CurrentHp = 300, MaxHp = 1_000 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var playerEntity));
        world.SetEntities([new(playerEntity, "Player")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false });
        world.DeclareRange([
            SimulatedActionSpec.Ogcd(SecondWind, recastMs: 120_000, rangeYalms: 0) with { Level = 8 },
            SimulatedActionSpec.Ogcd(24399, recastMs: 1_000, rangeYalms: 3) with { Level = 86 }
        ]);
        var frameworkDecision = new FrameworkActionDecision(settings, world);
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: frameworkDecision);
        var host = new Host();
        var sliceIntent = SchedulerScaffold.Intent(24399, ActionLane.Ogcd);
        using var busyAcr = new ScriptedRotation(
            [new("ogcd", ResolverLane.Ogcd)],
            [ResolverResult.Execute(sliceIntent)]);

        var baseFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000, 1, 1),
            Player = new PlayerSnapshot(world.Player.ObjectId, JobId.Reaper, 100, Vector3.Zero, 0, 300, 1_000, 10_000, 10_000, false)
            {
                Role = JobRole.MeleeDps, IsDead = false, InCombat = true
            },
            CurrentTarget = new CurrentTargetSnapshot(7),
            Entities = new[]
            {
                new EntitySnapshot(world.Player.ObjectId, 0u, CombatEntityCategory.PartyMember, Vector3.Zero, 0.5f, 0f,
                    false, false, null, null, true, false, false, true, 300u, 1_000u, 10_000u, 10_000u, null)
            },
            Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, false, false, 100)
        };
        var tightHostState = SchedulerScaffold.State(1_000, gcd: 1_000, duration: 1_500) with { ActorId = world.Player.ObjectId };
        var busyResult = scheduler.ExecuteFrame(baseFrame, tightHostState, host, busyAcr, enabled: true, paused: false);
        Assert.True(busyResult.Succeeded);
        Assert.Equal(24399u, Assert.Single(scheduler.Attempts).ActualId);

        // 同一 1.5s 单插窗若 ACR 本帧无能力技要插，后置兜底自动补发内丹，不浪费空闲槽位。
        var idleScheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new FrameworkActionDecision(settings, world));
        using var idleAcr = new ScriptedRotation([new("ogcd", ResolverLane.Ogcd)], [ResolverResult.NoDecision]);
        var idleResult = idleScheduler.ExecuteFrame(baseFrame, tightHostState, host, idleAcr, enabled: true, paused: false);
        Assert.True(idleResult.Succeeded);
        Assert.Equal(SecondWind, Assert.Single(idleScheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(JobId.WhiteMage, 0b1010UL, 20UL)] // 标记 2 与 4 号位：H1 选 2 号位
    [InlineData(JobId.Scholar, 0b1010UL, 22UL)]   // 标记 2 与 4 号位：H2 选 4 号位
    [InlineData(JobId.WhiteMage, 0b0101UL, 1UL)]  // 标记 1（自己）与 3 号位：H1 选自己
    [InlineData(JobId.Scholar, 0b0101UL, 21UL)]   // 标记 1（自己）与 3 号位：H2 选 3 号位
    public void AutoCleanseShouldCleanseMaskRespectsPartyPositionOrder(JobId job, ulong mask, ulong expectedTargetId)
    {
        var world = CleanseOrderWorld(job, includeSelfInParty: true, out var selfId, out var slot2Id, out var slot3Id, out var slot4Id);
        world.SetStatuses([
            new(selfId, 9990, 99, 10_000, 1) { CanDispel = true },
            new(slot2Id, 9991, 99, 10_000, 1) { CanDispel = true },
            new(slot3Id, 9992, 99, 10_000, 1) { CanDispel = true },
            new(slot4Id, 9993, 99, 10_000, 1) { CanDispel = true }
        ]);

        var hints = new StubWorldHintsProvider(shouldCleanseMask: mask);
        var attempt = Assert.Single(RunWithHints(world, new() { IsEnabled = true, AutoCleanse = true }, hints));
        Assert.Equal(Esuna, attempt.ActualId);
        Assert.Equal(expectedTargetId, attempt.TargetObjectId);
    }

    private static SimulatedCombatWorld CleanseOrderWorld(
        JobId job, bool includeSelfInParty, out ulong selfId, out ulong slot2Id, out ulong slot3Id, out ulong slot4Id)
    {
        var world = new SimulatedCombatWorld();
        selfId = world.Player.ObjectId;
        slot2Id = 20UL;
        slot3Id = 21UL;
        slot4Id = 22UL;
        world.SetPlayer(world.Player with { Job = job, Role = JobRole.Healer, Level = 100, CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.SetCurrentTarget(null);
        var selfMember = new PartyMemberSnapshot(1, selfId, job, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.Healer, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var allySlot2 = new PartyMemberSnapshot(2, slot2Id, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(4, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var allySlot3 = new PartyMemberSnapshot(3, slot3Id, JobId.Samurai, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.MeleeDps, PositionYalms = new Vector3(5, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        var allySlot4 = new PartyMemberSnapshot(4, slot4Id, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)
        {
            Role = JobRole.RangedDps, PositionYalms = new Vector3(6, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };
        world.SetParty(includeSelfInParty ? [selfMember, allySlot2, allySlot3, allySlot4] : [allySlot2, allySlot3, allySlot4]);
        Assert.True(world.TryReadLiveEntity(selfId, out var player));
        Assert.True(world.TryReadLiveEntity(slot2Id, out var ally2Entity));
        Assert.True(world.TryReadLiveEntity(slot3Id, out var ally3Entity));
        Assert.True(world.TryReadLiveEntity(slot4Id, out var ally4Entity));
        world.SetEntities([new(player, "Player"), new(ally2Entity, "Ally2"), new(ally3Entity, "Ally3"), new(ally4Entity, "Ally4")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(Esuna, rangeYalms: 30, castMs: 0) with { Level = 10, ResourceCost = 400 }]);
        return world;
    }

    [Theory]
    [InlineData(10f, null, 0)]
    [InlineData(10f, 0f, 1)]
    [InlineData(10f, 12f, 1)]
    [InlineData(2f, null, 1)]
    [InlineData(10f, float.NaN, 0)]
    [InlineData(10f, float.PositiveInfinity, 0)]
    [InlineData(10f, float.NegativeInfinity, 0)]
    public void DamageDashRangeGuardLimitsAutomaticDamagingTargetDashByJobRange(float enemyDistance, float? configuredRange, int expectedSubmitted)
    {
        const uint forkedRaiju = 25777u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero
        });
        var enemy = new SimEntity(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(0, 0, enemyDistance), 1f, 0f,
            null, false, null, null, true, true, false, true, 100, 100, null, null, null), "Boss");
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player"), enemy]);
        world.SetCurrentTarget(50UL);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(forkedRaiju, rangeYalms: 20) with { Level = 90 }]);

        var hints = new StubWorldHintsProvider(isDashSafe: true);
        var settings = new CombatRoutineSettings { IsEnabled = true, DamageDashMaxRangeYalms = configuredRange };

        var attempts = RunWithHints(world, settings, hints, frameCount: 3, beforeFrame: (service, frame) =>
        {
            if (frame == 0)
                InstallTestDashRotation(service, JobId.Ninja, forkedRaiju, emitDash: true);
        });

        Assert.Equal(expectedSubmitted, attempts.Length);
        if (expectedSubmitted > 0)
            Assert.Equal(forkedRaiju, attempts[0].ActualId);
    }

    [Fact]
    public void DamageDashRangeGuardPublishesRangeLimitWithoutTouchingDashSafety()
    {
        static SimulatedCombatWorld BuildWorld(JobId job, JobRole role, float enemyDistance)
        {
            var world = new SimulatedCombatWorld();
            world.SetPlayer(world.Player with
            {
                Job = job,
                Role = role,
                Level = 100,
                PositionYalms = Vector3.Zero
            });
            var enemy = new SimEntity(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(0, 0, enemyDistance), 1f, 0f,
                null, false, null, null, true, true, false, true, 100, 100, null, null, null), "Boss");
            Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
            world.SetEntities([new(player, "Player"), enemy]);
            world.SetCurrentTarget(50UL);
            world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
            world.DeclareRange([SimulatedActionSpec.Gcd(25777u, rangeYalms: 20) with { Level = 90 }]);
            return world;
        }

        // 近战：帧内下发 5 码上限；WorldHints.IsDashSafe 保持安全判定，不被距离限制污染。
        var meleeWorld = BuildWorld(JobId.Ninja, JobRole.MeleeDps, 10f);
        var meleeHints = new StubWorldHintsProvider(isDashSafe: true);
        float? meleeLimit = null;
        bool? meleeDashSafe = null;
        RunWithHints(meleeWorld, new CombatRoutineSettings { IsEnabled = true }, meleeHints, frameCount: 2,
            beforeFrame: (service, frame) =>
            {
                if (frame == 1)
                {
                    var lastFrame = service.Snapshot.LastFrame;
                    meleeLimit = lastFrame.DamageDashMaxRangeYalms;
                    meleeDashSafe = lastFrame.WorldHints.IsDashSafe;
                }
            });
        Assert.Equal(5f, meleeLimit);
        Assert.True(meleeDashSafe);

        // 法系：默认按职业攻击射程 25 码。
        var casterWorld = BuildWorld(JobId.RedMage, JobRole.MagicDps, 10f);
        var casterHints = new StubWorldHintsProvider(isDashSafe: true);
        float? casterLimit = null;
        bool? casterDashSafe = null;
        RunWithHints(casterWorld, new CombatRoutineSettings { IsEnabled = true }, casterHints, frameCount: 2,
            beforeFrame: (service, frame) =>
            {
                if (frame == 1)
                {
                    var lastFrame = service.Snapshot.LastFrame;
                    casterLimit = lastFrame.DamageDashMaxRangeYalms;
                    casterDashSafe = lastFrame.WorldHints.IsDashSafe;
                }
            });
        Assert.Equal(25f, casterLimit);
        Assert.NotEqual(false, casterDashSafe);
    }

    [Fact]
    public void DamageDashRangeGuardDoesNotBlockNonDamagingTargetDash()
    {
        const uint thunderclap = 25762u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Monk,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero
        });
        var enemy = new SimEntity(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(0, 0, 10f), 1f, 0f,
            null, false, null, null, true, true, false, true, 100, 100, null, null, null), "Boss");
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player"), enemy]);
        world.SetCurrentTarget(50UL);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(thunderclap, rangeYalms: 20) with { Level = 90 }]);

        var hints = new StubWorldHintsProvider(isDashSafe: true);
        var attempts = RunWithHints(world, new CombatRoutineSettings { IsEnabled = true }, hints, frameCount: 3,
            beforeFrame: (service, frame) =>
            {
                if (frame == 0)
                    InstallTestDashRotation(service, JobId.Monk, thunderclap, emitDash: true);
            });

        Assert.Single(attempts);
        Assert.Equal(thunderclap, attempts[0].ActualId);
    }

    [Fact]
    public void DamageDashRangeGuardLeavesManualQueuedDashAlone()
    {
        const uint forkedRaiju = 25777u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero
        });
        var enemy = new SimEntity(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(0, 0, 10f), 1f, 0f,
            null, false, null, null, true, true, false, true, 100, 100, null, null, null), "Boss");
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player"), enemy]);
        world.SetCurrentTarget(50UL);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(forkedRaiju, rangeYalms: 20) with { Level = 90 }]);

        var hints = new StubWorldHintsProvider(isDashSafe: true);
        var settings = new CombatRoutineSettings
        {
            IsEnabled = true,
            QueueManualActions = true
        };
        var manualCapture = new StubManualActionCapture();
        var attempts = RunWithHints(world, settings, hints, frameCount: 4, beforeFrame: (service, frame) =>
        {
            if (frame == 0)
            {
                InstallTestDashRotation(service, JobId.Ninja, forkedRaiju, emitDash: false);
            }
            else if (frame == 1)
            {
                Assert.NotNull(manualCapture.Capture);
                var lastFrame = service.Snapshot.LastFrame;
                Assert.True(manualCapture.Capture!(new ManualActionPress(
                    forkedRaiju, forkedRaiju, true,
                    ResolvedActionTarget.ForObjectId(50UL) with { FrozenDataId = 500u },
                    world.Player.ObjectId, lastFrame.Header.TerritoryId, JobId.Ninja, world.MonotonicTimeMs)));
            }
        }, manualActionsOverride: manualCapture);

        Assert.Single(attempts);
        Assert.Equal(forkedRaiju, attempts[0].ActualId);
    }

    [Fact]
    public void MovementActionCatalogMarksDamagingTargetDashes()
    {
        Assert.True(MovementActionCatalog.TryGet(16461, out var intervene));
        Assert.True(intervene is { Kind: MovementActionKind.TargetDash, DealsDamage: true });
        Assert.True(MovementActionCatalog.TryGet(96, out var dragonfireDive));
        Assert.True(dragonfireDive is { Kind: MovementActionKind.TargetDash, DealsDamage: true });
        Assert.True(MovementActionCatalog.TryGet(16480, out var stardiver));
        Assert.True(stardiver is { Kind: MovementActionKind.TargetDash, DealsDamage: true });
        Assert.False(MovementActionCatalog.TryGet(92, out _));
        Assert.False(MovementActionCatalog.TryGet(16478, out _));
        Assert.True(MovementActionCatalog.TryGet(25762, out var thunderclap));
        Assert.True(thunderclap is { Kind: MovementActionKind.TargetDash, DealsDamage: false });
        Assert.True(MovementActionCatalog.TryGet(7506, out var corps));
        Assert.True(corps is { Kind: MovementActionKind.TargetDash, DealsDamage: true });
    }

    [Fact]
    public void SuppressTargetFacingActionsBlocksHostileTargetFacingSkill()
    {
        const uint spinningEdge = 2240u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero
        });
        var enemy = new SimEntity(new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(0, 0, 2), 1f, 0f,
            null, false, null, null, true, true, false, true, 100, 100, null, null, null), "Boss");
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player"), enemy]);
        world.SetCurrentTarget(50UL);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(spinningEdge, rangeYalms: 3) with { Level = 1 }]);

        // 非位移面向目标技能：凝视将于 0.5s 后判定时应拦截。
        var hints = new StubWorldHintsProvider(isDashSafe: true, suppressTargetFacing: true, forbiddenDirectionsNextInMs: 500);
        var settings = new CombatRoutineSettings { IsEnabled = true };

        var attempts = RunWithHints(world, settings, hints, frameCount: 3, beforeFrame: (service, frame) =>
        {
            if (frame == 0)
                InstallTestDashRotation(service, JobId.Ninja, spinningEdge, emitDash: true);
        });

        Assert.Empty(attempts);
    }

    [Fact]
    public void CannotHardcastHonorsUnsafePositionWhenMaxCastTimeUnset()
    {
        var unsafeNoLimit = default(CombatFrame) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = null }
        };
        var unsafeWithLeeway = default(CombatFrame) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 2_000 }
        };
        var safeNoLimit = default(CombatFrame) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = null }
        };

        Assert.True(FrameQuery.IsPositionUnsafe(in unsafeNoLimit));
        Assert.True(FrameQuery.CannotHardcast(in unsafeNoLimit));
        Assert.False(FrameQuery.CannotHardcast(in unsafeWithLeeway));
        Assert.False(FrameQuery.IsPositionUnsafe(in safeNoLimit));
        Assert.False(FrameQuery.CannotHardcast(in safeNoLimit));
    }

    private static void InstallTestDashRotation(CombatRoutineService service, JobId job, uint actionId, bool emitDash)
    {
        var key = new ActionCatalogKey("test.dash");
        var sessionKey = PackageSessionKey.Create("dash-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(key, ContractActionKind.Gcd, actionId, ActionTargetCompatibility.Hostile, false)
        ]);
        var intent = new ActionIntent(key, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test");
        ResolverCallback resolve = (_, _) => emitDash ? ResolverResult.Execute(intent) : ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "dash", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("dash.test"), new RotationId("dash.test.rot")),
            "dash-test",
            "test",
            [job],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Gcd:dash"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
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
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("dash-test", "dash-test.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void AutoAutosSuppressesAutoAttackDuringCountdownOnlyWhenEnabled(bool autoAutos, bool expectedSuppressed)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetEncounter(world.Encounter with { InCombat = false, IsPvp = false, CountdownRemainingMs = 5_000 });

        var suppressAutoCalls = new List<ulong>();
        var suppressCombatCalls = new List<ulong>();
        RunWithActionSpy(world, new() { IsEnabled = true, AutoAutos = autoAutos },
            suppressAutoCalls, suppressCombatCalls, frameCount: 3);

        Assert.Equal(expectedSuppressed ? 3 : 0, suppressAutoCalls.Count);
        Assert.Empty(suppressCombatCalls);
        if (expectedSuppressed)
            Assert.All(suppressAutoCalls, id => Assert.Equal(world.Player.ObjectId, id));

        // 倒计时结束进入正常战斗后不再抑制自动攻击。
        suppressAutoCalls.Clear();
        world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null });
        RunWithActionSpy(world, new() { IsEnabled = true, AutoAutos = autoAutos },
            suppressAutoCalls, suppressCombatCalls, frameCount: 2);
        Assert.Empty(suppressAutoCalls);
    }

    [Theory]
    [InlineData(true, 1, 2, 2)]
    [InlineData(false, 1, 2, 0)]
    [InlineData(true, 3, 0, 0)]
    [InlineData(false, 3, 0, 0)]
    public void AutoAutosSuppressesAutoAttackDuringPyreticOnly_AndNeverDuringFreezing(
        bool autoAutos, int specialModeType, int expectedCombatSuppressCalls, int expectedAutoAttackSuppressCalls)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });

        var suppressAutoCalls = new List<ulong>();
        var suppressCombatCalls = new List<ulong>();
        var specialMode = specialModeType switch
        {
            1 => WorldSpecialMode.Pyretic,
            2 => WorldSpecialMode.NoMovement,
            3 => WorldSpecialMode.Freezing,
            _ => WorldSpecialMode.None,
        };
        var hints = new StubWorldHintsProvider(
            specialMode: specialMode,
            suppressActions: specialMode == WorldSpecialMode.Pyretic,
            forceCancelCast: specialMode == WorldSpecialMode.Pyretic);
        RunWithActionSpy(world, new() { IsEnabled = true, AutoAutos = autoAutos },
            suppressAutoCalls, suppressCombatCalls, frameCount: 2, hintsOverride: hints);

        Assert.Equal(expectedCombatSuppressCalls, suppressCombatCalls.Count);
        Assert.Equal(expectedAutoAttackSuppressCalls, suppressAutoCalls.Count);
    }

    private static SimulatedCombatWorld CleanseWorld(JobId job, JobRole role, bool targetDead, bool canDispel)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = job, Role = role, Level = 100, CurrentHp = 100, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.SetCurrentTarget(null);
        var ally = new PartyMemberSnapshot(2, 20, JobId.Warrior, 100, targetDead ? 0u : 100u, 100, 10_000, 10_000, targetDead)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(5, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        };
        world.SetParty([ally]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        Assert.True(world.TryReadLiveEntity(ally.ObjectId, out var allyEntity));
        world.SetEntities([new(player, "Player"), new(allyEntity, "Ally")]);
        world.SetStatuses([new(ally.ObjectId, 9991, 99, 10_000, 1) { CanDispel = canDispel }]);
        world.DeclareRange([SimulatedActionSpec.Gcd(Esuna, rangeYalms: 30, castMs: 0) with { Level = 10, ResourceCost = 400 }]);
        return world;
    }

    private static void RunWithActionSpy(
        SimulatedCombatWorld world,
        CombatRoutineSettings settings,
        List<ulong> suppressAutoCalls,
        List<ulong> suppressCombatCalls,
        int frameCount,
        IWorldHintsProvider? hintsOverride = null)
    {
        IMemApiAction api = world;
        var spyActions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.SuppressAutoAttack) => Void(() => suppressAutoCalls.Add((ulong)args![0]!)),
            nameof(IMemApiAction.SuppressCombatActions) => Void(() =>
            {
                suppressCombatCalls.Add((ulong)args![0]!);
                api.SuppressCombatActions((ulong)args[0]!);
            }),
            nameof(IMemApiAction.IsUnlocked) => api.IsUnlocked((uint)args![0]!),
            nameof(IMemApiAction.IsLevelEnough) => api.IsLevelEnough((uint)args![0]!),
            nameof(IMemApiAction.IsReady) => api.IsReady((uint)args![0]!),
            nameof(IMemApiAction.IsReadyOnTarget) => api.IsReadyOnTarget((uint)args![0]!, (ulong)args[1]!),
            nameof(IMemApiAction.CanQueueGcd) => api.CanQueueGcd((uint)args![0]!, (float)args[1]!, (ulong)args[2]!),
            nameof(IMemApiAction.IsActionOffCooldown) => api.IsActionOffCooldown((uint)args![0]!),
            nameof(IMemApiAction.IsResourceSufficient) => api.IsResourceSufficient((uint)args![0]!),
            nameof(IMemApiAction.GetGCDDurationMs) => api.GetGCDDurationMs(),
            nameof(IMemApiAction.GetRemainingGCDMs) => api.GetRemainingGCDMs(),
            "get_AnimationLock" => api.AnimationLock,
            nameof(IMemApiAction.GetCooldownMs) => api.GetCooldownMs((uint)args![0]!),
            nameof(IMemApiAction.GetCastTimeMs) => api.GetCastTimeMs((uint)args![0]!),
            nameof(IMemApiAction.GetActionRange) => api.GetActionRange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionChange) => api.CheckActionChange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionRange) => api.CheckActionRange((uint)args![0]!, (ResolvedActionTarget)args[1]!),
            nameof(IMemApiAction.RecastGroup) => api.RecastGroup((uint)args![0]!),
            nameof(IMemApiAction.TryUseAction) => api.TryUseAction((uint)args![0]!, (NativeActionKind)args[1]!, (ResolvedActionTarget)args[2]!),
            nameof(IMemApiAction.ReadActionSequence) => api.ReadActionSequence(),
            nameof(IMemApiAction.ReadActionQueue) => api.ReadActionQueue(),
            nameof(IMemApiAction.ReadCombo) => api.ReadCombo(),
            nameof(IMemApiAction.ReadPhantomActions) => api.ReadPhantomActions(),
            nameof(IMemApiAction.ReadCurrentCast) => api.ReadCurrentCast(),
            nameof(IMemApiAction.CurrentCastingActionId) => api.CurrentCastingActionId(),
            nameof(IMemApiAction.TryCancelCast) => api.TryCancelCast((ulong)args![0]!),
            nameof(IMemApiAction.PulseHotbarAction) => Void(() => api.PulseHotbarAction((uint)args![0]!)),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(spyActions);
        if (hintsOverride is not null)
            services.AddSingleton<IWorldHintsProvider>(hintsOverride);
        services.AddSingleton(new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = settings,
        });
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<AEAssist4.Framework.Services.FrameworkDispatcher>().MarkFrameworkThread();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var timeline = provider.GetRequiredService<TimelineInterpreter>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
        for (var frame = 0; frame < frameCount; frame++)
        {
            world.Advance(100);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        static object? Void(Action action) { action(); return null; }
    }

    private sealed class StubWorldHintsProvider(
        WorldSpecialMode specialMode = WorldSpecialMode.None,
        bool suppressActions = false,
        bool forceCancelCast = false,
        ulong shouldCleanseMask = 0UL,
        bool? isDashSafe = null,
        bool suppressTargetFacing = false,
        long? forbiddenDirectionsNextInMs = null) : IWorldHintsProvider
    {
        public bool IsActiveFor(in CombatFrame frame)
            => frame.Encounter is { DutyState: DutyState.InProgress, IsPvp: false };

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
            => new(
                WorldHints: new WorldHints
                {
                    IsAvailable = true,
                    ImminentSpecialMode = specialMode,
                    ShouldCleansePlayers = shouldCleanseMask != 0UL,
                    IsDashSafe = isDashSafe,
                    ForbiddenDirectionsActive = suppressTargetFacing,
                },
                ForceCancelCast: forceCancelCast,
                SuppressActions: suppressActions,
                SuppressTargetFacingActions: suppressTargetFacing,
                ShouldCleanseMask: shouldCleanseMask,
                ForbiddenDirectionsNextInMs: forbiddenDirectionsNextInMs);
    }

    private static ActionAttempt[] RunWithHints(
        SimulatedCombatWorld world,
        CombatRoutineSettings settings,
        IWorldHintsProvider hintsOverride,
        int frameCount = 10,
        Action<CombatRoutineService, int>? beforeFrame = null,
        IMemApiManualActions? manualActionsOverride = null)
    {
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton<IWorldHintsProvider>(hintsOverride);
        if (manualActionsOverride is not null)
            services.AddSingleton(manualActionsOverride);
        services.AddSingleton(new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = settings,
        });
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<AEAssist4.Framework.Services.FrameworkDispatcher>().MarkFrameworkThread();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var timeline = provider.GetRequiredService<TimelineInterpreter>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
        for (var frame = 0; frame < frameCount; frame++)
        {
            world.Advance(100);
            beforeFrame?.Invoke(routine, frame);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        return routine.Snapshot.Attempts.ToArray();
    }

    private sealed class StubManualActionCapture : IMemApiManualActions
    {
        public Func<ManualActionPress, bool>? Capture { get; private set; }
        public void SetCapture(Func<ManualActionPress, bool>? capture) => Capture = capture;
    }

    private static SimEntity CastingEnemy(ulong id, long remainingMs, float distance = 2) =>
        new(new(id, (uint)id, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 0.5f, 0,
            null, true, 100, remainingMs, true, true, false, true, 100, 100, null, null, null)
        {
            IsCastInterruptible = true
        }, "Casting enemy");

    private static SimulatedCombatWorld InterruptWorld(params SimEntity[] enemies)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Machinist, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player"), .. enemies]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, IsLevelSynced = true, SyncedLevel = 100 });
        world.DeclareRange([
            SimulatedActionSpec.Ogcd(HeadGraze, recastMs: 30_000, rangeYalms: 25) with { Level = 24 },
            SimulatedActionSpec.Ogcd(Interject, recastMs: 30_000, rangeYalms: 3) with { Level = 18 }
        ]);
        return world;
    }

    private static SimEntity OtherPlayer(ulong id, JobRole role, bool alliance = false) =>
        new(new(id, (uint)id, CombatEntityCategory.Friendly, new Vector3(5, 0, 0), 0.5f, 0,
            null, false, null, null, true, false, true, true, 0, 100, 0, 10_000, null)
        {
            IsPlayerCharacter = true, IsAllianceMember = alliance, Role = role
        }, "Other player");

    private static SimulatedCombatWorld RaiseWorld(JobId job, uint raise, uint instantStatus, params SimEntity[] extraPlayers)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = job, Level = 100, CurrentHp = 100, MaxHp = 100 });
        world.SetCurrentTarget(null);
        var tank = DeadMember(20, 2, JobRole.Tank);
        var healer = DeadMember(21, 3, JobRole.Healer);
        var damage = DeadMember(22, 4, JobRole.MagicDps);
        world.SetParty([tank, healer, damage]);
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        Assert.True(world.TryReadLiveEntity(tank.ObjectId, out var tankEntity));
        Assert.True(world.TryReadLiveEntity(healer.ObjectId, out var healerEntity));
        Assert.True(world.TryReadLiveEntity(damage.ObjectId, out var dpsEntity));
        world.SetEntities([new(player, "Player"), new(tankEntity, "Tank"), new(healerEntity, "Healer"), new(dpsEntity, "Dps"), .. extraPlayers]);
        world.DeclareRange([SimulatedActionSpec.Gcd(raise, rangeYalms: 30, castMs: 8000) with
        {
            Level = 12, ResourceCost = 2400, RequiresDeadPlayer = true, InstantCastStatus = instantStatus,
            AppliedStatuses = [new(148, 10_000)]
        }]);
        return world;

        static PartyMemberSnapshot DeadMember(ulong id, byte slot, JobRole role) =>
            new(slot, id, null, 100, 0, 100, 0, 10_000, true)
            {
                Role = role, PositionYalms = new Vector3(slot, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
            };
    }

    private static SimulatedCombatWorld TankStanceWorld(JobId job, uint actionId, uint statusId, bool inCombat)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = job, Role = JobRole.Tank, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(world.Encounter with { InCombat = inCombat, IsPvp = false });
        world.Declare(SimulatedActionSpec.Ogcd(actionId, recastMs: 2000, rangeYalms: 0) with
        {
            Level = 10,
            AppliedStatuses = [new(statusId, 60_000, Side: SimulatedStatusSide.Self)]
        });
        return world;
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, CombatRoutineSettings settings, bool paused = false,
        int frameCount = 10, Action<CombatRoutineService, int>? beforeFrame = null)
    {
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = settings,
        });
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<AEAssist4.Framework.Services.FrameworkDispatcher>().MarkFrameworkThread();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        routine.IsPaused = paused;
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var timeline = provider.GetRequiredService<TimelineInterpreter>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
        for (var frame = 0; frame < frameCount; frame++)
        {
            world.Advance(100);
            beforeFrame?.Invoke(routine, frame);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        Assert.Null(routine.Snapshot.CurrentRotationKey);
        return routine.Snapshot.Attempts.ToArray();
    }

    [Fact]
    public void MemApiDutyReportsOverWhileInsideCompletedDutyAndResetsOnExitOrWipe()
    {
        var condition = new StubDutyCondition();
        var clientState = new StubDutyClientState { TerritoryType = 1000 };
        var dutyState = new StubDutyState();
        using var duty = new MemApiDuty(condition, clientState, new MockDataManager(), new MockPartyList(new SimulatedCombatWorld()), dutyState);

        // 非副本区域与进场前均不得报告完成。
        Assert.False(duty.IsOver());

        condition.Set(ConditionFlag.BoundByDuty, true);
        Assert.False(duty.IsOver());

        // 尾王击杀完成但玩家仍在副本内（TerritoryType != 0）时，立刻报告通关。
        dutyState.RaiseCompleted(new StubDutyEventArgs());
        Assert.True(duty.IsOver());

        // 团灭、重新开始或新开场时清除完成态。
        dutyState.RaiseWiped(new StubDutyEventArgs());
        Assert.False(duty.IsOver());

        dutyState.RaiseCompleted(new StubDutyEventArgs());
        Assert.True(duty.IsOver());
        dutyState.RaiseRecommenced(new StubDutyEventArgs());
        Assert.False(duty.IsOver());

        dutyState.RaiseCompleted(new StubDutyEventArgs());
        Assert.True(duty.IsOver());
        dutyState.RaiseStarted(new StubDutyEventArgs());
        Assert.False(duty.IsOver());

        // 切图离开副本后清除完成态，回到主城不误报通关。
        dutyState.RaiseCompleted(new StubDutyEventArgs());
        Assert.True(duty.IsOver());
        condition.Set(ConditionFlag.BoundByDuty, false);
        clientState.TerritoryType = 128;
        clientState.RaiseTerritoryChanged(128);
        Assert.False(duty.IsOver());
    }

    [Fact]
    public void MemApiDutyIgnoresCompletionInPvpOrAfterDispose()
    {
        var condition = new StubDutyCondition();
        var clientState = new StubDutyClientState { TerritoryType = 1000, IsPvP = true };
        var dutyState = new StubDutyState();
        var duty = new MemApiDuty(condition, clientState, new MockDataManager(), new MockPartyList(new SimulatedCombatWorld()), dutyState);

        condition.Set(ConditionFlag.BoundByDuty, true);
        dutyState.RaiseCompleted(new StubDutyEventArgs());
        Assert.False(duty.IsOver());

        clientState.IsPvP = false;
        duty.Dispose();
        duty.Dispose();
        dutyState.RaiseCompleted(new StubDutyEventArgs());
        Assert.False(duty.IsOver());
    }

    [Fact]
    public void MemApiDutyMembersNumberFallbackTreatsFourPartyMembersAsFullParty()
    {
        var world = new SimulatedCombatWorld();
        using var duty = new MemApiDuty(
            new StubDutyCondition(),
            new StubDutyClientState { TerritoryType = 0 },
            new MockDataManager(),
            new MockPartyList(world),
            new StubDutyState());

        // IPartyList.Length 不含自己：3 名队友 -> 4 人本；4 名队友 -> 8 人本。
        world.SetParty([
            new PartyMemberSnapshot(0, 10, null, 100, 100, 100, 100, 100, false),
            new PartyMemberSnapshot(1, 11, null, 100, 100, 100, 100, 100, false),
            new PartyMemberSnapshot(2, 12, null, 100, 100, 100, 100, 100, false),
        ]);
        Assert.Equal(4, duty.DutyMembersNumber());

        world.SetParty([
            new PartyMemberSnapshot(0, 10, null, 100, 100, 100, 100, 100, false),
            new PartyMemberSnapshot(1, 11, null, 100, 100, 100, 100, 100, false),
            new PartyMemberSnapshot(2, 12, null, 100, 100, 100, 100, 100, false),
            new PartyMemberSnapshot(3, 13, null, 100, 100, 100, 100, 100, false),
        ]);
        Assert.Equal(8, duty.DutyMembersNumber());
    }

    [Fact]
    public void DisableAutoActionsInHighEndSuppressesTankStanceAntiKnockbackAndTrueNorth()
    {
        const ulong playerId = 100UL;
        const ulong enemyId = 200UL;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetCastTimeMs) => 0L,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var settings = new CombatRoutineSettings
        {
            IsEnabled = true,
            DisableAutoActionsInHighEnd = true,
            DutyMode = CombatDutyMode.Auto,
            AutoTankStance = true,
            AutoAntiKnockback = true,
            AutoTrueNorth = true,
            SecondWindHpThresholdPercent = 50,
        };
        var decision = new AEAssist4.Actions.FrameworkActionDecision(settings, actions);

        var highEndEncounter = default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsHighEndDuty = true,
        };
        var casualEncounter = highEndEncounter with { IsHighEndDuty = false };

        var tankFrame = default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = playerId,
                JobId = JobId.Paladin,
                Role = JobRole.Tank,
                Level = 100,
                CurrentHp = 100_000u,
                MaxHp = 100_000u,
                IsDead = false,
                InCombat = true,
            },
            Encounter = highEndEncounter,
        };
        var meleeFrame = default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = playerId,
                JobId = JobId.Samurai,
                Role = JobRole.MeleeDps,
                Level = 100,
                CurrentHp = 20_000u,
                MaxHp = 100_000u,
                PositionYalms = new Vector3(0f, 0f, 2f),
                HitboxRadiusYalms = 0.5f,
                IsDead = false,
                InCombat = true,
            },
            CurrentTarget = new(enemyId),
            Encounter = highEndEncounter,
            ExecutionWindow = default(ExecutionWindow) with
            {
                GcdDurationMs = 2_500L,
                GcdRemainingMs = 700L,
                RemainingWeaveCapacity = 1,
            },
            Entities = new[]
            {
                CombatRoutineServiceFixture.Friendly(playerId, 0) with { PositionYalms = new Vector3(0f, 0f, 2f), HitboxRadiusYalms = 0.5f },
                CombatRoutineServiceFixture.Enemy(enemyId, 100) with
                {
                    PositionYalms = Vector3.Zero,
                    FacingRadians = 0f,
                    HitboxRadiusYalms = 0.5f,
                    InCombat = true,
                },
            },
        };

        // 1. 高难副本（Auto 模式）下：自动盾姿、自动防击退（含 Plan A 可用性）与自动真北全部无效化；其他技能（如内丹）不受影响。
        Assert.Null(decision.SelectTankStance(in tankFrame));
        Assert.False(AEAssist4.Actions.FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in meleeFrame, settings, actions, kbRemainingSec: 2.5f));
        var highEndSelect = decision.Select(in meleeFrame, canUseOgcd: true, out _, knockbackAtMs: 12_000L);
        Assert.NotNull(highEndSelect);
        Assert.Equal(SecondWind, highEndSelect!.Value.ActionId);
        Assert.Null(decision.SelectTrueNorth(in meleeFrame, JobActionPositional.Rear, trustPlannerDirective: true));

        // 2. 日常副本（Auto 模式）下：三项全部正常触发。
        var casualTank = tankFrame with { Encounter = casualEncounter };
        var casualMelee = meleeFrame with { Encounter = casualEncounter };
        Assert.Equal(28u, decision.SelectTankStance(in casualTank)?.ActionId);
        Assert.True(AEAssist4.Actions.FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in casualMelee, settings, actions, kbRemainingSec: 2.5f));
        Assert.Equal(AEAssist4.Actions.FrameworkActionDecision.ArmsLengthId, decision.Select(in casualMelee, canUseOgcd: true, out _, knockbackAtMs: 12_000L)?.ActionId);
        Assert.Equal(JobActionPositional.TrueNorthActionId, decision.SelectTrueNorth(in casualMelee, JobActionPositional.Rear, trustPlannerDirective: true)?.ActionId);

        // 3. 手动强制高难模式：即使帧本身标记非高难也无效化。
        settings.DutyMode = CombatDutyMode.HighEnd;
        Assert.Null(decision.SelectTankStance(in casualTank));
        Assert.False(AEAssist4.Actions.FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in casualMelee, settings, actions, kbRemainingSec: 2.5f));
        Assert.Null(decision.SelectTrueNorth(in casualMelee, JobActionPositional.Rear, trustPlannerDirective: true));

        // 4. 手动强制日常模式：即使帧本身标记高难也恢复生效。
        settings.DutyMode = CombatDutyMode.Casual;
        Assert.Equal(28u, decision.SelectTankStance(in tankFrame)?.ActionId);
        Assert.True(AEAssist4.Actions.FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in meleeFrame, settings, actions, kbRemainingSec: 2.5f));
        Assert.Equal(JobActionPositional.TrueNorthActionId, decision.SelectTrueNorth(in meleeFrame, JobActionPositional.Rear, trustPlannerDirective: true)?.ActionId);
    }

    private sealed class StubDutyCondition : ICondition
    {
        private readonly HashSet<ConditionFlag> _flags = [];
        public int MaxEntries => 0;
        public nint Address => nint.Zero;
        public bool this[int flag] => _flags.Contains((ConditionFlag)flag);
        public bool this[ConditionFlag flag] => _flags.Contains(flag);
        public void Set(ConditionFlag flag, bool value) { if (value) _flags.Add(flag); else _flags.Remove(flag); }
        public IReadOnlySet<ConditionFlag> AsReadOnlySet() => _flags;
        public bool Any() => _flags.Count > 0;
        public bool Any(params ConditionFlag[] flags) => flags.Any(_flags.Contains);
        public bool AnyExcept(params ConditionFlag[] except) => _flags.Any(f => !except.Contains(f));
        public bool OnlyAny(params ConditionFlag[] other) => _flags.All(other.Contains);
        public bool EqualTo(params ConditionFlag[] other) => _flags.SetEquals(other);
        public event ICondition.ConditionChangeDelegate? ConditionChange { add { } remove { } }
    }

    private sealed class StubDutyClientState : IClientState
    {
        public bool IsLoggedIn => true;
        public uint TerritoryType { get; set; }
        public uint MapId => 0;
        public uint Instance => 0;
        public bool IsGPosing => false;
        public bool IsPvP { get; set; }
        public bool IsPvPExcludingDen => IsPvP;
        public Dalamud.Game.ClientLanguage ClientLanguage => Dalamud.Game.ClientLanguage.English;
        public event Action<Lumina.Excel.Sheets.ContentFinderCondition>? CfPop { add { } remove { } }
        public event IClientState.ClassJobChangeDelegate? ClassJobChanged { add { } remove { } }
        public event Action? EnterPvP { add { } remove { } }
        public event Action<uint>? InstanceChanged { add { } remove { } }
        public event Action? LeavePvP { add { } remove { } }
        public event IClientState.LevelChangeDelegate? LevelChanged { add { } remove { } }
        public event Action? Login { add { } remove { } }
        public event IClientState.LogoutDelegate? Logout { add { } remove { } }
        public event Action<uint>? MapIdChanged { add { } remove { } }
        public event Action<uint>? TerritoryChanged;
        public event Action<Dalamud.Game.ClientState.ZoneInitEventArgs>? ZoneInit { add { } remove { } }
        public bool IsClientIdle() => true;
        public bool IsClientIdle(out ConditionFlag blockingFlag) { blockingFlag = default; return true; }
        public void RaiseTerritoryChanged(uint territoryId) => TerritoryChanged?.Invoke(territoryId);
    }

    private sealed class StubDutyState : IDutyState
    {
        public bool IsDutyStarted => true;
        public RowRef<Lumina.Excel.Sheets.ContentFinderCondition> ContentFinderCondition => default;
        public event IDutyState.DutyStartedDelegate? DutyStarted;
        public event IDutyState.DutyWipedDelegate? DutyWiped;
        public event IDutyState.DutyRecommencedDelegate? DutyRecommenced;
        public event IDutyState.DutyCompletedDelegate? DutyCompleted;
        public void RaiseStarted(IDutyStateEventArgs args) => DutyStarted?.Invoke(args);
        public void RaiseCompleted(IDutyStateEventArgs args) => DutyCompleted?.Invoke(args);
        public void RaiseWiped(IDutyStateEventArgs args) => DutyWiped?.Invoke(args);
        public void RaiseRecommenced(IDutyStateEventArgs args) => DutyRecommenced?.Invoke(args);
    }

    private sealed class StubDutyEventArgs : IDutyStateEventArgs
    {
        public RowRef<Lumina.Excel.Sheets.TerritoryType> TerritoryType => default;
        public RowRef<Lumina.Excel.Sheets.ContentFinderCondition> ContentFinderCondition => default;
        public uint EventHandlerId => 0;
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包验证主动攻击开关，不把自身准备动作视为开怪。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class ProactiveAttackTests
{
    private const ulong Enemy = 10;

    [Theory]
    [InlineData(JobId.Astrologian, JobRole.Healer, "ast", 100)]
    [InlineData(JobId.Bard, JobRole.RangedDps, "bard", 100)]
    [InlineData(JobId.Beastmaster, JobRole.MeleeDps, "bst", 50)]
    [InlineData(JobId.BlackMage, JobRole.MagicDps, "blm", 100)]
    [InlineData(JobId.BlueMage, JobRole.MagicDps, "blu", 80)]
    [InlineData(JobId.Dancer, JobRole.RangedDps, "dnc", 100)]
    [InlineData(JobId.DarkKnight, JobRole.Tank, "drk", 100)]
    [InlineData(JobId.Dragoon, JobRole.MeleeDps, "drg", 100)]
    [InlineData(JobId.Gunbreaker, JobRole.Tank, "gnb", 100)]
    [InlineData(JobId.Machinist, JobRole.RangedDps, "mch", 100)]
    [InlineData(JobId.Monk, JobRole.MeleeDps, "mnk", 100)]
    [InlineData(JobId.Ninja, JobRole.MeleeDps, "nin", 100)]
    [InlineData(JobId.Paladin, JobRole.Tank, "pld", 100)]
    [InlineData(JobId.Pictomancer, JobRole.MagicDps, "pct", 100)]
    [InlineData(JobId.Reaper, JobRole.MeleeDps, "rpr", 100)]
    [InlineData(JobId.RedMage, JobRole.MagicDps, "rdm", 100)]
    [InlineData(JobId.Sage, JobRole.Healer, "sge", 100)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, "sam", 100)]
    [InlineData(JobId.Scholar, JobRole.Healer, "sch", 100)]
    [InlineData(JobId.Summoner, JobRole.MagicDps, "smn", 100)]
    [InlineData(JobId.Viper, JobRole.MeleeDps, "vpr", 100)]
    [InlineData(JobId.Warrior, JobRole.Tank, "war", 100)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, "whm", 100)]
    public void OnlyAttacksSelectedEnemyAfterEnabling(JobId job, JobRole role, string key, byte level)
    {
        Assert.NotNull(Run(job, role, key, level));
    }

    [Theory]
    [InlineData(JobId.Warrior, JobRole.Tank, "war", 100, 46u)]
    [InlineData(JobId.Dragoon, JobRole.MeleeDps, "drg", 100, 90u)]
    [InlineData(JobId.Monk, JobRole.MeleeDps, "mnk", 100, null)]
    [InlineData(JobId.Warrior, JobRole.Tank, "war", 5, null)]
    public void RangedFallbackRequiresReachAndUnlock(JobId job, JobRole role, string key, byte level, uint? expected)
    {
        Assert.Equal(expected, Run(job, role, key, level, distance: 12));
    }

    [Fact]
    public void RedMageUsesRiposteAtLevelOneAndWaitsForStationaryPrecastAtMaxLevel()
    {
        Assert.Equal(7504u, Run(JobId.RedMage, JobRole.MagicDps, "rdm", 1));
        Assert.Null(Run(JobId.RedMage, JobRole.MagicDps, "rdm", 100, moving: true));
    }

    [Theory]
    [InlineData(JobId.Paladin, "pld")]
    [InlineData(JobId.Warrior, "war")]
    [InlineData(JobId.Gunbreaker, "gnb")]
    [InlineData(JobId.DarkKnight, "drk")]
    public void TankDoesNotBypassDungeonAutoPull(JobId job, string key)
    {
        Assert.Null(Run(job, JobRole.Tank, key, 100, dungeon: true));
    }

    [Fact]
    public void BlueMageUsesOnlyEquippedSpells()
    {
        Assert.Equal(11385u, Run(JobId.BlueMage, JobRole.MagicDps, "blu", 80, equipped: [11385]));
        Assert.Null(Run(JobId.BlueMage, JobRole.MagicDps, "blu", 80, equipped: [11407]));
    }

    [Fact]
    public void DoesNotSwitchToCloserEnemyWhenSelectedEnemyIsTooFar()
    {
        Assert.Null(Run(JobId.Machinist, JobRole.RangedDps, "mch", 100, distance: 40));
    }

    [Theory]
    [InlineData(JobId.Warrior, "war", 100, 31u, 37u)]
    [InlineData(JobId.Paladin, "pld", 20, 9u, 15u)]
    [InlineData(JobId.DarkKnight, "drk", 20, 3617u, 3623u)]
    [InlineData(JobId.Gunbreaker, "gnb", 20, 16137u, 16139u)]
    [InlineData(JobId.Ninja, "nin", 10, 2240u, 2242u)]
    [InlineData(JobId.Dragoon, "drg", 10, 75u, 78u)]
    [InlineData(JobId.Machinist, "mch", 2, 2866u, 2868u)]
    [InlineData(JobId.Machinist, "mch", 4, 2866u, 2872u)]
    [InlineData(JobId.Dancer, "dnc", 4, 15989u, 15990u)]
    public void ChangingTargetsAfterCombatUsesTheSamePriorityAsCombat(JobId job, string key, byte level, uint first, uint next)
    {
        var role = job switch
        {
            JobId.Ninja or JobId.Dragoon => JobRole.MeleeDps,
            JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
            _ => JobRole.Tank
        };
        var normal = Run(job, role, key, level, previous: [first], inCombat: true);
        Assert.Equal(next, normal);
        Assert.Equal(normal, Run(job, role, key, level, previous: [first]));
    }

    [Fact]
    public void WarriorRefreshesTempestAfterMaimButRestartsAnExpiredCombo()
    {
        Assert.Equal(45u, Run(JobId.Warrior, JobRole.Tank, "war", 100, previous: [31, 37]));
        Assert.Equal(31u, Run(JobId.Warrior, JobRole.Tank, "war", 100, previous: [31, 37], expire: true));
    }

    private static uint? Run(JobId job, JobRole role, string key, byte level,
        float distance = 2, uint[]? equipped = null, bool moving = false, bool dungeon = false,
        uint[]? previous = null, bool inCombat = false, bool expire = false)
    {
        var world = new SimulatedCombatWorld();
        var maxLevel = job switch { JobId.BlueMage => 80, JobId.Beastmaster => 50, _ => 100 };
        world.SetPlayer(SimulatedPlayer.Default with { Job = job, Level = (byte)maxLevel, Role = role, IsMoving = moving });
        world.SetEncounter(world.Encounter with
        {
            InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null,
            IsDungeon = dungeon, IsDutyStarted = dungeon,
            IsLevelSynced = level < maxLevel, SyncedLevel = level < maxLevel ? level : null
        });
        var data = JobCatalog.For(job)!.World;
        var specs = data.ActionsForLevel(level);
        world.DeclareRange(equipped is null ? specs : specs.Where(s => equipped.Contains(s.ActionId)).ToArray());
        world.DeclareDamageModifiers([.. data.DamageModifiers]);
        if (previous is not null)
        {
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            world.SetCurrentTarget(Enemy + 1);
            world.SetEntities([Hostile(Enemy + 1, 2)]);
            foreach (var action in previous)
            {
                Assert.True(world.TryUseAction(action, AEAssist4.Framework.MemApi.NativeActionKind.Action,
                    AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy + 1)).Succeeded, world.LastFailureReason);
                world.Advance(2500);
            }
            Assert.Equal(previous[^1], world.ReadCombo()?.LastActionId);
            world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
            if (expire)
                world.Advance(30_000);
        }
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetEntities([
            new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
                0, false, false, null, null, true, false, false, false, 100, 100, 10000, 10000, null), "Player"),
            Hostile(Enemy, distance), .. (distance == 40 ? new[] { Hostile(Enemy + 1, 1) } : Array.Empty<SimEntity>())
        ]);

        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessInput());
        });
        App.Resolve<AEAssist4.Config.Configuration>().TargetSelector.Enabled = false;
        var combat = App.Resolve<ICombatRoutineService>();
        combat.IsEnabled = false;
        // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，避免误扫全部 23 个包。
        host.MockFramework.TriggerFrame();
        var manager = App.Resolve<RotationManager>();
        var folder = job + "AI";
        var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        // 直接加载本次构建的单包，避免并行分片覆盖共享测试目录。
        manager.ReloadAll([root]);
        Assert.True(manager.SelectRotationByKey($"AEAssist.ACR.{folder}::ai.{key}"));
        host.MockFramework.TriggerFrame();
        combat.IsEnabled = true;
        Assert.False(combat.IsProactiveAttackEnabled);
        for (var elapsed = 0; elapsed < 20_000; elapsed += 100)
        {
            if (elapsed == 10_000)
            {
                if (inCombat)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                else
                    combat.IsProactiveAttackEnabled = true;
            }
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            Assert.Equal(0u, world.LastFailureActionId);
            foreach (var attempt in combat.Snapshot.Attempts)
            {
                Assert.False(attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
                if (attempt.TargetObjectId == world.Player.ObjectId)
                    continue;
                Assert.True(elapsed >= 10_000);
                Assert.Equal(Enemy, attempt.TargetObjectId);
                if (attempt.State == ActionAttemptState.Confirmed)
                    return attempt.ActualId;
            }
        }
        return null;
    }

    private static SimEntity Hostile(ulong id, float distance) => new(new(id, (uint)id, CombatEntityCategory.Hostile,
        new Vector3(distance, 0, 0), 0.5f, 0, false, false, null, null, true, true, false, false,
        10_000_000, 10_000_000, 0, 0, null, IsDummy: false), "Enemy");

    // 禁用键盘和热键输入，确保攻击完全来自职业决策。
    private sealed class HeadlessInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }
}
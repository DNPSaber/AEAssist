using System.Numerics;
using AEAssist.ACR.BardAI;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人 1–99 级等级同步回退链的全链路仿真测试：确认低等级会出手、只使用当前等级已解锁的动作，
/// 并在关键等级使用对应的低级 DoT/战歌/替换战技形态。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BardLevelSyncCombatTests
{
    private const ulong DummyId = 10;
    private const string PackageFolder = "BardAI";
    private const string RotationKey = "AEAssist.ACR.BardAI::ai.bard";

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)20)]
    [InlineData((byte)30)]
    [InlineData((byte)50)]
    [InlineData((byte)70)]
    [InlineData((byte)80)]
    [InlineData((byte)90)]
    [InlineData((byte)99)]
    public void LevelSyncFallbackActsWithoutUnavailableActions(byte level)
    {
        var trace = Run(level, durationMs: 20_000, enableBurst: true);

        Assert.NotEmpty(trace);
        Assert.InRange(trace[0].Ms, 0L, 2_500L);
    }

    [Fact]
    public void Level70UsesSeventyLevelDoTsProcsAndSongs()
    {
        var trace = Run(70, durationMs: 120_000, enableBurst: true);

        Assert.Contains(trace, static x => x.Id == BardActionIds.Stormbite);
        Assert.Contains(trace, static x => x.Id == BardActionIds.CausticBite);
        Assert.Contains(trace, static x => x.Id == BardActionIds.IronJaws);
        Assert.Contains(trace, static x => x.Id == BardActionIds.HeavyShot);
        Assert.Contains(trace, static x => x.Id == BardActionIds.RefulgentArrow);
        Assert.Contains(trace, static x => x.Id == BardActionIds.WanderersMinuet);
        Assert.Contains(trace, static x => x.Id == BardActionIds.MagesBallad);
        Assert.Contains(trace, static x => x.Id == BardActionIds.ArmysPaeon);
        Assert.Contains(trace, static x => x.Id == BardActionIds.RagingStrikes);
        Assert.Contains(trace, static x => x.Id == BardActionIds.BattleVoice);
        Assert.Contains(trace, static x => x.Id == BardActionIds.EmpyrealArrow);
        Assert.Contains(trace, static x => x.Id == BardActionIds.Sidewinder);
        Assert.Contains(trace, static x => x.Id == BardActionIds.PitchPerfect);
        Assert.Contains(trace, static x => x.Id == BardActionIds.Bloodletter);

        // 70 级尚未解锁的升级形态不得被尝试。
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.BurstShot);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Shadowbite);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Ladonsbite);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.ApexArrow);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.BlastArrow);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.ResonantArrow);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.HeartbreakShot);
    }

    [Fact]
    public void Level50UsesPreSixtyFourDotsAndTwoSongs()
    {
        var trace = Run(50, durationMs: 120_000, enableBurst: true);

        Assert.Contains(trace, static x => x.Id == BardActionIds.Windbite);
        Assert.Contains(trace, static x => x.Id == BardActionIds.VenomousBite);
        Assert.Contains(trace, static x => x.Id == BardActionIds.HeavyShot);
        Assert.Contains(trace, static x => x.Id == BardActionIds.MagesBallad);
        Assert.Contains(trace, static x => x.Id == BardActionIds.ArmysPaeon);
        Assert.Contains(trace, static x => x.Id == BardActionIds.RagingStrikes);
        Assert.Contains(trace, static x => x.Id == BardActionIds.BattleVoice);
        Assert.Contains(trace, static x => x.Id == BardActionIds.Bloodletter);

        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Stormbite);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.CausticBite);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.IronJaws);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.WanderersMinuet);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.PitchPerfect);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.RefulgentArrow);
    }

    [Fact]
    public void Level30UsesWindbiteAndBalladOnly()
    {
        var trace = Run(30, durationMs: 120_000, enableBurst: true);

        Assert.Contains(trace, static x => x.Id == BardActionIds.Windbite);
        Assert.Contains(trace, static x => x.Id == BardActionIds.VenomousBite);
        Assert.Contains(trace, static x => x.Id == BardActionIds.HeavyShot);
        Assert.Contains(trace, static x => x.Id == BardActionIds.MagesBallad);

        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.ArmysPaeon);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.WanderersMinuet);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.BattleVoice);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Barrage);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Stormbite);
    }

    [Fact]
    public void Level80UsesApexAndBurstShot()
    {
        var trace = Run(80, durationMs: 180_000, enableBurst: true);

        Assert.Contains(trace, static x => x.Id == BardActionIds.BurstShot);
        Assert.Contains(trace, static x => x.Id == BardActionIds.ApexArrow);
        Assert.Contains(trace, static x => x.Id == BardActionIds.Bloodletter);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.HeartbreakShot);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.ResonantArrow);
    }

    [Fact]
    public void Level90UsesBlastArrowAndRadiantFinale()
    {
        var trace = Run(90, durationMs: 180_000, enableBurst: true);

        Assert.Contains(trace, static x => x.Id == BardActionIds.ApexArrow);
        Assert.Contains(trace, static x => x.Id == BardActionIds.BlastArrow);
        Assert.Contains(trace, static x => x.Id == BardActionIds.RadiantFinale);

        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.ResonantArrow);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.RadiantEncore);
    }

    [Fact]
    public void Level30AoePackUsesQuickNock()
    {
        var trace = Run(30, durationMs: 60_000, enableBurst: true,
            prepare: static world => world.SetEntities(Pack(3)));

        Assert.Contains(trace, static x => x.Id == BardActionIds.QuickNock);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Ladonsbite);
        Assert.DoesNotContain(trace, static x => x.Id == BardActionIds.Shadowbite);
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] Run(
        byte level,
        int durationMs,
        bool enableBurst,
        Action<SimulatedCombatWorld>? prepare = null,
        int stepMs = 100)
    {
        var world = new SimulatedCombatWorld();
        Seed(world, level);
        prepare?.Invoke(world);

        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });

        try
        {
            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;

            var targetSettings = config.TargetSelector;
            targetSettings.Enabled = false;
            targetSettings.PrioritizeAttackMarkers = false;
            targetSettings.KeepCurrentTarget = false;
            targetSettings.ExcludeTrainingDummies = false;
            targetSettings.Priority = TargetSelectorPriority.Nearest;

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = enableBurst;
            combat.IsAoeEnabled = true;
            // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，再直接加载构建产物单包。
            host.MockFramework.TriggerFrame();

            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
            manager.ReloadAll([root]);
            Assert.True(manager.SelectRotationByKey(RotationKey));
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var trace = new List<(long, uint, SimulatedActionKind)>();
            var recorded = 0;
            var hasPending = false;
            for (var elapsed = 0; elapsed < durationMs; elapsed += stepMs)
            {
                RecordAction();
                world.Advance(stepMs);
                var hadPending = hasPending;
                var beforeRequests = world.ActionRequests;
                var beforeTarget = world.CurrentTargetObjectId;
                host.MockFramework.TriggerFrame();
                RecordAction();
                if (hadPending
                    || world.ActionRequests != beforeRequests
                    || world.LastFailureActionId != 0
                    || world.CurrentTargetObjectId != beforeTarget)
                {
                    host.MockFramework.TriggerFrame();
                    RecordAction();
                    hasPending = HasSubmittedAttempt(combat.Snapshot.Attempts);
                }
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                static x => x.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return trace.ToArray();

            void RecordAction()
            {
                if (world.ActionRequests == recorded)
                    return;
                Assert.Equal(recorded + 1, world.ActionRequests);
                recorded = world.ActionRequests;
                var actionId = world.LastSuccessfulActionId;
                Assert.True(world.IsDeclared(actionId, out var kind));
                trace.Add((world.MonotonicTimeMs, actionId, kind));
            }
        }
        finally
        {
            core.Dispose();
        }
    }

    private static bool HasSubmittedAttempt(IReadOnlyList<ActionAttempt> attempts)
    {
        for (var i = attempts.Count - 1; i >= 0; i--)
        {
            if (attempts[i].State == ActionAttemptState.Submitted)
                return true;
        }
        return false;
    }

    private static void Seed(SimulatedCombatWorld world, byte level)
    {
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = level, Role = JobRole.RangedDps });
        world.SetCurrentTarget(DummyId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, DummyId, CombatEntityCategory.Hostile);
        world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3))]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);
    }

    private static SimEntity PlayerEntity() => new(new EntitySnapshot(
        SimulatedPlayer.Default.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
        false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer");

    private static SimEntity EnemyEntity(ulong id, Vector3 position) => new(new EntitySnapshot(
        id, (uint)id, CombatEntityCategory.Hostile, position, 0.5f, 0,
        false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Training Dummy");

    private static SimEntity[] Pack(int count) =>
        [PlayerEntity(), .. Enumerable.Range(0, count).Select(static i =>
            EnemyEntity(DummyId + (ulong)i, new Vector3(i % 2, 0, 3f + i * 0.2f)))];

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }
}

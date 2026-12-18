using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 武士纯优先级策略无头基准回归测试：覆盖木桩（reactive）、林德沃姆（timeline）、
/// M1S（timeline）与 M2S 双目标（timeline）四类代表性战斗，检验 rPPS、团辅窗占比、
/// 爆发技能团辅对齐率、风月/风花/彼岸花覆盖率及零失败动作下限。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
[Trait("suite", "slow")]
public sealed class SamuraiStrategyBenchmarkTests
{
    // 按仅必暴后的同场景分数重标 rPPS 下限，向上取整到 5，保留原门槛的相对约束。
    private const double Free390MinimumRatedPotencyPerSec = 460.0;
    private const double LindwurmMinimumRatedPotencyPerSec = 465.0;
    private const double M1SMinimumRatedPotencyPerSec = 465.0;

    private const ulong DummyId = 10;
    private const long StepMs = 100;
    private const string RotationKey = "AEAssist.ACR.SamuraiAI::ai.sam";
    private const uint HiganbanaStatus = 1228;
    private const uint FugetsuStatus = 1298;
    private const uint FukaStatus = 1299;
    private const uint SeneiId = 16481;
    private const uint OgiNamikiriId = 25781;
    private const uint KaeshiNamikiriId = 25782;
    private const uint ZanshinId = 36964;
    private const uint TendoSetsugekkaId = 36966;
    private const uint TendoKaeshiSetsugekkaId = 36968;

    private static readonly ulong PlayerObjectId = SimulatedPlayer.Default.ObjectId;
    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    static SamuraiStrategyBenchmarkTests()
    {
        var schedulesDir = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules");
        FightSchedules.LoadDirectory(schedulesDir);
    }

    [Fact]
    public void Free390ReactiveAlignsBurstAndMaintainsBuffsAndDot()
    {
        var result = RunScenario("free", useTimeline: false, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.FugetsuUptime >= 0.99, $"Expected FugetsuUptime >= 0.99, actual {result.FugetsuUptime:P2}.");
        Assert.True(result.FukaUptime >= 0.99, $"Expected FukaUptime >= 0.99, actual {result.FukaUptime:P2}.");
        Assert.True(result.HiganbanaUptime >= 0.91, $"Expected HiganbanaUptime >= 0.91, actual {result.HiganbanaUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= Free390MinimumRatedPotencyPerSec,
            $"Expected rPPS >= {Free390MinimumRatedPotencyPerSec:F1}, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.27, $"Expected SupportBuffShare >= 0.27, actual {result.SupportBuffShare:P2}.");
    }

    [Fact]
    public void LindwurmTimelineAlignsBurstAndFollowUps()
    {
        var result = RunScenario("lindwurm", useTimeline: true, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.FugetsuUptime >= 0.99, $"Expected FugetsuUptime >= 0.99, actual {result.FugetsuUptime:P2}.");
        Assert.True(result.FukaUptime >= 0.99, $"Expected FukaUptime >= 0.99, actual {result.FukaUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= LindwurmMinimumRatedPotencyPerSec,
            $"Expected rPPS >= {LindwurmMinimumRatedPotencyPerSec:F1}, actual {result.RatedPotencyPerSec:F2}.");
        // 零取模时间轴权威且 SimulatedPartySpec.Default 无真实团辅状态下的团辅占比基线。
        Assert.True(result.SupportBuffShare >= 0.31, $"Expected SupportBuffShare >= 0.31, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.BurstInSuppRatio >= 0.56, $"Expected BurstInSuppRatio >= 0.56, actual {result.BurstInSuppRatio:P1}.");
    }

    [Fact]
    public void M1STimelineMaintainsBuffsAndBurstAlignment()
    {
        var result = RunScenario("m1s", useTimeline: true, durationMs: 515_900, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.FugetsuUptime >= 0.99, $"Expected FugetsuUptime >= 0.99, actual {result.FugetsuUptime:P2}.");
        Assert.True(result.FukaUptime >= 0.99, $"Expected FukaUptime >= 0.99, actual {result.FukaUptime:P2}.");
        Assert.True(result.HiganbanaUptime >= 0.88, $"Expected HiganbanaUptime >= 0.88, actual {result.HiganbanaUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= M1SMinimumRatedPotencyPerSec,
            $"Expected rPPS >= {M1SMinimumRatedPotencyPerSec:F1}, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.29, $"Expected SupportBuffShare >= 0.29, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.BurstInSuppRatio >= 0.60, $"Expected BurstInSuppRatio >= 0.60, actual {result.BurstInSuppRatio:P1}.");
    }

    [Fact]
    public void M2STwoTargetTimelinePreservesBaselineUptimeAndContribution()
    {
        var result = RunScenario("m2s", useTimeline: true, durationMs: 573_300, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.FugetsuUptime >= 0.84, $"Expected FugetsuUptime >= 0.84, actual {result.FugetsuUptime:P2}.");
        Assert.True(result.FukaUptime >= 0.78, $"Expected FukaUptime >= 0.78, actual {result.FukaUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 250.0, $"Expected rPPS >= 250.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.14, $"Expected SupportBuffShare >= 0.14, actual {result.SupportBuffShare:P2}.");
    }

    private static ScenarioBenchmarkMetrics RunScenario(string scheduleName, bool useTimeline, long durationMs, ulong seed)
    {
        var schedule = FightSchedules.Resolve(scheduleName);
        var timelineForAcr = useTimeline ? schedule.Timeline : null;
        var jobDefinition = JobCatalog.For(JobId.Samurai)!;

        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(seed);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Samurai, Level = 100, Role = JobRole.MeleeDps });
        world.SetCombatStats(RealisticLevel100Stats);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(jobDefinition.World.ActionsForLevel(100));
        world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
        world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
        world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
        world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
        world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
        world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
        if (jobDefinition.World.Potion is { } potion)
            world.Declare(potion);

        world.SetGauge(jobDefinition.World.CreateGaugeModel().GetPayload());
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });

        var party = BuildParty();
        world.SetParty(party);

        if (schedule.Timeline.Targets.Count > 0)
        {
            world.SetEntities([new SimEntity(BuildPlayerSnapshot(world.Player), "SimPlayer"), .. BuildPartyEntities(party)]);
            world.SetSchedule(schedule);
            if (world.CurrentTargetObjectId is { } initialTarget)
                world.SetUserTargetObservation(TargetObservationOrigin.User, initialTarget, CombatEntityCategory.Hostile);
        }
        else
        {
            world.SetEntities([new SimEntity(BuildPlayerSnapshot(world.Player), "SimPlayer"), BuildDummyHostile(), .. BuildPartyEntities(party)]);
            world.SetCurrentTarget(DummyId);
            world.SetUserTargetObservation(TargetObservationOrigin.User, DummyId, CombatEntityCategory.Hostile);
            world.SetSchedule(schedule);
        }

        var hasScheduleTimeline = schedule.LengthMs > 0
            || schedule.Segments.Count > 0
            || schedule.Timeline.Targets.Count > 0;

        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            for (var i = overrides.Count - 1; i >= 0; i--)
            {
                if (overrides[i].ServiceType == typeof(ICombatTimeline))
                    overrides.RemoveAt(i);
            }
            overrides.AddSingleton<ICombatTimeline>(new StaticCombatTimeline(timelineForAcr));
        });

        try
        {
            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.TargetSelector.Enabled = false;
            config.TargetSelector.KeepCurrentTarget = false;
            config.TargetSelector.ExcludeTrainingDummies = false;

            var manager = App.Resolve<RotationManager>();
            SamuraiCombatRunTests.InstallBuiltSamuraiPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var uptimeSamples = 0;
            var fugetsuActive = 0;
            var fukaActive = 0;
            var higanbanaActive = 0;

            for (long elapsed = 0; elapsed < durationMs; elapsed += StepMs)
            {
                if (world.CurrentTargetObjectId is { } tid)
                    world.SetUserTargetObservation(TargetObservationOrigin.User, tid, CombatEntityCategory.Hostile);

                world.Advance(StepMs);
                if (!hasScheduleTimeline)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                for (var eval = 0; eval < 2; eval++)
                    host.MockFramework.TriggerFrame();

                var isIdle = world.IsPlayerActionLocked || world.CurrentWindow.HasFlag(FightWindow.Untargetable);
                if (!isIdle && !world.IsPlayerDead && world.CombatElapsedMs > 12_000)
                {
                    uptimeSamples++;
                    if (world.TryGetStatus(FugetsuStatus, (uint)PlayerObjectId, out _))
                        fugetsuActive++;
                    if (world.TryGetStatus(FukaStatus, (uint)PlayerObjectId, out _))
                        fukaActive++;
                    if (world.CurrentTargetObjectId is { } activeTarget
                        && world.TryGetStatus(HiganbanaStatus, (uint)activeTarget, out _))
                    {
                        higanbanaActive++;
                    }
                }
            }

            var failedActions = world.LastFailureActionId != 0 ? 1 : 0;
            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            int burstSupp = 0, burstTot = 0;
            foreach (var (at, id) in world.UseLog)
            {
                if (id is SeneiId or OgiNamikiriId or KaeshiNamikiriId or ZanshinId
                    or TendoSetsugekkaId or TendoKaeshiSetsugekkaId)
                {
                    burstTot++;
                    if (InSupport(at))
                        burstSupp++;
                }
            }

            var activeSec = Math.Max(1.0, world.ActiveMs / 1000.0);
            return new ScenarioBenchmarkMetrics(
                RatedPotencyPerSec: world.TotalRatedPotency / activeSec,
                SupportBuffShare: world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0,
                BurstInSuppRatio: burstTot > 0 ? (double)burstSupp / burstTot : 0,
                FugetsuUptime: uptimeSamples > 0 ? (double)fugetsuActive / uptimeSamples : 1.0,
                FukaUptime: uptimeSamples > 0 ? (double)fukaActive / uptimeSamples : 1.0,
                HiganbanaUptime: uptimeSamples > 0 ? (double)higanbanaActive / uptimeSamples : 1.0,
                FailedActions: failedActions);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static bool InSupport(long atMs)
    {
        var spec = SimulatedPartySpec.Default;
        var phase = atMs % spec.CycleMs;
        return phase >= spec.SupportStartMs && phase < spec.SupportStartMs + spec.SupportDurationMs;
    }

    private static EntitySnapshot BuildPlayerSnapshot(SimulatedPlayer player) =>
        new(
            player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
            false, false, null, null, true, false, false, false,
            player.CurrentHp, player.MaxHp, 10_000, 10_000, null)
        {
            Role = player.Role,
            IsPlayerCharacter = true,
        };

    private static SimEntity BuildDummyHostile() =>
        new(new EntitySnapshot(
            DummyId, (uint)DummyId, CombatEntityCategory.Hostile, new Vector3(0, 0, 3f), 0.5f, 0f,
            false, false, null, null, true, true, false, true,
            10_000_000, 10_000_000, 0, 0, PlayerObjectId, IsDummy: true), "Training Dummy");

    private static PartyMemberSnapshot[] BuildParty() =>
    [
        new(1, PlayerObjectId, JobId.Samurai, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
        new(2, 1002, JobId.WhiteMage, 100, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer },
        new(3, 1003, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(4, 1004, JobId.Warrior, 100, 120_000, 120_000, 10_000, 10_000, false) { Role = JobRole.Tank },
    ];

    private static SimEntity[] BuildPartyEntities(PartyMemberSnapshot[] party)
    {
        var list = new List<SimEntity>(party.Length);
        foreach (var member in party)
        {
            if (member.ObjectId == PlayerObjectId)
                continue;
            list.Add(new SimEntity(
                new EntitySnapshot(
                    member.ObjectId, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                    null, null, null, null, true, false, false, true,
                    member.CurrentHp, member.MaxHp, member.CurrentMp, member.MaxMp, null)
                {
                    Role = member.Role,
                    IsPlayerCharacter = true,
                },
                $"Party{member.Slot}"));
        }

        return [.. list];
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private readonly record struct ScenarioBenchmarkMetrics(
        double RatedPotencyPerSec,
        double SupportBuffShare,
        double BurstInSuppRatio,
        double FugetsuUptime,
        double FukaUptime,
        double HiganbanaUptime,
        int FailedActions);
}

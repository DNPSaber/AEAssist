using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 绘灵法师纯优先级策略无头基准回归测试：覆盖免费木桩（reactive）、林德沃姆（timeline）、
/// M1S（timeline）与 M2S 双目标（timeline）四类代表性战斗，检验 rPPS、团辅占比、
/// 星空平均 GCD、生物构想溢出及零预备浪费下限。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
[Trait("suite", "slow")]
public sealed class PictomancerStrategyBenchmarkTests
{
    private const ulong DummyId = 10;
    private const long StepMs = 100;
    private const string PackageFolder = "PictomancerAI";
    private const string RotationKey = "AEAssist.ACR.PictomancerAI::ai.pct";
    private static readonly ulong PlayerObjectId = SimulatedPlayer.Default.ObjectId;
    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    static PictomancerStrategyBenchmarkTests()
    {
        var schedulesDir = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules");
        FightSchedules.LoadDirectory(schedulesDir);
    }

    [Fact]
    public void Free390ReactiveAchievesHighRPpsAndNineGcdStarryWindows()
    {
        var result = RunScenario("free", useTimeline: false, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ExpiredProcs);
        Assert.True(result.LivingMuseOvercapMs <= 2_000, $"Expected LivingMuseOvercapMs <= 2000, actual {result.LivingMuseOvercapMs}.");
        Assert.True(result.RatedPotencyPerSec >= 350.0, $"Expected rPPS >= 350.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.34, $"Expected SupportBuffShare >= 0.34, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.StarryAvgGcds >= 8.5, $"Expected StarryAvgGcds >= 8.5, actual {result.StarryAvgGcds:F2}.");
    }

    [Fact]
    public void LindwurmTimelineMaintainsHighRPpsAndZeroProcWaste()
    {
        var result = RunScenario("lindwurm", useTimeline: true, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ExpiredProcs);
        Assert.True(result.LivingMuseOvercapMs <= 2_000, $"Expected LivingMuseOvercapMs <= 2000, actual {result.LivingMuseOvercapMs}.");
        Assert.True(result.RatedPotencyPerSec >= 362.0, $"Expected rPPS >= 362.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.34, $"Expected SupportBuffShare >= 0.34, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.StarryAvgGcds >= 8.5, $"Expected StarryAvgGcds >= 8.5, actual {result.StarryAvgGcds:F2}.");
    }

    [Fact]
    public void M1STimelineMaximizesStarryGcdsAndSupportAlignment()
    {
        var result = RunScenario("m1s", useTimeline: true, durationMs: 515_900, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ExpiredProcs);
        Assert.True(result.LivingMuseOvercapMs <= 2_000, $"Expected LivingMuseOvercapMs <= 2000, actual {result.LivingMuseOvercapMs}.");
        Assert.True(result.RatedPotencyPerSec >= 350.0, $"Expected rPPS >= 350.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.34, $"Expected SupportBuffShare >= 0.34, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.StarryAvgGcds >= 8.8, $"Expected StarryAvgGcds >= 8.8, actual {result.StarryAvgGcds:F2}.");
    }

    [Fact]
    public void M2STwoTargetTimelineLeveragesCleaveAndControlsOvercap()
    {
        var result = RunScenario("m2s", useTimeline: true, durationMs: 573_300, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ExpiredProcs);
        Assert.True(result.LivingMuseOvercapMs <= 5_000, $"Expected LivingMuseOvercapMs <= 5000, actual {result.LivingMuseOvercapMs}.");
        Assert.True(result.RatedPotencyPerSec >= 342.0, $"Expected rPPS >= 342.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.StarryAvgGcds >= 8.5, $"Expected StarryAvgGcds >= 8.5, actual {result.StarryAvgGcds:F2}.");
    }

    private static ScenarioBenchmarkMetrics RunScenario(string scheduleName, bool useTimeline, long durationMs, ulong seed)
    {
        var schedule = FightSchedules.Resolve(scheduleName);
        var timelineForAcr = useTimeline ? schedule.Timeline : null;

        var jobDefinition = JobCatalog.For(JobId.Pictomancer)
            ?? throw new InvalidOperationException("Pictomancer job definition is missing.");

        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(seed);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pictomancer, Level = 100, Role = JobRole.MagicDps });
        world.SetCombatStats(RealisticLevel100Stats);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(jobDefinition.World.ActionsForLevel(100));
        world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
        world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
        world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
        world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
        world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
        world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
        world.SetGauge(new JobGaugePayload
        {
            Kind = JobGaugeKind.Pictomancer,
            SchemaVersion = 1,
            Pictomancer = new PictomancerGauge(
                0,
                0,
                PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                PictomancerCreatureFlags.None)
        });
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
            PackageSessionTests.TestPackage.FromPictomancer().InstallInto(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var failedActions = 0;
            var sawWorldFailure = false;
            long activeMs = 0;
            long livingMuseOvercapMs = 0;
            var expiredProcs = 0;
            var prevPrism = false;
            var prevRainbow = false;
            var prevSubtractive = false;
            var prevMonochrome = false;
            var lastUseIdx = 0;

            for (long elapsed = 0; elapsed < durationMs; elapsed += StepMs)
            {
                if (world.CurrentTargetObjectId is { } tid)
                    world.SetUserTargetObservation(TargetObservationOrigin.User, tid, CombatEntityCategory.Hostile);

                world.Advance(StepMs);
                if (!hasScheduleTimeline)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                for (var eval = 0; eval < 2; eval++)
                    host.MockFramework.TriggerFrame();

                if (world.LastFailureActionId != 0 && !sawWorldFailure)
                {
                    sawWorldFailure = true;
                    failedActions++;
                }

                var isDead = world.IsPlayerDead;
                var isIdle = world.IsPlayerActionLocked || world.CurrentWindow.HasFlag(FightWindow.Untargetable);
                if (!isIdle)
                    activeMs += StepMs;

                var frame = combat.Snapshot.LastFrame;
                if (!isIdle && (IsMaxCharges(frame, 34670) || IsMaxCharges(frame, 34671)
                    || IsMaxCharges(frame, 34672) || IsMaxCharges(frame, 34673)))
                    livingMuseOvercapMs += StepMs;

                var castInStep = new HashSet<uint>();
                while (lastUseIdx < world.UseLog.Count)
                    castInStep.Add(world.UseLog[lastUseIdx++].ActionId);

                var nowPrism = !isDead && world.TryGetStatus(PrismReady, (uint)PlayerObjectId, out _);
                var nowRainbow = !isDead && world.TryGetStatus(RainbowReady, (uint)PlayerObjectId, out _);
                var nowSub = !isDead && world.TryGetStatus(Subtractive, (uint)PlayerObjectId, out _);
                var nowMono = !isDead && world.TryGetStatus(Monochrome, (uint)PlayerObjectId, out _);
                if (!isDead)
                {
                    if (prevPrism && !nowPrism && !castInStep.Contains(34681)) expiredProcs++;
                    if (prevRainbow && !nowRainbow && !castInStep.Contains(34688)) expiredProcs++;
                    if (prevSubtractive && !nowSub && !(castInStep.Contains(34653) || castInStep.Contains(34654)
                        || castInStep.Contains(34655) || castInStep.Contains(34659) || castInStep.Contains(34660)
                        || castInStep.Contains(34661))) expiredProcs++;
                    if (prevMonochrome && !nowMono && !castInStep.Contains(34663)) expiredProcs++;
                }

                prevPrism = nowPrism;
                prevRainbow = nowRainbow;
                prevSubtractive = nowSub;
                prevMonochrome = nowMono;
            }

            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            var effectiveActiveMs = Math.Max(1L, activeMs);
            var rPps = world.TotalRatedPotency / (effectiveActiveMs / 1000.0);
            var supportShare = world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0;

            var starryStarts = new List<long>();
            foreach (var (at, id) in world.UseLog)
            {
                if (id == 34675)
                    starryStarts.Add(at);
            }

            var starryGcds = new List<int>(starryStarts.Count);
            foreach (var st in starryStarts)
            {
                var cnt = 0;
                foreach (var (at, id) in world.UseLog)
                {
                    if (at > st && at <= st + 20_500 && id is (>= 34650 and <= 34663) or (>= 34678 and <= 34681) or 34688)
                        cnt++;
                }

                starryGcds.Add(cnt);
            }

            return new ScenarioBenchmarkMetrics(
                rPps,
                supportShare,
                starryGcds.Count > 0 ? starryGcds.Average() : 0,
                livingMuseOvercapMs,
                expiredProcs,
                failedActions);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static bool IsMaxCharges(ICombatFrame frame, uint actionId)
    {
        foreach (ref readonly var state in frame.ActionStates.Span)
        {
            if (state.CanonicalId == actionId)
                return state.IsUnlocked == true && state.CurrentCharges is { } cur && state.MaximumCharges is { } max && cur >= max;
        }

        return false;
    }

    private static EntitySnapshot BuildPlayerSnapshot(SimulatedPlayer player) =>
        new(
            player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
            false, false, null, null, true, false, false, false,
            player.CurrentHp, player.MaxHp, 10_000, 10_000, null)
        {
            Role = player.Role,
            IsPlayerCharacter = true
        };

    private static SimEntity BuildDummyHostile() =>
        new(new EntitySnapshot(
            DummyId, (uint)DummyId, CombatEntityCategory.Hostile, new Vector3(0, 0, 3f), 0.5f, 0f,
            false, false, null, null, true, true, false, true,
            10_000_000, 10_000_000, 0, 0, null, IsDummy: true), "Dummy0");

    private static PartyMemberSnapshot[] BuildParty() =>
    [
        new(1, PlayerObjectId, JobId.Pictomancer, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MagicDps },
        new(2, 1002, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank },
        new(3, 1003, JobId.WhiteMage, 100, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer },
        new(4, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(5, 1005, JobId.Dragoon, 100, 105_000, 105_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps }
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
                    IsPlayerCharacter = true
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
        double StarryAvgGcds,
        long LivingMuseOvercapMs,
        int ExpiredProcs,
        int FailedActions);
}

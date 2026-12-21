using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Sage;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 贤者纯优先级策略无头基准回归测试：覆盖木桩（reactive）、林德沃姆（timeline）、
/// M1S（timeline）与 M2S 双目标（timeline）四类代表性战斗，检验 rPPS、团辅占比、
/// 发炎 III 与心神风息入团辅率、均衡注药 III 覆盖率、蛇胆防溢出与零失败动作。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
[Trait("suite", "slow")]
public sealed class SageStrategyBenchmarkTests
{
    private const ulong DummyId = 10;
    private const long StepMs = 100;
    private const string PackageFolder = "SageAI";
    private const string RotationKey = "AEAssist.ACR.SageAI::ai.sge";
    private static readonly ulong PlayerObjectId = SimulatedPlayer.Default.ObjectId;
    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    static SageStrategyBenchmarkTests()
    {
        var schedulesDir = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules");
        FightSchedules.LoadDirectory(schedulesDir);
    }

    [Fact]
    public void Free390ReactiveAlignsPhlegmaAndMaintainsDotUptime()
    {
        var result = RunScenario("free", useTimeline: false, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.AddersgallOvercapMs <= 5_000, $"Expected AddersgallOvercapMs <= 5000, actual {result.AddersgallOvercapMs}.");
        Assert.True(result.DotUptime >= 0.96, $"Expected DotUptime >= 0.96, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 195.0, $"Expected rPPS >= 195.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.25, $"Expected SupportBuffShare >= 0.25, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.PhlegmaInSupportRatio >= 0.45, $"Expected PhlegmaInSupport >= 0.45, actual {result.PhlegmaInSupportRatio:P1}.");
        Assert.True(result.PsycheInSupportRatio >= 0.50, $"Expected PsycheInSupport >= 0.50, actual {result.PsycheInSupportRatio:P1}.");
    }

    [Fact]
    public void LindwurmTimelineAlignsPsycheAndSkipsDowntimeWaste()
    {
        var result = RunScenario("lindwurm", useTimeline: true, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.AddersgallOvercapMs <= 5_000, $"Expected AddersgallOvercapMs <= 5000, actual {result.AddersgallOvercapMs}.");
        Assert.True(result.DotUptime >= 0.94, $"Expected DotUptime >= 0.94, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 198.0, $"Expected rPPS >= 198.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.24, $"Expected SupportBuffShare >= 0.24, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.PhlegmaInSupportRatio >= 0.40, $"Expected PhlegmaInSupport >= 0.40, actual {result.PhlegmaInSupportRatio:P1}.");
        Assert.True(result.PsycheInSupportRatio >= 0.50, $"Expected PsycheInSupport >= 0.50, actual {result.PsycheInSupportRatio:P1}.");
    }

    [Fact]
    public void M1STimelineMaintainsUptimeAndBurstAlignment()
    {
        var result = RunScenario("m1s", useTimeline: true, durationMs: 515_900, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.AddersgallOvercapMs <= 5_000, $"Expected AddersgallOvercapMs <= 5000, actual {result.AddersgallOvercapMs}.");
        Assert.True(result.DotUptime >= 0.95, $"Expected DotUptime >= 0.95, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 188.0, $"Expected rPPS >= 188.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.25, $"Expected SupportBuffShare >= 0.25, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.PhlegmaInSupportRatio >= 0.50, $"Expected PhlegmaInSupport >= 0.50, actual {result.PhlegmaInSupportRatio:P1}.");
        Assert.True(result.PsycheInSupportRatio >= 0.50, $"Expected PsycheInSupport >= 0.50, actual {result.PsycheInSupportRatio:P1}.");
    }

    [Fact]
    public void M2STwoTargetTimelineMultiDotsAndControlsAddersgall()
    {
        var result = RunScenario("m2s", useTimeline: true, durationMs: 573_300, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.AddersgallOvercapMs <= 5_000, $"Expected AddersgallOvercapMs <= 5000, actual {result.AddersgallOvercapMs}.");
        Assert.True(result.DotUptime >= 0.90, $"Expected DotUptime >= 0.90, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 194.0, $"Expected rPPS >= 194.0, actual {result.RatedPotencyPerSec:F2}.");
    }

    private static ScenarioBenchmarkMetrics RunScenario(string scheduleName, bool useTimeline, long durationMs, ulong seed)
    {

        var schedule = FightSchedules.Resolve(scheduleName);
        var timelineForAcr = useTimeline ? schedule.Timeline : null;
        var jobDefinition = JobCatalog.For(JobId.Sage)!;

        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(seed);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Sage, Level = 100, Role = JobRole.Healer });
        world.SetCombatStats(RealisticLevel100Stats);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(jobDefinition.World.ActionsForLevel(100));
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
            InstallSagePackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var sawFirstDot = false;
            var dotSamples = 0;
            var dotActiveSamples = 0;
            long addersgallOvercapMs = 0;

            for (long elapsed = 0; elapsed < durationMs; elapsed += StepMs)
            {
                if (world.CurrentTargetObjectId is { } tid)
                    world.SetUserTargetObservation(TargetObservationOrigin.User, tid, CombatEntityCategory.Hostile);

                world.Advance(StepMs);
                if (!hasScheduleTimeline)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                for (var eval = 0; eval < 2; eval++)
                    host.MockFramework.TriggerFrame();

                var isDead = world.IsPlayerDead;
                var isIdle = world.IsPlayerActionLocked || world.CurrentWindow.HasFlag(FightWindow.Untargetable);
                var currentTargetId = world.CurrentTargetObjectId ?? 0UL;
                var targetTargetable = currentTargetId != 0
                    && world.TryGetEntity(currentTargetId, out var targetEnt)
                    && targetEnt.Snapshot.IsTargetable == true;

                if (!isIdle && world.TryReadGauge(out var gauge)
                    && gauge.Kind == JobGaugeKind.Sage
                    && gauge.Sage is { Addersgall: >= SageJobFacts.AddersgallCap })
                {
                    addersgallOvercapMs += StepMs;
                }

                var hasDot = currentTargetId != 0 && world.TryGetStatus(SageJobFacts.EukrasianDosisIIIStatus, (uint)currentTargetId, out _);
                if (hasDot)
                    sawFirstDot = true;
                if (sawFirstDot && targetTargetable && !isDead)
                {
                    dotSamples++;
                    if (hasDot)
                        dotActiveSamples++;
                }
            }

            var failedActions = world.LastFailureActionId != 0 ? 1 : 0;
            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            static bool InSupport(long atMs)
            {
                var spec = SimulatedPartySpec.Default;
                var phase = atMs % spec.CycleMs;
                return phase >= spec.SupportStartMs && phase < spec.SupportStartMs + spec.SupportDurationMs;
            }

            int phlegmaSupp = 0, phlegmaTot = 0, psycheSupp = 0, psycheTot = 0;
            foreach (var (atMs, actionId) in world.UseLog)
            {
                var inSupport = InSupport(atMs);
                if (actionId == 24313u)
                {
                    phlegmaTot++;
                    if (inSupport) phlegmaSupp++;
                }
                else if (actionId == 37033u)
                {
                    psycheTot++;
                    if (inSupport) psycheSupp++;
                }
            }

            var activeSec = Math.Max(1.0, world.ActiveMs / 1000.0);
            return new ScenarioBenchmarkMetrics(
                RatedPotencyPerSec: world.TotalRatedPotency / activeSec,
                SupportBuffShare: world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0,
                PhlegmaInSupportRatio: phlegmaTot > 0 ? (double)phlegmaSupp / phlegmaTot : 0,
                PsycheInSupportRatio: psycheTot > 0 ? (double)psycheSupp / psycheTot : 0,
                DotUptime: dotSamples > 0 ? (double)dotActiveSamples / dotSamples : 1.0,
                AddersgallOvercapMs: addersgallOvercapMs,
                FailedActions: failedActions);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static void InstallSagePackage(string acrRootDirectory)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        if (!File.Exists(Path.Combine(sourceRoot, "SageAI.dll")))
            throw new FileNotFoundException($"The built package '{PackageFolder}' was not found.", Path.Combine(sourceRoot, "SageAI.dll"));

        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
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
        new(1, PlayerObjectId, JobId.Sage, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.Healer },
        new(2, 1002, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank },
        new(3, 1003, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(4, 1004, JobId.Dragoon, 100, 105_000, 105_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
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

    /// <summary>离线基准不读取键盘输入。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }

    /// <summary>向测试注入静态时间轴。</summary>
    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private readonly record struct ScenarioBenchmarkMetrics(
        double RatedPotencyPerSec,
        double SupportBuffShare,
        double PhlegmaInSupportRatio,
        double PsycheInSupportRatio,
        double DotUptime,
        long AddersgallOvercapMs,
        int FailedActions);
}

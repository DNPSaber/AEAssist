using System.Numerics;
using AEAssist.ACR.BardAI;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人纯优先级策略无头基准回归测试：覆盖免费木桩（reactive）、林德沃姆（timeline）、
/// M1S（timeline）与 M2S 双目标（timeline）四类代表性战斗，检验 rPPS、团辅覆盖、
/// 爆发对齐率、战歌与 DoT 覆盖率及零预备/纷乱浪费下限。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
[Trait("suite", "slow")]
public sealed class BardStrategyBenchmarkTests
{
    private const ulong DummyId = 10;
    private const long StepMs = 100;
    private const string PackageFolder = "BardAI";
    private const string RotationKey = "AEAssist.ACR.BardAI::ai.bard";
    private static readonly ulong PlayerObjectId = SimulatedPlayer.Default.ObjectId;
    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    private const uint BarrageBuffStatusId = 128;

    static BardStrategyBenchmarkTests()
    {
        var schedulesDir = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules");
        FightSchedules.LoadDirectory(schedulesDir);
    }

    [Fact]
    public void Free390ReactiveMaintainsHighBurstAlignmentAndZeroProcWaste()
    {
        var result = RunScenario("free", useTimeline: false, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ProcWaste);
        Assert.True(result.SongUptime >= 0.98, $"Expected SongUptime >= 0.98, actual {result.SongUptime:P2}.");
        Assert.True(result.DotUptime >= 0.995, $"Expected DotUptime >= 0.995, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 299.0, $"Expected rPPS >= 299.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.HeartbreakPerRaging >= 2.95, $"Expected HB/RS >= 2.95, actual {result.HeartbreakPerRaging:F2}.");
        Assert.True(result.SidewinderInRagingRatio >= 0.50, $"Expected SW-RS >= 0.50, actual {result.SidewinderInRagingRatio:P1}.");
        Assert.True(result.ApexInRagingRatio >= 0.45, $"Expected Apex-RS >= 0.45, actual {result.ApexInRagingRatio:P1}.");
    }

    [Fact]
    public void LindwurmTimelineAlignsSupportAndHeartbreakWithinRaging()
    {
        var result = RunScenario("lindwurm", useTimeline: true, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ProcWaste);
        Assert.True(result.SongUptime >= 0.98, $"Expected SongUptime >= 0.98, actual {result.SongUptime:P2}.");
        Assert.True(result.DotUptime >= 0.97, $"Expected DotUptime >= 0.97, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 300.0, $"Expected rPPS >= 300.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.HeartbreakPerRaging >= 3.20, $"Expected HB/RS >= 3.20, actual {result.HeartbreakPerRaging:F2}.");
        Assert.True(result.SupportBuffShare >= 0.30, $"Expected SupportBuffShare >= 0.30, actual {result.SupportBuffShare:P2}.");
    }

    [Fact]
    public void M1STimelineHoldsApexForSupportWindowsAndKeepsZeroWaste()
    {
        var result = RunScenario("m1s", useTimeline: true, durationMs: 515_900, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ProcWaste);
        Assert.True(result.SongUptime >= 0.98, $"Expected SongUptime >= 0.98, actual {result.SongUptime:P2}.");
        Assert.True(result.DotUptime >= 0.97, $"Expected DotUptime >= 0.97, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 295.0, $"Expected rPPS >= 295.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.30, $"Expected SupportBuffShare >= 0.30, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.ApexInRagingRatio >= 0.45, $"Expected Apex-RS >= 0.45, actual {result.ApexInRagingRatio:P1}.");
    }

    [Fact]
    public void M2STwoTargetTimelinePreservesSidewinderAlignmentAndUptime()
    {
        var result = RunScenario("m2s", useTimeline: true, durationMs: 573_300, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.Equal(0, result.ProcWaste);
        Assert.True(result.SongUptime >= 0.95, $"Expected SongUptime >= 0.95, actual {result.SongUptime:P2}.");
        Assert.True(result.DotUptime >= 0.97, $"Expected DotUptime >= 0.97, actual {result.DotUptime:P2}.");
        Assert.True(result.RatedPotencyPerSec >= 277.0, $"Expected rPPS >= 277.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SidewinderInRagingRatio >= 0.50, $"Expected SW-RS >= 0.50, actual {result.SidewinderInRagingRatio:P1}.");
    }

    private static ScenarioBenchmarkMetrics RunScenario(string scheduleName, bool useTimeline, long durationMs, ulong seed)
    {
        var schedule = FightSchedules.Resolve(scheduleName);
        var timelineForAcr = useTimeline ? schedule.Timeline : null;

        var jobDefinition = JobCatalog.For(JobId.Bard)
            ?? throw new InvalidOperationException("Bard job definition is missing.");

        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(seed);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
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
        {
            world.Declare(potion);
            world.SetPotionItemId(BardActionTable.BardPotionItemId);
        }

        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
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
            PackageSessionTests.TestPackage.FromAi().InstallInto(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsAutoPotionEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var firstSongStarted = false;
            var songSamples = 0;
            var songActiveSamples = 0;
            var sawFirstDots = false;
            var dotSamples = 0;
            var dotActiveSamples = 0;

            var prevBarrage = false;
            var prevBlast = false;
            var prevResonant = false;
            var prevEncore = false;
            var prevDead = false;
            var droppedBarrageCount = 0;
            var droppedProcCount = 0;
            var lastObservedUseCount = 0;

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

                var song = world.ReadActiveSong();
                if (song != BardSong.None)
                    firstSongStarted = true;
                if (firstSongStarted && !isDead && !isIdle && targetTargetable)
                {
                    songSamples++;
                    if (song != BardSong.None)
                        songActiveSamples++;
                }

                var hasCaustic = currentTargetId != 0 && world.TryGetStatus(BardJobStatusIds.CausticBite, (uint)currentTargetId, out _);
                var hasStorm = currentTargetId != 0 && world.TryGetStatus(BardJobStatusIds.Stormbite, (uint)currentTargetId, out _);
                if (hasCaustic && hasStorm)
                    sawFirstDots = true;
                if (sawFirstDots && !isDead && targetTargetable)
                {
                    dotSamples++;
                    if (hasCaustic && hasStorm)
                        dotActiveSamples++;
                }

                var refulgentCast = false;
                var blastCast = false;
                var resonantCast = false;
                var encoreCast = false;
                while (lastObservedUseCount < world.UseLog.Count)
                {
                    var (_, actionId) = world.UseLog[lastObservedUseCount++];
                    if (actionId is BardActionIds.RefulgentArrow or BardActionIds.Shadowbite)
                        refulgentCast = true;
                    else if (actionId == BardActionIds.BlastArrow)
                        blastCast = true;
                    else if (actionId == BardActionIds.ResonantArrow)
                        resonantCast = true;
                    else if (actionId == BardActionIds.RadiantEncore)
                        encoreCast = true;
                }

                var nowBarrage = !isDead && world.TryGetStatus(BarrageBuffStatusId, (uint)PlayerObjectId, out _);
                var nowBlast = !isDead && world.TryGetStatus(BardJobStatusIds.BlastArrowReady, (uint)PlayerObjectId, out _);
                var nowResonant = !isDead && world.TryGetStatus(BardJobStatusIds.ResonantArrowReady, (uint)PlayerObjectId, out _);
                var nowEncore = !isDead && world.TryGetStatus(BardJobStatusIds.RadiantEncoreReady, (uint)PlayerObjectId, out _);

                if (!isDead && !prevDead)
                {
                    if (prevBarrage && !nowBarrage && !refulgentCast)
                        droppedBarrageCount++;
                    if (prevBlast && !nowBlast && !blastCast)
                        droppedProcCount++;
                    if (prevResonant && !nowResonant && !resonantCast)
                        droppedProcCount++;
                    if (prevEncore && !nowEncore && !encoreCast)
                        droppedProcCount++;
                }

                prevBarrage = nowBarrage;
                prevBlast = nowBlast;
                prevResonant = nowResonant;
                prevEncore = nowEncore;
                prevDead = isDead;
            }

            var failedActions = world.LastFailureActionId != 0 ? 1 : 0;
            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            var rsTimes = world.UseLog
                .Where(static u => u.ActionId == BardActionIds.RagingStrikes)
                .Select(static u => u.AtMs)
                .ToList();

            bool InRs(long atMs)
            {
                for (var i = 0; i < rsTimes.Count; i++)
                {
                    if (atMs >= rsTimes[i] && atMs <= rsTimes[i] + 20_500)
                        return true;
                }

                return false;
            }

            int hbInRs = 0, swInRs = 0, swTotal = 0, apexInRs = 0, apexTotal = 0;
            foreach (var (atMs, actionId) in world.UseLog)
            {
                var inRs = InRs(atMs);
                if (actionId is BardActionIds.HeartbreakShot or BardActionIds.Bloodletter or BardActionIds.RainOfDeath)
                {
                    if (inRs) hbInRs++;
                }
                else if (actionId == BardActionIds.Sidewinder)
                {
                    swTotal++;
                    if (inRs) swInRs++;
                }
                else if (actionId == BardActionIds.ApexArrow)
                {
                    apexTotal++;
                    if (inRs) apexInRs++;
                }
            }

            var activeSec = Math.Max(1.0, world.ActiveMs / 1000.0);
            return new ScenarioBenchmarkMetrics(
                RatedPotencyPerSec: world.TotalRatedPotency / activeSec,
                SupportBuffShare: world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0,
                HeartbreakPerRaging: rsTimes.Count > 0 ? (double)hbInRs / rsTimes.Count : 0,
                SidewinderInRagingRatio: swTotal > 0 ? (double)swInRs / swTotal : 0,
                ApexInRagingRatio: apexTotal > 0 ? (double)apexInRs / apexTotal : 0,
                SongUptime: songSamples > 0 ? (double)songActiveSamples / songSamples : 0,
                DotUptime: dotSamples > 0 ? (double)dotActiveSamples / dotSamples : 0,
                ProcWaste: droppedBarrageCount + droppedProcCount,
                FailedActions: failedActions);
        }
        finally
        {
            core.Dispose();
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
        new(1, PlayerObjectId, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(2, 1002, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank },
        new(3, 1003, JobId.WhiteMage, 100, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer },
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
        double HeartbreakPerRaging,
        double SidewinderInRagingRatio,
        double ApexInRagingRatio,
        double SongUptime,
        double DotUptime,
        int ProcWaste,
        int FailedActions);
}

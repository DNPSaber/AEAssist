using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 机工士纯优先级策略无头基准回归测试：覆盖免费木桩（reactive）、林德沃姆（timeline）、
/// M1S（timeline）与 M2S 双目标（timeline），检验 rPPS、团辅占比、人偶／工具／能力技入团辅率、
/// 充能溢出上限及满 6 发野火。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
[Trait("suite", "slow")]
public sealed class MachinistStrategyBenchmarkTests
{
    private const ulong DummyId = 10;
    private const long StepMs = 100;
    private const string PackageFolder = "MachinistAI";
    private const string RotationKey = "AEAssist.ACR.MachinistAI::ai.mch";
    private static readonly ulong PlayerObjectId = SimulatedPlayer.Default.ObjectId;
    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    static MachinistStrategyBenchmarkTests()
    {
        var schedulesDir = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules");
        FightSchedules.LoadDirectory(schedulesDir);
    }

    [Fact]
    public void Free390ReactiveAlignsQueenToolsAndSixHitWildfire()
    {
        var result = RunScenario("free", useTimeline: false, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.WildfireAvgHits >= 6.0, $"Expected WildfireAvgHits >= 6.0, actual {result.WildfireAvgHits:F2}.");
        Assert.True(result.RatedPotencyPerSec >= 286.0, $"Expected rPPS >= 286.0, actual {result.RatedPotencyPerSec:F2}.");
        Assert.True(result.SupportBuffShare >= 0.29, $"Expected SupportBuffShare >= 0.29, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.QueenInSuppRatio >= 0.45, $"Expected QueenInSuppRatio >= 0.45, actual {result.QueenInSuppRatio:P1}.");
        Assert.True(result.ToolsInSuppRatio >= 0.36, $"Expected ToolsInSuppRatio >= 0.36, actual {result.ToolsInSuppRatio:P1}.");
        Assert.True(result.DcCmInSuppRatio >= 0.40, $"Expected DcCmInSuppRatio >= 0.40, actual {result.DcCmInSuppRatio:P1}.");
    }

    [Fact]
    public void LindwurmTimelineAlignsSupportAndDumpsCleanly()
    {
        var result = RunScenario("lindwurm", useTimeline: true, durationMs: 390_000, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.WildfireAvgHits >= 6.0, $"Expected WildfireAvgHits >= 6.0, actual {result.WildfireAvgHits:F2}.");
        Assert.True(result.RatedPotencyPerSec >= 284.0, $"Expected rPPS >= 284.0, actual {result.RatedPotencyPerSec:F2}.");
        // 零取模时间轴权威且 SimulatedPartySpec.Default 无真实团辅状态下的团辅占比基线。
        Assert.True(result.SupportBuffShare >= 0.29, $"Expected SupportBuffShare >= 0.29, actual {result.SupportBuffShare:P2}.");
        // 合入 8 人偶重塑与零取模林德沃姆 W3 [242.4s, 270.3s) 后第 5 尊人偶在 244.6s 提前 400ms 召唤（攻击全进 245s..265s 窗），按 3/8=37.5% 下限校对。
        Assert.True(result.QueenInSuppRatio >= 0.37, $"Expected QueenInSuppRatio >= 0.37, actual {result.QueenInSuppRatio:P1}.");
        Assert.True(result.ToolsInSuppRatio >= 0.38, $"Expected ToolsInSuppRatio >= 0.38, actual {result.ToolsInSuppRatio:P1}.");
        Assert.True(result.DcCmInSuppRatio >= 0.40, $"Expected DcCmInSuppRatio >= 0.40, actual {result.DcCmInSuppRatio:P1}.");
    }

    [Fact]
    public void M1STimelineMaintainsBurstAndChargeAlignment()
    {
        var result = RunScenario("m1s", useTimeline: true, durationMs: 515_900, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.WildfireAvgHits >= 6.0, $"Expected WildfireAvgHits >= 6.0, actual {result.WildfireAvgHits:F2}.");
        Assert.True(result.RatedPotencyPerSec >= 282.5, $"Expected rPPS >= 282.5, actual {result.RatedPotencyPerSec:F2}.");
        // 零取模时间轴权威且 SimulatedPartySpec.Default 无真实团辅状态下的团辅占比基线。
        Assert.True(result.SupportBuffShare >= 0.26, $"Expected SupportBuffShare >= 0.26, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.QueenInSuppRatio >= 0.42, $"Expected QueenInSuppRatio >= 0.42, actual {result.QueenInSuppRatio:P1}.");
        Assert.True(result.ToolsInSuppRatio >= 0.36, $"Expected ToolsInSuppRatio >= 0.36, actual {result.ToolsInSuppRatio:P1}.");
        Assert.True(result.DcCmOvercapMs <= 2_500, $"Expected DcCmOvercapMs <= 2500, actual {result.DcCmOvercapMs}.");
    }

    [Fact]
    public void M2STwoTargetTimelinePreservesSupportShareAndLowOvercap()
    {
        var result = RunScenario("m2s", useTimeline: true, durationMs: 573_300, seed: 1);

        Assert.Equal(0, result.FailedActions);
        Assert.True(result.WildfireAvgHits >= 6.0, $"Expected WildfireAvgHits >= 6.0, actual {result.WildfireAvgHits:F2}.");
        Assert.True(result.RatedPotencyPerSec >= 258.5, $"Expected rPPS >= 258.5, actual {result.RatedPotencyPerSec:F2}.");
        // 零取模时间轴权威下 m2s 4/5 轮爆发窗口对齐 390.9s/511.8s（偏离固定 120s 相位），且 SimulatedPartySpec.Default 无真实团辅状态。
        Assert.True(result.SupportBuffShare >= 0.195, $"Expected SupportBuffShare >= 0.195, actual {result.SupportBuffShare:P2}.");
        Assert.True(result.DcCmOvercapMs <= 2_500, $"Expected DcCmOvercapMs <= 2500, actual {result.DcCmOvercapMs}.");
    }

    [Theory]
    [InlineData("m3s", 628_300, 1)]
    [InlineData("free", 120_000, 3)]
    public void ExtendedScenariosPreserveWildfireAndWeaves(string schedule, long durationMs, int targets)
    {
        var result = RunScenario(schedule, schedule != "free", durationMs, 1, targets);
        Assert.Equal(0, result.FailedActions);
        Assert.Equal(6.0, result.WildfireAvgHits);
        Assert.True(result.DcCmInSuppRatio > 0);
    }

    private static ScenarioBenchmarkMetrics RunScenario(string scheduleName, bool useTimeline, long durationMs, ulong seed,
        int targetCount = 1)
    {
        var schedule = FightSchedules.Resolve(scheduleName);
        var timelineForAcr = useTimeline ? schedule.Timeline : null;

        var jobDefinition = JobCatalog.For(JobId.Machinist)
            ?? throw new InvalidOperationException("Machinist job definition is missing.");

        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(seed);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Machinist, Level = MaxLevel, Role = JobRole.RangedDps });
        world.SetCombatStats(RealisticLevel100Stats);
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(jobDefinition.World.ActionsForLevel(MaxLevel));
        world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
        world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
        world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
        world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
        world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
        world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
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
            world.SetEntities([new SimEntity(BuildPlayerSnapshot(world.Player), "SimPlayer"),
                .. Enumerable.Range(0, targetCount).Select(BuildDummyHostile), .. BuildPartyEntities(party)]);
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
            PackageSessionTests.TestPackage.FromMachinist().InstallInto(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            long dcCmOvercapMs = 0;
            long checkmateOvercapMs = 0;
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
                if (!isIdle && IsAtMaxCharges(combat.Snapshot.LastFrame, DoubleCheck, GaussRound))
                    dcCmOvercapMs += StepMs;
                if (!isIdle && IsAtMaxCharges(combat.Snapshot.LastFrame, Checkmate, Ricochet))
                    checkmateOvercapMs += StepMs;
            }

            var failedActions = world.LastFailureActionId != 0 ? 1 : 0;
            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            var partySpec = SimulatedPartySpec.Default;
            bool InSupport(long atMs)
            {
                var phase = atMs % partySpec.CycleMs;
                return phase >= partySpec.SupportStartMs && phase < partySpec.SupportStartMs + partySpec.SupportDurationMs;
            }

            int toolsSupp = 0, toolsTot = 0, dccmSupp = 0, dccmTot = 0, qSupp = 0, qTot = 0;
            var wfStarts = new List<long>();
            var casts = new Dictionary<uint, int>();
            var battery = 0;
            var wasted = 0;
            var queens = new List<string>();
            foreach (var (atMs, actionId) in world.UseLog)
            {
                casts[actionId] = casts.GetValueOrDefault(actionId) + 1;
                var inSupp = InSupport(atMs);
                var gain = actionId switch
                {
                    AirAnchor or ChainSaw or Excavator or HotShot => ToolBattery,
                    CleanShot or HeatedCleanShot => ComboBattery,
                    _ => 0
                };
                wasted += Math.Max(0, battery + gain - GaugeMax);
                battery = Math.Min(GaugeMax, battery + gain);
                if (actionId is Drill or AirAnchor or ChainSaw or Excavator or FullMetalField or HotShot)
                {
                    toolsTot++;
                    if (inSupp)
                        toolsSupp++;
                }

                if (actionId is GaussRound or Ricochet or DoubleCheck or Checkmate)
                {
                    dccmTot++;
                    if (inSupp)
                        dccmSupp++;
                }

                if (actionId is AutomatonQueen or RookAutoturret)
                {
                    queens.Add($"{atMs}={battery}");
                    battery = 0;
                    qTot++;
                    if (inSupp)
                        qSupp++;
                }

                if (actionId == Wildfire)
                    wfStarts.Add(atMs);
            }

            // 按实际动作 ID 记整场次数，等级替换后的动作也能独立对账。
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"schedule={scheduleName} wasted={wasted} remaining={battery} queens={string.Join(",", queens)}");
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"schedule={scheduleName} targets={targetCount} doubleCapMs={dcCmOvercapMs} mateCapMs={checkmateOvercapMs} " +
                string.Join(" ", casts.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}")));
            Assert.Equal(0, wasted);
            double wfAvgHits = 0;
            if (wfStarts.Count > 0)
            {
                var totalHits = 0;
                foreach (var wfMs in wfStarts)
                {
                    var hits = 0;
                    foreach (var (atMs, actionId) in world.UseLog)
                    {
                        if (atMs > wfMs && atMs <= wfMs + WildfireDurationMs && IsGcdAction(actionId))
                            hits++;
                    }

                    totalHits += Math.Min(6, hits);
                }

                wfAvgHits = (double)totalHits / wfStarts.Count;
            }

            var activeSec = Math.Max(1.0, world.ActiveMs / 1000.0);
            return new ScenarioBenchmarkMetrics(
                RatedPotencyPerSec: world.TotalRatedPotency / activeSec,
                SupportBuffShare: world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0,
                QueenInSuppRatio: qTot > 0 ? (double)qSupp / qTot : 0,
                ToolsInSuppRatio: toolsTot > 0 ? (double)toolsSupp / toolsTot : 0,
                DcCmInSuppRatio: dccmTot > 0 ? (double)dccmSupp / dccmTot : 0,
                DcCmOvercapMs: dcCmOvercapMs,
                WildfireAvgHits: wfAvgHits,
                FailedActions: failedActions);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static bool IsAtMaxCharges(ICombatFrame frame, uint upgraded, uint original)
    {
        foreach (ref readonly var a in frame.ActionStates.Span)
        {
            if (a.CanonicalId != upgraded && a.CanonicalId != original)
                continue;
            if (a.CurrentCharges is { } ch && a.MaximumCharges is { } max && ch >= max)
                return true;
        }

        return false;
    }

    private static bool IsGcdAction(uint id) => id is
        SplitShot or SlugShot or CleanShot or HotShot or SpreadShot or Scattergun
        or AutoCrossbow or Bioblaster or HeatedSplitShot or HeatedSlugShot or HeatedCleanShot
        or Drill or AirAnchor or ChainSaw or Excavator or FullMetalField or HeatBlast or BlazingShot;

    private static EntitySnapshot BuildPlayerSnapshot(SimulatedPlayer player) =>
        new(
            player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
            false, false, null, null, true, false, false, false,
            player.CurrentHp, player.MaxHp, 10_000, 10_000, null)
        {
            Role = player.Role,
            IsPlayerCharacter = true,
        };

    private static SimEntity BuildDummyHostile(int index) =>
        new(new EntitySnapshot(
            DummyId + (ulong)index, (uint)DummyId + (uint)index, CombatEntityCategory.Hostile,
            new Vector3(index % 2, 0, 3f + index * 0.2f), 0.5f, 0f,
            false, false, null, null, true, true, false, true,
            10_000_000, 10_000_000, 0, 0, PlayerObjectId, IsDummy: true), "Training Dummy");

    private static PartyMemberSnapshot[] BuildParty() =>
    [
        new(1, PlayerObjectId, JobId.Machinist, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(2, 1002, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank },
        new(3, 1003, JobId.WhiteMage, 100, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer },
        new(4, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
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
        double QueenInSuppRatio,
        double ToolsInSuppRatio,
        double DcCmInSuppRatio,
        long DcCmOvercapMs,
        double WildfireAvgHits,
        int FailedActions);
}

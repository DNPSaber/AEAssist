using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>按实际动作请求验证野火留位、工具衔接和跨轮次数。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 首窗相差 1 ms，第二窗不变。跨拍清层可能错过下一轮，同拍双插有余量时仍可先用双将。
    [Theory]
    [InlineData(141_188, 259_500, 16, Wildfire)]
    [InlineData(141_189, 259_500, 16, Wildfire)]
    [InlineData(141_700, 259_500, 33, Wildfire)]
    [InlineData(141_700, 259_500, 60, Wildfire)]
    [InlineData(141_700, 265_500, 16, DoubleCheck)]
    [InlineData(141_700, 259_500, 16, Wildfire, 11_000)]
    [InlineData(141_700, 265_500, 16, DoubleCheck, 11_000)]
    [InlineData(143_000, 259_500, 16, DoubleCheck, 4_900, 1_800)]
    [InlineData(143_000, 259_500, 16, DoubleCheck, 4_900, 1_500)]
    [InlineData(143_000, 259_500, 16, Wildfire, 4_900, 1_400)]
    [InlineData(143_000, 259_500, 16, DoubleCheck, 11_000, 1_800)]
    [InlineData(143_000, 258_100, 16, Wildfire, 4_900, 1_400)]
    [InlineData(143_000, 258_100, 16, Wildfire, 4_900, 1_400, false)]
    [InlineData(143_000, 259_500, 16, Wildfire, 4_900, 1_800, false, true)]
    [InlineData(143_000, 258_450, 16, Wildfire, 4_900, 1_800, true, true)]
    [InlineData(143_000, 258_100, 16, Wildfire, 4_900, 1_500, true, true)]
    public void WildfirePlanningKeepsBothBurstsWhenDrillAndDoubleCheckCompete(
        int firstEndMs, int secondEndMs, int stepMs, uint firstAction, int drillCapMs = 4_900,
        int gcdMs = 900, bool hasShot = true, bool pairBeforeDrill = false)
    {
        var trace = RunTwoWildfires(firstEndMs, secondEndMs, stepMs, drillCapMs, gcdMs, hasShot);
        Assert.Equal(firstAction, trace[0].Id);
        if (pairBeforeDrill)
            Assert.Equal(Hypercharge, trace[1].Id);
        else
            Assert.True(trace.First(x => x.Id == Drill).Ms < drillCapMs);
    }

    // 首帧仍有冷却。按能交第一轮的那一帧比较，窄窗不能先清层，宽窗仍可清层。
    [Theory]
    [InlineData(96, 0, 259_500, Wildfire)]
    [InlineData(96, 96, 259_500, Wildfire)]
    [InlineData(192, 0, 259_500, Wildfire)]
    [InlineData(192, 192, 259_500, Wildfire)]
    [InlineData(192, 192, 265_500, DoubleCheck)]
    [InlineData(96, 96, 258_100, Wildfire)]
    [InlineData(496, 0, 258_400, Wildfire, 1_800)]
    [InlineData(0, 496, 258_400, Wildfire, 1_800)]
    [InlineData(496, 496, 258_400, Wildfire, 1_800)]
    [InlineData(496, 496, 259_500, DoubleCheck, 1_800)]
    public void WildfirePlanningUsesFirstReadyFrameForBothBursts(
        int fireCdMs, int heatCdMs, int endMs, uint first, int gcdMs = 1_400)
    {
        var trace = RunTwoWildfires(143_000, endMs, 16, 4_900, gcdMs, true, (fireCdMs, heatCdMs));
        Assert.Equal(first, trace[0].Id);
        Assert.True(trace.First(x => x.Id == Wildfire).Ms >= Math.Max(fireCdMs, heatCdMs));
    }

    // 整备会阻止超荷，枪管会开启全金属预备。即使有两插，第一插也可能妨碍第二插的野火配对。
    [Theory]
    [InlineData(4_900, 0u, 259_500, Wildfire)]
    [InlineData(4_900, Reassemble, 259_500, Wildfire)]
    [InlineData(0, Reassemble, 259_500, Wildfire)]
    [InlineData(0, Reassemble, 265_500, Reassemble)]
    [InlineData(15_000, 0u, 259_500, Wildfire)]
    [InlineData(15_000, BarrelStabilizer, 259_500, Wildfire)]
    [InlineData(15_000, BarrelStabilizer, 265_500, BarrelStabilizer)]
    public void WildfirePlanningDistinguishesSetupFromAShortWeave(
        int drillCapMs, uint available, int endMs, uint firstAction)
    {
        var trace = RunTwoWildfires(143_000, endMs, 16, drillCapMs, 1_800, false, (496, 496), available);
        Assert.Equal(firstAction, trace[0].Id);
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] RunTwoWildfires(
        int firstEndMs, int secondEndMs, int stepMs, int drillCapMs, int gcdMs, bool hasShot,
        (int FireMs, int HeatMs) cooldown = default, uint available = 0)
    {
        const int startMs = 137_804;
        const int secondStartMs = 253_212;
        var schedule = new TimelineSchedule(540_000, [], [], [], [
            new TimelineBurstWindow(126_600, firstEndMs, TimelineBurstMode.Allowed),
            new TimelineBurstWindow(secondStartMs, secondEndMs, TimelineBurstMode.Allowed),
        ]);
        // 第二轮即使在窗尾才提交，也要记录完整的野火结算期。
        var durationMs = secondEndMs - startMs + (int)WildfireDurationMs + stepMs;
        var trace = Run(durationMs, true, stepMs: stepMs, timeline: schedule, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.PutOnRecast(Wildfire, BurstRecastMs - cooldown.FireMs);
            world.PutOnRecast(Hypercharge, HyperchargeRecastMs - cooldown.HeatMs);
            world.PutOnRecast(Reassemble, available == Reassemble ? 2 * ReassembleRecastMs : 0);
            world.PutOnRecast(Drill, 2 * DrillRecastMs - drillCapMs);
            world.PutOnRecast(GaussRound, hasShot ? 3 * ChargeShotRecastMs : 0);
            world.PutOnRecast(AirAnchor, 11_000);
            world.PutOnRecast(ChainSaw, 11_000);
            world.PutOnRecast(BarrelStabilizer, available == BarrelStabilizer ? BurstRecastMs : 11_000);
            world.PutOnRecast(SplitShot, BaseGcdMs - gcdMs);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + ms }));

        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(" ", trace
            .Where(x => x.Ms < 13_000 || x.Ms > 115_000).Select(x => $"{x.Id}@{x.Ms}")));
        var fires = trace.Where(x => x.Id == Wildfire).ToArray();
        Assert.Equal(2, fires.Length);
        Assert.InRange(startMs + fires[0].Ms, startMs, firstEndMs - 1);
        Assert.InRange(startMs + fires[1].Ms, secondStartMs, secondEndMs - 1);
        foreach (var fire in fires)
            AssertFullWildfire(trace, fire.Ms);
        return trace;
    }

    // 野火 896 ms 后转好，超荷仍在冷却。只要能赶上最后一插，就保留满层整备。
    [Theory]
    [InlineData(0, true)]
    [InlineData(496, true)]
    [InlineData(496, false)]
    [InlineData(896, true)]
    [InlineData(1_008, true)]
    public void WildfirePlanningReservesLateWeaveWhileHyperchargeRecovers(int heatCdMs, bool reassemble)
    {
        var trace = RunWildfireWithReassemble(896, heatCdMs, reassemble, 1_500);
        AssertWildfireThenDrill(trace, Math.Max(896, heatCdMs), 1_500);
    }

    // 距战技 1,800 ms，16 ms 一帧。超荷再晚 1 ms 转好就必须等到 1,024 ms，已放不下动画锁和延迟。
    [Theory]
    [InlineData(1_008, true)]
    [InlineData(1_009, false)]
    [InlineData(0, false)]
    [InlineData(null, false)]
    [InlineData(496, false, false)]
    public void WildfirePlanningReleasesReassembleWhenHyperchargeCannotRecover(
        int? heatCdMs, bool wait, bool resources = true)
    {
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(106_500, 121_500, TimelineBurstMode.Allowed),
        ]);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or Drill or SplitShot or Reassemble,
                state => state.CanonicalId switch
                {
                    Drill or Reassemble => state with { CurrentCharges = 2, MaximumCharges = 2 },
                    Hypercharge => state with
                    {
                        IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = heatCdMs, IsResourceSufficient = resources,
                    },
                    Wildfire => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 896 },
                    _ => state,
                });
            var result = ResolveBeforeDrill(rotation, ogcdKey, states, 1_800);
            if (wait)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(MachinistActions.Reassemble.Key, result.Intent.ActionKey);
        }, schedule);
    }

    // 野火和允许窗可以在同一帧就绪。满层双将不能占去唯一一插。
    [Theory]
    [InlineData(160, 160, 16, true)]
    [InlineData(160, 160, 16, false)]
    [InlineData(0, 160, 16, true)]
    [InlineData(160, 0, 16, true)]
    [InlineData(160, 160, 33, true)]
    [InlineData(160, 160, 60, true)]
    public void WildfirePlanningWaitsForConfirmedOpeningBeforeSpendingDoubleCheck(
        int opensMs, int wildfireCdMs, int stepMs, bool hasShot)
    {
        const int startMs = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(startMs + opensMs, startMs + 1_300, TimelineBurstMode.Allowed),
        ]);
        var trace = RunWildfireWithDoubleCheck(schedule, stepMs, 1_056, wildfireCdMs, hasShot);

        AssertWildfireThenDrill(trace, Math.Max(opensMs, wildfireCdMs), 1_300);
    }

    // 只为已确认、采样后仍能提交的窗口留位。实时禁止时，下一窗只有起点，不能借用静态窗尾。
    [Theory]
    [InlineData(160, 1_300, null, true)]
    [InlineData(272, 1_300, null, true)]
    [InlineData(273, 1_300, null, false)]
    [InlineData(100, 160, null, false)]
    [InlineData(100, 161, null, true)]
    [InlineData(0, 1_300, TimelineBurstPolicy.Forbidden, false)]
    [InlineData(0, 160, TimelineBurstPolicy.Allowed, false)]
    [InlineData(0, 161, TimelineBurstPolicy.Allowed, true)]
    public void WildfirePlanningRespectsLastUsableSampleAndLiveWindow(
        int opensMs, int endMs, TimelineBurstPolicy? live, bool wait)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(now + opensMs, now + (live is null ? endMs : 1_300), TimelineBurstMode.Allowed),
        ]);
        var timeline = new MachinistLiveTimeline(schedule, live switch
        {
            TimelineBurstPolicy.Forbidden => new(true, TimelineBurstPolicy.Forbidden, 0, 160),
            TimelineBurstPolicy.Allowed => new(true, TimelineBurstPolicy.Allowed, endMs, 0),
            _ => default,
        });
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or Drill or SplitShot or GaussRound,
                state => state.CanonicalId switch
                {
                    Drill => state with { CurrentCharges = 2, MaximumCharges = 2 },
                    GaussRound => state with { CurrentCharges = 3, MaximumCharges = 3 },
                    Wildfire => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 160 },
                    _ => state,
                });
            var result = ResolveBeforeDrill(rotation, ogcdKey, states, 1_056);
            if (wait)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(MachinistActions.Gauss.Key, result.Intent.ActionKey);
        }, timeline);
    }

    // 窗尾早于后半拍，仍然能在前半拍连插野火、超荷。不能因等待晚插让整备抢走首插。
    [Theory]
    [InlineData(112, 0, true)]
    [InlineData(112, 112, true)]
    [InlineData(112, 112, false)]
    public void WildfirePlanningUsesBothEarlyWeavesBeforeTheWindowCloses(int fireCdMs, int heatCdMs, bool reassemble)
    {
        var trace = RunWildfireWithReassemble(fireCdMs, heatCdMs, reassemble, 384);
        var fire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.InRange(fire.Ms, Math.Max(fireCdMs, heatCdMs), 383);
        Assert.Equal(Wildfire, trace[0].Id);
        Assert.Equal(Hypercharge, trace[1].Id);
        Assert.Equal(BlazingShot, trace[2].Id);
        AssertFullWildfire(trace, fire.Ms);
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] RunWildfireWithReassemble(
        int fireCdMs, int heatCdMs, bool reassemble, int endMs)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(106_500, now + endMs, TimelineBurstMode.Allowed),
        ]);
        return Run(13_000, true, stepMs: 16, timeline: schedule, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.PutOnRecast(Drill, 2 * DrillRecastMs);
            world.PutOnRecast(Reassemble, reassemble ? 2 * ReassembleRecastMs : 0);
            world.PutOnRecast(Wildfire, BurstRecastMs - fireCdMs);
            world.PutOnRecast(Hypercharge, HyperchargeRecastMs - heatCdMs);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = now + ms }));
    }

    private static ResolverResult ResolveBeforeDrill(
        IRotationCallbackHost rotation, string ogcdKey, ActionStateSnapshot[] states, int gcdMs)
    {
        const int now = 120_000;
        rotation.OnUpdate(SingleTargetFrame(now - 16, gcdMs + 16, states, HeatCost), 1);
        var frame = SingleTargetFrame(now, gcdMs, states, HeatCost);
        frame = frame with
        {
            ExecutionWindow = frame.ExecutionWindow with { WeaveLockBudgetMs = 600, EstimatedLatencyMs = 80, SafetyMarginMs = 100 },
        };
        rotation.OnUpdate(frame, 1);
        return rotation.Resolve(frame, ogcdKey, 1);
    }

    private static void AssertWildfireThenDrill((long Ms, uint Id, SimulatedActionKind Kind)[] trace,
        int earliestMs, int endMs)
    {
        var fire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.InRange(fire.Ms, earliestMs, endMs - 1);
        Assert.Equal(Wildfire, trace[0].Id);
        Assert.Equal(Drill, trace[1].Id);
        Assert.Equal(Hypercharge, trace[2].Id);
        AssertFullWildfire(trace, fire.Ms);
    }

    // 禁止段把短窗切成两段。首段来不及打满，第二段却能在常规后半拍前容纳一次野火。
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void WildfirePlanningFindsSecondOpeningBeforeLateWeave(bool split, bool hasShot)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(now + (split ? 80 : 176), now + 320, TimelineBurstMode.Allowed),
            new TimelineBurstWindow(now + 128, now + 176, TimelineBurstMode.Forbidden),
        ]);
        var trace = RunWildfireWithDoubleCheck(schedule, 16, 1_400, 96, hasShot);

        AssertWildfireThenDrill(trace, 176, 320);
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] RunWildfireWithDoubleCheck(
        TimelineSchedule schedule, int stepMs, int gcdMs, int wildfireCdMs, bool hasShot, bool drillReady = true) =>
        Run(13_000, true, stepMs: stepMs, timeline: schedule, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.PutOnRecast(Drill, drillReady ? 2 * DrillRecastMs : 0);
            world.PutOnRecast(GaussRound, hasShot ? 3 * ChargeShotRecastMs : 0);
            world.PutOnRecast(Wildfire, BurstRecastMs - wildfireCdMs);
            world.PutOnRecast(SplitShot, BaseGcdMs - gcdMs);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = 120_000 + ms }));

    // 常规留热窗外。即使过热后每拍都产热也赶不上窗尾时，除非还有 50 热或枪管能及时转好，先保野火。
    [Theory]
    [InlineData(50, 19_000, 24_400, 26_000, false)]
    [InlineData(50, 19_000, 24_400, 24_400, false)]
    [InlineData(50, 19_000, 24_400, 24_100, false)]
    [InlineData(50, 19_000, 24_400, 23_800, false)]
    [InlineData(50, 25_000, 26_000, 30_000, false)]
    [InlineData(50, 25_000, 25_600, 22_000, false)]
    [InlineData(50, 25_000, 26_800, 22_000, true)]
    [InlineData(50, 19_000, 24_400, 22_000, true)]
    [InlineData(50, 19_000, 36_000, 40_000, true)]
    [InlineData(100, 19_000, 24_400, 26_000, true)]
    public void WildfirePlanningKeepsHeatOnlyWhenItCannotBeRebuilt(
        int heat, int openMs, int closeMs, int barrelMs, bool spend)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(360_000, [], [], [], [
            new TimelineBurstWindow(now + openMs, now + closeMs, TimelineBurstMode.Allowed),
        ]);
        var trace = Run(480, true, stepMs: 16, timeline: schedule, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = (byte)heat }
            });
            world.PutOnRecast(Wildfire, BurstRecastMs - 23_400);
            world.PutOnRecast(BarrelStabilizer, BurstRecastMs - barrelMs);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = now + ms }));

        Assert.Equal(spend, trace.Any(x => x.Id == Hypercharge));
    }

    // 钻头已用掉，下一发是连击。野火转好前 288 ms 仍要保留唯一的插槽。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WildfirePlanningKeepsTheLastWeaveBeforeACombo(bool hasShot)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(360_000, [], [], [], [
            new TimelineBurstWindow(now - 4_000, now + 1_184, TimelineBurstMode.Allowed),
        ]);
        var trace = RunWildfireWithDoubleCheck(schedule, 16, 1_288, 288, hasShot, drillReady: false);
        Assert.Equal(Wildfire, trace[0].Id);
        Assert.InRange(trace[0].Ms, 288, 1_183);
        Assert.Equal(HeatedSplitShot, trace[1].Id);
        Assert.Equal(Hypercharge, trace[2].Id);
        AssertFullWildfire(trace, trace[0].Ms);
    }

    private static void AssertFullWildfire((long Ms, uint Id, SimulatedActionKind Kind)[] trace, long startMs)
    {
        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > startMs && x.Ms < startMs + WildfireDurationMs).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.True(hits[^1].Ms + 200 < startMs + WildfireDurationMs);
        Assert.Equal(5, hits.Count(x => x.Id == BlazingShot));
        Assert.Single(trace, x => x.Id == Hypercharge && x.Ms > startMs && x.Ms < startMs + WildfireDurationMs);
    }
}

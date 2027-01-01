using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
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
    [InlineData(143_000, 258_300, 16, Wildfire, 4_900, 1_400)]
    [InlineData(143_000, 258_300, 16, Wildfire, 4_900, 1_400, false)]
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
    [InlineData(96, 96, 258_300, Wildfire)]
    [InlineData(496, 0, 258_400, Wildfire, 1_800)]
    [InlineData(0, 496, 258_400, Wildfire, 1_800)]
    [InlineData(496, 496, 258_400, Wildfire, 1_800)]
    [InlineData(496, 496, 259_500, DoubleCheck, 1_800)]
    [InlineData(246, 0, 258_400, Wildfire, 1_550)]
    [InlineData(0, 246, 258_400, Wildfire, 1_550)]
    [InlineData(246, 246, 258_400, Wildfire, 1_550)]
    [InlineData(246, 246, 259_500, DoubleCheck, 1_550)]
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

    // 禁止段后的第二个窗口必须能放下野火；没有首段或没有双将时也要按同一窗口放行。
    [Theory]
    [InlineData(16, 1_400, 128, 176, 320, true, true)]
    [InlineData(16, 1_400, 128, 176, 320, true, false)]
    [InlineData(16, 1_400, 128, 176, 320, false, true)]
    [InlineData(8, 1_408, 368, 384, 400, true, true)]
    [InlineData(8, 1_408, 368, 384, 400, true, false)]
    [InlineData(8, 1_408, 368, 384, 400, false, true)]
    // 首段能紧急早插，但第二段仍有常规晚插机会，不能提前消耗野火。
    [InlineData(16, 1_400, 320, 448, 800, true, true)]
    public void WildfirePlanningFindsSecondOpeningBeforeLateWeave(
        int stepMs, int gcdMs, int forbiddenStartMs, int secondStartMs, int endMs, bool split, bool hasShot)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(now + (split ? 80 : secondStartMs), now + endMs, TimelineBurstMode.Allowed),
            new TimelineBurstWindow(now + forbiddenStartMs, now + secondStartMs, TimelineBurstMode.Forbidden),
        ]);
        var trace = RunWildfireWithDoubleCheck(schedule, stepMs, gcdMs, 96, hasShot);

        AssertWildfireThenDrill(trace, secondStartMs, endMs);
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

    // Issue #444 回归：原版客户端动画锁随 RTT 膨胀至 720–780 ms 时，同拍野火+超荷不能被憋到 ~1,440 ms
    // 导致宿主关闭第二插，拆成「野火 → 常规战技 → 超荷」后压缩第六发的结算余量。
    [Theory]
    [InlineData(720)]
    [InlineData(750)]
    [InlineData(780)]
    public void WildfirePairsInSameCycleUnderVanillaAnimationLockInflation(int actualLockMs)
    {
        var trace = Run(16_000, enableBurst: true, stepMs: 16, prepare: world =>
        {
            world.SetDefaultAnimationLockMs(actualLockMs);
            PrepareWildfireOnlyWeave(world);
        });

        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var hypercharge = trace.First(x => x.Id == Hypercharge);
        Assert.True(wildfire.Ms < hypercharge.Ms, $"WF={wildfire.Ms}, HC={hypercharge.Ms}");
        Assert.DoesNotContain(trace, x => x.Kind == SimulatedActionKind.Gcd && x.Ms > wildfire.Ms && x.Ms < hypercharge.Ms);

        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.Equal(5, hits.Count(x => x.Id == BlazingShot));
        // 同拍 5×烈焰弹 + 第 6 发收尾战技预留实机结算延迟差（≥ 500 ms）。
        Assert.True(hits[^1].Ms + 500 < wildfire.Ms + WildfireDurationMs,
            $"Lock={actualLockMs}, WF={wildfire.Ms}, HC={hypercharge.Ms}, 6th={hits[^1].Ms}, end={wildfire.Ms + WildfireDurationMs}");
    }

    // 减锁客户端（约 450 ms 动画锁）解锁时 gcdRemain ≈ 2,050 ms，仍须等待至安全同拍双插窗，避免第 6 发结算超时。
    [Theory]
    [InlineData(true, 1_400, 1_440, 1_000)]
    [InlineData(false, 1_500, 1_700, 700)]
    public void WildfireHoldsVeryEarlyLowLockWeaveForSixHitLanding(
        bool armsLengthReady, int minRemainingMs, int maxRemainingMs, int marginMs)
    {
        var trace = Run(16_000, enableBurst: true, stepMs: 16, prepare: world =>
        {
            world.SetDefaultAnimationLockMs(450);
            PrepareWildfireOnlyWeave(world);
            if (!armsLengthReady)
                world.PutOnRecast(ArmsLength, 0);
        });

        var firstGcd = trace.First(x => x.Kind == SimulatedActionKind.Gcd);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var hypercharge = trace.First(x => x.Id == Hypercharge);
        var wfGcdRemainMs = firstGcd.Ms + BaseGcdMs - wildfire.Ms;
        Assert.InRange(wfGcdRemainMs, minRemainingMs, maxRemainingMs);
        Assert.DoesNotContain(trace, x => x.Kind == SimulatedActionKind.Gcd && x.Ms > wildfire.Ms && x.Ms < hypercharge.Ms);

        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.True(hits[^1].Ms + marginMs < wildfire.Ms + WildfireDurationMs,
            $"WF={wildfire.Ms}, gcdRem={wfGcdRemainMs}, 6th={hits[^1].Ms}, end={wildfire.Ms + WildfireDurationMs}");
    }

    // 已观测到原版锁膨胀（740 ms）时，若野火在 ~1,450 ms 或 ~1,320 ms 死区才转好（双插放不下第二插、跨拍单插又过早），
    // 在双将/将死、整备与 >=50 电量普通人偶同场竞争下，穿越 [1,001ms, 1,379ms]（RemainingWeaveCapacity=1 且
    // SecondHalfOpen=false）期间不得被任何竞争技能抢槽，野火须在 <= 1,020ms 安全窗交出并打满 6 发。
    [Theory]
    [InlineData(1_450)]
    [InlineData(1_320)]
    public void WildfireDeadZoneWaitsForSafeCrossCycleWeaveUnderVanillaLock(int readyAtGcdRemainMs)
    {
        // 首拍用于实测 740 ms 原版动画锁，第二拍在指定死区时刻同时转好野火、双将/将死、整备与普通人偶。
        var secondCycleGcdAtMs = 2 * BaseGcdMs;
        var readyAtMs = secondCycleGcdAtMs - readyAtGcdRemainMs;
        var trace = Run(19_000, enableBurst: true, stepMs: 16, robotBattery: "50", prepare: world =>
        {
            world.SetDefaultAnimationLockMs(740);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = 40, Battery = 60 }
            });
            foreach (var action in new[] { AirAnchor, Drill, ChainSaw, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(Wildfire, BurstRecastMs - readyAtMs);
            world.PutOnRecast(RookAutoturret, QueenRecastMs - readyAtMs);
            // 仅保留 1 层充能（不会触发过热前清层推迟野火），专门检验 [1,001ms, 1,379ms] 抢槽真空。
            world.PutOnRecast(GaussRound, ChargeShotRecastMs - readyAtMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs - readyAtMs);
            world.PutOnRecast(Reassemble, ReassembleRecastMs - readyAtMs);
            world.PutOnRecast(SplitShot, BaseGcdMs);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = ms + 16 }));

        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        var secondGcd = gcds[1];
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var wfGcdRemainMs = secondGcd.Ms + BaseGcdMs - wildfire.Ms;
        Assert.InRange(wfGcdRemainMs, 780, 1_020);
        // 野火所在拍内，普通人偶、双将/将死与整备均不得在死区抢走野火插槽。
        Assert.DoesNotContain(trace, x =>
            x.Ms > secondGcd.Ms && x.Ms < wildfire.Ms
            && x.Id is AutomatonQueen or RookAutoturret or DoubleCheck or GaussRound or Checkmate or Ricochet or Reassemble);

        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.Equal(5, hits.Count(x => x.Id == BlazingShot));
        Assert.True(hits[^1].Ms + 300 < wildfire.Ms + WildfireDurationMs,
            $"ReadyAt={readyAtGcdRemainMs}, WF={wildfire.Ms}, gcdRem={wfGcdRemainMs}, 6th={hits[^1].Ms}, end={wildfire.Ms + WildfireDurationMs}");
    }

    // 740 ms 原版锁下无时间轴残血收尾（最后一轮野火机会），即使枪管加热与双将/人偶同在死区就绪，
    // WaitForWildfireWeave 与 LastWildfireWeave 也须协同保住跨拍晚插而不被枪管抢槽。
    [Fact]
    public void WildfireDeadZoneBlocksBarrelOnLastOpportunityUnderVanillaLock()
    {
        var readyAtMs = 2 * BaseGcdMs - 1_450;
        var schedule = new TimelineSchedule(readyAtMs + 11_400, [], [], [], []);
        var trace = Run(17_000, enableBurst: true, stepMs: 16, timeline: schedule, robotBattery: "50", prepare: world =>
        {
            world.SetDefaultAnimationLockMs(740);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = 40, Battery = 60 }
            });
            foreach (var action in new[] { AirAnchor, Drill, ChainSaw })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(Wildfire, BurstRecastMs - readyAtMs);
            world.PutOnRecast(BarrelStabilizer, BurstRecastMs - readyAtMs);
            world.PutOnRecast(RookAutoturret, QueenRecastMs - readyAtMs);
            world.PutOnRecast(GaussRound, ChargeShotRecastMs - readyAtMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs - readyAtMs);
            world.PutOnRecast(Reassemble, ReassembleRecastMs - readyAtMs);
            world.PutOnRecast(SplitShot, BaseGcdMs);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = ms + 16 }));

        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        var secondGcd = gcds[1];
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var wfGcdRemainMs = secondGcd.Ms + BaseGcdMs - wildfire.Ms;
        Assert.InRange(wfGcdRemainMs, 780, 1_020);
        Assert.DoesNotContain(trace, x =>
            x.Ms > secondGcd.Ms && x.Ms < wildfire.Ms
            && x.Id is BarrelStabilizer or AutomatonQueen or RookAutoturret or DoubleCheck or GaussRound or Checkmate or Ricochet or Reassemble);

        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.True(hits[^1].Ms + 300 < wildfire.Ms + WildfireDurationMs,
            $"WF={wildfire.Ms}, gcdRem={wfGcdRemainMs}, 6th={hits[^1].Ms}, end={wildfire.Ms + WildfireDurationMs}");
    }

    // 已观测到 740 ms 原版动画锁时，gcdRemain = 1,450 ms（宿主仍报 2 插，但实测 TwoLockBudgetMs = 1,536 ms）
    // 下自动人偶满电普通召唤不得误判 HasSecondWeave == true 抢占野火插槽，穿越 1,300 ms 单插区亦保持留位等待。
    [Theory]
    [InlineData(1_450, 2)]
    [InlineData(1_300, 1)]
    [InlineData(1_008, 1)]
    public void AutomaticQueenDoesNotStealDeadZoneWildfireSlotUnderVanillaLock(int gcdRemainMs, int hostCapacity)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot or RookAutoturret or GaussRound or Ricochet,
                state => state.CanonicalId is GaussRound or Ricochet
                    ? state with { CurrentCharges = 1, MaximumCharges = 3, NextChargeRemainingMs = 20_000 }
                    : state);
            CombatFrame FrameAt(long nowMs, int gcdRem, long animLockMs, long cycle, int capacity, byte battery)
            {
                var frame = SingleTargetFrame(nowMs, gcdRem, states, HeatCost, gcdCycle: cycle);
                return frame with
                {
                    JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                    {
                        Machinist = new MachinistGauge { Heat = HeatCost, Battery = battery }
                    },
                    ExecutionWindow = frame.ExecutionWindow with
                    {
                        RemainingWeaveCapacity = capacity,
                        AnimationLockRemainingMs = animLockMs,
                        WeaveLockBudgetMs = 600,
                        EstimatedLatencyMs = 80,
                        SafetyMarginMs = 100,
                    },
                };
            }

            // 先经由一个常规 GCD 观测到 740 ms 原版动画锁。
            rotation.OnUpdate(FrameAt(10_000, 0, 0, 10, 2, 0), 1);
            rotation.OnUpdate(FrameAt(10_016, 2_484, 724, 11, 0, 0), 1);
            rotation.OnUpdate(FrameAt(10_756, 1_744, 0, 11, 2, 0), 1);

            // 进入死区：满电 100 但下一发为分裂弹（+0 电，走普通召唤 AutomatonQueenRule）。
            var evalNow = 10_000 + BaseGcdMs - gcdRemainMs;
            rotation.OnUpdate(FrameAt(evalNow - 16, gcdRemainMs + 16, 0, 11, hostCapacity, GaugeMax), 1);
            var eval = FrameAt(evalNow, gcdRemainMs, 0, 11, hostCapacity, GaugeMax);
            rotation.OnUpdate(eval, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(eval, ogcdKey, 1).Outcome);

            // 对照组：推进至后半拍安全跨拍晚插窗（992 ms）后立即放行野火，不卡死也未被普通人偶抢占。
            var openFrame = FrameAt(10_000 + BaseGcdMs - 992, 992, 0, 11, 1, GaugeMax);
            rotation.OnUpdate(openFrame, 1);
            Assert.Equal(MachinistActions.Wildfire.Key, rotation.Resolve(openFrame, ogcdKey, 1).Intent.ActionKey);
        });
    }

    // 740 ms 动作锁只够单插。静态轴上，终战倒计时和下一轮复唱都能缩短本轮的可用窗口。
    [Theory]
    [InlineData(180_000, 4_000, 120_030, 0)]
    [InlineData(180_000, 4_000, 120_500, 208)]
    [InlineData(10_010, 120, 0, 0)]
    [InlineData(10_010, 4_000, 0, 0)]
    [InlineData(10_300, 120, 0, 96)]
    [InlineData(10_300, 4_000, 0, 208)]
    [InlineData(10_000, 120, 0, 0)]
    [InlineData(9_999, 120, 0, 0, false)]
    public void WildfirePlanningRespectsLongLockDeadlines(
        int lifetimeMs, int closeMs, int nextCloseMs, int submitMs, bool expectWildfire = true)
    {
        const int now = 120_000;
        const int remain = 1_200;
        var first = new TimelineBurstWindow(now - 2_000, now + closeMs, TimelineBurstMode.Allowed);
        var schedule = new TimelineSchedule(now + lifetimeMs, [], [], [], nextCloseMs == 0
            ? [first]
            : [first, new TimelineBurstWindow(now + 119_000, now + nextCloseMs, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot);
            ObserveVanillaWildfireLock(rotation, states, now, remain);

            for (var offset = 0; offset <= submitMs; offset += 16)
            {
                var frame = WildfireLockFrame(states, now + offset, remain - offset, 0, 11);
                frame = frame with { ExecutionWindow = frame.ExecutionWindow with { RemainingWeaveCapacity = 1 } };
                rotation.OnUpdate(frame, 1);
                var result = rotation.Resolve(frame, ogcdKey, 1);
                if (offset < submitMs)
                    Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
                else
                    Assert.Equal(expectWildfire ? MachinistActions.Wildfire.Key : MachinistActions.Hypercharge.Key,
                        result.Intent.ActionKey);
            }
        }, schedule);
    }

    private static void ObserveVanillaWildfireLock(IRotationCallbackHost rotation, ActionStateSnapshot[] states,
        long now, int remain, int lockMs = 740, int stepMs = 16)
    {
        var start = now - (BaseGcdMs - remain);
        var unlockedMs = (lockMs + stepMs - 1) / stepMs * stepMs;
        rotation.OnUpdate(WildfireLockFrame(states, start, 0, 0, 10), 1);
        rotation.OnUpdate(WildfireLockFrame(states, start + stepMs, (int)BaseGcdMs - stepMs, lockMs - stepMs, 11), 1);
        rotation.OnUpdate(WildfireLockFrame(states, start + unlockedMs, (int)BaseGcdMs - unlockedMs, 0, 11), 1);
        rotation.OnUpdate(WildfireLockFrame(states, now - stepMs, remain + stepMs, 0, 11), 1);
    }

    private static CombatFrame WildfireLockFrame(ActionStateSnapshot[] states, long nowMs, int gcdRemainMs,
        long animLockMs, long cycle, params ExecutionHistoryEntry[] history)
    {
        var frame = SingleTargetFrame(nowMs, gcdRemainMs, states, HeatCost, gcdCycle: cycle);
        return frame with
        {
            ExecutionHistory = new ExecutionHistory(history),
            ExecutionWindow = frame.ExecutionWindow with
            {
                AnimationLockRemainingMs = animLockMs,
                WeaveLockBudgetMs = 600,
                EstimatedLatencyMs = 80,
                SafetyMarginMs = 100,
            },
        };
    }

    // 单个长锁不应使野火过早出手。两次同样的长锁则要保留足够的双插时间。
    [Theory]
    [InlineData(true, 600, 900)]
    [InlineData(false, 600, 900, 600)]
    [InlineData(false, 600, 900, 600, 600)]
    [InlineData(true, 600, 900, 600, 900)]
    [InlineData(false, 900, 900, 600, 600, 600)]
    public void ObservedActionLockFiltersAnIsolatedSpike(bool useNow, params int[] durations)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot);
            var start = 10_000;
            var cycle = 10;
            rotation.OnUpdate(WildfireLockFrame(states, start, 0, 0, cycle), 1);
            foreach (var duration in durations)
            {
                cycle++;
                rotation.OnUpdate(WildfireLockFrame(states, start + 16, 2_484, duration - 16, cycle), 1);
                rotation.OnUpdate(WildfireLockFrame(states, start + duration, 2_500 - duration, 0, cycle), 1);
                start += 2_500;
            }

            rotation.OnUpdate(WildfireLockFrame(states, start + 764, 1_736, 0, cycle + 1), 1);
            var check = WildfireLockFrame(states, start + 780, 1_720, 0, cycle + 1);
            rotation.OnUpdate(check, 1);
            var result = rotation.Resolve(check, ogcdKey, 1);
            if (useNow)
                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        });
    }

    // 宿主通用动作可能紧随一次未产生动画锁的能力技请求，不能沿用前一次的起点。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObservedActionLockUsesOnlyTheLatestSubmittedAction(bool hostAction)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot or GaussRound);
            var player = SimulatedPlayer.Default.ObjectId;
            var gauss = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, MachinistActions.Gauss.Key,
                DoubleCheck, player, DummyId, null, 10_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var other = new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new ActionCatalogKey("host.common"),
                3, player, player, null, 10_100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            ExecutionHistoryEntry[] history = hostAction ? [gauss, other] : [gauss];
            rotation.OnUpdate(WildfireLockFrame(states, 10_000, 1_500, 0, 10, gauss), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_116, 1_384, 784, 10, history), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_900, 600, 0, 10, history), 1);

            rotation.OnUpdate(WildfireLockFrame(states, 12_264, 1_736, 0, 11, history), 1);
            var check = WildfireLockFrame(states, 12_280, 1_720, 0, 11, history);
            rotation.OnUpdate(check, 1);
            var result = rotation.Resolve(check, ogcdKey, 1);
            if (hostAction)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
        });
    }

    // 尾插能力技微卡 GCD 导致两段 450 ms 动画锁无缝衔接（期间无 animLock=0 帧）时，
    // 跨 GcdCycle 翻转必须切分观测窗口，不得拼成 ~900 ms 伪锁导致 1,750 ms 过早放行野火。
    [Fact]
    public void ObservedActionLockSplitsAcrossClippedGcdCycleTransition()
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot or GaussRound);
            var player = SimulatedPlayer.Default.ObjectId;
            var ogcdSubmit = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, MachinistActions.Gauss.Key,
                DoubleCheck, player, DummyId, null, 10_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            // 10_000 提交尾插能力技（450 ms 锁），10_440 尚余 10 ms 锁；10_456 跨周期翻页到 cycle 11 并立即带入新 GCD 的 450 ms 锁。
            rotation.OnUpdate(WildfireLockFrame(states, 9_984, 466, 0, 10), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_000, 450, 0, 10, ogcdSubmit), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_016, 434, 434, 10, ogcdSubmit), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_440, 10, 10, 10, ogcdSubmit), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_456, 2_494, 444, 11, ogcdSubmit), 1);
            rotation.OnUpdate(WildfireLockFrame(states, 10_904, 2_046, 0, 11, ogcdSubmit), 1);

            // 若两段锁被错误拼成 ~900 ms，pairLeadMs 会飙升至 ~1,790 ms 而在 1,750 ms 立即放行；
            // 正确切分后实测锁为 450 ms，pairLeadMs 维持 1,600 ms，1,750 ms 应继续等待。
            var checkFrame = WildfireLockFrame(states, 11_200, 1_750, 0, 11, ogcdSubmit);
            rotation.OnUpdate(checkFrame, 1);
            var result = rotation.Resolve(checkFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);

            // 对照组：推进至同拍双插安全窗（1,580 ms <= 1,600 ms）后正常放行野火。
            var openFrame = WildfireLockFrame(states, 11_370, 1_580, 0, 11, ogcdSubmit);
            rotation.OnUpdate(openFrame, 1);
            Assert.Equal(MachinistActions.Wildfire.Key, rotation.Resolve(openFrame, ogcdKey, 1).Intent.ActionKey);
        });
    }

    // 实机 0015 复现：跨拍「野火 → 常规 GCD → 超荷 → 5×烈焰弹」不得在 gcdRemain = 1,206 / 1,050 ms 过早单插，
    // 须等到 <= 1,019 ms（含 300 ms 实机落地余量）后再提交。
    [Theory]
    [InlineData(1_206, false)]
    [InlineData(1_050, false)]
    [InlineData(1_000, true)]
    [InlineData(875, true)]
    public void CrossCycleWildfireRejectsPrematureWindowAboveLandingMargin(int gcdMs, bool expectWildfire)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(now - 2_000, now + gcdMs + 100, TimelineBurstMode.Allowed),
        ]);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or Drill or SplitShot,
                state => state.CanonicalId == Drill
                    ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                    : state);
            rotation.OnUpdate(SingleTargetFrame(now - 16, gcdMs + 16, states, HeatCost), 1);
            var frame = SingleTargetFrame(now, gcdMs, states, HeatCost);
            frame = frame with
            {
                ExecutionWindow = frame.ExecutionWindow with
                {
                    ConfirmedWeaveCount = 1,
                    RemainingWeaveCapacity = 1,
                    WeaveLockBudgetMs = 600,
                    EstimatedLatencyMs = 80,
                    SafetyMarginMs = 100,
                },
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expectWildfire)
                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }, schedule);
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

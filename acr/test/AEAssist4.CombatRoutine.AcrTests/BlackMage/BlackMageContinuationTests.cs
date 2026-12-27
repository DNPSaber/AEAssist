using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B15a 黑魔离线首步与后续价值实验测试：
/// 用真实初始状态、固定事件带/动作延迟/种子/完整旧轴，验证最多三首步、同一旧优先级续演、T/T2 同刻结算、
/// 跨界按生效时间只计一次、先否决再比较、128 节点轮转上限、缺对照整次回退与平局保留基准。
/// 反例：A 在 T 领先 150，但后续强制移动少打 300，B 续演后领先 150；完整对照必须选 B、不能只看窗口内领先。
/// </summary>
public sealed class BlackMageContinuationTests
{
    private static readonly BlmAxisEventSpec CounterexampleMovement = new(BlmAxisKind.ForcedMovement, 16_800, 18_800);

    private static BlmContinuationResultView Run(BlmScenarioSpec scenario, BlmContinuationScript script) =>
        BlmContinuationHost.Instance.Run(scenario, script);

    private static BlmScenarioSpec CounterexampleScenario(
        BlmAxisEventSpec[]? axis = null,
        BlmMechanicSpec[]? mechanics = null,
        long fightEndMs = long.MaxValue,
        long trustedUntilMs = 200_000,
        long axisCoverageEndMs = 200_000,
        int nodeBudget = 128,
        int seed = 1) =>
        new(
            InitialState: new BlmStateSpec(),
            BaseGcdMs: 2_400,
            FirstWindowGcds: 6,
            StartMs: 0,
            ActionDelayMs: 500,
            Seed: seed,
            FightEndMs: fightEndMs,
            TrustedUntilMs: trustedUntilMs,
            AxisCoverageEndMs: axisCoverageEndMs,
            Axis: axis ?? [CounterexampleMovement],
            Mechanics: mechanics,
            NodeBudget: nodeBudget);

    /// <summary>
    /// 反例夹具：基准 fire(480)，A despair(630) 在 T 领先 150，B blizzard-iii(480) 留下三连；
    /// 后续槽位每发 300；强制移动发生在槽位 7，只有 B 能瞬发打出该 300，A/基准少打 300。
    /// 槽位 12（延长一个基准 GCD 的稳定性样本）三路径各加 300，或按 tailReversal 让基准反超。
    /// </summary>
    private static BlmContinuationScript CounterexampleScript(bool reverse = false, bool tailReversal = false, bool lowerBaselineDelay = false)
    {
        var baseline = new BlmFirstStepSpec("fire", Potency: 480, ReturnDelayMs: lowerBaselineDelay ? 800 : 0);
        var a = new BlmFirstStepSpec("despair", Potency: 630, NextState: static s => s with { Mp = 6_000, Soul = 3 });
        var b = new BlmFirstStepSpec("blizzard-iii", Potency: 480, NextState: static s => s with { Poly = 2, Triple = 1, PolyOverflow = 1 });
        var script = new BlmContinuationScript { Baseline = baseline };
        if (reverse)
        {
            script.Alternatives.Add(b);
            script.Alternatives.Add(a);
        }
        else
        {
            script.Alternatives.Add(a);
            script.Alternatives.Add(b);
        }

        script.Continuation = input =>
        {
            var gcd = input.Scenario.BaseGcdMs;
            var t = input.Scenario.StartMs + 6L * gcd;
            var axis = input.Scenario.Axis ?? [];
            var inDowntime = axis.Any(e => e.Kind == BlmAxisKind.Downtime && input.SlotStartMs < e.EndMs && input.SlotStartMs + gcd > e.StartMs);
            if (inDowntime)
                return BlmStepOutcome.Skip();
            var inMovement = axis.Any(e => e.Kind == BlmAxisKind.ForcedMovement && input.SlotStartMs < e.EndMs && input.SlotStartMs + gcd > e.StartMs);
            if (input.SlotStartMs >= t && inMovement)
            {
                if (input.State.Triple > 0)
                    return BlmStepOutcome.Action(300, nextState: static s => s with { Triple = 0 });
                return BlmStepOutcome.Skip();
            }

            if (tailReversal && input.SlotStartMs >= t + 6L * gcd)
            {
                // 只用窗口末状态区分路径（旧优先级不得按候选身份分支）：B 通晓 2、A MP 6000/星极魂 3、基准初始态。
                if (input.State.Poly >= 2)
                    return BlmStepOutcome.Action(0);
                if (input.State.Mp == 6_000 || input.State.Soul == 3)
                    return BlmStepOutcome.Action(300);
                return BlmStepOutcome.Action(1_000);
            }

            return BlmStepOutcome.Action(300);
        };
        return script;
    }

    // ─────────────────────────── 核心反例与顺序/轮转 ───────────────────────────

    [Fact]
    public void Counterexample_ShortWindowLeaderLosesToContinuationValue_SelectsB()
    {
        var result = Run(CounterexampleScenario(), CounterexampleScript());

        // A 在 T 领先 150：630+5*300=2130 vs 基准/B 480+5*300=1980。
        var baseline = result.Path("fire");
        var a = result.Path("despair");
        var b = result.Path("blizzard-iii");
        Assert.Equal(14_400, result.T);
        Assert.Equal(28_800, result.T2);
        Assert.Equal(31_200, result.EvaluationEndMs);
        Assert.True(result.StabilityChecked);
        Assert.Equal(39, result.ExpandedNodes);
        Assert.Equal(128, result.NodeBudget);
        Assert.Equal(150d, a.FirstWindowPotency - baseline.FirstWindowPotency);
        Assert.Equal(1_980d, baseline.FirstWindowPotency);
        Assert.Equal(2_130d, a.FirstWindowPotency);
        Assert.Equal(1_980d, b.FirstWindowPotency);

        // [T,T2) 续演：A/基准在强制移动槽少打 300（1500），B 多打该 300（1800）。
        Assert.Equal(1_500d, baseline.ContinuationPotency);
        Assert.Equal(1_500d, a.ContinuationPotency);
        Assert.Equal(1_800d, b.ContinuationPotency);
        Assert.Equal(300d, b.ContinuationPotency - a.ContinuationPotency);
        Assert.Equal(3_480d, baseline.TotalAtT2);
        Assert.Equal(3_630d, a.TotalAtT2);
        Assert.Equal(3_780d, b.TotalAtT2);

        // 完整对照（含延长一个基准 GCD 的稳定性样本）应选 B，而非只看 T 会选的 A。
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal(BlmReason.None, result.Reason);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
        Assert.Equal("blizzard-iii", result.SelectedPath?.FirstActionKey);
        Assert.True(a.TotalAtT2 > baseline.TotalAtT2);
        Assert.Equal(150d, b.TotalAtT2 - a.TotalAtT2);
        Assert.True(b.TotalAtT2 > baseline.TotalAtT2);
        Assert.True(b.TotalAtExtendedEnd > a.TotalAtExtendedEnd);
    }

    [Fact]
    public void ReversedCandidateOrder_SelectsSameFirstStepAndScores()
    {
        var forward = Run(CounterexampleScenario(), CounterexampleScript());
        var reversed = Run(CounterexampleScenario(), CounterexampleScript(reverse: true));

        Assert.Equal(BlmDecision.SelectAlternative, forward.Decision);
        Assert.Equal(BlmDecision.SelectAlternative, reversed.Decision);
        Assert.Equal("blizzard-iii", forward.SelectedActionKey);
        Assert.Equal("blizzard-iii", reversed.SelectedActionKey);
        Assert.Equal(forward.T2, reversed.T2);
        Assert.Equal(forward.EvaluationEndMs, reversed.EvaluationEndMs);
        Assert.Equal(forward.ExpandedNodes, reversed.ExpandedNodes);
        foreach (var key in new[] { "fire", "despair", "blizzard-iii" })
        {
            Assert.Equal(forward.Path(key).FirstWindowPotency, reversed.Path(key).FirstWindowPotency);
            Assert.Equal(forward.Path(key).ContinuationPotency, reversed.Path(key).ContinuationPotency);
            Assert.Equal(forward.Path(key).ExtendedContinuationPotency, reversed.Path(key).ExtendedContinuationPotency);
            Assert.Equal(forward.Path(key).TotalAtT2, reversed.Path(key).TotalAtT2);
        }
    }

    [Fact]
    public void Rollout_ExpandsRoundRobinByDepth_AcrossBaselineAndCandidates()
    {
        var trace = new List<(int Depth, string Path, bool Forced, long SlotStart)>();
        var script = CounterexampleScript();
        script.OnStep = input =>
        {
            var key = input.ForcedFirstStep?.ActionKey
                ?? (input.State.Soul == 3 || input.State.Mp == 6_000
                    ? "despair"
                    : input.State.Poly >= 2 ? "blizzard-iii" : "fire");
            trace.Add((input.Depth, key, input.ForcedFirstStep is not null, input.SlotStartMs));
        };
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal(39, trace.Count);
        Assert.Equal(3, trace.Count(static e => e.Depth == 0));
        // 每个深度固定一组基准 + 两个候选，且深度单调递增：按相同深度轮转。
        for (var depth = 0; depth <= 12; depth++)
        {
            var row = trace.Skip(depth * 3).Take(3).ToArray();
            Assert.All(row, e => Assert.Equal(depth, e.Depth));
            Assert.All(row, e => Assert.Equal(depth == 0, e.Forced));
            Assert.All(row, e => Assert.Equal(depth * 2_400L, e.SlotStart));
            Assert.Equal(new[] { "fire", "blizzard-iii", "despair" }, row.Select(static e => e.Path).ToArray());
        }

        Assert.Equal(13, result.Path("fire").NodeCount);
        Assert.Equal(13, result.Path("blizzard-iii").NodeCount);
        Assert.Equal(13, result.Path("despair").NodeCount);
    }

    [Fact]
    public void CandidatePool_AtMostTwoAlternatives_AndSeedKeepsOrderIndependentChoice()
    {
        BlmContinuationScript Pool()
        {
            var script = CounterexampleScript();
            var c = new BlmFirstStepSpec("xenoglossy", Potency: 1_000);
            script.Alternatives.Add(c);
            return script;
        }

        var scenario = CounterexampleScenario(seed: 7);
        var first = Run(scenario, Pool());
        var second = Run(scenario, Pool());
        var reversedScript = CounterexampleScript(reverse: true);
        reversedScript.Alternatives.Add(new BlmFirstStepSpec("xenoglossy", Potency: 1_000));
        var reversed = Run(scenario, reversedScript);

        // 基准 + 最多两个候选（总路径 ≤ 3），第三个候选不会被评估。
        Assert.Equal(3, first.Paths.Length);
        Assert.Equal(3, second.Paths.Length);
        Assert.Equal(3, reversed.Paths.Length);
        Assert.Equal(3 * 13, first.ExpandedNodes);
        Assert.Equal(first.SelectedActionKey, second.SelectedActionKey);
        Assert.Equal(first.SelectedActionKey, reversed.SelectedActionKey);
        Assert.Equal(first.Paths.Select(static p => p.FirstActionKey), reversed.Paths.Select(static p => p.FirstActionKey));
        Assert.Equal(first.Paths.Select(static p => p.TotalAtT2), reversed.Paths.Select(static p => p.TotalAtT2));
        Assert.Equal(7, first.Seed);
        Assert.True(first.Paths.Count(static p => !p.IsBaseline) <= 2);
    }

    [Fact]
    public void InfeasibleAlternative_DoesNotConsumeOneOfTheTwoFeasibleSlots()
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        script.Alternatives.Add(new BlmFirstStepSpec("aaa-overdraft", Potency: 10_000, MpCost: 99_999));
        script.Alternatives.Add(new BlmFirstStepSpec("despair", Potency: 630, NextState: static s => s with { Mp = 6_000, Soul = 3 }));
        script.Alternatives.Add(new BlmFirstStepSpec("blizzard-iii", Potency: 480, NextState: static s => s with { Poly = 2, Triple = 1, PolyOverflow = 1 }));
        script.Continuation = CounterexampleScript().Continuation;
        var result = Run(CounterexampleScenario(), script);

        // 排序最前的 aaa-overdraft 资源不足被先否决；两个可行首步仍全部获得评估槽位（总路径 ≤ 3）。
        Assert.Equal(3, result.Paths.Length);
        Assert.Contains(result.Paths, static p => p.FirstActionKey == "despair");
        Assert.Contains(result.Paths, static p => p.FirstActionKey == "blizzard-iii");
        Assert.DoesNotContain(result.Paths, static p => p.FirstActionKey == "aaa-overdraft");
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
        var rejection = Assert.Single(result.Rejections);
        Assert.Equal("aaa-overdraft", rejection.ActionKey);
        Assert.Equal(BlmRejectFlags.InsufficientResource, rejection.Rejection);
    }

    // ─────────────────────────── 边界与可信范围 ───────────────────────────

    [Theory]
    [InlineData(21_600)] // 缺 T2 之前的一半
    [InlineData(30_000)] // T2 可见但缺稳定性延长 GCD 的后半段
    public void TruncatedAxis_MissingSecondHalf_UnverifiedAndKeepsBaseline(long axisCoverageEndMs)
    {
        var result = Run(CounterexampleScenario(axisCoverageEndMs: axisCoverageEndMs), CounterexampleScript());

        Assert.Equal(BlmDecision.Unverified, result.Decision);
        Assert.Equal(BlmReason.TruncatedAxis, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(0, result.ExpandedNodes);
        Assert.Empty(result.Paths);
    }

    [Theory]
    [InlineData(28_000)] // 连 T2 都未覆盖
    [InlineData(30_000)] // 覆盖 T2 但未覆盖稳定性延长终点
    public void TrustedHorizonBeyondInput_UnverifiedAndKeepsBaseline(long trustedUntilMs)
    {
        var result = Run(CounterexampleScenario(trustedUntilMs: trustedUntilMs), CounterexampleScript());

        Assert.Equal(BlmDecision.Unverified, result.Decision);
        Assert.Equal(BlmReason.UntrustedHorizon, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(0, result.ExpandedNodes);
        Assert.Empty(result.Paths);
    }

    [Fact]
    public void CrossBoundaryEffect_CountedOnceByActualEffectTime()
    {
        // 槽位 5 在 T=14400 之前开始、在 14500 生效（跨界读条）；按生效时刻只计入 [T,T2)，不得同时计入首窗。
        var script = new BlmContinuationScript
        {
            Baseline = new BlmFirstStepSpec("fire", Potency: 480),
        };
        script.Alternatives.Add(new BlmFirstStepSpec("blizzard-iii", Potency: 480));
        script.Continuation = input =>
        {
            if (input.Depth == 5)
                return BlmStepOutcome.Action(300, effectTimeMs: 14_500, nextState: static s => s with { Mp = 7_000 });
            return BlmStepOutcome.Action(300);
        };
        var scenario = new BlmScenarioSpec(
            InitialState: new BlmStateSpec(),
            Axis: [],
            BaseGcdMs: 2_400,
            StartMs: 0,
            ActionDelayMs: 500);

        var result = Run(scenario, script);
        var baseline = result.Path("fire");
        var cross = baseline.Steps.Single(static s => s.SlotStartMs == 12_000);
        Assert.Equal(5, cross.Depth);
        Assert.Equal(14_500, cross.EffectTimeMs);
        Assert.Equal(300d, cross.Potency);
        Assert.Equal(1_680d, baseline.FirstWindowPotency); // 480 + 槽位 1..4 的 4*300；不含跨界的槽位 5
        Assert.Equal(2_100d, baseline.ContinuationPotency); // 槽位 5 的跨界 300 + 槽位 6..11 的 6*300
        Assert.Equal(300d, baseline.ExtendedContinuationPotency - baseline.ContinuationPotency);

        // 已生效总和 = 首窗 + 续演；槽位 5 只出现一次，不重复计分。
        var t2 = result.T2;
        var countedBeforeT2 = baseline.Steps
            .Where(s => s.Kind == BlmStepKind.Action && s.EffectTimeMs < t2)
            .Sum(static s => s.Potency);
        Assert.Equal(baseline.FirstWindowPotency + baseline.ContinuationPotency, countedBeforeT2);
        Assert.Equal(1, baseline.Steps.Count(static s => s.SlotStartMs == 12_000 && s.Kind == BlmStepKind.Action));

        // 窗口末状态按生效时间：跨界技能在 T 尚未生效，T2 前已生效。
        Assert.Equal(8_000u, baseline.WindowEndState.Mp);
        Assert.Equal(7_000u, baseline.ContinuationEndState.Mp);
        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.Tie, result.Reason);
    }

    [Fact]
    public void TrueFightEnd_TruncatesAtActualEndWithoutStabilityExtension()
    {
        var result = Run(CounterexampleScenario(fightEndMs: 19_200), CounterexampleScript());

        Assert.Equal(14_400, result.T);
        Assert.Equal(19_200, result.T2);
        Assert.Equal(19_200, result.EvaluationEndMs);
        Assert.False(result.StabilityChecked);
        Assert.Equal(24, result.ExpandedNodes); // 8 槽位 * 3 路径；槽位 8（起点 19200）不再展开
        var baseline = result.Path("fire");
        var a = result.Path("despair");
        var b = result.Path("blizzard-iii");
        Assert.Equal(2_280d, baseline.TotalAtT2);
        Assert.Equal(2_430d, a.TotalAtT2);
        Assert.Equal(2_580d, b.TotalAtT2);
        Assert.Equal(7, baseline.Steps.Max(static s => s.Depth));
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
    }

    [Fact]
    public void MidFightDowntime_ContinuesAfterReselectableAndExtendsT2ForSixUsableGcds()
    {
        var axis = new[]
        {
            new BlmAxisEventSpec(BlmAxisKind.Downtime, 16_800, 21_600),
        };
        var result = Run(CounterexampleScenario(axis: axis), CounterexampleScript());

        // T2 从 28800 延到 33600：槽位 7/8 停手，需再凑满 6 个可选 GCD（14400,21600,24000,26400,28800,31200）。
        Assert.Equal(14_400, result.T);
        Assert.Equal(33_600, result.T2);
        Assert.Equal(36_000, result.EvaluationEndMs);
        Assert.Equal(45, result.ExpandedNodes);

        var baseline = result.Path("fire");
        var a = result.Path("despair");
        var b = result.Path("blizzard-iii");
        Assert.Equal(1_980d, baseline.FirstWindowPotency);
        Assert.Equal(2_130d, a.FirstWindowPotency);
        Assert.Equal(1_800d, baseline.ContinuationPotency);
        Assert.Equal(1_800d, a.ContinuationPotency);
        Assert.Equal(1_800d, b.ContinuationPotency);
        Assert.Equal(3_930d, a.TotalAtT2);
        Assert.Equal(3_780d, baseline.TotalAtT2);

        // 停手槽位合法空过；重新可选后的槽位 9（起点 21600、生效 22100）确实计入续演。
        Assert.Equal(BlmStepKind.Skip, baseline.Steps.Single(static s => s.Depth == 7).Kind);
        Assert.Equal(BlmStepKind.Skip, baseline.Steps.Single(static s => s.Depth == 8).Kind);
        var afterDowntime = baseline.Steps.Single(static s => s.SlotStartMs == 21_600);
        Assert.Equal(BlmStepKind.Action, afterDowntime.Kind);
        Assert.Equal(22_100, afterDowntime.EffectTimeMs);
        Assert.Equal(300d, afterDowntime.Potency);
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("despair", result.SelectedActionKey);
    }

    [Fact]
    public void KnownMovementNearT2_ExtendsToFirstLegalGcdAfterMovement()
    {
        var axis = new[] { new BlmAxisEventSpec(BlmAxisKind.ForcedMovement, 26_400, 30_000) };
        var result = Run(CounterexampleScenario(axis: axis), CounterexampleScript());

        // 移动 [26400,30000) 后第一发合法 GCD 起点 31200，T2 延到 33600 以完整覆盖该 GCD。
        Assert.Equal(33_600, result.T2);
        Assert.Equal(36_000, result.EvaluationEndMs);
        Assert.Equal(45, result.ExpandedNodes);
        var baseline = result.Path("fire");
        var b = result.Path("blizzard-iii");
        var a = result.Path("despair");
        Assert.Equal(1_800d, baseline.ContinuationPotency);
        Assert.Equal(2_100d, b.ContinuationPotency);
        Assert.Equal(1_800d, a.ContinuationPotency);
        Assert.Equal(4_080d, b.TotalAtT2);
        var firstLegal = baseline.Steps.Single(static s => s.SlotStartMs == 31_200);
        Assert.Equal(BlmStepKind.Action, firstLegal.Kind);
        Assert.Equal(31_700, firstLegal.EffectTimeMs);
        Assert.Equal(300d, firstLegal.Potency);
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
    }

    [Fact]
    public void AffectedBuffWindow_ExtendsT2ToNearestWindowEnd()
    {
        var axis = new[]
        {
            CounterexampleMovement,
            new BlmAxisEventSpec(BlmAxisKind.BuffWindow, 24_000, 36_000),
        };
        var result = Run(CounterexampleScenario(axis: axis), CounterexampleScript());

        Assert.Equal(36_000, result.T2);
        Assert.Equal(38_400, result.EvaluationEndMs);
        Assert.Equal(48, result.ExpandedNodes);
        var baseline = result.Path("fire");
        var b = result.Path("blizzard-iii");
        Assert.Equal(2_400d, baseline.ContinuationPotency); // 槽位 6..14 内的 8 个 300（槽位 7 移动空过）
        Assert.Equal(2_700d, b.ContinuationPotency);
        Assert.Equal(4_680d, b.TotalAtT2);
        var insideWindow = baseline.Steps.Single(static s => s.SlotStartMs == 33_600);
        Assert.Equal(34_100, insideWindow.EffectTimeMs);
        Assert.Equal(300d, insideWindow.Potency);
        Assert.True(insideWindow.EffectTimeMs < result.T2);
        // 槽位 15 起点 36000 恰为 T2，其生效 36500 仅进入稳定性延长样本。
        Assert.Equal(300d, baseline.ExtendedContinuationPotency - baseline.ContinuationPotency);
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
    }

    // ─────────────────────────── 拒绝、回退与稳定性 ───────────────────────────

    [Theory]
    [InlineData(9_000, 0, 0, 0, false, BlmRejectFlags.InsufficientResource)]
    [InlineData(100, 8_000, 0, 0, false, BlmRejectFlags.ResourceFloorUnmet)]
    [InlineData(0, 0, 2, 0, false, BlmRejectFlags.InsufficientResource)]
    [InlineData(0, 0, 0, 1, false, BlmRejectFlags.InsufficientResource)]
    [InlineData(0, 0, 0, 0, true, BlmRejectFlags.InsufficientResource)]
    public void InsufficientResources_RejectAlternativeBeforeRollout(
        int mpCost,
        int minimumMpAfter,
        int polyglotCost,
        int triplecastCost,
        bool requiresInstant,
        BlmRejectFlags expected)
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        script.Alternatives.Add(new BlmFirstStepSpec(
            "despair",
            Potency: 10_000,
            MpCost: (uint)mpCost,
            MinimumMpAfter: (uint)minimumMpAfter,
            PolyglotCost: (byte)polyglotCost,
            TriplecastCost: (byte)triplecastCost,
            RequiresInstant: requiresInstant));
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.CandidatesRejected, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(0, result.ExpandedNodes);
        var rejection = Assert.Single(result.Rejections);
        Assert.Equal("despair", rejection.ActionKey);
        Assert.Equal(expected, rejection.Rejection);
        Assert.Equal("FirstStep", rejection.Stage);
    }

    [Theory]
    [InlineData(BlmRejectFlags.TakesHit)]
    [InlineData(BlmRejectFlags.ViolatesConstraint)]
    [InlineData(BlmRejectFlags.Expired)]
    [InlineData(BlmRejectFlags.ResourceFloorUnmet)]
    public void InvalidFirstStepFlags_AreRejectedBeforeComparison(BlmRejectFlags flag)
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        script.Alternatives.Add(new BlmFirstStepSpec("despair", Potency: 10_000, Rejection: flag));
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.CandidatesRejected, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(0, result.ExpandedNodes);
        Assert.Equal(flag, Assert.Single(result.Rejections).Rejection);
    }

    [Fact]
    public void FirstStepEffectAfterExpiry_IsRejected()
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        script.Alternatives.Add(new BlmFirstStepSpec("despair", Potency: 10_000, ExpiresAtMs: 100));
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.CandidatesRejected, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        var rejection = Assert.Single(result.Rejections);
        Assert.Equal("despair", rejection.ActionKey);
        Assert.Equal(BlmRejectFlags.Expired, rejection.Rejection);
        Assert.Equal("Continuation", rejection.Stage);
    }

    [Fact]
    public void NodeBudgetOverrun_At128Nodes_WholeComparisonFallsBackToBaseline()
    {
        var axis = new[]
        {
            CounterexampleMovement,
            new BlmAxisEventSpec(BlmAxisKind.BuffWindow, 2_400, 100_800), // T2=100800 -> 延长终点 103200 -> 每路径 43 节点，共 129 > 128
        };
        var result = Run(CounterexampleScenario(axis: axis, nodeBudget: 128), CounterexampleScript());

        Assert.Equal(100_800, result.T2);
        Assert.Equal(103_200, result.EvaluationEndMs);
        Assert.Equal(BlmDecision.Unverified, result.Decision);
        Assert.Equal(BlmReason.NodeBudgetExceeded, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(128, result.ExpandedNodes);
        Assert.Equal(128, result.NodeBudget);
    }

    [Fact]
    public void NodeBudgetTooSmall_WholeComparisonFallsBackToBaseline()
    {
        var result = Run(CounterexampleScenario(nodeBudget: 20), CounterexampleScript());

        Assert.Equal(BlmDecision.Unverified, result.Decision);
        Assert.Equal(BlmReason.NodeBudgetExceeded, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(20, result.ExpandedNodes);
        Assert.Equal(20, result.NodeBudget);
    }

    [Fact]
    public void MissingContinuationOutcome_FallsBackAsWholeComparison_NotFirstFinished()
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        // 完整候选 B 可在 T2 领先基准；高威力候选 xenoglossy 在第 3 步缺对照。
        script.Alternatives.Add(new BlmFirstStepSpec("blizzard-iii", Potency: 480, NextState: static s => s with { Triple = 1 }));
        script.Alternatives.Add(new BlmFirstStepSpec("xenoglossy", Potency: 10_000, NextState: static s => s with { Soul = 7 }));
        var baseContinuation = CounterexampleScript().Continuation!;
        script.Continuation = input =>
            input.State.Soul == 7 && input.Depth >= 3
                ? BlmStepOutcome.Missing()
                : baseContinuation(input);
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(BlmDecision.Unverified, result.Decision);
        Assert.Equal(BlmReason.IncompleteContinuation, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(3, result.Paths.Length);
        Assert.False(result.Path("xenoglossy").IsComplete);
        Assert.True(result.Path("blizzard-iii").IsComplete);
        Assert.True(result.Path("blizzard-iii").TotalAtT2 > result.Path("fire").TotalAtT2);
    }

    [Fact]
    public void RankingReversalAfterOneMoreGcd_KeepsBaseline()
    {
        var result = Run(CounterexampleScenario(), CounterexampleScript(tailReversal: true));

        // T2 时 B(3780) > A(3630) > 基准(3480)；延长一个基准 GCD 后基准 4480 反超 B 3780。
        var baseline = result.Path("fire");
        var a = result.Path("despair");
        var b = result.Path("blizzard-iii");
        Assert.Equal(3_480d, baseline.TotalAtT2);
        Assert.Equal(3_630d, a.TotalAtT2);
        Assert.Equal(3_780d, b.TotalAtT2);
        Assert.Equal(4_480d, baseline.TotalAtExtendedEnd);
        Assert.Equal(3_780d, b.TotalAtExtendedEnd);
        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.UnstableRanking, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
    }

    [Fact]
    public void Tie_EqualOutputAndDelay_KeepsBaseline()
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        script.Alternatives.Add(new BlmFirstStepSpec("blizzard-iii", Potency: 480));
        script.Continuation = CounterexampleScript().Continuation;
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(result.Path("fire").TotalAtT2, result.Path("blizzard-iii").TotalAtT2);
        Assert.Equal(result.Path("fire").ReturnDelayMs, result.Path("blizzard-iii").ReturnDelayMs);
        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.Tie, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.True(result.StabilityChecked);
    }

    [Fact]
    public void LowerReturnDelay_BreaksOutputTieOnly()
    {
        var baseline = new BlmFirstStepSpec("fire", Potency: 480, ReturnDelayMs: 800);
        var script = new BlmContinuationScript { Baseline = baseline };
        script.Alternatives.Add(new BlmFirstStepSpec("blizzard-iii", Potency: 480, ReturnDelayMs: 400));
        script.Continuation = input =>
        {
            var gcd = input.Scenario.BaseGcdMs;
            var inMovement = (input.Scenario.Axis ?? []).Any(e => e.Kind == BlmAxisKind.ForcedMovement && input.SlotStartMs < e.EndMs && input.SlotStartMs + gcd > e.StartMs);
            return inMovement && input.SlotStartMs >= input.Scenario.StartMs + 6L * gcd ? BlmStepOutcome.Skip() : BlmStepOutcome.Action(300);
        };
        var result = Run(CounterexampleScenario(), script);

        var baselinePath = result.Path("fire");
        var candidate = result.Path("blizzard-iii");
        Assert.Equal(baselinePath.TotalAtT2, candidate.TotalAtT2);
        Assert.Equal(800, baselinePath.ReturnDelayMs);
        Assert.Equal(400, candidate.ReturnDelayMs);
        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
    }

    [Fact]
    public void StateDifferenceAffectsNextKnownMechanicWithoutSample_KeepsBaseline()
    {
        // B 的窗口末通晓为 2，基准为 1；下一已知机制（16800）关心通晓，但采样 38400 超出 T2=28800 → 无后续样本。
        var mechanics = new[]
        {
            new BlmMechanicSpec(AtMs: 16_800, SampleAtMs: 38_400, RequiredResources: BlmResource.Polyglot),
        };
        var result = Run(CounterexampleScenario(mechanics: mechanics), CounterexampleScript());

        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.StateDifferenceNeedsSample, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.NotEqual(result.Path("fire").WindowEndState.Poly, result.Path("blizzard-iii").WindowEndState.Poly);
    }

    [Fact]
    public void StateDifferenceAffectsKnownMechanicWithSample_AllowsAlternative()
    {
        var mechanics = new[]
        {
            new BlmMechanicSpec(AtMs: 16_800, SampleAtMs: 19_200, RequiredResources: BlmResource.Polyglot),
        };
        var result = Run(CounterexampleScenario(mechanics: mechanics), CounterexampleScript());

        Assert.Equal(BlmDecision.SelectAlternative, result.Decision);
        Assert.Equal("blizzard-iii", result.SelectedActionKey);
        Assert.True(result.Path("blizzard-iii").TotalAtT2 > result.Path("fire").TotalAtT2);
    }

    [Fact]
    public void WindowEndResources_RetainMpPhasePolyglotTriplecastAndOverflowComparisons()
    {
        var result = Run(CounterexampleScenario(), CounterexampleScript());

        var baseline = result.Path("fire");
        var a = result.Path("despair");
        var b = result.Path("blizzard-iii");
        Assert.Equal(new BlmStateSpec(), baseline.WindowEndState);
        Assert.Equal(new BlmStateSpec(Mp: 6_000, Soul: 3), a.WindowEndState);
        Assert.Equal(new BlmStateSpec(Poly: 2, Triple: 1, PolyOverflow: 1), b.WindowEndState);

        // 续演终点：B 在移动槽消耗三连充能；通晓与溢出计数保留对照。
        Assert.Equal(0, b.ContinuationEndState.Triple);
        Assert.Equal(2, b.ContinuationEndState.Poly);
        Assert.Equal(1, b.ContinuationEndState.PolyOverflow);
        Assert.Equal(3, baseline.ContinuationEndState.Af);
        Assert.Equal(8_000u, baseline.ContinuationEndState.Mp);
    }

    [Fact]
    public void RecursiveEvaluation_IsDetectedAndFallsBackToBaseline()
    {
        var scenario = CounterexampleScenario();
        var script = CounterexampleScript();
        script.RecursiveCall = () =>
        {
            var inner = BlmContinuationHost.Instance.Run(scenario, script);
            Assert.Equal(BlmDecision.Unverified, inner.Decision);
            Assert.Equal(BlmReason.RecursiveEvaluation, inner.Reason);
        };
        var result = Run(scenario, script);

        Assert.Equal(BlmDecision.Unverified, result.Decision);
        Assert.Equal(BlmReason.RecursiveEvaluation, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
    }

    [Fact]
    public void NoAlternatives_KeepsBaselineWithoutClaimingUnverified()
    {
        var script = new BlmContinuationScript { Baseline = new BlmFirstStepSpec("fire", Potency: 480) };
        var result = Run(CounterexampleScenario(), script);

        Assert.Equal(BlmDecision.KeepBaseline, result.Decision);
        Assert.Equal(BlmReason.NoFeasibleCandidate, result.Reason);
        Assert.Equal("fire", result.SelectedActionKey);
        Assert.Equal(0, result.ExpandedNodes);
    }
}

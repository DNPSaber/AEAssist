using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 按帧验证策略确认槽位（<c>.Confirm</c>）与爆发暂缓租约（<c>HoldBurst</c>/<c>ReleaseBurst</c>）的生命周期、
/// 阶段边界退出优先于超时判定、执行历史截断不可判定语义、以及脱战复位隔离。
/// </summary>
public sealed class TimelineStrategyScopeTests
{
    private static readonly ActionCatalogKey Key = new("test.burst");

    [Fact]
    public void HoldBurstTimesOutAtMaxDurationAndReleaseBurstClearsEarly()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class HoldBurstScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnPhaseEnter("global").HoldBurst(maxDurationMs: 500, phaseBound: false);
                    plan.AtPhaseTime("global", 200, windowMs: 100).ReleaseBurst();
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var timeline = Publish(compiled, plan);

        Assert.Empty(Tick(timeline, 100));
        Assert.True(timeline.ScopeHoldsBurst);
        Assert.Empty(Tick(timeline, 299));
        Assert.True(timeline.ScopeHoldsBurst);

        // AtPhaseTime(200) -> ReleaseBurst 提前释放
        Assert.Empty(Tick(timeline, 300));
        Assert.False(timeline.ScopeHoldsBurst);
        Assert.Equal(0, timeline.ScopeTimeouts);

        // 脱战后新一场仅测试超时路径（跳过 ReleaseBurst 窗口）
        timeline.Tick(default);
        Assert.Empty(Tick(timeline, 1000));
        Assert.True(timeline.ScopeHoldsBurst);
        Assert.Empty(Tick(timeline, 1499));
        Assert.True(timeline.ScopeHoldsBurst);
        Assert.Empty(Tick(timeline, 1500));
        Assert.False(timeline.ScopeHoldsBurst);
        Assert.Equal(1, timeline.ScopeTimeouts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PhaseTransitionEndsOnlyPhaseBoundHoldBurst(bool bound)
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.Time(200))], []),
            new TimelinePhase("p2", null, null, [], [], [], []),
        ]);
        var schedule = new TimelineSchedule(2000, [], [], [], [], [], graph);

        var source = $$"""
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class BoundHoldScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p1").HoldBurst(maxDurationMs: 1000, phaseBound: {{(bound ? "true" : "false")}});
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan, schedule);
        var timeline = Publish(compiled, plan, schedule);

        Assert.Empty(Tick(timeline, 100));
        Assert.True(timeline.ScopeHoldsBurst);

        Tick(timeline, 300);
        Assert.Equal("p2", timeline.PhaseState.PhaseId);
        Assert.Equal(!bound, timeline.ScopeHoldsBurst);
        Assert.Equal(bound ? 1 : 0, timeline.PhaseBoundScopeExits);
        Assert.Equal(0, timeline.ScopeTimeouts);

        if (!bound)
        {
            Tick(timeline, 1100);
            Assert.False(timeline.ScopeHoldsBurst);
            Assert.Equal(1, timeline.ScopeTimeouts);
        }
    }

    [Fact]
    public void ReentrantSelfTransitionEndsAPhaseBoundHoldWhilePhaseIdStaysSame()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase("p1", null, null, [], [], [new("p1", TimelinePhaseTrigger.Time(200))], [], reentrant: true),
        ]);
        var schedule = new TimelineSchedule(2000, [], [], [], [], [], graph);

        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class ReentrantHoldScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    // 超时与自转移落在同一帧：阶段代次判据先判定，只记 PhaseBoundScopeExits。
                    plan.AtPhaseTime("p1", 0, windowMs: 100).HoldBurst(maxDurationMs: 200, phaseBound: true);
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan, schedule);
        var timeline = Publish(compiled, plan, schedule);

        Tick(timeline, 100);
        Assert.True(timeline.ScopeHoldsBurst);
        Tick(timeline, 250);
        Assert.Equal("p1", timeline.PhaseState.PhaseId);
        Assert.Equal(0, timeline.PhaseState.TransitionCount);

        Tick(timeline, 300);
        Assert.Equal("p1", timeline.PhaseState.PhaseId);
        Assert.Equal(1, timeline.PhaseState.TransitionCount);
        Assert.Equal(1, timeline.PhaseBoundScopeExits);
        Assert.Equal(0, timeline.ScopeTimeouts);

        // 新 run 从零开始
        timeline.Tick(default);
        Assert.Equal(0, timeline.PhaseBoundScopeExits);
    }

    [Fact]
    public void OnlyFreshMatchingSubmissionAndConfirmationSatisfiesConfirm()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class ConfirmScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnPhaseEnter("global").UseCommand("request").Confirm("test.burst", timeoutMs: 1000, phaseBound: false);
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var timeline = Publish(compiled, plan);

        var old = Submitted(1, 100);
        Assert.Equal(["request"], Tick(timeline, 100, old));
        Assert.Empty(Tick(timeline, 110, old, Confirmed(old, 2, 110)));

        var stale = Submitted(3, 99);
        Assert.Empty(Tick(timeline, 120, stale, Confirmed(stale, 4, 120)));

        var other = Submitted(5, 130) with { ActorObjectId = 2 };
        Assert.Empty(Tick(timeline, 140, other, Confirmed(other, 6, 140)));

        var unrelated = Submitted(7, 150) with { ActionKey = new("test.other") };
        Assert.Empty(Tick(timeline, 160, unrelated, Confirmed(unrelated, 8, 160)));

        var rejected = Submitted(9, 170);
        Assert.Empty(Tick(timeline, 180, rejected, Confirmed(rejected, 10, 180) with { State = ExecutionHistoryState.Rejected }));

        var current = Submitted(11, 190);
        Assert.Empty(Tick(timeline, 190, current));
        Assert.Empty(Tick(timeline, 200, current, Confirmed(rejected, 12, 200)));
        Assert.Equal(0, timeline.Confirmations);

        var confirmed = Confirmed(current, 13, 210);
        Assert.Empty(Tick(timeline, 210, current, confirmed));
        Assert.Equal(1, timeline.Confirmations);

        timeline.Tick(default);
        Assert.Equal(0, timeline.Confirmations);
    }

    [Fact]
    public void TruncationCoveringWaitReportsUndecidableInsteadOfUnconfirmedCommand()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class ConfirmTruncScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnPhaseEnter("global").UseCommand("request").Confirm("test.burst", timeoutMs: 500, phaseBound: false);
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var timeline = Publish(compiled, plan);

        Assert.Equal(["request"], Tick(timeline, 100));

        // 截断水位 150 覆盖起点 100 -> 不可判定，只记一次
        Assert.Empty(Tick(timeline, 200, cutoffMs: 150));
        Assert.Equal(0, timeline.Confirmations);
        Assert.Equal(0, timeline.UnconfirmedCommands);
        Assert.Equal(1, timeline.UndecidableConfirmations);

        Assert.Empty(Tick(timeline, 300, cutoffMs: 250));
        Assert.Equal(1, timeline.UndecidableConfirmations);

        // 超时后计入 ScopeTimeouts，但不计入 UnconfirmedCommands
        Assert.Empty(Tick(timeline, 600, cutoffMs: 250));
        Assert.Equal(1, timeline.ScopeTimeouts);
        Assert.Equal(0, timeline.UnconfirmedCommands);
        Assert.Equal(1, timeline.UndecidableConfirmations);
    }

    [Theory]
    [InlineData(99L, false)]
    [InlineData(100L, true)]
    [InlineData(150L, true)]
    public void CutoffCoveringWaitStartDecidesWhetherWaitIsUndecidable(long cutoffMs, bool undecidable)
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class CutoffConfirmScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnPhaseEnter("global").UseCommand("request").Confirm("test.burst", timeoutMs: 500, phaseBound: false);
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var timeline = Publish(compiled, plan);

        Assert.Equal(["request"], Tick(timeline, 100));
        Assert.Empty(Tick(timeline, 200, cutoffMs: cutoffMs));
        Assert.Equal(undecidable ? 1 : 0, timeline.UndecidableConfirmations);
    }

    [Fact]
    public void LaterVerifiableConfirmationClearsEarlierUndecidableCount()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class RecoverConfirmScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("global");
                    plan.OnPhaseEnter("global").UseCommand("request").Confirm("test.burst", timeoutMs: 1000, phaseBound: false);
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan);
        var timeline = Publish(compiled, plan);

        Assert.Equal(["request"], Tick(timeline, 100));
        Assert.Empty(Tick(timeline, 200, cutoffMs: 150));
        Assert.Equal(1, timeline.UndecidableConfirmations);

        var started = Submitted(1, 150);
        var confirmed = Confirmed(started, 2, 210);
        Assert.Empty(Tick(timeline, 210, cutoffMs: 150, started, confirmed));
        Assert.Equal(1, timeline.Confirmations);
        Assert.Equal(0, timeline.UndecidableConfirmations);
        Assert.Equal(0, timeline.UnconfirmedCommands);
    }

    [Fact]
    public void PhaseBoundConfirmExitsOnPhaseTransitionInsteadOfTimeout()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.Time(200))], []),
            new TimelinePhase("p2", null, null, [], [], [], []),
        ]);
        var schedule = new TimelineSchedule(2000, [], [], [], [], [], graph);

        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ScopeScripts;

            public sealed class PhaseConfirmScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p1").UseCommand("request").Confirm("test.burst", timeoutMs: 200, phaseBound: true);
                }
            }
            """;

        using var compiled = CompileScript(source, out var plan, schedule);
        var timeline = Publish(compiled, plan, schedule);

        Assert.Equal(["request"], Tick(timeline, 100));
        // 300ms 既是超时点也是阶段转换点：阶段边界优先
        Tick(timeline, 300);
        Assert.Equal("p2", timeline.PhaseState.PhaseId);
        Assert.Equal(1, timeline.PhaseBoundScopeExits);
        Assert.Equal(0, timeline.ScopeTimeouts);
        Assert.Equal(0, timeline.UnconfirmedCommands);
    }

    private static CompiledTimelineScript CompileScript(string source, out TimelineCompiledJobPlan plan, TimelineSchedule? schedule = null)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "Scope.cs");
        File.WriteAllText(path, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Scope.cs", path, source)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        plan = extraction.Plan!;
        return compile.Compiled!;
    }

    private static TimelineInterpreter Publish(CompiledTimelineScript compiled, TimelineCompiledJobPlan plan, TimelineSchedule? schedule = null)
    {
        var owner = PackageSessionKey.Create("strategy");
        var timeline = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, timeline.Publish(new TimelinePublication(owner, schedule, ["Scope.cs"], plan, compiled), owner));
        return timeline;
    }

    private static string[] Tick(TimelineInterpreter timeline, long nowMs, params ExecutionHistoryEntry[] entries) =>
        Tick(timeline, nowMs, 0, entries);

    private static string[] Tick(TimelineInterpreter timeline, long nowMs, long cutoffMs, params ExecutionHistoryEntry[] entries)
    {
        timeline.Tick(new CombatFrame
        {
            Header = new(nowMs, 1, 1),
            Player = new() { ObjectId = 1, InCombat = true },
            Encounter = new() { InCombat = true },
            ExecutionHistory = new(entries, cutoffMs)
        });
        return timeline.DrainDispatched().ToArray().OfType<NamedCommandInvocationAction>().Select(action => action.Name).ToArray();
    }

    private static ExecutionHistoryEntry Submitted(long sequence, long nowMs) =>
        new(sequence, new AttemptId(1, sequence), null, Key, 123, 1, null, null, nowMs,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);

    private static ExecutionHistoryEntry Confirmed(ExecutionHistoryEntry start, long sequence, long nowMs) =>
        start with { Sequence = sequence, OccurredAtMs = nowMs, State = ExecutionHistoryState.Confirmed, Evidence = ExecutionEvidenceKind.ActionEffect };
}

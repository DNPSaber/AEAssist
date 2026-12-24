using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// `ActivePlan.ProgressSequence` 仅在真实进展时递增（排除每帧重复的 `ExecuteSelected` 与 `Waited`），
// 防止等窗口或等待帧以帧率刷满 128 条诊断环形缓冲。
public sealed class PlanProgressSequenceTests
{
    // ① 每帧被选中但未推进时：`ProgressSequence` 不变，环形历史序号 `TransitionSequence` 照常 +30。
    [Fact]
    public void AnExecuteSelectedStepDoesNotCountAsProgress()
    {
        const int frames = 30;
        var scheduler = new CombatScheduler();
        RegisterSingleStepPlan(scheduler);
        var rotation = new AlwaysSelectingRotation(Intent(30, ActionLane.Gcd));
        var host = new Host();
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));

        // 第一帧把 plan 激活起来（`Activated` 是真进展，所以它是基线的一部分，不是被测对象）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), host, rotation, true, false), nowMs: 100);
        var progressBefore = scheduler.ActivePlanProgressSequence;
        var transitionBefore = scheduler.ActivePlanTransitionSequence;
        var planCallsBefore = rotation.PlanCalls;
        Assert.True(progressBefore > 0, $"the activation itself must count as progress: {progressBefore}");
        Assert.Equal(PlanState.Active, scheduler.PlanState);

        var nowMs = 116L;
        for (var index = 0; index < frames; index++)
        {
            var at = nowMs;
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(at, gcd: 2_000), host, rotation, true, false), nowMs: at);
            nowMs += 16;
        }

        // 回调每帧都被调：步骤确实在重评，不是"没跑到"，而是"跑了没进展"。
        Assert.Equal(planCallsBefore + frames, rotation.PlanCalls);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(0, scheduler.ActivePlanSnapshot!.Value.RetryCount);
        // 进展一步都没走——这 30 帧里唯一的状态变化是 `ExecuteSelected`。
        Assert.Equal(progressBefore, scheduler.ActivePlanProgressSequence);
        // 而历史序号照旧 +30：它是历史条目的编号，不是"有没有进展"。
        Assert.Equal(transitionBefore + frames, scheduler.ActivePlanTransitionSequence);
    }

    // ② 真实状态变化（服务器 `Confirmed`）必须推进 `ProgressSequence` 并落入 `last=`。
    [Fact]
    public void AConfirmedStepStillCounts()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
            .WithSteps([new("01.first"), new("02.second")])
            .WithCallback((_, _) => PlanStepResult.Wait)]);
        var rotation = new ScriptedStepsRotation([PlanStepResult.Execute(Intent(10)), PlanStepResult.Wait]);
        var host = new Host();
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));

        // 帧 1：首步给出意图、提交成功（尝试绑定）。帧 2：服务器确认这一发 → 步骤推进到第二步。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), nowMs: 100);
        var beforeConfirm = scheduler.ActivePlanProgressSequence;
        Assert.Equal("01.first", scheduler.ActivePlanSnapshot!.Value.StepKey);

        var confirmation = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), host, rotation, true, false), [confirmation], 110);

        // 确认这一步状态变化本身就值 +1（它把步骤推到了下一步，没有人能说它不是进展）。
        Assert.Equal(beforeConfirm + 1, scheduler.ActivePlanProgressSequence);
        // 行尾的 `last=` 也钉住种类：这一次进展必须自称 Confirmed，别被后续的 `Waited` 顶掉。
        Assert.Contains(scheduler.Diagnostics, x => x.Contains("last=Confirmed", StringComparison.Ordinal));
        Assert.Equal("02.second", scheduler.ActivePlanSnapshot!.Value.StepKey);
    }

    // ③ 等待中的步骤连跑 30 帧仅产出 1 条 `ACR plan:`，`ProgressSequence` 保持不变。
    [Fact]
    public void ConsecutiveExecuteSelectedEmitsASinglePlanLine()
    {
        const int frames = 30;
        var scheduler = new CombatScheduler();
        RegisterSingleStepPlan(scheduler);
        var rotation = new AlwaysSelectingRotation(Intent(30, ActionLane.Gcd));
        var host = new Host();
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));

        var nowMs = 100L;
        for (var index = 0; index < frames; index++)
        {
            var at = nowMs;
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(at, gcd: 2_000), host, rotation, true, false), nowMs: at);
            nowMs += 16;
        }

        Assert.Equal(frames, rotation.PlanCalls);
        Assert.Single(scheduler.Diagnostics);
        Assert.Equal(1, scheduler.Diagnostics.Count(x => x.StartsWith("ACR plan:", StringComparison.Ordinal)));
        // 行尾的 `last=` 只报"让 progress 走到这个值的那一次状态变化"——它不可能是 `ExecuteSelected`。
        Assert.Contains("last=Activated", scheduler.Diagnostics[0], StringComparison.Ordinal);
        Assert.Equal(1, scheduler.ActivePlanProgressSequence);
    }

    private static void RegisterSingleStepPlan(CombatScheduler scheduler)
        => scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
            .WithSteps([new("step")])
            .WithCallback((_, _) => PlanStepResult.Wait)]);



    // 每帧都给同一个意图、从不推进也不完成：一个"被选中但不推进"的步骤的形状。
    private sealed class AlwaysSelectingRotation(ActionIntent intent) : IRotationCallbackHost
    {
        public string Name => "test";
        public string Author => "test";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("resolver", ResolverLane.Ogcd)];
        public int PlanCalls { get; private set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation) { PlanCalls++; return PlanStepResult.Execute(intent); }
        public void Dispose() { }
    }

    private sealed class ScriptedStepsRotation(IReadOnlyList<PlanStepResult> results) : IRotationCallbackHost
    {
        private int _index;
        public string Name => "test";
        public string Author => "test";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("resolver", ResolverLane.Ogcd)];
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation)
            => _index < results.Count ? results[_index++] : PlanStepResult.Wait;
        public void Dispose() { }
    }
}

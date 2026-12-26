using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
// 逐类型别名：不引入整个 MemApi 命名空间，否则其 ActionKind 会与契约侧同名枚举打架。
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine.Tests;

// `CombatSchedulerTests` 的 partial 另一半：结算与终态、计划中断、Update 诊断、步骤重试与预算、同帧再决策。
public sealed partial class CombatSchedulerTests
{
    private sealed class SettlementAreaRotation(ActionIntent intent, ActionCatalog catalog) : TestRotation(intent), IRotationCallbackHost
    {
        ActionCatalog IRotationCallbackHost.ActionCatalog => catalog;
    }

    private sealed class SettlementAreaTargets(ulong animationTarget) : AEAssist4.Framework.MemApi.IActionEffectTargetSource
    {
        private readonly ulong[] _targets = [42, 20, 99];

        public ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId)
        {
            animationTargetId = animationTarget;
            return _targets;
        }
    }

    [Theory]
    [InlineData(true, 0UL, ActionAttemptState.Confirmed)]
    [InlineData(false, 0UL, ActionAttemptState.Confirmed)]
    [InlineData(true, 20UL, ActionAttemptState.Confirmed)]
    [InlineData(true, 99UL, ActionAttemptState.Submitted)]
    [InlineData(false, 99UL, ActionAttemptState.Confirmed)]
    public void HitListAndAnimationEvidenceConfirmWithoutCatalogDeclaration(
        bool isHostile, ulong animationTarget, ActionAttemptState expected)
    {
        const uint actionId = 24397;
        var intent = Intent(actionId) with { Target = ActionTarget.ForObjectId(20) };
        var scheduler = new CombatScheduler { ActionEffectTargetSource = new SettlementAreaTargets(animationTarget) };
        var host = new Host { Target = ResolvedActionTarget.ForObjectId(20) };
        var rotation = new SettlementAreaRotation(intent, new ActionCatalog([]));
        var enemy = default(EntitySnapshot) with
        {
            ObjectId = 20,
            IsHostile = isHostile,
            IsDead = false,
            IsTargetable = true
        };

        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Entities = new[] { enemy }, EntityIndex = default, Encounter = frame.Encounter with { InCombat = true } },
            State(100), host, rotation, true, false));
        Assert.Equal(1, host.Requests);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);

        var hit = new CombatEvent(CombatEventKind.ActionEffect, 7, actionId, 110, 2, 1, 42);
        WithFrame(frame => scheduler.ExecuteFrame(frame with { Encounter = frame.Encounter with { InCombat = true } },
            State(110), host, rotation, true, false), [hit], 110);

        Assert.Equal(expected, scheduler.Attempts[0].State);
    }

    [Fact]
    public void RejectionTimeoutAndConflictingEvidenceReachOneTerminalState()
    {
        var rejected = PlanWithAttempt();
        WithFrame(frame => rejected.Scheduler.ExecuteFrame(frame, State(101), rejected.Host, rejected.Rotation, true, false), [new(CombatEventKind.ActionEffect, 7, 10, 101, 1, 1, 7, ErrorCode.RequestNotAccepted)], 101);
        Assert.Equal(PlanAbortReason.AttemptRejected, rejected.Scheduler.PlanAbortReason);

        var timedOut = PlanWithAttempt();
        var success = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1);
        WithFrame(frame => timedOut.Scheduler.ExecuteFrame(frame, State(110), timedOut.Host, timedOut.Rotation, true, false), [success, success with { SourceOrdinal = 2, ErrorCode = ErrorCode.RequestNotAccepted }], 110);
        Assert.Equal(ActionAttemptState.Submitted, timedOut.Scheduler.Attempts[0].State);
        WithFrame(frame => timedOut.Scheduler.ExecuteFrame(frame, State(3100), timedOut.Host, timedOut.Rotation, true, false), nowMs: 3100);
        Assert.Equal(ActionAttemptState.TimedOut, timedOut.Scheduler.Attempts[0].State);
        Assert.Equal(PlanAbortReason.AttemptTimedOut, timedOut.Scheduler.PlanAbortReason);
        Assert.Single(timedOut.Scheduler.Diagnostics, x => x.StartsWith("TimedOut:", StringComparison.Ordinal));
    }

    [Fact]
    public void DynamicPlanCallbackFaultExplicitAbortAndRequestFailureAbort()
    {
        var faulted = new CombatScheduler();
        RegisterPlan(faulted, "plan", "step");
        faulted.RequestPlan(new("plan", "test"));
        WithFrame(frame => faulted.ExecuteFrame(frame, State(100), new Host(), new PlanRotation([], true), true, false));
        Assert.Equal(PlanAbortReason.CallbackFault, faulted.PlanAbortReason);

        var explicitAbort = new CombatScheduler();
        RegisterPlan(explicitAbort, "plan", "step");
        explicitAbort.RequestPlan(new("plan", "test"));
        WithFrame(frame => explicitAbort.ExecuteFrame(frame, State(100), new Host(), new PlanRotation([PlanStepResult.Abort(PlanAbortReason.TargetResolution)]), true, false));
        Assert.Equal(PlanAbortReason.TargetResolution, explicitAbort.PlanAbortReason);

        var rejected = new CombatScheduler();
        RegisterPlan(rejected, "plan", "step");
        rejected.RequestPlan(new("plan", "test"));
        var rotation = new PlanRotation([PlanStepResult.Execute(Intent(10)), PlanStepResult.Execute(Intent(10))]);
        var host = new Host { Accept = false };
        WithFrame(frame => rejected.ExecuteFrame(frame, State(100), host, rotation, true, false));
        WithFrame(frame => rejected.ExecuteFrame(frame, State(101), host, rotation, true, false), nowMs: 101);
        Assert.Equal(1, host.Requests);
        Assert.Equal(PlanAbortReason.RequestRejected, rejected.PlanAbortReason);
    }

    [Fact]
    public void PlanWaitBusyIdentityAndInterruptionAreDeterministic()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        var rotation = new CapturingPlanRotation([PlanStepResult.Wait, PlanStepResult.Complete]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "first")));
        Assert.Equal(PlanRequestResult.Busy, scheduler.RequestPlan(new("plan", "second")));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Empty(scheduler.Attempts);
        var activation = scheduler.ActivePlanSnapshot!.Value.ActivationId;
        scheduler.InterruptPlan(101);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(102), new Host(), rotation, true, false), nowMs: 102);
        Assert.Equal(activation, rotation.Invocations[1].ActivationId);
        Assert.Equal(PlanPreviousOutcome.Interrupted, rotation.Invocations[1].PreviousOutcome);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);

        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "next")));
        Assert.NotEqual(activation, scheduler.ActivePlanSnapshot!.Value.ActivationId);
    }

    // 固定序列等待时不借用常规循环，终止后同帧恢复。未声明独占的计划继续允许补位。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WaitingPlanCanReserveActionsUntilItEnds(bool reserve)
    {
        var scheduler = new CombatScheduler();
        var plan = PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
            .WithSteps([new("step")]).WithCallback((_, _) => PlanStepResult.Wait);
        scheduler.RegisterPlans([reserve ? plan.WithoutResolverFallback() : plan]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        var rotation = new PlanAndResolverRotation([PlanStepResult.Wait, PlanStepResult.Complete],
            [ResolverResult.Execute(Intent(30, ActionLane.Gcd))]);
        var host = new Host();
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, duration: 0), host, rotation, true, false));
        if (reserve)
        {
            Assert.Empty(scheduler.Attempts);
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(110, gcd: 0, duration: 0), host, rotation, true, false), nowMs: 110);
            Assert.Equal(PlanState.Completed, scheduler.PlanState);
        }
        Assert.Equal(30u, Assert.Single(scheduler.Attempts).ActualId);
    }

    // 打断必须清掉已绑定的 attempt，使当前步在下一帧重新求值而非沿用旧结论。
    [Fact]
    public void InterruptingAPlanLetsTheCurrentStepBeReevaluated()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        var rotation = new CapturingPlanRotation([PlanStepResult.Execute(Intent(10)), PlanStepResult.Wait]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));

        // 帧 1：本步被求值一次并绑上 attempt——此后它就该等到这次 attempt 结算为止。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false), nowMs: 100);
        Assert.Single(rotation.Invocations);
        Assert.Single(scheduler.Attempts);

        scheduler.InterruptPlan(101);

        // 帧 2（t=110）：距离帧 1 只有 10ms，远早于 3000ms 的 attempt 超时，也远早于 1000ms 的步骤预算。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), new Host(), rotation, true, false), nowMs: 110);

        // 重新求值 = 回调又被调了一次（第二次拿到的 previousOutcome 必须是 Interrupted）。
        Assert.Equal(2, rotation.Invocations.Count);
        Assert.Equal(PlanPreviousOutcome.Interrupted, rotation.Invocations[1].PreviousOutcome);
        Assert.Equal("step", rotation.Invocations[1].StepKey);
        // 而且没有把这次打断算成"这一步超时了"：plan 仍然活着，卡住的形态根本没出现。
        Assert.Equal(PlanState.Active, scheduler.PlanState);
    }

    // 打断必须推进 `ProgressSequence` 并写入诊断环形缓冲，避免诊断里无记录。
    [Fact]
    public void InterruptIsVisibleInThePlanTransitionLog()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        var rotation = new CapturingPlanRotation([PlanStepResult.Wait]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false), nowMs: 100);

        var before = scheduler.ActivePlanProgressSequence;
        scheduler.InterruptPlan(101);
        var interrupted = scheduler.ActivePlanProgressSequence;
        // 打断本身必须推进进展序号——它就是探测器唯一能比的标量，不推进就等于不可见。
        Assert.True(interrupted > before, $"progress sequence did not advance: {before} -> {interrupted}");

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), new Host(), rotation, true, false), nowMs: 110);
        // 别的状态变化也会落进这个环形缓冲，所以只认这一条：序号必须是被打断之后的那一个。
        // 用 `progress=N `（带尾随空格）而不是 Contains 裸数字：`progress=3` 与 `progress=30` 在裸 Contains 下分不开，
        // 而这一行后面还有 `last=` 字段，所以 EndsWith 也不再成立——边界靠那个空格守住。
        Assert.Contains(scheduler.Diagnostics, x => x.Contains($"progress={interrupted} ", StringComparison.Ordinal));
        // 顺带钉住这次状态变化的种类：打断必须自称 Interrupted，别被后一帧的 `Waited` 顶掉。
        Assert.Contains(scheduler.Diagnostics, x => x.Contains("last=Interrupted", StringComparison.Ordinal));
    }

    // 连续 Wait 帧仅报出一行：探测按 `ProgressSequence`（排除 `Waited`）而非帧率写入，避免冲掉 128 条环形缓冲。
    [Fact]
    public void ConsecutiveWaitFramesEmitASinglePlanLine()
    {
        const int frames = 30;
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit).WithSteps([new("step")]).WithCallback((_, _) => PlanStepResult.Wait)]);
        var rotation = new WaitOnlyRotation();
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));

        var nowMs = 100L;
        for (var index = 0; index < frames; index++)
        {
            var at = nowMs;
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(at), new Host(), rotation, true, false), nowMs: at);
            nowMs += 16;
        }

        // 回调每帧都被调（步骤确实在重评），但报出的行只有激活那一行。
        Assert.Equal(frames, rotation.PlanCalls);
        Assert.Single(scheduler.Diagnostics);
        Assert.Equal(1, scheduler.Diagnostics.Count(x => x.StartsWith("ACR plan:", StringComparison.Ordinal)));
        // `last=` 记录末次引起进展的状态变化，连续 Wait 不得覆盖它。
        Assert.Contains("last=Activated", scheduler.Diagnostics[0], StringComparison.Ordinal);
    }

    // 进展序号只在真进展时走：一个"执行 → 完成"的步骤必须照常报出（别为了降噪把真实进展也吞掉）。
    [Fact]
    public void PlanCompletionStillEmitsATransitionLine()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        var rotation = new CapturingPlanRotation([PlanStepResult.Execute(Intent(10)), PlanStepResult.Complete]);
        var host = new Host();

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), nowMs: 100);
        // 帧 2：服务器确认首步 → 步骤完成、plan 随之 Completed。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), host, rotation, true, false), [new(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1)], 110);

        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        Assert.Contains(scheduler.Diagnostics, x => x.Contains("state=Completed", StringComparison.Ordinal));
    }

    // 被打断的关闸步骤仍保留同一次激活：关闸持续到周期翻页为止，期间该步不得提交。
    [Fact]
    public void InterruptingAStepStillHonoursTheClosedCycleUntilItReleases()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new CapturingPlanRotation([
            PlanStepResult.Execute(Intent(10) with { HoldGcdCycle = true }),
            PlanStepResult.Wait,
            PlanStepResult.Execute(Intent(11))
        ]);
        RegisterPlan(scheduler, "plan", "step");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));

        // 帧 1：本步要求先关掉本 GCD 周期——本帧不出动作，关闸生效。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd: 2_000, duration: 2_500), host, rotation, true, false), nowMs: 200);
        Assert.Empty(scheduler.Attempts);
        Assert.True(scheduler.LastWindow.ClosedForCycle);

        scheduler.InterruptPlan(201);

        // 帧 2：同周期。本步确实被重新求值了（回调又被调了一次），但关闸把它的意图挡了回来。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(300, gcd: 1_900, duration: 2_500), host, rotation, true, false), nowMs: 300);
        Assert.Equal(2, rotation.Invocations.Count);
        Assert.True(scheduler.LastWindow.ClosedForCycle);
        Assert.Empty(scheduler.Attempts);

        // 帧 3：GCD 周期翻页，关闸按自己的条件释放——打断没有把它变成"永远关着"。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(400, gcd: 2_400, duration: 2_500, cycle: 2), host, rotation, true, false), nowMs: 400);
        Assert.False(scheduler.LastWindow.ClosedForCycle);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(11u, attempt.ActualId);
    }

    // 打断 GCD 步骤时 `Interrupt` 需保留 `_lastIntentKind` / `_lastIntentLane`，避免等排队窗口期间误扣步骤预算。
    [Fact]
    public void InterruptingAGcdStepDoesNotBurnItsBudgetWhileWaiting()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        // GCD lane + SecondHalf：前半段提交门不放行，所以"等窗口"这段正是预算该被豁免的那段。
        var step = PlanStepResult.Execute(Intent(30, ActionLane.Gcd) with { Weave = WeaveTiming.SecondHalf });
        var rotation = new CapturingPlanRotation([step, step, step]);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), new Host(), rotation, true, false), nowMs: 100);
        Assert.Empty(scheduler.Attempts);
        scheduler.InterruptPlan(101);

        // t=1800：距首帧 1700ms，远超 1000ms 的步骤预算。这一步一直动不了（GCD 还剩 2 秒、没进排队窗口），
        // 所以预算一秒都不该走——plan 必须还活着。
        // 不把 `Interrupt` 里那一对 intent 读数装回去，这里就是 Aborted/StepTimedOut。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(1_800, gcd: 2_000), new Host(), rotation, true, false), nowMs: 1_800);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
    }

    // 声明了倒计时偏移的步骤在到点前只等待、不消耗步骤预算（状态机 `IsEligible` 叠加物理 `CanStepAct`）。
    [Fact]
    public void ACountdownOffsetStepWaitsForItsMomentWithoutBurningTheBudget()
    {
        var scheduler = new CombatScheduler();
        // 整段 45 秒截止时间，与参考诗人 opener 一致：等待倒计时不该撞上 plan 自己的 deadline。
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown, 45_000)
            .WithSteps([new("01.windbite", CountdownOffsetMs: 1_500)])
            .WithCallback((_, _) => PlanStepResult.Execute(Intent(10)))]);
        var rotation = new CapturingPlanRotation([PlanStepResult.Execute(Intent(10))]);
        var host = new Host();

        // 倒计时还有 13 秒：opener 当帧由 Countdown policy 自动激活，但这一步远没到点。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 13_000, nowMs: 100);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Empty(scheduler.Attempts);
        // 步骤回调根本不该被调：`Advance` 的 `IsEligible` 闸门在编排层就把它挡住了。
        Assert.Empty(rotation.Invocations);

        // 13 秒是 1 秒步骤预算的十三倍。等待期间预算一秒都不许走，plan 必须还活着、也没有重试。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(13_100), host, rotation, true, false), countdownMs: 13_000, nowMs: 13_100);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
        Assert.Equal(0, scheduler.ActivePlanSnapshot!.Value.RetryCount);
        Assert.Empty(scheduler.Attempts);

        // 倒计时进到偏移以内（1400 ≤ 1500）：这一步才出手，动作真的交出去。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(13_200), host, rotation, true, false), countdownMs: 1_400, nowMs: 13_200);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
    }

    // 取消倒计时（消失前最后读数 > 0）不等于归零，不得触发偏移步骤；重新 `/countdown` 后须可再激活。
    [Fact]
    public void CompletedOpenerCanRunAgainOnlyOnNextCountdown()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown)
            .WithSteps([new("pull", CountdownOffsetMs: 1_500)])
            .WithCallback((_, _) => PlanStepResult.Complete)]);
        var rotation = new CapturingPlanRotation([PlanStepResult.Complete, PlanStepResult.Complete]);
        var host = new Host();
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 500, nowMs: 100);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        var first = scheduler.ActivePlanSnapshot!.Value.ActivationId;
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), countdownMs: 400, nowMs: 200);
        Assert.Equal(first, scheduler.ActivePlanSnapshot!.Value.ActivationId);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(600), host, rotation, true, false), countdownMs: null, nowMs: 600);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(700), host, rotation, true, false), countdownMs: 6500, nowMs: 700);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.NotEqual(first, scheduler.ActivePlanSnapshot!.Value.ActivationId);
    }

    [Fact]
    public void ACancelledCountdownNeverFiresTheOpenerAndLetsItReactivate()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown, 45_000)
            .WithSteps([new("01.windbite", CountdownOffsetMs: 1_500)])
            .WithCallback((_, _) => PlanStepResult.Execute(Intent(10)))]);
        var rotation = new CapturingPlanRotation([PlanStepResult.Execute(Intent(10))]);
        var host = new Host();

        // 倒计时还有 6.5 秒：plan 已激活，离偏移还远。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 6_500, nowMs: 100);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Empty(scheduler.Attempts);

        // 取消：倒计时事实消失，而消失前最后读到的是 6.5 秒——这不是归零。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), countdownMs: null, nowMs: 200);
        Assert.Equal(PlanState.Cancelled, scheduler.PlanState);
        Assert.Equal(PlanCancellationReason.CountdownCancelled, scheduler.ActivePlanSnapshot!.Value.CancellationReason);
        Assert.Empty(scheduler.Attempts);

        // 重新 `/countdown`：去重已撤，opener 必须能再激活，并在进偏移之后真的出手。
        // 帧间隔保持 ≤ 500ms：步骤预算按"能动的帧"累计，跨一个 3 秒的大步会当场 StepTimedOut
        // ——那测的是测试自己的走秒方式，不是被取消的那条行为。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(300), host, rotation, true, false), countdownMs: 3_000, nowMs: 300);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(800), host, rotation, true, false), countdownMs: 2_500, nowMs: 800);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(1_300), host, rotation, true, false), countdownMs: 2_000, nowMs: 1_300);
        Assert.Empty(scheduler.Attempts);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(1_800), host, rotation, true, false), countdownMs: 1_500, nowMs: 1_800);
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void PlanRetryIsBoundedAndUsesFreshCallbackEvaluation()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit).WithSteps([new("step", MaxRetries: 1, FailurePolicy: PlanFailurePolicy.Retry)]).WithCallback((_, _) => PlanStepResult.Wait)]);
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new CapturingPlanRotation([PlanStepResult.Execute(Intent(10)), PlanStepResult.Execute(Intent(11))]);
        var host = new Host { Accept = false };
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.RetryCount);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101), host, rotation, true, false), nowMs: 101);
        Assert.Equal(PlanState.Aborted, scheduler.PlanState);
        Assert.Equal(2, rotation.Invocations.Count);
        Assert.Equal(PlanPreviousOutcome.Retrying, rotation.Invocations[1].PreviousOutcome);
        Assert.Empty(scheduler.Attempts);
    }

    [Theory]
    [InlineData(PlanFailurePolicy.Skip, PlanState.Completed)]
    [InlineData(PlanFailurePolicy.Abort, PlanState.Aborted)]
    public void PlanFailurePolicySkipsOrAborts(PlanFailurePolicy policy, PlanState expected)
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit).WithSteps([new("step", FailurePolicy: policy)]).WithCallback((_, _) => PlanStepResult.Wait)]);
        scheduler.RequestPlan(new("plan", "test"));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host { Accept = false }, new PlanRotation([PlanStepResult.Execute(Intent(10))]), true, false));
        Assert.Equal(expected, scheduler.PlanState);
    }

    [Fact]
    public void PlanDeadlineTimeoutPauseAndCancellationBoundariesAreExact()
    {
        var deadline = new CombatScheduler();
        deadline.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit, 10).WithSteps([new("step")]).WithCallback((_, _) => PlanStepResult.Wait)]);
        deadline.RequestPlan(new("plan", "test"));
        WithFrame(frame => deadline.ExecuteFrame(frame, State(100), new Host(), new PlanRotation([PlanStepResult.Wait]), true, false));
        WithFrame(frame => deadline.ExecuteFrame(frame, State(109), new Host(), new PlanRotation([PlanStepResult.Wait]), true, false), nowMs: 109);
        Assert.Equal(PlanState.Active, deadline.PlanState);
        deadline.SetPaused(true, 109);
        WithFrame(frame => deadline.ExecuteFrame(frame, State(200), new Host(), null, true, true), nowMs: 200);
        deadline.SetPaused(false, 200);
        WithFrame(frame => deadline.ExecuteFrame(frame, State(200), new Host(), new PlanRotation([PlanStepResult.Wait]), true, false), nowMs: 200);
        Assert.Equal(PlanState.Active, deadline.PlanState);
        WithFrame(frame => deadline.ExecuteFrame(frame, State(201), new Host(), null, true, false), nowMs: 201);
        Assert.Equal(PlanAbortReason.DeadlineExpired, deadline.PlanAbortReason);

        foreach (var reason in Enum.GetValues<PlanCancellationReason>().Where(x => x != PlanCancellationReason.None))
        {
            var scheduler = new CombatScheduler();
            RegisterPlan(scheduler, "plan", "step");
            scheduler.RequestPlan(new("plan", "test"));
            scheduler.CancelPlan(reason, 100);
            Assert.Equal(reason, scheduler.ActivePlanSnapshot!.Value.CancellationReason);
            Assert.Equal(PlanState.Cancelled, scheduler.PlanState);
        }
    }

    [Fact]
    public void UpdateFailureIsDiagnosedAndDoesNotEscape()
    {
        var scheduler = new CombatScheduler();
        var rotation = new ThrowingUpdateRotation();
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101), new Host(), rotation, true, false), nowMs: 101);
        Assert.Equal(2, rotation.UpdateCalls);
        Assert.Equal(2, scheduler.Diagnostics.Count(x => x.StartsWith("LifecycleError:Update:", StringComparison.Ordinal)));
    }

    [Fact]
    public void FireAndForgetConfirmsImmediatelyWithoutServerEvidence()
    {
        var scheduler = new CombatScheduler();
        var intent = Intent(10) with { ConfirmPolicy = ConfirmPolicy.FireAndForget };
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), new TestRotation(intent), true, false));
        // 提交成功当帧即 Confirmed，无需 CombatEvent；无 3 秒超时风险。
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
    }

    [Fact]
    public void FireAndForgetPlanStepAdvancesSameFrame()
    {
        var scheduler = new CombatScheduler();
        // 单步 plan：FireAndForget 提交成功当帧确认 → 无需等服务器，同帧步进完成。
        RegisterPlan(scheduler, "plan", "step1");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanRotation([PlanStepResult.Execute(Intent(10) with { ConfirmPolicy = ConfirmPolicy.FireAndForget })]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    // 刚中止的同一 plan 在退避窗口内返回 `Busy`，防止失败路径高频重试刷爆日志；低优先规则照常兜底。
    [Fact]
    public void APlanThatJustAbortedIsThrottledBeforeItCanBeRequestedAgain()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
            .WithSteps([new("step")])
            .WithCallback((_, _) => PlanStepResult.Wait)]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        var rotation = new PlanRotation([PlanStepResult.Wait]);

        // 步骤预算 1 秒：跨过它这一步就判超时，plan 中止（真机上恢复序列就是这个形态）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false), nowMs: 100);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(1_300), new Host(), rotation, true, false), nowMs: 1_300);
        Assert.Equal(PlanState.Aborted, scheduler.PlanState);
        Assert.Equal(PlanAbortReason.StepTimedOut, scheduler.PlanAbortReason);

        // 刚中止（t=1300）：同一个 plan 立刻重来被挡回去。
        Assert.Equal(PlanRequestResult.Busy, scheduler.RequestPlan(new("plan", "test")));
        // 别的键不受影响——节流只管刚中止的那一个 plan，不是"一律拒绝"。
        // （目录里只有这一个 plan，所以未知键照旧报 UnknownPlan。）
        Assert.Equal(PlanRequestResult.UnknownPlan, scheduler.RequestPlan(new("other", "test")));

        // 过了节流窗口（t=1900，距中止 600ms > 500ms）就放行。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(1_900), new Host(), rotation, true, false), nowMs: 1_900);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
    }

    [Fact]
    public void PlanStepRetriesAtMostTwiceThenAborts()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
            .WithSteps([new("step", MaxRetries: 2, FailurePolicy: PlanFailurePolicy.Retry)])
            .WithCallback((_, _) => PlanStepResult.Wait)]);
        scheduler.RequestPlan(new("plan", "test"));
        var host = new Host();
        // 初发：Submit → Submitted → plan Bind；服务器 Rejected → plan Fail → Retry(1)。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, new PlanRotation([PlanStepResult.Execute(Intent(10))]), true, false));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), host, new PlanRotation([PlanStepResult.Execute(Intent(10))]), true, false), [new(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1, ErrorCode: ContractErrorCode.ActionUnavailable)], 110);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(1, scheduler.ActivePlanSnapshot!.Value.RetryCount);
        // 那一次进展是一次重试，日志必须这么说——`progress` 涨了却不说是什么，等于没写。
        Assert.Contains(scheduler.Diagnostics, x => x.Contains("last=Retry", StringComparison.Ordinal));
        // 重试 1：再次 Submit → Rejected → Retry(2)。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(120), host, new PlanRotation([PlanStepResult.Execute(Intent(10))]), true, false), [new(CombatEventKind.ActionEffect, 7, 10, 120, 1, 2, ErrorCode: ContractErrorCode.ActionUnavailable)], 120);
        Assert.Equal(2, scheduler.ActivePlanSnapshot!.Value.RetryCount);
        // 重试 2（最后一次）：Rejected 且 retryCount 已到 MaxRetries → Abort（不再重试）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(130), host, new PlanRotation([PlanStepResult.Execute(Intent(10))]), true, false), [new(CombatEventKind.ActionEffect, 7, 10, 130, 1, 3, ErrorCode: ContractErrorCode.ActionUnavailable)], 130);
        Assert.Equal(PlanState.Aborted, scheduler.PlanState);
        Assert.Equal(PlanAbortReason.AttemptRejected, scheduler.PlanAbortReason);
    }

    [Fact]
    public void PotionStepGetsTheHostsOneAndAHalfSecondAttemptWindow()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanRotation([PlanStepResult.Execute(PotionIntent(30))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionKind.Potion, scheduler.Attempts[0].ActionKind);
        // 道具不看服务器回包，等的是自己那口复唱起转：窗口是 1.5 秒，不是动作的 3 秒。
        Assert.Equal(1_600, scheduler.Attempts[0].DeadlineMs);
    }

    [Fact]
    public void PotionStepIsSkippedWhenTheHostCannotUseTheItem()
    {
        var scheduler = new CombatScheduler();
        // 作者给这一步声明的是 Abort，但道具/药水的失败由宿主兜底：跳过本步、plan 继续。
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanRotation([PlanStepResult.Execute(PotionIntent(30))]);
        var host = new Host { Validation = ContractErrorCode.ItemUnavailable };
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    [Fact]
    public void PotionAttemptConfirmsWhenTheItemGoesOnRecast()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanRotation([PlanStepResult.Execute(PotionIntent(30))]);
        // 第一帧：道具不在复唱，提交成功。
        WithItemFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false), nowMs: 100, itemCooldownMs: 0);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        // 第二帧：道具自己的复唱起转了——这就是"喝下去了"的证据，不用等服务器事件。
        WithItemFrame(frame => scheduler.ExecuteFrame(frame, State(110), new Host(), rotation, true, false), nowMs: 110, itemCooldownMs: 30_000);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    [Fact]
    public void PotionAttemptTimesOutIntoASkipNotAnAbort()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanRotation([PlanStepResult.Execute(PotionIntent(30))]);
        WithItemFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false), nowMs: 100, itemCooldownMs: 0);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        // 复唱始终没起转：attempt 超时，本步跳过，plan 继续往下走。
        WithItemFrame(frame => scheduler.ExecuteFrame(frame, State(1_700), new Host(), rotation, true, false), nowMs: 1_700, itemCooldownMs: 0);
        Assert.Equal(ActionAttemptState.TimedOut, scheduler.Attempts[0].State);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    [Theory]
    [InlineData(ActionKind.Ogcd, 1_000, PlanState.Aborted)]
    [InlineData(ActionKind.Potion, 1_500, PlanState.Completed)]
    public void StepBudgetRunsOnlyWhileTheStepCanActAndDependsOnTheKind(ActionKind kind, long budgetMs, PlanState expected)
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        // SecondHalf 在 GCD 前半段放行不了：意图一直被提交门挡着，预算就一直在走。
        var intent = kind == ActionKind.Potion ? PotionIntent(30) : Intent(30);
        var rotation = new PlanRotation([PlanStepResult.Execute(intent with { Weave = WeaveTiming.SecondHalf })]);
        // 前半段判定要求 gcd 剩余 > (时长 − 后摇)/2，这里 2000 > 1000，确认处于前半段。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), new Host(), rotation, true, false));
        Assert.Empty(scheduler.Attempts);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100 + budgetMs - 100, gcd: 2_000), new Host(), rotation, true, false), nowMs: 100 + budgetMs - 100);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100 + budgetMs + 100, gcd: 2_000), new Host(), rotation, true, false), nowMs: 100 + budgetMs + 100);
        Assert.Equal(expected, scheduler.PlanState);
    }

    [Fact]
    public void GcdStepBudgetDoesNotBurnWhileWaitingForTheGcd()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var step = PlanStepResult.Execute(Intent(30, ActionLane.Gcd));
        var rotation = new PlanRotation([step, step, step]);
        // GCD 还剩 2 秒：这一步根本动不了，预算一帧都不该走，所以耗掉整整一个预算时长也还是 Active。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), new Host(), rotation, true, false));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(2_000, gcd: 2_000), new Host(), rotation, true, false), nowMs: 2_000);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        // GCD 进排队窗口：这一步立刻动得了，不再需要预算兜底。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(2_100, gcd: 400), new Host(), rotation, true, false), nowMs: 2_100);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
    }

    [Fact]
    public void NonPlanRejectionRedecidesWithinSameFrame()
    {
        var scheduler = new CombatScheduler();
        // resolver 首帧提交 action-10，随后服务器拒绝；同帧结算已落地 → 决策管线当帧再跑一次，
        // 下一个候选 action-11 被提交。用 ScriptedRotation 先出 10 再出 11。
        var rotation = new ScriptedRotation([new("resolver", ResolverLane.Ogcd)], [ResolverResult.Execute(Intent(10)), ResolverResult.Execute(Intent(11))]);
        var host = new Host();
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false));
        Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        // 服务器拒绝 action-10：结算先于决策 → lane 当帧可用 → resolver 再决策出 action-11。
        var rejection = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1, ErrorCode: ContractErrorCode.ActionUnavailable);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), host, rotation, true, false), [rejection], 110);
        Assert.Equal(ActionAttemptState.Rejected, scheduler.Attempts[0].State);
        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
        Assert.Equal(11u, scheduler.Attempts[1].ActualId);
    }

    [Fact]
    public void NewGcdSubmissionSilentlyCancelsPreviousInFlightGcdWithoutTimeoutWarning()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(10, ActionLane.Gcd)), ResolverResult.Execute(Intent(11, ActionLane.Gcd))]);

        // 100ms 提交第一发 GCD（10）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, duration: 2_500), host, rotation, true, false), nowMs: 100);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 超过 GcdQueueMissGraceMs（200ms）后仍未确认，窗口再次允许 GCD；新 GCD（11）成功提交并提前静默结案旧 GCD。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(350, gcd: 0, duration: 2_500), host, rotation, true, false), nowMs: 350);
        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
        Assert.DoesNotContain(scheduler.Diagnostics, entry => entry.StartsWith("TimedOut:", StringComparison.Ordinal));

        // 晚到的旧 GCD（10）事件与超时推进不得改写其 Cancelled 终态。
        var lateEffect = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 4_000, 1, 1);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(4_000, gcd: 0, duration: 2_500), host, null, true, false), [lateEffect], 4_000);
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void PlayerDeathAndBetweenAreasSilentlyCancelInFlightAttempts(bool isDead, bool betweenAreas)
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new ScriptedRotation([new("gcd", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, duration: 2_500), host, rotation, true, false), nowMs: 100);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);

        WithFrame(frame => scheduler.ExecuteFrame(
            frame with
            {
                Player = frame.Player with { IsDead = isDead },
                Encounter = frame.Encounter with { IsBetweenAreas = betweenAreas }
            },
            State(120, gcd: 0, duration: 2_500),
            host,
            null,
            true,
            false), nowMs: 120);

        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        Assert.DoesNotContain(scheduler.Diagnostics, entry => entry.StartsWith("TimedOut:", StringComparison.Ordinal));
    }

    [Fact]
    public void CastCancelledEventInFrameSilentlyCancelsInFlightAttemptAndReleasesGcdReservation()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(10, ActionLane.Gcd)), ResolverResult.Execute(Intent(11, ActionLane.Gcd))]);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, duration: 2_500), host, rotation, true, false), nowMs: 100);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);

        // 110ms（早于 200ms 宽限与 3000ms 超时）收到 CastCancelled：当帧即静默结案并释放 GCD 预留，同帧可立即重提交新 GCD。
        var cancelled = new CombatEvent(CombatEventKind.CastCancelled, 7, 10, 110, 1, 1);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110, gcd: 0, duration: 2_500), host, rotation, true, false), [cancelled], 110);

        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
        Assert.DoesNotContain(scheduler.Diagnostics, entry => entry.StartsWith("TimedOut:", StringComparison.Ordinal));
    }

    [Fact]
    public void CombatEndSilentlyCancelsInFlightAttemptsWithoutTimeoutWarning()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);

        // 战斗中提交一发动作但未等到回包。
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Encounter = frame.Encounter with { InCombat = true, CombatElapsedMs = 1_000 } },
            State(100, gcd: 0, duration: 2_500),
            host,
            rotation,
            true,
            false), nowMs: 100);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);

        // 脱战且无倒计时：孤儿在途 attempt 立即静默取消，不触发超时告警。
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Encounter = frame.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null } },
            State(150, gcd: 0, duration: 2_500),
            host,
            null,
            true,
            false), nowMs: 150);

        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        Assert.DoesNotContain(scheduler.Diagnostics, entry => entry.StartsWith("TimedOut:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, ActionAttemptState.Confirmed)]
    [InlineData(false, ActionAttemptState.Cancelled)]
    public void CombatEndOnlyDefersTheCastAwaitingItsEffect(bool landed, ActionAttemptState expected)
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        WithFrame(frame => scheduler.ExecuteFrame(frame with { Encounter = frame.Encounter with { InCombat = true } },
            State(100), host, new TestRotation(Intent(11)), true, false));
        var cast = new ScriptedRotation([new("gcd", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame with { Encounter = frame.Encounter with { InCombat = true } },
            State(1_200, gcd: 0), host, cast, true, false), nowMs: 1_200);
        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.All(scheduler.Attempts, attempt => Assert.Equal(ActionAttemptState.Submitted, attempt.State));

        var pending = scheduler.Attempts[1].Id;
        var exited = State(1_210) with { PendingCastEffect = pending };
        WithFrame(frame => scheduler.ExecuteFrame(frame with { Encounter = frame.Encounter with { InCombat = false } },
            exited, host, null, true, false), nowMs: 1_210);
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);

        var effect = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 1_225, 1, 1);
        WithFrame(frame => scheduler.ExecuteFrame(frame with { Encounter = frame.Encounter with { InCombat = false } },
            State(1_225), host, null, true, false), landed ? [effect] : [], 1_225);
        Assert.Equal(expected, scheduler.Attempts[1].State);
    }

    [Fact]
    public void ActionEffectOnCombatEndFrameStillConfirmsBeforeOrphanCancel()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);

        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Encounter = frame.Encounter with { InCombat = true, CombatElapsedMs = 1_000 } },
            State(100, gcd: 0, duration: 2_500),
            host,
            rotation,
            true,
            false), nowMs: 100);

        var hit = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 150, 1, 1);
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Encounter = frame.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null } },
            State(150, gcd: 0, duration: 2_500),
            host,
            null,
            true,
            false), [hit], nowMs: 150);

        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
    }
}

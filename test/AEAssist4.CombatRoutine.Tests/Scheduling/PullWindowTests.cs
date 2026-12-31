using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

// 倒计时归零后的"开怪窗口"。
//
// resolver 在 `InCombat == false` 时被宿主的战斗相关性 gate 关着，而倒计时归零到第一发动作落地
// 之间游戏仍然报"不在战斗"（真机日志：`countdown=-`、`inCombat=0`、`attempts=+0`）。
// 于是任何没有脚本化 opener 的 ACR（如 AI 诗人包）在倒计时结束后一发都不出手——
// "倒计时结束时也不工作"。
//
// 这组用例钉的是"倒计时自己就是开怪信号"：不需要任何 plan，归零后 resolver 必须出得了手；
// 而中途取消的倒计时不许把它变成一个"随手开怪"的开关。四条各管一个输入形状：
// 归一帧、最后一秒被跳过的消失、中途取消、以及窗口有界。
public sealed class PullWindowTests
{
    [Fact]
    public void CountdownEndLetsTheResolverLaneOpenWithoutAnyOpenerPlan()
    {
        var scheduler = new CombatScheduler();
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        // 倒计时还有 13 秒：战斗外，resolver 不许出手（否则整个倒计时都在乱打）。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 13_000, nowMs: 100);
        Assert.Empty(scheduler.Attempts);

        // 归零那一帧：没有任何 plan，resolver 必须出得了手——那就是开怪的那一发。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(1_000), host, rotation, true, false), countdownMs: 0, nowMs: 1_000);
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void CountdownDisappearingInItsLastSecondAlsoOpensTheWindow()
    {
        // 60fps 下最后一秒内可能被帧间隔跳过：读到 800ms，下一帧就直接没有倒计时了（真机读到 349ms）。
        var scheduler = new CombatScheduler();
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 800, nowMs: 100);
        Assert.Empty(scheduler.Attempts);

        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), countdownMs: null, nowMs: 200);
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void RestartingTheCountdownRevokesThePreviousPullWindow()
    {
        var scheduler = new CombatScheduler();
        var rotation = new GcdTestRotation(Intent(10, ActionLane.Gcd));
        var host = new Host();
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 1_500), host, rotation, true, false),
            countdownMs: 100, nowMs: 100);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd: 1_400), host, rotation, true, false),
            countdownMs: null, nowMs: 200);
        Assert.True(scheduler.LastWindow.PullWindowOpen);
        Assert.Empty(scheduler.Attempts);

        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(500, gcd: 0), host, rotation, true, false),
            countdownMs: 15_000, nowMs: 500);
        Assert.False(scheduler.LastWindow.PullWindowOpen);
        Assert.Equal(15_000L, scheduler.LastWindow.PrePullOpenMs);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void ACancelledCountdownDoesNotOpenThePullWindow()
    {
        var scheduler = new CombatScheduler();
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        // 8 秒时取消：这不是"马上开打"，而是一把不拉了。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 8_000, nowMs: 100);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), countdownMs: null, nowMs: 200);
        Assert.Empty(scheduler.Attempts);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(300), host, rotation, true, false), countdownMs: null, nowMs: 300);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void CountdownDisappearingAbove1SecondDoesNotOpenThePullWindow()
    {
        var scheduler = new CombatScheduler();
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        // 1.4 秒（>1s）时取消倒计时：不得补开开怪窗口。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 1_400, nowMs: 100);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200), host, rotation, true, false), countdownMs: null, nowMs: 200);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void TheWindowClosesOnItsOwnWhenCombatNeverStarts()
    {
        var scheduler = new CombatScheduler();
        var rotation = new TestRotation(Intent(10));
        var host = new Host();

        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false), countdownMs: 0, nowMs: 100);
        Assert.Single(scheduler.Attempts);

        // 窗口是 3 秒：拉怪失败（没选中/不在射程）时 ACR 必须回到"战斗外不出手"，
        // 而不是从此永远每帧往外扔动作。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(3_200), host, rotation, true, false), countdownMs: null, nowMs: 3_200);
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void CountdownWithin100MsOpensPullWindowAndClearsPrePullOpenMs()
    {
        var scheduler = new CombatScheduler();
        var rotation = new GcdTestRotation(Intent(10, ActionLane.Gcd));
        var host = new Host();

        // 200ms 尚未进入 100ms 开怪窗口：PrePullOpenMs 保持 200，非预拉常规队列不放行。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false), countdownMs: 200, nowMs: 100);
        Assert.False(scheduler.IsPullWindowOpen(100));
        Assert.False(scheduler.LastWindow.PullWindowOpen);
        Assert.Equal(200L, scheduler.LastWindow.PrePullOpenMs);
        Assert.Empty(scheduler.Attempts);

        // 100ms 进入开怪窗口：PrePullOpenMs 清为 null，PullWindowOpen 为 true，非预拉 GCD 可提交。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd: 0), host, rotation, true, false), countdownMs: 100, nowMs: 200);
        Assert.True(scheduler.IsPullWindowOpen(200));
        Assert.True(scheduler.LastWindow.PullWindowOpen);
        Assert.Null(scheduler.LastWindow.PrePullOpenMs);
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void ActiveCastAt100MsStillProtectsPrecastingJob()
    {
        var scheduler = new CombatScheduler();
        var rotation = new ScriptedRotation([new("gcd", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);
        var host = new Host();

        // 预读条中的法系/治疗在 <=100ms 仍由 IsCasting 保护，不得被打断。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd: 0, casting: true), host, rotation, true, false), countdownMs: 100, nowMs: 200);
        Assert.True(scheduler.LastWindow.PullWindowOpen);
        Assert.Null(scheduler.LastWindow.PrePullOpenMs);
        Assert.False(scheduler.LastWindow.CanSubmitGcd);
        Assert.False(scheduler.LastWindow.CanSubmitOgcd);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void PullWindowFallsBackToCombatStartOpenerAndDoesNotRetriggerOnCombatStart()
    {
        var scheduler = new CombatScheduler();
        var activations = 0;
        scheduler.RegisterPlans([PlanDefinition.Create("combat-opener", PlanKind.Opener, PlanActivationPolicy.CombatStart)
            .WithSteps([new("01.hit")])
            .WithCallback((_, _) => PlanStepResult.Execute(Intent(10, ActionLane.Gcd)))]);
        var rotation = new OpenerProbeRotation(() => activations++);
        var host = new Host();

        // 500ms：未进开怪窗口且无 Countdown 起手，CombatStart 起手不提前激活。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false), countdownMs: 500, nowMs: 100);
        Assert.Equal(PlanState.Idle, scheduler.PlanState);
        Assert.Empty(scheduler.Attempts);

        // 100ms：进入开怪窗口，回退激活 CombatStart 起手并提交第一步。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(500, gcd: 0), host, rotation, true, false), countdownMs: 100, nowMs: 500);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(1, activations);
        var openerAttempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, openerAttempt.ActualId);

        // 确认起手步完成，随后真正进战（InCombat=true）：去重应阻止 CombatStart 起手再次激活。
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Encounter = frame.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null } },
            State(600, gcd: 0),
            host,
            rotation,
            true,
            false),
            [new(CombatEventKind.ActionEffect, 7, 10, 600, 1, 1)],
            nowMs: 600);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        Assert.Equal(1, activations);
    }

    [Fact]
    public void ActiveCountdownOpenerKeepsPrePullOpenMsUntilZeroAndIsNotPreemptedAt100Ms()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown, 45_000)
            .WithSteps([new("01.drill", CountdownOffsetMs: 0)])
            .WithCallback((_, _) => PlanStepResult.Execute(Intent(10, ActionLane.Gcd)))]);
        var rotation = new CountdownOpenerFallbackProbeRotation(Intent(10, ActionLane.Gcd), Intent(11, ActionLane.Gcd));
        var host = new Host();

        // 500ms：Countdown 起手激活，等待 CountdownOffsetMs=0。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false), countdownMs: 500, nowMs: 100);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Empty(scheduler.Attempts);

        // 100ms（>0）：显式 Countdown 起手仍在等待 0 点，不得提前清零 PrePullOpenMs 或让常规 GCD 抢跑。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(500, gcd: 0), host, rotation, true, false), countdownMs: 100, nowMs: 500);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(100L, scheduler.LastWindow.PrePullOpenMs);
        Assert.False(scheduler.LastWindow.PullWindowOpen);
        Assert.Empty(scheduler.Attempts);

        // 0ms：起手到点执行 10 号动作，而非常规 GCD 11 号动作。
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(600, gcd: 0), host, rotation, true, false), countdownMs: 0, nowMs: 600);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, attempt.ActualId);
    }

    [Fact]
    public void EarlyPullReleasesAnUnsubmittedCountdownWithoutWaitingForTheClock()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown)
            .WithoutResolverFallback()
            .WithSteps([new("precast", CountdownOffsetMs: 1_500), new("burst")])
            .WithCallback((_, _) => PlanStepResult.Execute(Intent(10, ActionLane.Gcd)))]);
        using var rotation = new CountdownOpenerFallbackProbeRotation(Intent(10, ActionLane.Gcd), Intent(11, ActionLane.Gcd));
        var host = new Host();
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false), 8_000, 100);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        WithCountdownFrame(frame =>
        {
            var pulled = frame with { Encounter = frame.Encounter with { InCombat = true, CombatElapsedMs = 0 } };
            scheduler.ExecuteFrame(pulled, State(200, gcd: 0), host, rotation, true, false);
        }, 7_900, 200);

        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CountdownCancellationDuringABoundPrecastRespectsHostileCombat(bool hostile)
    {
        var plan = new ActivePlan(PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown)
            .WithSteps([new("precast", CountdownOffsetMs: 4_000), new("burst")])
            .WithCallback((_, _) => PlanStepResult.Wait), new ActivationId(1));
        var frame = default(CombatFrame) with
        {
            Encounter = default(EncounterSnapshot) with { InCombat = false, CountdownRemainingMs = 3_000 },
            CurrentTarget = new CurrentTargetSnapshot(10),
            Entities = new[] { new EntitySnapshot { ObjectId = 10, IsHostile = hostile, InCombat = true } }
        };
        plan.ObserveCountdown(frame with { CurrentTarget = default });
        var attempt = new ActionAttempt(new(1, 1), 1, new("test"), ActionKind.Gcd, 23, ActionLane.Gcd,
            10, 0, 5_000, ActionAttemptState.Confirmed);
        plan.Bind(attempt.Id, 0);
        var cancelled = frame with { Encounter = frame.Encounter with { CountdownRemainingMs = null } };
        plan.ObserveCountdown(in cancelled);
        Assert.Equal(!hostile, plan.CountdownCancelled);
        if (!hostile)
            return;
        plan.Observe([attempt], 1_000);
        plan.ObserveCountdown(cancelled with { CurrentTarget = default });
        Assert.False(plan.CountdownCancelled);
        Assert.Equal(PlanState.Active, plan.State);
        Assert.Equal(1, plan.StepIndex);
    }

    [Fact]
    public void CountdownVanishingInTheLastSecondReleasesTheZeroOffsetStep()
    {
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans([PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown)
            .WithoutResolverFallback()
            .WithSteps([new("pull", CountdownOffsetMs: 0)])
            .WithCallback((_, _) => PlanStepResult.Execute(Intent(10, ActionLane.Gcd)))]);
        using var rotation = new CountdownOpenerFallbackProbeRotation(Intent(10, ActionLane.Gcd), Intent(11, ActionLane.Gcd));
        var host = new Host();
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false), 400, 100);
        Assert.Empty(scheduler.Attempts);
        WithCountdownFrame(frame => scheduler.ExecuteFrame(frame, State(500, gcd: 0), host, rotation, true, false), null, 500);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
    }

    private sealed class CountdownOpenerFallbackProbeRotation(ActionIntent openerIntent, ActionIntent fallbackGcdIntent)
        : TestRotation(fallbackGcdIntent)
    {
        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("gcd", ResolverLane.Gcd)];
        public override PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation) =>
            PlanStepResult.Execute(openerIntent);
    }

    private sealed class GcdTestRotation(ActionIntent intent) : TestRotation(intent)
    {
        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("gcd", ResolverLane.Gcd)];
    }

    private sealed class OpenerProbeRotation(Action onPlanAdvance) : TestRotation(Intent(11, ActionLane.Gcd))
    {
        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("gcd", ResolverLane.Gcd)];
        public override ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public override PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation)
        {
            onPlanAdvance();
            return PlanStepResult.Execute(Intent(10, ActionLane.Gcd));
        }
    }
}

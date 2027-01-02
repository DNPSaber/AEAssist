using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 三段式动作确认（RequestAccepted → IsLocallyDispatched → ActionEffect）、分来源序号边界、
/// 服务器确认栅栏及宠物/变体豁免规则的调度与账本测试。
/// </summary>
public sealed class ServerConfirmationBarrierTests
{
    [Fact]
    public void CrossOrdinalSourceSequenceBoundariesDoNotMaskOtherOrdinals()
    {
        var ledger = new AttemptLedger(attemptCapacity: 16, historyCapacity: 32);
        var boundaries = new AttemptSequenceBoundaries(
            HasPerOrdinal: true,
            Ordinal0: 0,
            Ordinal1: 50_000,
            Ordinal2: 0,
            Ordinal3: 0,
            OtherOrdinalMax: 0,
            FallbackBoundary: 50_000);
        var attempt = new ActionAttempt(
            new AttemptId(1, 1),
            ActorId: 7,
            new ActionCatalogKey("test.ogcd"),
            ActionKind.Ogcd,
            ActualId: 10,
            ActionLane.Ogcd,
            TargetObjectId: 7,
            SubmittedAfterEventSequence: 50_000,
            DeadlineMs: 2_000,
            State: ActionAttemptState.Submitted,
            GcdCycle: 1,
            Source: "test")
        {
            SubmittedAtMs = 100
        };
        ledger.Add(attempt, boundaries);

        // SourceOrdinal = 2 的首条 ActionEffect 序号仅 1，不得被 SourceOrdinal = 1 的 50_000 吞掉。
        var batch = new CombatEventBatch(
            100,
            150,
            new(EventLossKind.Complete, null),
            new[]
            {
                new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 140, SourceOrdinal: 2, SourceSequence: 1)
            });

        ActionAttemptState? terminal = null;
        ledger.Correlate(batch, epoch: 1, (index, state, _) => terminal = state);

        Assert.Equal(ActionAttemptState.Confirmed, terminal);
        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);
    }

    [Fact]
    public void ThreeStageLifecycleUpdatesDispatchTimestampAdjustsLockAndProtectsGcdQueue()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        const uint longGcdId = 25823u; // 具有固有锁或排队语义的测试 GCD
        var gcdIntent = Intent(longGcdId, ActionLane.Gcd);
        using var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(gcdIntent), ResolverResult.NoDecision]);

        // 1) t=100 排队提交 GCD（距 GCD 归零还差 400ms，在队列窗口内）：Submitted 且未本地分发。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(100, gcd: 400), host, rotation, true, false),
            nowMs: 100);
        var submitted = Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionAttemptState.Submitted, submitted.State);
        Assert.False(submitted.IsLocallyDispatched);

        // 2) t=140 客户端 RequestAccepted：标记 IsLocallyDispatched = true，仍保持 Submitted 等待 ActionEffect。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(140, gcd: 360), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.RequestAccepted, 7, longGcdId, 140, SourceOrdinal: 1, SourceSequence: 1)],
            nowMs: 140);
        var dispatched = scheduler.Attempts[0];
        Assert.Equal(ActionAttemptState.Submitted, dispatched.State);
        Assert.True(dispatched.IsLocallyDispatched);
        Assert.Equal(140L, dispatched.LocallyDispatchedAtMs);

        // 3) t=510 GCD 已归零且客户端已分发：RequestAccepted 后即使尚无 ActionEffect，也不得误判 GcdQueueProvablyMissed。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(510, gcd: 0, animationLock: 0), host, rotation, true, false),
            nowMs: 510);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 4) t=750 ActionEffect 到达：最终推进为 Confirmed，历史记 ActionEffect 证据。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(750, gcd: 0), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, longGcdId, 740, SourceOrdinal: 2, SourceSequence: 1)],
            nowMs: 750);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.Contains(scheduler.LastFrame.ExecutionHistory.Entries.ToArray(),
            e => e.ActualId == longGcdId && e.State == ExecutionHistoryState.Confirmed && e.Evidence == ExecutionEvidenceKind.ActionEffect);
    }

    [Fact]
    public void RequestAcceptedAdjustsPendingAnimationLockStartAnchor()
    {
        const uint betweenTheLinesId = 7419u; // 800ms 固有动画锁
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("ogcd", ResolverLane.Ogcd)],
            [ResolverResult.Execute(Intent(betweenTheLinesId)), ResolverResult.NoDecision]);

        // t=100 提交（预计锁 100..900ms）。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(100, gcd: 1_500), host, rotation, true, false),
            nowMs: 100);

        // t=120 收到 RequestAccepted（此时只过了 20ms，窗口内仍为 800ms 锁起点前移/重锚测试）：
        // 直接把 RequestAccepted 送到比预期提交稍早的批窗结束时刻或验证分发回调不推迟锁结束时刻。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(120, gcd: 1_480, animationLock: 600), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.RequestAccepted, 7, betweenTheLinesId, 120, SourceOrdinal: 1, SourceSequence: 1)],
            nowMs: 120);
        Assert.True(scheduler.Attempts[0].IsLocallyDispatched);
        Assert.Equal(120L, scheduler.Attempts[0].LocallyDispatchedAtMs);
        // 原始 _pendingLockStartMs = 100 < 120，不会因 RequestAccepted 滞后到达而被向后推迟 +20ms。
        Assert.Equal(780L, scheduler.LastWindow.AnimationLockRemainingMs);
    }

    [Fact]
    public void ServerAckBarrierBlocksSubsequentGcdAndOgcdUntilActionEffectOrMaxWindow()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new TestRotation(Intent(10));

        // t=100 提交 10（AwaitServer oGCD）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), host, rotation, true, false), nowMs: 100);
        Assert.Single(scheduler.Attempts);

        // t=200（100ms < 1000ms）与 t=1099（999ms < 1000ms）：无 ActionEffect，GCD 与 oGCD 通道皆受栅栏阻塞。
        Assert.False(scheduler.CalculateWindow(State(200, gcd: 400)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(200, gcd: 1_500)).CanSubmitOgcd);

        Assert.False(scheduler.CalculateWindow(State(1_099, gcd: 400)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(1_099, gcd: 1_500)).CanSubmitOgcd);

        // t=1100（已满 ServerAckBarrierMaxMs = 1000ms）：栅栏超时兜底放行，防止卡死循环。
        Assert.True(scheduler.CalculateWindow(State(1_100, gcd: 400)).CanSubmitGcd);
        Assert.True(scheduler.CalculateWindow(State(1_100, gcd: 1_500)).CanSubmitOgcd);

        // 在 1000ms 之内收到 ActionEffect：立即解除栅栏，恢复 GCD 与 oGCD 通道。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(250, gcd: 400), host, null, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 250, SourceOrdinal: 2, SourceSequence: 1)],
            nowMs: 250);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.True(scheduler.CalculateWindow(State(250, gcd: 400)).CanSubmitGcd);
        Assert.True(scheduler.CalculateWindow(State(250, gcd: 1_500)).CanSubmitOgcd);
    }

    [Fact]
    public void HookUnavailableFallbackConfirmsOnRequestAcceptedAndDisablesBarrier()
    {
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("ogcd", ResolverLane.Ogcd)],
            [ResolverResult.Execute(Intent(10)), ResolverResult.NoDecision]);

        // t=100 提交 AwaitServer 动作 10。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), host, rotation, true, false), nowMs: 100);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 勾子失效降级：未收 ActionEffect 前也不施加栅栏。
        Assert.True(scheduler.CalculateWindow(State(120, gcd: 400)).CanSubmitGcd);
        Assert.True(scheduler.CalculateWindow(State(120, gcd: 1_500)).CanSubmitOgcd);

        // 勾子失效降级：收到 RequestAccepted 时直接推进为 Confirmed。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(140, gcd: 1_960), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.RequestAccepted, 7, 10, 140, SourceOrdinal: 1, SourceSequence: 1)],
            nowMs: 140);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
    }

    [Theory]
    [InlineData(16537u, true)]  // 学者：低语
    [InlineData(16538u, true)]  // 学者：幻光
    [InlineData(16543u, true)]  // 学者：祥光
    [InlineData(16546u, true)]  // 学者：慰藉
    [InlineData(7437u, true)]   // 学者：以太契约
    [InlineData(7869u, true)]   // 学者：融光解除
    [InlineData(7429u, true)]   // 召唤：真源迸发（巴哈）
    [InlineData(16516u, true)]  // 召唤：真源迸发（不死鸟）
    [InlineData(36998u, true)]  // 召唤：真源迸发（烈日巴哈）
    [InlineData(7415u, true)]   // 机工：超负荷（车式）
    [InlineData(16502u, true)]  // 机工：超负荷（后式）
    [InlineData(47093u, true)]  // 驯兽师：宠物协同指令
    [InlineData(3577u, false)]  // 普通玩家技能
    public void PetActionOrdersUpgradeToLocalDispatchAndConfirmOnRequestAccepted(uint actionId, bool expectedExempt)
    {
        Assert.Equal(expectedExempt, ActionConfirmationRules.ShouldConfirmOnLocalDispatch(actionId));

        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("ogcd", ResolverLane.Ogcd)],
            [ResolverResult.Execute(Intent(actionId)), ResolverResult.NoDecision]);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), host, rotation, true, false), nowMs: 100);
        var attempt = Assert.Single(scheduler.Attempts);
        if (!expectedExempt)
        {
            Assert.Equal(ConfirmPolicy.AwaitServer, attempt.ConfirmPolicy);
            Assert.True(scheduler.CalculateWindow(State(120, gcd: 0, cycle: 2)).ServerAckPending);
            return;
        }
        Assert.Equal(ConfirmPolicy.LocalDispatch, attempt.ConfirmPolicy);

        // LocalDispatch 不受服务器 ActionEffect 栅栏阻塞，且在 RequestAccepted 时直接 Confirmed。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(120, gcd: 1_980), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.RequestAccepted, 7, actionId, 120, SourceOrdinal: 1, SourceSequence: 1)],
            nowMs: 120);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
    }

    [Theory]
    [InlineData(16003u, 16003u, true)]
    [InlineData(16003u, 16191u, true)] // 舞者：单色标准舞步结束
    [InlineData(16003u, 16192u, true)] // 舞者：双色标准舞步结束
    [InlineData(16003u, 16193u, false)]
    [InlineData(16004u, 16004u, true)]
    [InlineData(16004u, 16193u, true)] // 舞者：零色技巧舞步结束
    [InlineData(16004u, 16196u, true)] // 舞者：四色技巧舞步结束
    [InlineData(16004u, 16191u, false)]
    [InlineData(2265u, 2272u, true)]   // 忍者：风魔手里剑 → 兔印误结
    [InlineData(16492u, 2272u, true)]  // 忍者：冰晶乱流之术 → 兔印
    [InlineData(18881u, 2272u, true)]  // 忍者：天地人水遁 → 兔印
    [InlineData(3577u, 2272u, false)]
    public void VariantActionEffectsMatchInAttemptCorrelation(uint submittedActionId, uint eventActionId, bool shouldConfirm)
    {
        Assert.Equal(shouldConfirm, ActionConfirmationRules.MatchesActionEffectId(submittedActionId, eventActionId));

        var ledger = new AttemptLedger(16, 32);
        ledger.Add(new ActionAttempt(
            new AttemptId(1, 1),
            7,
            new ActionCatalogKey("test.variant"),
            ActionKind.Gcd,
            submittedActionId,
            ActionLane.Gcd,
            7,
            0,
            2_000,
            ActionAttemptState.Submitted,
            1,
            "test")
        {
            SubmittedAtMs = 100
        });

        var batch = new CombatEventBatch(
            100,
            150,
            new(EventLossKind.Complete, null),
            new[]
            {
                new CombatEvent(CombatEventKind.ActionEffect, 7, eventActionId, 140, SourceOrdinal: 2, SourceSequence: 1)
            });

        ledger.Correlate(batch, epoch: 1, (_, _, _) => { });
        Assert.Equal(
            shouldConfirm ? ActionAttemptState.Confirmed : ActionAttemptState.Submitted,
            ledger.Attempts[0].State);
    }

    [Fact]
    public void InstantGcdIsBlockedByServerAckBarrierAfterRequestAcceptedUntilActionEffect()
    {
        const uint instantGcdId = 3577u;
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(instantGcdId, ActionLane.Gcd)), ResolverResult.NoDecision]);

        // 1) t=100 瞬发 GCD（ExpectedCastTimeMs == 0）排队提交。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 300), host, rotation, true, false), nowMs: 100);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(0L, attempt.ExpectedCastTimeMs);

        // 2) t=120 队列触发新 GCD 周期（cycle: 2）并收到 RequestAccepted：在 ActionEffect 到达前，瞬发 GCD 启用栅栏。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(120, gcd: 2_480, cycle: 2), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.RequestAccepted, 7, instantGcdId, 120, SourceOrdinal: 1, SourceSequence: 1)],
            nowMs: 120);
        Assert.True(scheduler.Attempts[0].IsLocallyDispatched);
        Assert.False(scheduler.CalculateWindow(State(200, gcd: 400, cycle: 2)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(200, gcd: 1_500, cycle: 2)).CanSubmitOgcd);

        // 3) 超过 ServerAckBarrierMaxMs (1000ms) 或 ActionEffect 落地后解除栅栏。
        Assert.True(scheduler.CalculateWindow(State(1_120, gcd: 400, cycle: 2)).CanSubmitGcd);
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(300, gcd: 400, cycle: 2), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, instantGcdId, 290, SourceOrdinal: 2, SourceSequence: 1)],
            nowMs: 300);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.True(scheduler.CalculateWindow(State(300, gcd: 400, cycle: 2)).CanSubmitGcd);
        Assert.True(scheduler.CalculateWindow(State(300, gcd: 1_500, cycle: 2)).CanSubmitOgcd);
    }

    [Theory]
    [InlineData(2_800L)] // 长读条（如魔炎法/火焰，滑步结束即可无损接下一 GCD）
    [InlineData(1_500L)] // 1.5s 短读条（读条完立刻可单插能力技）
    public void CastTimeSpellsAreExemptFromServerAckBarrierAndStillConfirmOrCancelCleanly(long castTimeMs)
    {
        const uint castSpellId = 162u;
        var scheduler = new CombatScheduler();
        var host = new CastTimeHost(castTimeMs);
        using var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(castSpellId, ActionLane.Gcd)), ResolverResult.NoDecision]);

        // 1) t=100 提交读条 GCD：尝试记录 Frozen ExpectedCastTimeMs。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0), host, rotation, true, false), nowMs: 100);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(castTimeMs, attempt.ExpectedCastTimeMs);

        // 2) t=120 RequestAccepted 且 GCD 起转进入 cycle=2：即使 ActionEffect 尚未到达且刚脱离 IsCasting，也不阻塞下一 GCD 或插槽。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(120, gcd: 2_480, casting: true, cycle: 2), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.RequestAccepted, 7, castSpellId, 120, SourceOrdinal: 1, SourceSequence: 1)],
            nowMs: 120);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        Assert.True(scheduler.Attempts[0].IsLocallyDispatched);

        var postCastAtMs = 120 + castTimeMs;
        Assert.True(scheduler.CalculateWindow(State(postCastAtMs, gcd: 300, casting: false, cycle: 2)).CanSubmitGcd);
        Assert.True(scheduler.CalculateWindow(State(postCastAtMs, gcd: 1_000, casting: false, cycle: 2)).CanSubmitOgcd);

        // 3) 读条战果随后到达仍正常 Confirmed。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(postCastAtMs + 200, gcd: 0, casting: false, cycle: 2), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, castSpellId, postCastAtMs + 150, SourceOrdinal: 2, SourceSequence: 1)],
            nowMs: postCastAtMs + 200);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);

        // 4) 若中途 CastCancelled，同样干净进入 Cancelled。
        var cancelScheduler = new CombatScheduler();
        using var cancelRotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(castSpellId, ActionLane.Gcd)), ResolverResult.NoDecision]);
        WithFrame(frame => cancelScheduler.ExecuteFrame(frame, State(100, gcd: 0), host, cancelRotation, true, false), nowMs: 100);
        WithFrame(
            frame => cancelScheduler.ExecuteFrame(frame, State(500, gcd: 0, casting: false), host, cancelRotation, true, false),
            [new CombatEvent(CombatEventKind.CastCancelled, 7, castSpellId, 480, SourceOrdinal: 2, SourceSequence: 1)],
            nowMs: 500);
        Assert.Equal(ActionAttemptState.Cancelled, cancelScheduler.Attempts[0].State);
    }

    [Fact]
    public void ServerAckBarrierBlocksAllowsFrameworkOgcdAndIdleOgcdAtZeroGcdUntilActionEffectOrMaxWindow()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var idleFollowup = Intent(20) with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle };
        using var rotation = new ScriptedRotation(
            [new("always", ResolverLane.Always)],
            [
                ResolverResult.Execute(Intent(10)),
                ResolverResult.Execute(idleFollowup),
                ResolverResult.Execute(idleFollowup)
            ]);

        // t=100 提交 AwaitServer 动作 10（cycle 1）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000, cycle: 1), host, rotation, true, false), nowMs: 100);
        Assert.Single(scheduler.Attempts);

        // t=200 进入 cycle 2 且 GCD 空闲（GcdRemainingMs == 0, SubmittedReservations == 0）：
        // 仍有在途未确认动作，ServerAckPending 必须阻塞 CanSubmitIdleOgcd、AllowsFrameworkOgcd 与 AllowIdleOgcd 提交。
        var zeroGcdState = State(200, gcd: 0, cycle: 2);
        var pendingWindow = scheduler.CalculateWindow(zeroGcdState);
        Assert.True(pendingWindow.ServerAckPending);
        Assert.True(pendingWindow.OgcdQueueOpen);
        Assert.Equal(0, pendingWindow.SubmittedReservations);
        Assert.False(pendingWindow.CanSubmitIdleOgcd);
        Assert.False(ExecutionWindowGates.AllowsFrameworkOgcd(in pendingWindow, in zeroGcdState));
        Assert.False(ExecutionWindowGates.Allows(idleFollowup, pendingWindow));
        // planStep: true 分支在 WeavesThatFit > 0 时仍必须受 ServerAckPending 约束（SCH-006）。
        var pendingPlanWindow = scheduler.CalculateWindow(State(200, gcd: 2_000, cycle: 2));
        Assert.True(pendingPlanWindow.ServerAckPending);
        Assert.True(pendingPlanWindow.WeavesThatFit > 0);
        Assert.False(ExecutionWindowGates.Allows(idleFollowup, pendingPlanWindow, planStep: true));

        WithFrame(frame => scheduler.ExecuteFrame(frame, zeroGcdState, host, rotation, true, false), nowMs: 200);
        Assert.Single(scheduler.Attempts);

        // t=1099（未满 ServerAckBarrierMaxMs = 1000ms）仍阻塞；t=1100 满栅栏上限兜底放行。
        var almostExpired = State(1_099, gcd: 0, cycle: 2);
        var almostWindow = scheduler.CalculateWindow(almostExpired);
        Assert.True(almostWindow.ServerAckPending);
        Assert.False(almostWindow.CanSubmitIdleOgcd);
        Assert.False(ExecutionWindowGates.AllowsFrameworkOgcd(in almostWindow, in almostExpired));
        Assert.False(ExecutionWindowGates.Allows(idleFollowup, scheduler.CalculateWindow(State(1_099, gcd: 2_000, cycle: 2)), planStep: true));

        var expired = State(1_100, gcd: 0, cycle: 2);
        var expiredWindow = scheduler.CalculateWindow(expired);
        Assert.False(expiredWindow.ServerAckPending);
        Assert.True(expiredWindow.CanSubmitIdleOgcd);
        Assert.True(ExecutionWindowGates.AllowsFrameworkOgcd(in expiredWindow, in expired));
        var expiredPlanWindow = scheduler.CalculateWindow(State(1_100, gcd: 2_000, cycle: 2));
        Assert.False(expiredPlanWindow.ServerAckPending);
        Assert.True(expiredPlanWindow.WeavesThatFit > 0);
        Assert.True(ExecutionWindowGates.Allows(idleFollowup, expiredPlanWindow, planStep: true));

        // t=250 收到 ActionEffect：立即清除栅栏并放行空闲 oGCD 与共通能力技。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(250, gcd: 0, cycle: 2), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 250, SourceOrdinal: 2, SourceSequence: 1)],
            nowMs: 250);
        Assert.False(scheduler.LastWindow.ServerAckPending);
        Assert.True(scheduler.LastWindow.CanSubmitIdleOgcd);
        Assert.True(ExecutionWindowGates.AllowsFrameworkOgcd(scheduler.LastWindow, State(250, gcd: 0, cycle: 2)));
        Assert.True(ExecutionWindowGates.Allows(idleFollowup, scheduler.LastWindow with { WeavesThatFit = 1 }, planStep: true));
        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(20u, scheduler.Attempts[1].ActualId);
    }

    private sealed class CastTimeHost(long castTimeMs) : IActionExecutionHost
    {
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) => new(
            ContractErrorCode.None,
            uint.Parse(intent.ActionKey.Value.AsSpan(7)),
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(7))
        {
            ExpectedCastTimeMs = castTimeMs
        };

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, AEAssist4.Framework.MemApi.ResolvedActionTarget target)
            => ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, AEAssist4.Framework.MemApi.ResolvedActionTarget target) => true;
    }
}

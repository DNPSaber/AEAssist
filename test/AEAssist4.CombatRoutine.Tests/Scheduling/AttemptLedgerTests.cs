using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Scheduling;

/// <summary>
/// <see cref="AttemptLedger"/> 三时刻链（提交 → 生效 → 确认）回归测试：验证动作事件填充生效时刻、拒绝不填充、终态保留与目标归因。
/// </summary>
public sealed class AttemptLedgerTests
{
    private const long Epoch = 1;
    private const ulong ActorObjectId = 7;

    /// <summary>
    /// 动作事件到达后该条目生效时刻为事件批窗口终点；提交边仍为未知。
    /// </summary>
    [Fact]
    public void ActionEffectAndCastStartedAreDifferentEdges()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        // 两个入口都要调：`Add` 把 attempt 放进匹配表（`Correlate` 从那里找），
        // `RecordSubmitted` 写历史。只调后者会让 `Correlate` 永远匹配不到——
        // 而那在读数上表现为"生效时刻还是未知"，看起来像缺陷其实是用错了 API。
        var attempt = Attempt(actualId: 100);
        ledger.Add(attempt);
        ledger.RecordSubmitted(attempt, occurredAtMs: 1_000);

        // ① 提交那条边：生效时刻必须未知（效果还没发生）。
        var submittedEntry = Last(ledger.Snapshot().Entries.Span);
        Assert.Equal(ExecutionHistoryEntry.UnknownEffectiveAtMs, submittedEntry.EffectiveAtMs);
        Assert.Equal(1_000, submittedEntry.OccurredAtMs);

        // ② 让动作事件到达（同 epoch、同 actor、同 action id）。
        const long eventWindowEndMs = 1_400;
        ledger.Correlate(Batch(actionId: 100, sequence: 10, windowEndMs: eventWindowEndMs, error: ErrorCode.None), Epoch, static (_, _, _) => { });

        var confirmedEntry = Last(ledger.Snapshot().Entries.Span);

        // 生效时刻就是事件批的窗口终点，不再是哨兵值。
        Assert.Equal(eventWindowEndMs, confirmedEntry.EffectiveAtMs);
        Assert.NotEqual(ExecutionHistoryEntry.UnknownEffectiveAtMs, confirmedEntry.EffectiveAtMs);
    }

    /// <summary>
    /// 拒绝证据不填充生效时刻（被拒绝动作未生效）。
    /// </summary>
    [Fact]
    public void RejectionDoesNotClaimAnEffectiveInstant()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 200);
        ledger.Add(attempt);
        ledger.RecordSubmitted(attempt, occurredAtMs: 1_000);

        ledger.Correlate(Batch(actionId: 200, sequence: 11, windowEndMs: 1_400, error: ErrorCode.ActionUnavailable), Epoch, static (_, _, _) => { });

        var rejected = Last(ledger.Snapshot().Entries.Span);
        Assert.Equal(ExecutionHistoryEntry.UnknownEffectiveAtMs, rejected.EffectiveAtMs);
    }

    /// <summary>
    /// 终态不丢信息：`Transition` 与编排层补写的 `RecordTerminal` 两条记录各自保留生效时刻与自身源数据（<see cref="RecentActionUse.Find"/> 取更大 Sequence）。
    /// </summary>
    [Fact]
    public void EveryTerminalFactOfOneAttemptKeepsItsEffectiveInstant()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 300);
        ledger.Add(attempt);
        ledger.RecordSubmitted(attempt, occurredAtMs: 1_000);
        const long eventWindowEndMs = 1_400;
        var requestId = new RequestId(1);

        ledger.Correlate(Batch(actionId: 300, sequence: 12, windowEndMs: eventWindowEndMs, error: ErrorCode.None), Epoch, static (_, _, _) => { });
        // 编排层随后补写终态（请求绑定在这一步才拿得到）。
        ledger.RecordTerminal(ledger.Attempts[0], requestId, occurredAtMs: 1_450, ActionAttemptState.Confirmed);

        var history = ledger.Snapshot();
        var terminals = Terminals(history.Entries.Span, attempt.Id);
        Assert.Equal(2, terminals.Count);
        // 判据：每一条终态都带着同一个生效时刻，没有一条把它丢掉。
        Assert.All(terminals, entry => Assert.Equal(eventWindowEndMs, entry.EffectiveAtMs));
        // 请求绑定只落在补写的那一条上；`Transition` 那条本来就没有绑定可言。
        Assert.Contains(terminals, entry => entry.RequestId == requestId);
        // 补写那条的生成时刻仍是结算时刻，没有因为继承生效时刻而被改写。
        Assert.Contains(terminals, entry => entry.OccurredAtMs == 1_450);

        // 真正被消费的入口：`Find` 取 Sequence 更大的那条 —— 它必须仍然说得出生效时刻。
        var recent = RecentActionUse.Find(history, attempt.ActionKey, sinceMs: 0);
        Assert.NotNull(recent.Confirmed);
        Assert.Equal(eventWindowEndMs, recent.Confirmed!.Value.EffectiveAtMs);
    }

    /// <summary>
    /// 双目标同技能混合成败不串单：有明确目标时不匹配他目标，缺目标仅在候选唯一时采纳。
    /// </summary>
    [Fact]
    public void ARejectionForOneTargetDoesNotSettleTheAttemptOnAnotherTarget()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var onA = Attempt(actualId: 400) with { Id = new AttemptId(Epoch, 1), TargetObjectId = 11 };
        var onB = Attempt(actualId: 400) with { Id = new AttemptId(Epoch, 2), TargetObjectId = 12 };
        ledger.Add(onA);
        ledger.Add(onB);
        ledger.RecordSubmitted(onA, occurredAtMs: 1_000);
        ledger.RecordSubmitted(onB, occurredAtMs: 1_000);

        // 事件只指向 11（A）：A 被拒，B 必须仍然在途。
        ledger.Correlate(Batch(actionId: 400, sequence: 20, windowEndMs: 1_400, error: ErrorCode.ActionUnavailable, target: 11), Epoch, static (_, _, _) => { });

        Assert.Equal(ActionAttemptState.Rejected, ledger.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, ledger.Attempts[1].State);
    }

    /// <summary>
    /// 缺目标的 attempt 在唯一时仍可被匹配（`null` 是合法缺信息），两个以上则不猜。
    /// </summary>
    [Fact]
    public void AMissingTargetStillMatchesWhenItIsTheOnlyCandidate()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var unique = Attempt(actualId: 500) with { Id = new AttemptId(Epoch, 1), TargetObjectId = null };
        ledger.Add(unique);
        ledger.RecordSubmitted(unique, occurredAtMs: 1_000);
        ledger.Correlate(Batch(actionId: 500, sequence: 30, windowEndMs: 1_400, error: ErrorCode.None, target: 11), Epoch, static (_, _, _) => { });
        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);

        // 两个都缺目标：无法归因，谁都不许被结算。
        var ambiguous = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var first = Attempt(actualId: 600) with { Id = new AttemptId(Epoch, 1), TargetObjectId = null };
        var second = Attempt(actualId: 600) with { Id = new AttemptId(Epoch, 2), TargetObjectId = null };
        ambiguous.Add(first);
        ambiguous.Add(second);
        ambiguous.RecordSubmitted(first, occurredAtMs: 1_000);
        ambiguous.RecordSubmitted(second, occurredAtMs: 1_000);
        ambiguous.Correlate(Batch(actionId: 600, sequence: 40, windowEndMs: 1_400, error: ErrorCode.None, target: 11), Epoch, static (_, _, _) => { });
        Assert.Equal(ActionAttemptState.Submitted, ambiguous.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, ambiguous.Attempts[1].State);
    }

    /// <summary>
    /// 一次成功提交仅关联一个 <see cref="AttemptId"/>，新 sequence 终态事件、超时与取消边重复到达均不再追加记录。
    /// </summary>
    [Fact]
    public void ASuccessfulSubmissionIsLinkedToOneAttemptExactlyOnce()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 700);
        ledger.Add(attempt);
        ledger.RecordSubmitted(attempt, occurredAtMs: 1_000);

        // ① 提交边：一条历史、一个计数。
        Assert.Equal(1L, ledger.SubmittedCount);
        Assert.Equal(1, Count(ledger.Snapshot().Entries.Span, attempt.Id, ExecutionHistoryState.Submitted));

        // ② 确认边：`Transition` 写一条、编排层补写一条（两条携带的事实不同源，见上一条测试）。
        ledger.Correlate(Batch(actionId: 700, sequence: 50, windowEndMs: 1_400, error: ErrorCode.None), Epoch, static (_, _, _) => { });
        ledger.RecordTerminal(ledger.Attempts[0], requestId: new RequestId(9), occurredAtMs: 1_450, ActionAttemptState.Confirmed);
        Assert.Equal(2, Terminals(ledger.Snapshot().Entries.Span, attempt.Id).Count);

        // ③ 终态重复到达：三条边都不许再写。
        ledger.Correlate(Batch(actionId: 700, sequence: 51, windowEndMs: 1_600, error: ErrorCode.None), Epoch, static (_, _, _) => { });
        ledger.Expire(nowMs: 10_000, static (_, _, _) => { });
        ledger.CancelSubmitted(static (_, _, _) => { });

        var history = ledger.Snapshot().Entries.Span;
        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);
        Assert.Equal(1, Count(history, attempt.Id, ExecutionHistoryState.Submitted));
        Assert.Equal(2, Terminals(history, attempt.Id).Count);
        // 提交计数是"提交过几发"，重复结算不许把它抬高。
        Assert.Equal(1L, ledger.SubmittedCount);
    }

    [Fact]
    public void CastCancelledEventTerminatesInFlightAttemptWithoutOverwritingByLateEvents()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 800);
        ledger.Add(attempt);
        ledger.RecordSubmitted(attempt, occurredAtMs: 1_000);

        var transitions = new List<(ActionAttemptState State, ErrorCode Evidence)>();
        var cancelBatch = new CombatEventBatch(
            WindowStartMs: 1_050,
            WindowEndMs: 1_100,
            Loss: new EventLoss(EventLossKind.Complete, null),
            Events: new[]
            {
                new CombatEvent(CombatEventKind.CastCancelled, ActorObjectId, 800, 1_100, 1, 60, ActorObjectId)
            });

        ledger.Correlate(cancelBatch, Epoch, (_, state, evidence) => transitions.Add((state, evidence)));

        Assert.Equal([(ActionAttemptState.Cancelled, ErrorCode.None)], transitions);
        Assert.Equal(ActionAttemptState.Cancelled, ledger.Attempts[0].State);

        // 晚到的成功、拒绝与超时不得改写已终结的 Cancelled 状态，也不得再追加终态记录。
        ledger.Correlate(Batch(actionId: 800, sequence: 61, windowEndMs: 1_400, error: ErrorCode.None), Epoch, (_, state, evidence) => transitions.Add((state, evidence)));
        ledger.Correlate(Batch(actionId: 800, sequence: 62, windowEndMs: 1_500, error: ErrorCode.ActionUnavailable), Epoch, (_, state, evidence) => transitions.Add((state, evidence)));
        ledger.Expire(nowMs: 10_000, (_, state, evidence) => transitions.Add((state, evidence)));

        Assert.Single(transitions);
        Assert.Equal(ActionAttemptState.Cancelled, ledger.Attempts[0].State);
        var terminal = Assert.Single(Terminals(ledger.Snapshot().Entries.Span, attempt.Id));
        Assert.Equal(ExecutionHistoryState.Cancelled, terminal.State);
        Assert.Equal(ExecutionEvidenceKind.HostCancellation, terminal.Evidence);
    }

    [Fact]
    public void EarlyCancellationHelpersOnlyCancelMatchingInFlightAttempts()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var confirmedGcd = Attempt(actualId: 901) with { Id = new AttemptId(Epoch, 1) };
        var submittedGcd = Attempt(actualId: 902) with { Id = new AttemptId(Epoch, 2), TargetObjectId = 20 };
        var submittedOgcd = Attempt(actualId: 903) with { Id = new AttemptId(Epoch, 3), ActionKind = ActionKind.Ogcd, Lane = ActionLane.Ogcd, TargetObjectId = 20 };
        ledger.Add(confirmedGcd);
        ledger.Correlate(Batch(actionId: 901, sequence: 70, windowEndMs: 1_050, error: ErrorCode.None), Epoch, static (_, _, _) => { });
        ledger.Add(submittedGcd);
        ledger.Add(submittedOgcd);

        ledger.CancelSubmittedGcds(static (_, _, _) => { });

        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Cancelled, ledger.Attempts[1].State);
        Assert.Equal(ActionAttemptState.Submitted, ledger.Attempts[2].State);

        ledger.CancelSubmittedForCast(actionId: 903, targetObjectId: 99, static (_, _, _) => { });
        Assert.Equal(ActionAttemptState.Submitted, ledger.Attempts[2].State);

        ledger.CancelSubmittedForCast(actionId: 903, targetObjectId: 20, static (_, _, _) => { });
        Assert.Equal(ActionAttemptState.Cancelled, ledger.Attempts[2].State);
    }

    [Fact]
    public void SelfTargetedAoeConfirmsWhenServerActionEffectTargetsHitEnemy()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var selfAoe = Attempt(actualId: 36925) with { Id = new AttemptId(Epoch, 1), TargetObjectId = ActorObjectId };
        ledger.Add(selfAoe);
        ledger.RecordSubmitted(selfAoe, occurredAtMs: 1_000);

        // 服务器对自身圆心 AoE 可能以首个命中敌人为 TargetObjectId 返回 ActionEffect。
        ledger.Correlate(Batch(actionId: 36925, sequence: 10, windowEndMs: 1_150, error: ErrorCode.None, target: 42), Epoch, static (_, _, _) => { });

        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);
    }

    private sealed class TestActionEffectTargets(params ulong[] targets) : AEAssist4.Framework.MemApi.IActionEffectTargetSource
    {
        public ulong AnimationTarget { get; init; }

        public ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId)
        {
            animationTargetId = AnimationTarget;
            return targets;
        }
    }

    [Theory]
    [InlineData(20UL, 42UL, 20UL, 1)]
    [InlineData(20UL, 42UL, 99UL, -1)]
    [InlineData(20UL, 20UL, 20UL, 0)]
    [InlineData(42UL, 42UL, 42UL, 0)]
    [InlineData(0UL, 42UL, 99UL, 0)]
    public void AnimationTargetControlsHostileCandidates(ulong animationTarget, ulong first, ulong second, int confirmedIndex)
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 24397) with { Id = new AttemptId(Epoch, 1), TargetObjectId = first };
        var boundaries = AttemptSequenceBoundaries.FromFallback(0) with { IsHostileTarget = true };
        ledger.Add(attempt, boundaries);
        ledger.Add(attempt with { Id = new AttemptId(Epoch, 2), TargetObjectId = second }, boundaries);

        var batch = Batch(actionId: 24397, sequence: 70, windowEndMs: 1_150, error: ErrorCode.None, target: 42);
        var targets = new TestActionEffectTargets(42, 20, 99) { AnimationTarget = animationTarget };
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);

        for (var index = 0; index < ledger.Attempts.Count; index++)
            Assert.Equal(index == confirmedIndex ? ActionAttemptState.Confirmed : ActionAttemptState.Submitted, ledger.Attempts[index].State);
    }

    [Theory]
    [InlineData(0, "same", 0)]
    [InlineData(1, "same", 0)]
    [InlineData(2, "same", 0)]
    [InlineData(0, "different", 1)]
    [InlineData(1, "different", 1)]
    [InlineData(2, "different", 1)]
    [InlineData(0, "self", -1)]
    [InlineData(1, "self", -1)]
    [InlineData(2, "self", -1)]
    [InlineData(0, "missing", -1)]
    [InlineData(1, "missing", -1)]
    [InlineData(2, "missing", -1)]
    public void AnimationEvidenceIsIndependentOfHitOrder(int position, string competitor, int confirmedIndex)
    {
        const ulong animationTarget = 20;
        ulong[] hitTargets = [42, 99, animationTarget];
        (hitTargets[2], hitTargets[position]) = (hitTargets[position], hitTargets[2]);
        var competingTarget = competitor switch
        {
            "same" => animationTarget,
            "different" => hitTargets.First(target => target != animationTarget),
            "self" => ActorObjectId,
            _ => (ulong?)null
        };
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 24397) with { Id = new AttemptId(Epoch, 1), TargetObjectId = competingTarget };
        var boundaries = AttemptSequenceBoundaries.FromFallback(0);
        ledger.Add(attempt, boundaries with { IsHostileTarget = competitor is "same" or "different" });
        ledger.Add(attempt with { Id = new AttemptId(Epoch, 2), TargetObjectId = animationTarget },
            boundaries with { IsHostileTarget = true });

        var batch = Batch(actionId: 24397, sequence: 70, windowEndMs: 1_150, error: ErrorCode.None, target: hitTargets[0]);
        var targets = new TestActionEffectTargets(hitTargets) { AnimationTarget = animationTarget };
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);

        for (var index = 0; index < ledger.Attempts.Count; index++)
            Assert.Equal(index == confirmedIndex ? ActionAttemptState.Confirmed : ActionAttemptState.Submitted, ledger.Attempts[index].State);
    }

    [Theory]
    [InlineData(true, false, false, ActionAttemptState.Confirmed)]
    [InlineData(false, false, false, ActionAttemptState.Submitted)]
    [InlineData(true, false, true, ActionAttemptState.Submitted)]
    [InlineData(true, true, false, ActionAttemptState.Submitted)]
    public void HitListConfirmationRequiresSubmittedTargetAndSubmitWatermark(
        bool hitsSubmittedTarget, bool stale, bool exactCompetitor, ActionAttemptState expected)
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 24397) with { Id = new AttemptId(Epoch, 1), TargetObjectId = 20 };
        ledger.Add(attempt, AttemptSequenceBoundaries.FromFallback(stale ? 70 : 0));
        if (exactCompetitor)
            ledger.Add(attempt with { Id = new AttemptId(Epoch, 2), TargetObjectId = 42 },
                AttemptSequenceBoundaries.FromFallback(0));

        var batch = Batch(actionId: 24397, sequence: 70, windowEndMs: 1_150, error: ErrorCode.None, target: 42);
        var targets = new TestActionEffectTargets(42, hitsSubmittedTarget ? 20UL : 21UL, 99);
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);

        Assert.Equal(expected, ledger.Attempts[0].State);
        if (exactCompetitor)
            Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[1].State);
    }

    // 没有动画目标凭证且同一个动作有多个同目标在途时，按提交顺序取最早一个确认。
    [Fact]
    public void HitListConfirmationPicksEarliestSameTargetSubmission()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 24397) with { Id = new AttemptId(Epoch, 1), TargetObjectId = 20 };
        var boundaries = AttemptSequenceBoundaries.FromFallback(0);
        ledger.Add(attempt, boundaries);
        ledger.Add(attempt with { Id = new AttemptId(Epoch, 2) }, boundaries);

        var batch = Batch(actionId: 24397, sequence: 70, windowEndMs: 1_150, error: ErrorCode.None, target: 42);
        var targets = new TestActionEffectTargets(42, 20, 99);
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);

        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, ledger.Attempts[1].State);
    }

    // 精确目标候选与动画目标候选分别指向不同提交时按歧义放弃，不用精确候选覆盖动画目标凭证。
    [Fact]
    public void ExactCandidateDoesNotOverrideAnimationTargetEvidence()
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 24397) with { Id = new AttemptId(Epoch, 1), TargetObjectId = 42 };
        var boundaries = AttemptSequenceBoundaries.FromFallback(0);
        ledger.Add(attempt, boundaries);
        ledger.Add(attempt with { Id = new AttemptId(Epoch, 2), TargetObjectId = 20 },
            boundaries with { IsHostileTarget = true });

        var batch = Batch(actionId: 24397, sequence: 70, windowEndMs: 1_150, error: ErrorCode.None, target: 42);
        var targets = new TestActionEffectTargets(42, 20, 99) { AnimationTarget = 20 };
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);

        Assert.All(ledger.Attempts, candidate => Assert.Equal(ActionAttemptState.Submitted, candidate.State));
    }

    [Theory]
    [InlineData("invalid_first_target")]
    [InlineData("failed_effect")]
    [InlineData("competing_secondary_target")]
    [InlineData("conflicting_evidence")]
    [InlineData("animation_conflicting_evidence")]
    [InlineData("animation_self_competitor")]
    public void AreaConfirmationDoesNotOverrideInvalidOrConflictingEvidence(string variant)
    {
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, log: static _ => { });
        var attempt = Attempt(actualId: 24397) with { Id = new AttemptId(Epoch, 1), TargetObjectId = 20 };
        var boundaries = AttemptSequenceBoundaries.FromFallback(0);
        ledger.Add(attempt, boundaries);
        if (variant == "competing_secondary_target")
        {
            ledger.Add(attempt with { Id = new AttemptId(Epoch, 2), TargetObjectId = 99 }, boundaries);
        }
        if (variant == "animation_self_competitor")
            ledger.Add(attempt with { Id = new AttemptId(Epoch, 2), TargetObjectId = ActorObjectId }, boundaries);

        var effect = new CombatEvent(CombatEventKind.ActionEffect, ActorObjectId, 24397, 1_150, 1, 70, 42,
            variant == "failed_effect" ? ErrorCode.RequestNotAccepted : ErrorCode.None);
        var batch = new CombatEventBatch(1_000, 1_150, new(EventLossKind.Complete, null),
            variant is "conflicting_evidence" or "animation_conflicting_evidence"
                ? new[] { effect, effect with { Kind = CombatEventKind.ActionRejected, TargetObjectId = 20, SourceSequence = 71 } }
                : new[] { effect });
        var targets = new TestActionEffectTargets(variant == "invalid_first_target" ? 20UL : 42UL, 20, 99)
        {
            AnimationTarget = variant is "competing_secondary_target" or "conflicting_evidence" ? 0UL : 20UL
        };
        ledger.Correlate(batch, Epoch, static (_, _, _) => { }, actionEffectTargetSource: targets);

        Assert.All(ledger.Attempts, candidate => Assert.Equal(ActionAttemptState.Submitted, candidate.State));
    }

    [Fact]
    public void AutoAttackActionEffectsDoNotEmitExternalNoise()
    {
        var externals = new List<uint>();
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 32, externalLog: externals.Add);

        var batch = new CombatEventBatch(
            WindowStartMs: 900,
            WindowEndMs: 1_000,
            Loss: new EventLoss(EventLossKind.Complete, null),
            Events: new[]
            {
                new CombatEvent(CombatEventKind.ActionEffect, ActorObjectId, 7, 950, 2, 1, 99),
                new CombatEvent(CombatEventKind.ActionEffect, ActorObjectId, 8, 960, 2, 2, 99),
                new CombatEvent(CombatEventKind.ActionEffect, ActorObjectId, 10, 970, 2, 3, 99)
            });

        ledger.Correlate(batch, Epoch, static (_, _, _) => { });
        Assert.Equal([10u], externals);

        // 7/8 事件已被消费，重复同一批不得再处理。
        externals.Clear();
        ledger.Correlate(batch, Epoch, static (_, _, _) => { });
        Assert.Empty(externals);
    }

    private static int Count(ReadOnlySpan<ExecutionHistoryEntry> entries, AttemptId id, ExecutionHistoryState state)
    {
        var found = 0;
        foreach (var entry in entries)
            if (entry.AttemptId == id && entry.State == state)
                found++;
        return found;
    }

    private static List<ExecutionHistoryEntry> Terminals(ReadOnlySpan<ExecutionHistoryEntry> entries, AttemptId id)
    {
        var found = new List<ExecutionHistoryEntry>();
        foreach (var entry in entries)
            if (entry.AttemptId == id && entry.State != ExecutionHistoryState.Submitted)
                found.Add(entry);
        return found;
    }

    private static CombatEventBatch Batch(uint actionId, ulong sequence, long windowEndMs, ErrorCode error, ulong target = ActorObjectId) =>
        new(
            WindowStartMs: windowEndMs - 200,
            WindowEndMs: windowEndMs,
            Loss: new EventLoss(EventLossKind.Complete, null),
            Events: new[]
            {
                new CombatEvent(
                    Kind: CombatEventKind.ActionEffect,
                    ActorObjectId: ActorObjectId,
                    ActionId: actionId,
                    ObservedAtMs: windowEndMs,
                    SourceOrdinal: 1,
                    SourceSequence: sequence,
                    TargetObjectId: target,
                    ErrorCode: error)
            });

    private static ExecutionHistoryEntry Last(ReadOnlySpan<ExecutionHistoryEntry> entries)
    {
        Assert.NotEqual(0, entries.Length);
        return entries[^1];
    }

    private static ActionAttempt Attempt(uint actualId) =>
        new(
            Id: new AttemptId(Epoch, 1),
            ActorId: ActorObjectId,
            ActionKey: new ActionCatalogKey("test-action"),
            ActionKind: ActionKind.Gcd,
            ActualId: actualId,
            Lane: ActionLane.Gcd,
            TargetObjectId: ActorObjectId,
            SubmittedAfterEventSequence: 0,
            DeadlineMs: 5_000,
            State: ActionAttemptState.Submitted);
}

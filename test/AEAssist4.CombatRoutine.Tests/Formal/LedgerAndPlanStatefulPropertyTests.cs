using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using CsCheck;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests.Formal;

/// <summary>
/// 动作尝试账本（<see cref="AttemptLedger"/>）与激活计划状态机（<see cref="ActivePlan"/> / <see cref="PlanCoordinator"/>）
/// 的有状态属性测试（<c>CsCheck</c>）。
/// </summary>
public sealed class LedgerAndPlanStatefulPropertyTests
{
    private enum LedgerOpKind : byte
    {
        Submit = 0,
        CorrelateRequestAccepted = 1,
        CorrelateServerAck = 2,
        CorrelateReject = 3,
        CorrelateCastCancel = 4,
        DuplicateLastReceipt = 5,
        ConfirmItemsFrame = 6,
        ConfirmNow = 7,
        Expire = 8,
        CancelSingle = 9,
        CancelAllSubmitted = 10,
        CancelSubmittedGcds = 11,
        RecordAndBindTerminal = 12,
        GenerationRolloverReset = 13,
        EpochRollover = 14,
    }

    private readonly record struct LedgerStep(
        LedgerOpKind Kind,
        int DtMs,
        int SlotSelector,
        byte KindChoice,
        byte PolicyChoice,
        bool ServerEffectAvailable,
        bool CooldownStarted,
        bool WithRequestId);

    /// <summary>
    /// 随机多步动作账本序列（提交、客户端分发确认、服务器回包、拒绝、取消、超时、重复回执、代次翻转与小容量淘汰）：
    /// 验证任意 attempt 至多发生一次非终态→终态转移、终态一经写入永不改写，且有界容量与截断水位不变量跨淘汰边界恒成立。
    /// </summary>
    [Fact]
    public void AttemptLedger_RandomMultiStepTraces_AtMostOnceTerminalTransitionImmutableAcrossEvictionAndReset()
    {
        var stepGen = Gen.Select(
            Gen.Byte[0, 14].Select(b => (LedgerOpKind)b),
            Gen.Int[0, 450],
            Gen.Int[0, 15],
            Gen.Byte[0, 3],
            Gen.Byte[0, 2],
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            (kind, dt, slot, kindChoice, policyChoice, serverAvail, cdStarted, withReq) =>
                new LedgerStep(kind, dt, slot, kindChoice, policyChoice, serverAvail, cdStarted, withReq));

        Gen.Select(Gen.Int[2, 5], Gen.Int[4, 10], stepGen.Array[15, 45]).Sample(sample =>
        {
            var (attemptCap, historyCap, steps) = sample;
            var ledger = new AttemptLedger(attemptCap, historyCap, log: static _ => { });

            var nowMs = 1_000L;
            var currentEpoch = 1L;
            var nextEventSeq = 1UL;
            var nextRequestId = 1L;
            const ulong actorId = 7UL;

            var allSubmitted = new List<ActionAttempt>();
            var terminalByAttempt = new Dictionary<AttemptId, ActionAttemptState>();
            var transitionCountByAttempt = new Dictionary<AttemptId, int>();
            var confirmedEffectiveAtByAttempt = new Dictionary<AttemptId, long>();
            CombatEvent? lastCorrelatedEvent = null;
            var lastCorrelatedEpoch = currentEpoch;
            var lastCutoffMs = 0L;

            void OnTransition(int index, ActionAttemptState newState, ContractErrorCode _)
            {
                Assert.NotEqual(ActionAttemptState.Submitted, newState);
                var transitioned = ledger.Attempts[index];
                Assert.Equal(newState, transitioned.State);

                var prevCount = transitionCountByAttempt.GetValueOrDefault(transitioned.Id, 0);
                Assert.Equal(0, prevCount);
                transitionCountByAttempt[transitioned.Id] = prevCount + 1;
                Assert.False(terminalByAttempt.ContainsKey(transitioned.Id));
                terminalByAttempt[transitioned.Id] = newState;
            }

            foreach (var step in steps)
            {
                nowMs += step.DtMs;

                switch (step.Kind)
                {
                    case LedgerOpKind.Submit:
                    {
                        var seq = ledger.NextSequence();
                        var actionKind = step.KindChoice switch
                        {
                            0 => ActionKind.Gcd,
                            1 => ActionKind.Ogcd,
                            2 => ActionKind.Potion,
                            _ => ActionKind.Item,
                        };
                        var lane = actionKind == ActionKind.Gcd ? ActionLane.Gcd : ActionLane.Ogcd;
                        var policy = step.PolicyChoice switch
                        {
                            1 => ConfirmPolicy.LocalDispatch,
                            2 => ConfirmPolicy.FireAndForget,
                            _ => ConfirmPolicy.AwaitServer,
                        };
                        var actualId = (uint)(100 + (seq % 4));
                        var targetId = 20UL + (ulong)(step.SlotSelector % 3);
                        var attempt = new ActionAttempt(
                            Id: new AttemptId(currentEpoch, seq),
                            ActorId: actorId,
                            ActionKey: new ActionCatalogKey($"formal.act.{actualId}"),
                            ActionKind: actionKind,
                            ActualId: actualId,
                            Lane: lane,
                            TargetObjectId: targetId,
                            SubmittedAfterEventSequence: (long)nextEventSeq,
                            DeadlineMs: nowMs + 600L,
                            State: ActionAttemptState.Submitted,
                            GcdCycle: 1L + (seq % 3),
                            Source: "formal")
                        {
                            SubmittedAtMs = nowMs,
                            ConfirmPolicy = policy,
                        };
                        ledger.Add(attempt);
                        ledger.RecordSubmitted(attempt, nowMs);
                        allSubmitted.Add(attempt);
                        break;
                    }

                    case LedgerOpKind.CorrelateRequestAccepted:
                    case LedgerOpKind.CorrelateServerAck:
                    case LedgerOpKind.CorrelateReject:
                    case LedgerOpKind.CorrelateCastCancel:
                    {
                        if (allSubmitted.Count == 0)
                            break;
                        var picked = allSubmitted[allSubmitted.Count - 1 - (step.SlotSelector % allSubmitted.Count)];
                        var evKind = step.Kind switch
                        {
                            LedgerOpKind.CorrelateRequestAccepted => CombatEventKind.RequestAccepted,
                            LedgerOpKind.CorrelateServerAck => CombatEventKind.ActionEffect,
                            LedgerOpKind.CorrelateReject => CombatEventKind.ActionRejected,
                            _ => CombatEventKind.CastCancelled,
                        };
                        var err = step.Kind == LedgerOpKind.CorrelateReject
                            ? ContractErrorCode.ActionUnavailable
                            : ContractErrorCode.None;
                        var ev = new CombatEvent(
                            Kind: evKind,
                            ActorObjectId: actorId,
                            ActionId: picked.ActualId,
                            ObservedAtMs: nowMs,
                            SourceOrdinal: 1,
                            SourceSequence: ++nextEventSeq,
                            TargetObjectId: picked.TargetObjectId,
                            ErrorCode: err);
                        lastCorrelatedEvent = ev;
                        lastCorrelatedEpoch = picked.Id.Epoch;

                        var batch = new CombatEventBatch(
                            WindowStartMs: Math.Max(0L, nowMs - 50L),
                            WindowEndMs: nowMs,
                            Loss: new EventLoss(EventLossKind.Complete, null),
                            Events: new[] { ev });

                        var beforeTerminals = terminalByAttempt.Count;
                        ledger.Correlate(batch, picked.Id.Epoch, OnTransition, serverActionEffectAvailable: step.ServerEffectAvailable);
                        if (terminalByAttempt.Count > beforeTerminals)
                        {
                            foreach (var kv in terminalByAttempt)
                            {
                                if (kv.Value == ActionAttemptState.Confirmed && !confirmedEffectiveAtByAttempt.ContainsKey(kv.Key))
                                    confirmedEffectiveAtByAttempt[kv.Key] = nowMs;
                            }
                        }
                        break;
                    }

                    case LedgerOpKind.DuplicateLastReceipt:
                    {
                        if (lastCorrelatedEvent is not { } dup)
                            break;

                        // 同时回放完全相同的序号（测 64 位去重滑窗）与递增序号（测终态不可重入匹配）。
                        var replaySameSeq = new CombatEventBatch(
                            Math.Max(0L, nowMs - 20L),
                            nowMs,
                            new EventLoss(EventLossKind.Complete, null),
                            new[] { dup });
                        ledger.Correlate(replaySameSeq, lastCorrelatedEpoch, OnTransition);

                        var replayNewSeq = new CombatEventBatch(
                            Math.Max(0L, nowMs - 20L),
                            nowMs,
                            new EventLoss(EventLossKind.Complete, null),
                            new[] { dup with { SourceSequence = ++nextEventSeq, ObservedAtMs = nowMs } });
                        ledger.Correlate(replayNewSeq, lastCorrelatedEpoch, OnTransition);
                        break;
                    }

                    case LedgerOpKind.ConfirmItemsFrame:
                    {
                        ActionStateSnapshot[] states =
                        [
                            SchedulerScaffold.ItemState(new ActionCatalogKey("formal.act.100"), step.CooldownStarted ? 25_000L : 0L),
                            SchedulerScaffold.ItemState(new ActionCatalogKey("formal.act.101"), step.CooldownStarted ? 25_000L : 0L),
                            SchedulerScaffold.ItemState(new ActionCatalogKey("formal.act.102"), step.CooldownStarted ? 25_000L : 0L),
                            SchedulerScaffold.ItemState(new ActionCatalogKey("formal.act.103"), step.CooldownStarted ? 25_000L : 0L),
                        ];
                        var frame = default(CombatFrame) with
                        {
                            Header = new CombatFrameHeader(nowMs, 1u, 1UL),
                            ActionStates = states,
                        };
                        ledger.ConfirmItems(frame, OnTransition);
                        break;
                    }

                    case LedgerOpKind.ConfirmNow:
                    {
                        if (allSubmitted.Count == 0)
                            break;
                        var picked = allSubmitted[allSubmitted.Count - 1 - (step.SlotSelector % allSubmitted.Count)];
                        ledger.ConfirmNow(picked.Id, OnTransition, nowMs);
                        break;
                    }

                    case LedgerOpKind.Expire:
                    {
                        ledger.Expire(nowMs, OnTransition);
                        break;
                    }

                    case LedgerOpKind.CancelSingle:
                    {
                        if (allSubmitted.Count == 0)
                            break;
                        var picked = allSubmitted[allSubmitted.Count - 1 - (step.SlotSelector % allSubmitted.Count)];
                        _ = ledger.CancelAttempt(picked.Id, nowMs, OnTransition);
                        break;
                    }

                    case LedgerOpKind.CancelAllSubmitted:
                    {
                        AttemptId? except = allSubmitted.Count > 0 && step.WithRequestId
                            ? allSubmitted[^1].Id
                            : null;
                        ledger.CancelSubmitted(OnTransition, nowMs, except);
                        break;
                    }

                    case LedgerOpKind.CancelSubmittedGcds:
                    {
                        ledger.CancelSubmittedGcds(OnTransition, nowMs);
                        break;
                    }

                    case LedgerOpKind.RecordAndBindTerminal:
                    {
                        if (ledger.Attempts.Count == 0)
                            break;
                        var current = ledger.Attempts[step.SlotSelector % ledger.Attempts.Count];
                        if (current.State == ActionAttemptState.Submitted)
                            break;
                        var reqId = step.WithRequestId ? new RequestId(nextRequestId++) : (RequestId?)null;
                        ledger.RecordTerminal(current, reqId, nowMs, current.State);
                        if (!step.WithRequestId)
                            ledger.BindTerminalRequest(current.Id, current.State, new RequestId(nextRequestId++), nowMs);
                        break;
                    }

                    case LedgerOpKind.GenerationRolloverReset:
                    {
                        // publication 换代只清空事件去重窗口，绝不复活或篡改已终态 attempt。
                        ledger.Reset();
                        break;
                    }

                    case LedgerOpKind.EpochRollover:
                    {
                        currentEpoch++;
                        break;
                    }
                }

                // ── 每步全局不变量校验 ──
                // 1. 提交计数单调且精确等于总 Add 次数，不受容量淘汰或 Reset 影响。
                Assert.Equal(allSubmitted.Count, ledger.SubmittedCount);

                // 2. 活跃窗口容量边界与严格 FIFO 顺序。
                var expectedWindowCount = Math.Min(allSubmitted.Count, attemptCap);
                Assert.Equal(expectedWindowCount, ledger.Attempts.Count);
                var windowOffset = allSubmitted.Count - expectedWindowCount;
                for (var i = 0; i < ledger.Attempts.Count; i++)
                {
                    var actualAttempt = ledger.Attempts[i];
                    var original = allSubmitted[windowOffset + i];
                    Assert.Equal(original.Id, actualAttempt.Id);

                    if (terminalByAttempt.TryGetValue(actualAttempt.Id, out var recordedTerminal))
                    {
                        // 终态一经记录，后续任何事件/超时/取消/Reset 均不可篡改。
                        Assert.Equal(recordedTerminal, actualAttempt.State);
                        Assert.Equal(1, transitionCountByAttempt[actualAttempt.Id]);
                    }
                    else
                    {
                        Assert.Equal(ActionAttemptState.Submitted, actualAttempt.State);
                    }
                }

                // 3. 执行历史快照有界性、序号单调性、CutoffMs 单调性与终态一致性。
                var snapshot = ledger.Snapshot();
                var entries = snapshot.Entries.Span;
                Assert.True(entries.Length <= historyCap);
                Assert.True(snapshot.CutoffMs >= lastCutoffMs);
                lastCutoffMs = snapshot.CutoffMs;

                var prevHistSeq = 0L;
                for (var i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    Assert.True(entry.Sequence > prevHistSeq);
                    prevHistSeq = entry.Sequence;

                    if (entry.State != ExecutionHistoryState.Submitted)
                    {
                        Assert.True(terminalByAttempt.TryGetValue(entry.AttemptId, out var expectedTerm));
                        var expectedHistState = expectedTerm switch
                        {
                            ActionAttemptState.Confirmed => ExecutionHistoryState.Confirmed,
                            ActionAttemptState.Rejected => ExecutionHistoryState.Rejected,
                            ActionAttemptState.TimedOut => ExecutionHistoryState.TimedOut,
                            _ => ExecutionHistoryState.Cancelled,
                        };
                        Assert.Equal(expectedHistState, entry.State);

                        if (entry.State != ExecutionHistoryState.Confirmed)
                            Assert.Equal(ExecutionHistoryEntry.UnknownEffectiveAtMs, entry.EffectiveAtMs);
                    }
                }

                _ = ledger.Summarize(currentEpoch, gcdCycle: 1L, nowMs, gcdReady: step.CooldownStarted);
            }
        }, iter: 220, threads: 1);
    }

    private enum CountdownFrameKind : byte
    {
        TickDown = 0,
        CancelDrop = 1,
        NaturalCombatStart = 2,
        NaturalSubSecondDrop = 3,
        IdleOutOfCombat = 4,
    }

    private readonly record struct CountdownTraceStep(CountdownFrameKind Kind, long ValueMs, int DtMs);

    /// <summary>
    /// 随机多轮倒计时轨迹（递减、高于 <c>1000ms</c> 突然消失取消、自然进战或 <c>&lt;= 1000ms</c> 归零、同会话二次开倒计时）：
    /// 验证倒计时取消绝不误把 <c>null</c> 当 <c>0</c> 触发起手执行，且取消后清理 opener 去重以允许后续合法倒计时重新激活。
    /// </summary>
    [Fact]
    public void PlanCoordinator_RandomCountdownTraces_CancellationNeverFalseTriggersOpenerAndAllowsCleanReactivation()
    {
        var stepGen = Gen.Select(
            Gen.Byte[0, 4].Select(b => (CountdownFrameKind)b),
            Gen.Long[0L, 18_000L],
            Gen.Int[20, 400],
            (kind, val, dt) => new CountdownTraceStep(kind, val, dt));

        Gen.Select(Gen.OneOf(Gen.Const(0L), Gen.Const(500L), Gen.Const(1_500L)), stepGen.Array[10, 35]).Sample(sample =>
        {
            var (openerOffsetMs, steps) = sample;
            var diagnostics = new SchedulerDiagnostics(enabled: false);
            var coordinator = new PlanCoordinator(diagnostics);
            var openerIntent = SchedulerScaffold.Intent(10, ActionLane.Gcd);

            var callbackInvocations = 0;
            var planDef = PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Countdown)
                .WithSteps([new PlanStepDeclaration("01.pull", CountdownOffsetMs: openerOffsetMs)])
                .WithCallback((_, _) => PlanStepResult.Execute(openerIntent));
            coordinator.Install([planDef]);

            var rotation = new DelegatingPlanRotation(() =>
            {
                callbackInvocations++;
                return PlanStepResult.Execute(openerIntent);
            });
            var view = new FrameView();
            var nowMs = 1_000L;
            long? lastActiveCountdownMs = null;

            foreach (var s in steps)
            {
                nowMs += s.DtMs;

                long? countdownMs;
                bool inCombat;
                switch (s.Kind)
                {
                    case CountdownFrameKind.TickDown:
                    {
                        var startOrNext = lastActiveCountdownMs is { } prev
                            ? Math.Max(0L, prev - (s.ValueMs % 2_500L))
                            : Math.Max(1_200L, 2_000L + (s.ValueMs % 15_000L));
                        countdownMs = startOrNext;
                        inCombat = false;
                        break;
                    }

                    case CountdownFrameKind.CancelDrop:
                    {
                        // 若当前尚未处于高于 1000ms 的倒计时，先推入一帧 >1000ms 倒计时，再在下一拍模拟中途取消。
                        if (lastActiveCountdownMs is not > 1_000L)
                        {
                            countdownMs = 3_500L + (s.ValueMs % 10_000L);
                            inCombat = false;
                        }
                        else
                        {
                            countdownMs = null;
                            inCombat = false;
                        }
                        break;
                    }

                    case CountdownFrameKind.NaturalCombatStart:
                    {
                        countdownMs = null;
                        inCombat = true;
                        break;
                    }

                    case CountdownFrameKind.NaturalSubSecondDrop:
                    {
                        if (lastActiveCountdownMs is > 1_000L)
                        {
                            countdownMs = s.ValueMs % 950L;
                            inCombat = false;
                        }
                        else
                        {
                            countdownMs = null;
                            inCombat = false;
                        }
                        break;
                    }

                    default:
                    {
                        countdownMs = lastActiveCountdownMs is > 1_000L ? lastActiveCountdownMs : null;
                        inCombat = false;
                        break;
                    }
                }

                var frame = BuildEncounterFrame(nowMs, inCombat, countdownMs);
                var prevCountdownForPlan = lastActiveCountdownMs;

                _ = coordinator.TryActivateOpener(in frame);
                if (coordinator.ActivePlan is { State: PlanState.Active } activeBeforeObserve)
                    activeBeforeObserve.Initialize(frame, nowMs);

                var hadActivePlanBeforeObserve = coordinator.ActivePlan is { State: PlanState.Active };
                coordinator.ObserveCountdown(in frame, nowMs);

                var wasMidCountdownCancel = hadActivePlanBeforeObserve
                    && countdownMs is null
                    && !inCombat
                    && prevCountdownForPlan is > 1_000L;

                var callsBeforeAdvance = callbackInvocations;
                ActionIntent? selected = null;
                if (coordinator.ActivePlan is { State: PlanState.Active } activeForAdvance)
                {
                    activeForAdvance.CheckBoundaries(frame, nowMs, canAct: true);
                    view.Update(in frame);
                    selected = coordinator.Advance(in frame, rotation, view, epoch: 1L);
                    if (selected is not null)
                    {
                        var attemptId = new AttemptId(1L, nowMs);
                        activeForAdvance.Bind(attemptId, nowMs);
                        activeForAdvance.Observe(
                        [
                            new ActionAttempt(
                                attemptId,
                                7UL,
                                openerIntent.ActionKey,
                                openerIntent.Kind,
                                10u,
                                openerIntent.Lane,
                                7UL,
                                0L,
                                nowMs + 1_000L,
                                ActionAttemptState.Confirmed)
                        ], nowMs);
                    }
                }

                // 核心安全不变量：最后读数 > 1000ms 的倒计时消失且未进战时，必须判定为 CountdownCancelled，
                // 绝不推进步骤回调或选出起手动作！
                if (wasMidCountdownCancel)
                {
                    Assert.Equal(PlanState.Cancelled, coordinator.State);
                    Assert.Equal(PlanCancellationReason.CountdownCancelled, coordinator.ActivePlan!.CancellationReason);
                    Assert.Equal(callsBeforeAdvance, callbackInvocations);
                    Assert.Null(selected);
                }

                // 倒计时仍高于步骤偏移量时，绝不提前触发起手动作。
                if (countdownMs is { } activeRem && activeRem > openerOffsetMs)
                {
                    Assert.Equal(callsBeforeAdvance, callbackInvocations);
                    Assert.Null(selected);
                }

                lastActiveCountdownMs = countdownMs;
            }
        }, iter: 220, threads: 1);
    }

    private enum PlanStepOpKind : byte
    {
        Wait = 0,
        SelectIntent = 1,
        TickBudget = 2,
        BindAndConfirm = 3,
        BindAndFail = 4,
        Interrupt = 5,
        Resume = 6,
        CheckDeadline = 7,
    }

    private readonly record struct PlanDeclSpec(PlanFailurePolicy Policy, int MaxRetries);

    private readonly record struct PlanExecOp(
        PlanStepOpKind Kind,
        int DtMs,
        byte IntentKindChoice,
        bool HoldGcdCycle,
        bool CanAct,
        bool Preempted,
        byte FailKind);

    /// <summary>
    /// 随机多步 <see cref="ActivePlan"/> 执行轨迹（等待、上层抢占、动作 <c>1000ms</c> vs 药水/道具 <c>1500ms</c> 步骤预算、
    /// 重试/跳过/中止策略、<c>HoldGcdCycle</c> 单次关闸、打断恢复与道具/药水失败强制跳过）：
    /// 逐帧对齐独立参考状态机并验证 <see cref="ActivePlan.ProgressSequence"/> 与预算不变量。
    /// </summary>
    [Fact]
    public void ActivePlan_RandomExecutionTraces_PreserveBudgetsPreemptionRetriesAndPotionSkipInvariants()
    {
        var declGen = Gen.Select(
            Gen.Byte[0, 2].Select(b => b switch
            {
                0 => PlanFailurePolicy.Retry,
                1 => PlanFailurePolicy.Skip,
                _ => PlanFailurePolicy.Abort,
            }),
            Gen.Int[0, 3],
            (policy, retries) => new PlanDeclSpec(policy, retries));

        var opGen = Gen.Select(
            Gen.Byte[0, 7].Select(b => (PlanStepOpKind)b),
            Gen.OneOf(Gen.Const(0), Gen.Const(100), Gen.Const(350), Gen.Const(500), Gen.Const(600), Gen.Const(1_050)),
            Gen.Byte[0, 3],
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            Gen.Byte[0, 2],
            (kind, dt, intentKind, holdCycle, canAct, preempted, failKind) =>
                new PlanExecOp(kind, dt, intentKind, holdCycle, canAct, preempted, failKind));

        Gen.Select(
            declGen.Array[1, 4],
            Gen.OneOf(Gen.Const((long?)null), Gen.Const((long?)4_500L), Gen.Const((long?)9_000L)),
            opGen.Array[12, 40])
        .Sample(sample =>
        {
            var (stepSpecs, planDeadlineDurationMs, ops) = sample;
            var declarations = stepSpecs
                .Select((spec, idx) => new PlanStepDeclaration($"step-{idx}", spec.MaxRetries, spec.Policy))
                .ToArray();
            var definition = PlanDefinition.Create("seq", PlanKind.Sequence, PlanActivationPolicy.Explicit, planDeadlineDurationMs)
                .WithSteps(declarations)
                .WithCallback((_, _) => PlanStepResult.Wait);

            var plan = new ActivePlan(definition, new ActivationId(1L));
            var nowMs = 1_000L;
            var initFrame = BuildEncounterFrame(nowMs, inCombat: true, countdownMs: null);
            plan.Initialize(initFrame, nowMs);

            // 独立参考状态机
            var refState = PlanState.Active;
            var refStepIndex = 0;
            var refRetryCount = 0;
            var refDeadlineMs = planDeadlineDurationMs is { } d ? nowMs + d : (long?)null;
            var refStepBudgetMs = 1_000L;
            var refStepElapsedMs = 0L;
            var refStepTickMs = nowMs;
            ActionKind? refLastIntentKind = null;
            var refHeldCycleThisStep = false;
            AttemptId? refBound = null;
            var refProgressSeq = 1L;
            var refTransitionSeq = 1L;
            var nextAttemptSeq = 1L;

            void ResetRefBudget(long atMs)
            {
                refStepBudgetMs = 1_000L;
                refStepElapsedMs = 0L;
                refStepTickMs = atMs;
                refLastIntentKind = null;
            }

            void AdvanceRefStep(long atMs)
            {
                refStepIndex++;
                if (refStepIndex >= stepSpecs.Length)
                {
                    refState = PlanState.Completed;
                    refTransitionSeq++;
                    refProgressSeq++;
                    return;
                }
                refRetryCount = 0;
                refBound = null;
                ResetRefBudget(atMs);
                refHeldCycleThisStep = false;
            }

            void FailRef(long atMs, ActionKind? kind)
            {
                if (refState != PlanState.Active)
                    return;
                if (kind is ActionKind.Item or ActionKind.Potion)
                {
                    refTransitionSeq++;
                    refProgressSeq++;
                    AdvanceRefStep(atMs);
                    return;
                }

                var spec = stepSpecs[refStepIndex];
                if (spec.Policy == PlanFailurePolicy.Retry && refRetryCount < spec.MaxRetries)
                {
                    refRetryCount++;
                    ResetRefBudget(atMs);
                    refTransitionSeq++;
                    refProgressSeq++;
                    return;
                }

                if (spec.Policy == PlanFailurePolicy.Skip)
                {
                    refTransitionSeq++;
                    refProgressSeq++;
                    AdvanceRefStep(atMs);
                    return;
                }

                refState = PlanState.Aborted;
                refTransitionSeq++;
                refProgressSeq++;
            }

            foreach (var op in ops)
            {
                nowMs += op.DtMs;
                var frame = BuildEncounterFrame(nowMs, inCombat: true, countdownMs: null);

                switch (op.Kind)
                {
                    case PlanStepOpKind.Wait:
                    {
                        if (plan.State != PlanState.Active || refBound is not null)
                            break;
                        var progressBefore = plan.ProgressSequence;
                        Assert.Null(plan.Wait(nowMs));
                        refTransitionSeq++;
                        Assert.Equal(progressBefore, plan.ProgressSequence);
                        break;
                    }

                    case PlanStepOpKind.SelectIntent:
                    {
                        if (plan.State != PlanState.Active || refBound is not null)
                            break;
                        var intentKind = op.IntentKindChoice switch
                        {
                            0 => ActionKind.Gcd,
                            1 => ActionKind.Ogcd,
                            2 => ActionKind.Potion,
                            _ => ActionKind.Item,
                        };
                        var lane = intentKind == ActionKind.Gcd ? ActionLane.Gcd : ActionLane.Ogcd;
                        var intent = new ActionIntent(
                            new ActionCatalogKey("formal.step"),
                            intentKind,
                            lane,
                            ActionTarget.Self,
                            HoldGcdCycle: op.HoldGcdCycle,
                            Source: "formal");

                        var progressBefore = plan.ProgressSequence;
                        var returned = plan.Select(intent, nowMs);
                        refTransitionSeq++;
                        refLastIntentKind = intentKind;
                        refStepBudgetMs = intentKind is ActionKind.Item or ActionKind.Potion ? 1_500L : 1_000L;

                        if (op.HoldGcdCycle && !refHeldCycleThisStep)
                        {
                            refHeldCycleThisStep = true;
                            refTransitionSeq++;
                            Assert.Null(returned);
                            Assert.True(plan.ConsumeCycleHoldRequest());
                            Assert.False(plan.ConsumeCycleHoldRequest());
                        }
                        else
                        {
                            Assert.NotNull(returned);
                            Assert.False(plan.ConsumeCycleHoldRequest());
                        }

                        // Select 与内部 Waited 均不推进 ProgressSequence。
                        Assert.Equal(progressBefore, plan.ProgressSequence);
                        break;
                    }

                    case PlanStepOpKind.TickBudget:
                    {
                        var elapsedBefore = refStepElapsedMs;
                        plan.CheckStepTimeout(in frame, nowMs, op.CanAct, op.Preempted);

                        if (refState == PlanState.Active)
                        {
                            if (op.Preempted)
                            {
                                refStepTickMs = nowMs;
                                // 抢占帧绝不消耗步骤预算。
                                Assert.Equal(elapsedBefore, refStepElapsedMs);
                            }
                            else
                            {
                                var effectiveCanAct = op.CanAct && refBound is null;
                                var delta = nowMs - refStepTickMs;
                                refStepTickMs = nowMs;
                                if (effectiveCanAct && delta > 0)
                                {
                                    refStepElapsedMs += delta;
                                    if (refStepElapsedMs >= refStepBudgetMs)
                                        FailRef(nowMs, refLastIntentKind);
                                }
                            }
                        }
                        break;
                    }

                    case PlanStepOpKind.BindAndConfirm:
                    {
                        if (plan.State != PlanState.Active || refBound is not null)
                            break;
                        var id = new AttemptId(1L, nextAttemptSeq++);
                        plan.Bind(id, nowMs);
                        refBound = id;
                        refTransitionSeq++;
                        refProgressSeq++;
                        Assert.False(plan.IsEligible(frame));

                        var kind = refLastIntentKind ?? ActionKind.Ogcd;
                        plan.Observe(
                        [
                            new ActionAttempt(
                                id,
                                7UL,
                                new ActionCatalogKey("formal.step"),
                                kind,
                                50u,
                                kind == ActionKind.Gcd ? ActionLane.Gcd : ActionLane.Ogcd,
                                7UL,
                                0L,
                                nowMs + 1_000L,
                                ActionAttemptState.Confirmed)
                        ], nowMs);
                        refBound = null;
                        refTransitionSeq++;
                        refProgressSeq++;
                        AdvanceRefStep(nowMs);
                        break;
                    }

                    case PlanStepOpKind.BindAndFail:
                    {
                        if (plan.State != PlanState.Active || refBound is not null)
                            break;
                        var id = new AttemptId(1L, nextAttemptSeq++);
                        plan.Bind(id, nowMs);
                        refBound = id;
                        refTransitionSeq++;
                        refProgressSeq++;

                        var kind = op.IntentKindChoice switch
                        {
                            2 => ActionKind.Potion,
                            3 => ActionKind.Item,
                            _ => refLastIntentKind ?? ActionKind.Gcd,
                        };
                        var failState = op.FailKind switch
                        {
                            0 => ActionAttemptState.Rejected,
                            1 => ActionAttemptState.TimedOut,
                            _ => ActionAttemptState.Cancelled,
                        };
                        var stepBeforeFail = plan.StepIndex;

                        plan.Observe(
                        [
                            new ActionAttempt(
                                id,
                                7UL,
                                new ActionCatalogKey("formal.step"),
                                kind,
                                50u,
                                kind == ActionKind.Gcd ? ActionLane.Gcd : ActionLane.Ogcd,
                                7UL,
                                0L,
                                nowMs + 1_000L,
                                failState)
                        ], nowMs);
                        refBound = null;
                        FailRef(nowMs, kind);

                        // 药水/道具失败必须无条件跳过本步（推进下一步或整条 Completed），绝不进入 Aborted 或停留原地重试！
                        if (kind is ActionKind.Item or ActionKind.Potion)
                        {
                            Assert.NotEqual(PlanState.Aborted, plan.State);
                            Assert.True(plan.State == PlanState.Completed || plan.StepIndex == stepBeforeFail + 1);
                        }
                        break;
                    }

                    case PlanStepOpKind.Interrupt:
                    {
                        if (plan.State != PlanState.Active)
                            break;
                        var savedKind = refLastIntentKind;
                        plan.Interrupt(nowMs);
                        refBound = null;
                        ResetRefBudget(nowMs);
                        refLastIntentKind = savedKind;
                        refHeldCycleThisStep = false;
                        refTransitionSeq++;
                        refProgressSeq++;
                        break;
                    }

                    case PlanStepOpKind.Resume:
                    {
                        const long pauseDeltaMs = 250L;
                        plan.Resume(nowMs, pauseDeltaMs);
                        if (refDeadlineMs is not null)
                            refDeadlineMs += pauseDeltaMs;
                        refStepTickMs = nowMs;
                        break;
                    }

                    case PlanStepOpKind.CheckDeadline:
                    {
                        plan.CheckDeadline(nowMs);
                        if (refState == PlanState.Active && refDeadlineMs is { } dl && nowMs >= dl)
                        {
                            refState = PlanState.Aborted;
                            refTransitionSeq++;
                            refProgressSeq++;
                        }
                        break;
                    }
                }

                // 每步核对参考模型状态、步骤下标、重试次数及两个单调序号。
                Assert.Equal(refState, plan.State);
                if (refState == PlanState.Active)
                {
                    Assert.Equal(refStepIndex, plan.StepIndex);
                    Assert.Equal(refRetryCount, plan.RetryCount);
                }
                else
                {
                    Assert.Equal(string.Empty, plan.StepKey);
                }

                Assert.Equal(refTransitionSeq, plan.TransitionSequence);
                Assert.Equal(refProgressSeq, plan.ProgressSequence);
            }
        }, iter: 220, threads: 1);
    }

    private static CombatFrame BuildEncounterFrame(long nowMs, bool inCombat, long? countdownMs) =>
        default(CombatFrame) with
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId: 1122u, RuntimeSessionId: 1UL),
            Player = new PlayerSnapshot(7UL, null, 100, default, 0f, 100u, 100u, null, null, InCombat: inCombat),
            Encounter = new EncounterSnapshot(
                InCombat: inCombat,
                CombatElapsedMs: inCombat ? 100L : null,
                CountdownRemainingMs: countdownMs,
                TerritoryId: 1122u,
                ContentId: 1u,
                DutyState: DutyState.InProgress,
                WeatherId: 0,
                IsPvp: false,
                IsHighEndDuty: true,
                IsLevelSynced: false,
                SyncedLevel: null),
        };

    private sealed class DelegatingPlanRotation(Func<PlanStepResult> onAdvance) : IRotationCallbackHost
    {
        public string Name => "formal";
        public string Author => "formal";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => [];
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation) => onAdvance();
        public void Dispose() { }
    }
}

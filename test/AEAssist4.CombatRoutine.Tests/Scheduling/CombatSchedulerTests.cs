using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
// 逐类型别名：不引入整个 MemApi 命名空间，否则其 ActionKind 会与契约侧同名枚举打架。
using IMemApiAction = AEAssist4.Framework.MemApi.IMemApiAction;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine.Tests;

// CombatScheduler 前半部分：窗口与 weave 容量、lane 间提交排序、plan 步骤与生命周期、
// 命名命令与 publication 装载；结算与终态见 partial 类 `CombatSchedulerTests`。
public sealed partial class CombatSchedulerTests
{

    [Fact]
    public void SharedHarnessRunsUtilityAndCancellationEndToEnd()
    {
        var harness = new HeadlessCombatHarness();
        var scheduler = new CombatScheduler();
        Assert.True(scheduler.RequestUtility(Intent(10)).Succeeded);
        harness.Execute(scheduler, new HarnessExecutionHost());
        Assert.Single(scheduler.Attempts);
        scheduler.Stop();
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
    }

    [Fact]
    public void AttemptIsCreatedOnlyAfterRequestIsAccepted()
    {
        var scheduler = new CombatScheduler();
        var host = new Host { Accept = false };
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, new TestRotation(Intent(10)), true, false));
        Assert.Equal(ContractErrorCode.RequestNotAccepted, scheduler.LastResult.ErrorCode);
        Assert.Empty(scheduler.Attempts);
        host.Accept = true;
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101), host, new TestRotation(Intent(10)), true, false), nowMs: 101);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);
    }

    /// <summary>
    /// 一次成功提交只关联一个 <see cref="AttemptId"/>，重复终态不新建 attempt 且不抬高提交计数。
    /// </summary>
    [Fact]
    public void ASubmissionLinksItsResultToTheOneAttemptItCreated()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_500, duration: 2_500), host, new TestRotation(Intent(10)), true, false));

        var id = scheduler.LastResult.AttemptId;
        Assert.NotNull(id);
        Assert.Equal(scheduler.Attempts[0].Id, id!.Value);
        Assert.Equal(1L, scheduler.SubmittedCount);

        // 两次确认：第一次结算这一发，第二次匹配不到任何在途 attempt（记 External），
        // 两条都不许让提交计数或 attempt 条数再涨。
        var first = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 101, 2, 1);
        var second = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 101, 2, 2);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101, gcd: 2_500, duration: 2_500), host, null, true, false), [first, second], 101);

        Assert.Single(scheduler.Attempts);
        Assert.Equal(1L, scheduler.SubmittedCount);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvincibilityBlocksRotationAttacksButAllowsUtilityOnTheSameTarget(bool dungeonTrash)
    {
        var harness = new HeadlessCombatHarness();
        harness.Entities[0] = harness.Entities[0] with { IsHostile = true, IsInvincible = true };
        var scheduler = new CombatScheduler();
        var host = new HarnessExecutionHost();
        var intent = Intent(10) with { Target = ActionTarget.ForObjectId(7), DungeonTrash = dungeonTrash };
        using var rotation = new TestRotation(intent);

        var blocked = harness.Execute(scheduler, host, rotation, harness.OpenState() with { ActorId = 1 });
        Assert.Equal(ContractErrorCode.TargetUnavailable, blocked.ErrorCode);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);

        harness.NowMs += 50;
        Assert.True(scheduler.RequestUtility(intent).Succeeded);
        harness.Execute(scheduler, host, rotation, harness.OpenState() with { ActorId = 1 });
        Assert.Equal(1, host.Requests);
        Assert.Equal(7UL, host.Target.ObjectId);
    }

    [Theory]
    [InlineData(CombatEntityCategory.Friendly, ActionTargetCompatibility.Hostile, false, false)]
    [InlineData(CombatEntityCategory.Friendly, ActionTargetCompatibility.Friendly, false, true)]
    [InlineData(CombatEntityCategory.PartyMember, ActionTargetCompatibility.Friendly, false, true)]
    [InlineData(CombatEntityCategory.Hostile, ActionTargetCompatibility.Hostile, true, true)]
    public void InvincibilityRespectsTargetCompatibilityAndExplicitUtility(
        CombatEntityCategory category, ActionTargetCompatibility compatibility, bool allowInvincible, bool submits)
    {
        var harness = new HeadlessCombatHarness();
        harness.Entities[0] = harness.Entities[0] with
        {
            Category = category, BattleNpcNameId = 1804, IsHostile = category == CombatEntityCategory.Hostile, IsInvincible = true
        };
        var scheduler = new CombatScheduler();
        var host = new HarnessExecutionHost();
        var intent = Intent(10) with
        {
            Target = ActionTarget.ForObjectId(7), DungeonTrash = category == CombatEntityCategory.Hostile,
            AllowInvincibleTarget = allowInvincible
        };
        var catalog = new ActionCatalog([new(intent.ActionKey, intent.Kind, 10, compatibility, false)]);
        using var rotation = new SettlementAreaRotation(intent, catalog);

        var result = harness.Execute(scheduler, host, rotation, harness.OpenState() with { ActorId = 1 });
        Assert.Equal(submits ? ContractErrorCode.None : ContractErrorCode.TargetUnavailable, result.ErrorCode);
        Assert.Equal(submits ? 1 : 0, host.Requests);
    }

    [Fact]
    public void HostReceivesFrozenLocationTarget()
    {
        var host = new Host { Target = ResolvedActionTarget.ForLocation(new(10, 20, 30)) };
        var scheduler = new CombatScheduler();
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, new TestRotation(Intent(10)), true, false));
        Assert.Equal(ResolvedActionTargetKind.Location, host.RequestTarget.Kind);
        Assert.Equal(new System.Numerics.Vector3(10, 20, 30), host.RequestTarget.Location);
        Assert.Null(scheduler.Attempts[0].TargetObjectId);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 1_499L)]
    public void BossModCastRestrictionSkipsACastAndLetsTheNextInstantResolverRun(bool moving, long? maxCastTime)
    {
        var hardcast = Intent(10, ActionLane.Gcd);
        var instant = Intent(11, ActionLane.Gcd);
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("spell", ResolverLane.Gcd), new("instant", ResolverLane.Gcd)],
            [ResolverResult.Execute(hardcast), ResolverResult.Execute(instant), ResolverResult.Execute(hardcast)]);
        ActionStateSnapshot[] spells =
        [
            ItemState(hardcast.ActionKey, 0) with { CastTimeMs = 1_500, ResolvedId = 10 },
            ItemState(instant.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = 11 }
        ];
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = spells },
            State(100, gcd: 0) with { HoldCasts = moving, MaxCastTimeMs = maxCastTime }, host, rotation, true, false));

        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
        var block = Assert.IsType<CastBlockVerdict>(scheduler.Verdicts.LastCastBlock);
        Assert.Equal(moving, block.Movement);
        Assert.Equal(maxCastTime, block.MaxCastTimeMs);
        Assert.Equal(1_500L, block.CastTimeMs);

        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = spells },
            State(300, gcd: 0, cycle: 2) with { MaxCastTimeMs = 1_500 }, host, rotation, true, false), nowMs: 300);
        Assert.Equal(new uint[] { 11, 10 }, scheduler.Attempts.Select(attempt => attempt.ActualId));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 0L)]
    public void BossModCastRestrictionAllowsTheSameSpellWhenItsCurrentCastTimeIsZero(bool moving, long? maxCastTime)
    {
        var spell = Intent(10, ActionLane.Gcd);
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation([new("spell", ResolverLane.Gcd)],
            [ResolverResult.Execute(spell), ResolverResult.Execute(spell)]);

        WithFrame(frame => Cast(frame, 1_500), nowMs: 100);
        Assert.Empty(scheduler.Attempts);
        WithFrame(frame => Cast(frame, 0), nowMs: 200);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);

        void Cast(CombatFrame frame, long castTime)
        {
            ActionStateSnapshot[] actions = [ItemState(spell.ActionKey, 0) with { CastTimeMs = castTime, ResolvedId = 10 }];
            scheduler.ExecuteFrame(frame with { ActionStates = actions },
                State(frame.Header.SampledAtMs, gcd: 0) with { HoldCasts = moving, MaxCastTimeMs = maxCastTime }, host, rotation, true, false);
        }
    }

    [Fact]
    public void ANewBossModCastLimitDoesNotCancelASubmittedSpell()
    {
        var spell = Intent(10, ActionLane.Gcd);
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation([new("spell", ResolverLane.Gcd)], [ResolverResult.Execute(spell)]);
        ActionStateSnapshot[] spells = [ItemState(spell.ActionKey, 0) with { CastTimeMs = 1_500, ResolvedId = 10 }];
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = spells },
            State(100, gcd: 0), host, rotation, true, false), nowMs: 100);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = spells },
            State(200) with { IsCasting = true, MaxCastTimeMs = 0 }, host, rotation, true, false), nowMs: 200);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);

        var effect = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 1_400, 2, 1);
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = spells },
            State(1_400) with { MaxCastTimeMs = 0 }, host, rotation, true, false), [effect], 1_400);
        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void BossModForceCancelCastBlocksNewCastsWhileAllowingInstants()
    {
        var hardcast = Intent(10, ActionLane.Gcd);
        var instant = Intent(11, ActionLane.Gcd);
        var scheduler = new CombatScheduler();
        var host = new Host();
        using var rotation = new ScriptedRotation(
            [new("spell", ResolverLane.Gcd), new("instant", ResolverLane.Gcd)],
            [ResolverResult.Execute(hardcast), ResolverResult.Execute(instant)]);
        ActionStateSnapshot[] spells =
        [
            ItemState(hardcast.ActionKey, 0) with { CastTimeMs = 1_500, ResolvedId = 10 },
            ItemState(instant.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = 11 }
        ];
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = spells },
            State(100, gcd: 0) with { ForceCancelCast = true }, host, rotation, true, false));

        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
        var block = Assert.IsType<CastBlockVerdict>(scheduler.Verdicts.LastCastBlock);
        Assert.True(block.ForceCancelCast);
        Assert.False(block.Movement);
        Assert.Equal(1_500L, block.CastTimeMs);
    }

    [Fact]
    public void CorrelationDeduplicatesBatchIdentityAndMatchesAttemptsFifo()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        // 长窗口（2.5s GCD 容 3 插）：确认第一发后仍可提交第二发，聚焦关联语义本身。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_500, duration: 2_500), host, new TestRotation(Intent(10)), true, false));
        var confirmation = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 101, 2, 1);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101, gcd: 2_500, duration: 2_500), host, new TestRotation(Intent(10)), true, false), [confirmation, confirmation], 101);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(120, gcd: 2_500, duration: 2_500), host, null, true, false), [confirmation], 120);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
        Assert.Single(scheduler.Diagnostics, x => x.StartsWith("Confirmed:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, false, true, null)]
    [InlineData(2, false, false, null)]
    [InlineData(1, true, false, null)]
    [InlineData(1, false, false, 209)]
    [InlineData(1, false, false, 210)]
    [InlineData(1, false, false, null, 0L)]
    [InlineData(1, false, false, null, 1_000L)]
    [InlineData(1, false, false, null, 3_000L)]
    [InlineData(1, false, true, null, 3_001L)]
    [InlineData(1, false, false, null, long.MaxValue)]
    public void OnlyUndispatchedSingleChargeOgcdIsSupersededOnReadyResubmission(
        int charges, bool dispatched, bool superseded, int? utilityCycle, long durationMs = 15_000)
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var arrow = Intent(3558) with { ConfirmPolicy = ConfirmPolicy.AwaitServer };
        ActionStateSnapshot[] ready = [ReadyArrow(arrow, charges, durationMs)];
        // 两种调度来源提交相同的意图，连诊断用的来源文本也相同。
        void Submit(long now, int gcd, int cycle)
        {
            if (cycle == utilityCycle)
                Assert.True(scheduler.RequestUtility(arrow).Succeeded);
            WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = ready },
                State(now, gcd: gcd, cycle: cycle), host, cycle == utilityCycle ? null : new TestRotation(arrow), true, false), nowMs: now);
        }

        Submit(100, 1198, 209);
        if (dispatched)
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(120, cycle: 209), host, null, true, false),
                [new CombatEvent(CombatEventKind.RequestAccepted, 7, 3558, 120, 2, 1, 7)], 120);
        Submit(1922, 1886, 210);
        Assert.Equal(2, scheduler.Attempts.Count);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(2067, cycle: 210), host, null, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, 3558, 2067, 2, 2, 7)], 2067);
        Assert.Equal(superseded ? ActionAttemptState.Cancelled : ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.Equal(superseded ? ActionAttemptState.Confirmed : ActionAttemptState.Submitted, scheduler.Attempts[1].State);
    }

    [Theory]
    [InlineData(209, 1_100, false)]
    [InlineData(210, 999, false)]
    [InlineData(210, 1_000, true)]
    public void ReadyOgcdRetryRequiresANewCycleAndTheFullAckWindow(int retryCycle, int delayMs, bool superseded)
    {
        // 关闭回执屏障，直接验证重试本身的时间与周期限制。
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        var host = new Host();
        var arrow = Intent(3558) with { ConfirmPolicy = ConfirmPolicy.AwaitServer };
        var rotation = new TestRotation(arrow);
        ActionStateSnapshot[] ready = [ReadyArrow(arrow, 1, 15_000)];
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = ready },
            State(100, gcd: 2_400, cycle: 209), host, rotation, true, false), nowMs: 100);
        WithFrame(frame => scheduler.ExecuteFrame(frame with { ActionStates = ready },
            State(100 + delayMs, gcd: 1_300, cycle: retryCycle), host, rotation, true, false), nowMs: 100 + delayMs);

        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(superseded ? ActionAttemptState.Cancelled : ActionAttemptState.Submitted, scheduler.Attempts[0].State);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[1].State);
    }

    private static ActionStateSnapshot ReadyArrow(ActionIntent arrow, int charges, long durationMs) =>
        ItemState(arrow.ActionKey, 0) with
        {
            ResolvedId = 3558, CanonicalId = 3558, CooldownDurationMs = durationMs,
            MaximumCharges = (byte)charges, IsOffCooldown = true, CastTimeMs = 0
        };

    [Fact]
    public void WindowsRespectQueueCastingAnimationLockAndReservations()
    {
        var scheduler = new CombatScheduler();
        // GCD 排队窗口（≤500ms）内只有 GCD lane：锁预算 + 延迟 + 余量放不下一个 oGCD。
        Assert.False(scheduler.CalculateWindow(State(100, gcd: 501)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(100, gcd: 501)).CanSubmitOgcd);
        Assert.True(scheduler.CalculateWindow(State(100, gcd: 500)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(100, animationLock: 1)).CanSubmitOgcd);
        var casting = scheduler.CalculateWindow(State(100, gcd: 0, casting: true));
        Assert.False(casting.CanSubmitGcd);
        Assert.False(casting.CanSubmitOgcd);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), new TestRotation(Intent(10)), true, false));
        // 提交即预留：下一帧动画锁还在（600ms），剩余容量按"从现在起"算就是 0；锁走满后再按剩余时间重算。
        var reserved = scheduler.CalculateWindow(State(101, animationLock: 600));
        Assert.Equal(1, reserved.SubmittedReservations);
        Assert.Equal(0, reserved.RemainingWeaveCapacity);
        Assert.False(reserved.CanSubmitOgcd);
    }

    // 未结算的 GCD 预留仅约束当前周期；GCD 周期翻页即代表上一发已打出，新周期必须打开 GCD lane。
    [Fact]
    public void AnUnconfirmedGcdReservationOnlyClosesItsOwnCycle()
    {
        var scheduler = new CombatScheduler();
        // resolver 注册在 Gcd lane 上（基类 `Rotation` 固定注册在 Ogcd lane，意图会被 lane 门挡下）。
        var rotation = new ScriptedRotation([new("resolver", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, cycle: 1), new Host(), rotation, true, false));
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 同一圈：不许对同一个 GCD 周期再发第二个 GCD。
        Assert.False(scheduler.CalculateWindow(State(110, gcd: 400, cycle: 1)).CanSubmitGcd);
        // 圈号翻页：这一发不再挡路。
        Assert.True(scheduler.CalculateWindow(State(2_500, gcd: 400, cycle: 2)).CanSubmitGcd);
    }

    // 排队窗口内未执行的 GCD 预留：复唱归零并停住超过宽限后释放 GCD lane，避免拖到 3000ms 超时。
    // 宽限必须从提交后复唱首次归零起算，避免执行前提前放行。
    [Fact]
    public void AnUnconfirmedGcdReservationReleasesTheLaneOnceTheGcdHasBeenReadyForAWhile()
    {
        var scheduler = new CombatScheduler();
        var rotation = new ScriptedRotation([new("resolver", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);
        // 复唱已经转好（剩余 0）：这一发在排队窗口里交出去，而游戏没有执行它。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, cycle: 1), new Host(), rotation, true, false));
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 同一圈、复唱一直停在全好上：先照旧挡住（不许提交当帧就放行）。
        Assert.False(scheduler.CalculateWindow(State(110, gcd: 0, cycle: 1)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(250, gcd: 0, cycle: 1)).CanSubmitGcd);
        // 宽限过去之后放手：这一发不会再来，再等下去就是三秒空洞。
        Assert.True(scheduler.CalculateWindow(State(300, gcd: 0, cycle: 1)).CanSubmitGcd);
    }

    // 复唱仍在走时不得提前放行，避免排队中的 GCD 在归零时刻与新发冲突。
    [Fact]
    public void TheGcdReservationIsNotReleasedWhileTheRecastIsStillRunning()
    {
        var scheduler = new CombatScheduler();
        var rotation = new ScriptedRotation([new("resolver", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);
        // 排队窗口末尾提交（复唱还剩 500ms）。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 500, cycle: 1), new Host(), rotation, true, false));
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 复唱一路走到底：全程都挡住，哪怕已经超过了宽限时长。
        Assert.False(scheduler.CalculateWindow(State(400, gcd: 200, cycle: 1)).CanSubmitGcd);
        Assert.False(scheduler.CalculateWindow(State(700, gcd: 0, cycle: 1)).CanSubmitGcd);
        // 转好之后停住超过宽限才放行（700 是"转好"的第一帧，900 才满足宽限）。
        Assert.True(scheduler.CalculateWindow(State(900, gcd: 0, cycle: 1)).CanSubmitGcd);
    }

    // GCD=0 但玩家仍在动画锁中时不得释放排队占位（防止 200ms 宽限期满后重复提交并刷爆 UseActionFailed）。
    [Fact]
    public void GcdQueuedDuringAnimationLockKeepsReservationUntilLockClears()
    {
        var scheduler = new CombatScheduler();
        var rotation = new ScriptedRotation([new("resolver", ResolverLane.Gcd)], [ResolverResult.Execute(Intent(10, ActionLane.Gcd))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, animationLock: 450, cycle: 1), new Host(), rotation, true, false));
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 已超过 200ms 宽限但动画锁尚未清零：排队占位必须继续保留。
        Assert.False(scheduler.CalculateWindow(State(350, gcd: 0, animationLock: 200, cycle: 1)).CanSubmitGcd);
        // 动画锁清零瞬间（550 是 gcdExecutable 第一帧）：仍保留占位直到宽限期满。
        Assert.False(scheduler.CalculateWindow(State(550, gcd: 0, animationLock: 0, cycle: 1)).CanSubmitGcd);
        // 动画锁清零后满 200ms 仍停在 gcd=0 才释放占位。
        Assert.True(scheduler.CalculateWindow(State(750, gcd: 0, animationLock: 0, cycle: 1)).CanSubmitGcd);
    }

    // 未结算的 oGCD 预留仅占用一个插槽容量（计入 `usedWeaves`），在无服务器回包栅栏时不会关闭整条 oGCD lane。
    [Fact]
    public void AnUnconfirmedOgcdReservationDoesNotCloseTheOgcdLane()
    {
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000), new Host(), new TestRotation(Intent(10)), true, false));
        var window = scheduler.CalculateWindow(State(110, gcd: 1_900));
        // 它在途、也确实占着一个插槽。
        Assert.Equal(1, window.SubmittedReservations);
        Assert.Equal(1, window.SubmittedWeaveReservations);
        Assert.Equal(1, window.RemainingWeaveCapacity);
        // 但容量还剩一格，所以还能再插一发。
        Assert.True(window.CanSubmitOgcd);
    }

    // ── 提交排序：GCD 优先于可随时插入的 oGCD ─────────────────────
    // 避免同一 GCD 边界先打 oGCD 的动画锁推迟 GCD；当 GCD 可立即提交时优先出 GCD，plan 步骤顺延一帧。
    [Fact]
    public void AnAsapPlanOgcdYieldsToAGcdThatIsReadyRightNow()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        // GCD 复唱组从未起转（剩余 0、时长 0）：两条 lane 同时开放，正是真机上撞车的那一格。
        var rotation = new PlanAndResolverRotation([PlanStepResult.Execute(Intent(10))], [ResolverResult.Execute(Intent(30, ActionLane.Gcd))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, duration: 0), new Host(), rotation, true, false));

        Assert.Single(scheduler.Attempts);
        Assert.Equal(30u, scheduler.Attempts[0].ActualId);
    }

    // 让位不等于丢掉：resolver 链没给出 GCD 时，plan 那一步必须照旧出手（否则就是拿"排序"换"卡死"）。
    [Fact]
    public void ADeferredPlanOgcdStillFiresWhenTheGcdLaneHasNothing()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanAndResolverRotation([PlanStepResult.Execute(Intent(10))], [ResolverResult.NoDecision]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 0, duration: 0), new Host(), rotation, true, false));

        Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, scheduler.Attempts[0].ActualId);
    }

    // GCD 还没进排队窗口（真机上就是 GCD 刚起、还剩两秒）：这一步不许被无谓顺延。
    [Fact]
    public void AnAsapPlanOgcdIsNotDeferredWhileTheGcdIsStillRunning()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanAndResolverRotation([PlanStepResult.Execute(Intent(10))], [ResolverResult.Execute(Intent(30, ActionLane.Gcd))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 1_000, duration: 2_500), new Host(), rotation, true, false));

        Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, scheduler.Attempts[0].ActualId);
    }

    // 提交门挡回 plan 的 oGCD 时不得连带阻塞 GCD lane，仍允许 resolver 发出本拍 GCD。
    [Theory]
    [InlineData(WeaveTiming.Asap)]
    [InlineData(WeaveTiming.SecondHalf)]
    public void AWindowBlockedPlanOgcdDoesNotStarveAReadyGcd(WeaveTiming weave)
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        scheduler.RequestPlan(new("plan", "test"));
        var rotation = new PlanAndResolverRotation(
            [PlanStepResult.Execute(Intent(10, weave: weave))],
            [ResolverResult.Execute(Intent(30, ActionLane.Gcd))]);
        // GCD 已进排队窗口（500ms）：GCD lane 开、插槽容量 0，plan 的 oGCD 必被提交门挡回。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 500, duration: 2_500), new Host(), rotation, true, false));

        Assert.Single(scheduler.Attempts);
        Assert.Equal(30u, scheduler.Attempts[0].ActualId);
    }

    [Fact]
    public void WeaveCapacityDerivesFromGcdTimeline()
    {
        var scheduler = new CombatScheduler();
        // GCD 刚起（自身后摇 500ms 中）：物理容量由剩余时间推导（预算 600/延迟 80/余量 100），策略上限只封顶。
        var shortWindow = scheduler.CalculateWindow(State(100, gcd: 1_500, animationLock: 500, duration: 1_500));
        Assert.Equal(1, shortWindow.WeavesThatFit);
        Assert.Equal(1, shortWindow.RemainingWeaveCapacity);
        var two = scheduler.CalculateWindow(State(100, gcd: 2_000, animationLock: 500, duration: 2_000));
        Assert.Equal(2, two.WeavesThatFit);
        Assert.Equal(2, two.RemainingWeaveCapacity);
        var borderline = scheduler.CalculateWindow(State(100, gcd: 2_500, animationLock: 500, duration: 2_500));
        Assert.Equal(3, borderline.WeavesThatFit);
        Assert.Equal(2, borderline.RemainingWeaveCapacity);
        var longWindow = scheduler.CalculateWindow(State(100, gcd: 3_000, animationLock: 500, duration: 3_000));
        Assert.Equal(3, longWindow.WeavesThatFit);
        Assert.Equal(2, longWindow.RemainingWeaveCapacity);
        // 非法预算视为不可插。
        Assert.Equal(0, scheduler.CalculateWindow(State(100, gcd: 3_000, animationLock: 0, duration: 3_000, budget: 0)).WeavesThatFit);
    }

    // 药水 1500ms 动画锁共用同一 weave 容量算式：锁在手时关闭 oGCD lane，锁清零后按剩余时间恢复容量。
    [Fact]
    public void WeaveCapacitySurvivesThePotionAnimationLock()
    {
        var scheduler = new CombatScheduler();
        // 刚喝下药（锁 1500 在手、GCD 剩 1900）：lane 必须关，容量按算式是
        // (1900 − 1500 − 80 − 100) / 600 截断 = 0。
        var locked = scheduler.CalculateWindow(State(100, gcd: 1_900, animationLock: 1_500));
        Assert.False(locked.CanSubmitOgcd);
        Assert.Equal(0, locked.WeavesThatFit);
        // 同一拍若锁已清零则是 (1900 − 180) / 600 = 2——对照钉住"锁真的被算式减掉了"。
        var unlocked = scheduler.CalculateWindow(State(100, gcd: 1_900, animationLock: 0));
        Assert.Equal(2, unlocked.WeavesThatFit);
        Assert.True(unlocked.CanSubmitOgcd);
        // 2500 窗口里药水落在第一插（锁 1500 < 剩余 1900，GCD 不被推迟），锁走满时剩 400：
        // 容量 0、lane 开着也插不进——这正是起手里"药水之后的 SecondHalf oGCD 等下一个 GCD 周期"的落点。
        var tailOfCycle = scheduler.CalculateWindow(State(100, gcd: 400, animationLock: 0));
        Assert.Equal(0, tailOfCycle.WeavesThatFit);
        // 下个周期过半（剩 1000）：容量恢复 1，SecondHalf 那发（如猛者强击）在这里落地。
        var nextCycle = scheduler.CalculateWindow(State(100, gcd: 1_000, animationLock: 0));
        Assert.Equal(1, nextCycle.WeavesThatFit);
        Assert.True(nextCycle.CanSubmitOgcd);
    }

    [Fact]
    public void GcdQueueBandAndOgcdLaneDoNotOverlap()
    {
        var scheduler = new CombatScheduler();
        // 排队段（≤500）只有 GCD；锁预算迟边界以下 oGCD 关闭；两 lane 无重叠区间。
        var queue = scheduler.CalculateWindow(State(100, gcd: 500));
        Assert.True(queue.CanSubmitGcd);
        Assert.False(queue.CanSubmitOgcd);
        var gap = scheduler.CalculateWindow(State(100, gcd: 600));
        Assert.False(gap.CanSubmitGcd);
        Assert.False(gap.CanSubmitOgcd);
        var weave = scheduler.CalculateWindow(State(100, gcd: 780));
        Assert.False(weave.CanSubmitGcd);
        Assert.True(weave.CanSubmitOgcd);
    }

    // 区分"GCD 从未起转"（duration=0, remaining=0 → 开放 oGCD）与"GCD 读不到"（duration=0, remaining=600 哨兵 → 双 lane 关闭）。
    [Fact]
    public void AnIdleGcdCycleOpensTheOgcdLaneButAnUnreadableGcdDoesNot()
    {
        var scheduler = new CombatScheduler();

        // 从未起转：总时长 0 + 剩余 0。没有周期可插，oGCD 按策略上限放开。
        var idle = scheduler.CalculateWindow(State(100, gcd: 0, duration: 0));
        Assert.True(idle.CanSubmitGcd, "没有 GCD 在转时 GCD 本来就该能按");
        Assert.True(idle.CanSubmitOgcd, "没有 GCD 周期时 oGCD 不该被插槽容量挡住");
        Assert.Equal(2, idle.AllowedWeaves);

        // 读不到：总时长 0 + 剩余 600 哨兵。两条 lane 都必须关。
        var unreadable = scheduler.CalculateWindow(State(100, gcd: 600, duration: 0));
        Assert.False(unreadable.CanSubmitGcd, "读不到 GCD 时不许说 GCD 可以提交");
        Assert.False(unreadable.CanSubmitOgcd, "读不到 GCD 时不许说 oGCD 可以插");
        Assert.Equal(0, unreadable.WeavesThatFit);
    }

    // GCD 已就绪（remaining = 0）但周期仍在跑（duration = 2500）时，oGCD lane 必须关：
    // 这一拍按 oGCD 会把下一个 GCD 推后一格。
    [Fact]
    public void AReadyGcdInsideARunningCycleClosesTheOgcdLane()
    {
        var scheduler = new CombatScheduler();

        var ready = scheduler.CalculateWindow(State(100, gcd: 0));
        Assert.True(ready.CanSubmitGcd, "GCD 就绪时本来就该能按下");
        Assert.Equal(0, ready.WeavesThatFit);
        Assert.False(ready.CanSubmitOgcd, "GCD 已就绪的周期里不许再挤 oGCD");

        // 同一周期里还剩一段复唱时容量按剩余算，lane 才是开的。
        var weaving = scheduler.CalculateWindow(State(100, gcd: 900));
        Assert.True(weaving.WeavesThatFit > 0);
        Assert.True(weaving.CanSubmitOgcd);
    }

    [Fact]
    public void ACountdownAllowsPreparationAbilitiesBeforeTheFirstGcd()
    {
        var scheduler = new CombatScheduler();
        var ready = scheduler.CalculateWindow(State(100, gcd: 0), prePullOpenMs: 4_000);
        Assert.True(ready.CanSubmitGcd);
        Assert.True(ready.CanSubmitOgcd);
        Assert.Equal(2, ready.RemainingWeaveCapacity);
        Assert.False(scheduler.CalculateWindow(State(100, gcd: 0)).CanSubmitOgcd);
        Assert.False(scheduler.CalculateWindow(State(100, gcd: 0), prePullOpenMs: 0).CanSubmitOgcd);
    }

    [Fact]
    public void ACountdownDoesNotOpenWeavesWhenTheGcdCannotBeRead()
    {
        var scheduler = new CombatScheduler();
        var unreadable = scheduler.CalculateWindow(State(100, gcd: 600, duration: 0), prePullOpenMs: 4_000);
        Assert.False(unreadable.CanSubmitGcd);
        Assert.False(unreadable.CanSubmitOgcd);
    }

    [Fact]
    public void ConfirmedWeaveCountIsScopedToCurrentGcdCycle()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        // 周期 1：提交并确认一发 oGCD，本周期容量相应扣减。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, cycle: 1), host, new TestRotation(Intent(10)), true, false));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110, cycle: 1), host, null, true, false), [new(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1)], 110);
        Assert.Equal(1, scheduler.CalculateWindow(State(111, gcd: 400, cycle: 1)).ConfirmedWeaveCount);
        Assert.False(scheduler.CalculateWindow(State(111, gcd: 400, cycle: 1)).CanSubmitOgcd);
        // 新周期：上一周期的确认不扣减预算，oGCD lane 照常开放。
        var next = scheduler.CalculateWindow(State(2_600, cycle: 2));
        Assert.Equal(0, next.ConfirmedWeaveCount);
        Assert.True(next.CanSubmitOgcd);
    }

    [Fact]
    public void SecondHalfGatesOnBackHalfPhase()
    {
        var scheduler = new CombatScheduler();
        // 2.5s GCD：后半段阈值 (2500-500)/2 = 1000ms。剩余 1400ms 未到相位，拒绝且不创建 attempt。
        var early = State(100, gcd: 1_400, duration: 2_500);
        Assert.False(scheduler.CalculateWindow(early).SecondHalfOpen);
        WithFrame(frame => scheduler.ExecuteFrame(frame, early, new Host(), new TestRotation(Intent(10, weave: WeaveTiming.SecondHalf)), true, false));
        Assert.Empty(scheduler.Attempts);
        // 剩余 1000ms（相位阈值）放行。
        var open = State(2_500, gcd: 1_000, duration: 2_500);
        Assert.True(scheduler.CalculateWindow(open).SecondHalfOpen);
        WithFrame(frame => scheduler.ExecuteFrame(frame, open, new Host(), new TestRotation(Intent(10, weave: WeaveTiming.SecondHalf)), true, false));
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void ThirdWeaveFollowsHostPolicyForRegularIntents()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        ConfirmTwoWeaves(scheduler, host);
        // 两插已确认：策略只给两插时不放行，打开策略后按普通意图放行。
        Assert.Equal(2, scheduler.CalculateWindow(State(121, gcd: 3_000, duration: 3_000, maxWeaves: 3)).AllowedWeaves);
        Assert.Equal(3, scheduler.CalculateWindow(State(121, gcd: 3_000, duration: 3_000, maxWeaves: 3, allowTriple: true)).AllowedWeaves);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(121, gcd: 3_000, duration: 3_000, maxWeaves: 3), host, new TestRotation(Intent(12)), true, false));
        Assert.Equal(2, scheduler.Attempts.Count);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(122, gcd: 3_000, duration: 3_000, maxWeaves: 3, allowTriple: true), host, new TestRotation(Intent(12)), true, false));
        Assert.Equal(3, scheduler.Attempts.Count);
    }

    [Fact]
    public void PlanStepsAreNotCappedByHostWeavePolicy()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        ConfirmTwoWeaves(scheduler, host);
        Assert.Equal(2, scheduler.CalculateWindow(State(121, gcd: 3_000, duration: 3_000)).AllowedWeaves);
        // plan 的序列布局就是它的容量声明：一个 GCD 后面连续排了三个 oGCD 步，宿主策略只给两插也照放，
        // 只要物理塞得下（这里是 3.0s GCD）。
        RegisterPlan(scheduler, "burst", "step");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("burst", "test")));
        var planRotation = new PlanRotation([PlanStepResult.Execute(Intent(12))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(121, gcd: 3_000, duration: 3_000), host, planRotation, true, false));
        Assert.Equal(3, scheduler.Attempts.Count);
    }

    [Fact]
    public void PlanStepCanHoldGcdCycleAndResolversCannotFillIt()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        // plan 的 GCD 步要求先把本 GCD 周期关掉：这一拍打完本周期不再出任何动作，等下个 GCD。
        var holdingGuard = Intent(10) with { HoldGcdCycle = true };
        // resolver 挂 Always lane：这个 lane 永远参与解析，所以下面第二帧挡住的只可能是关闸本身，
        // 而不是"oGCD lane 因为容量/队列被跳过"。
        var rotation = new ScriptedPlanRotation([PlanStepResult.Execute(holdingGuard), PlanStepResult.Wait, PlanStepResult.Execute(holdingGuard)], ResolverLane.Always);
        RegisterPlan(scheduler, "opener", "start");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("opener", "test")));

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd: 2_000, duration: 2_500), host, rotation, true, false), nowMs: 200);
        Assert.Empty(scheduler.Attempts);
        Assert.True(scheduler.LastWindow.ClosedForCycle);

        // 同周期内 plan 让出本帧、resolver 想插一脚：规则确实跑到了，但关闸把它的意图挡了回来。
        var callsBefore = rotation.Calls;
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(300, gcd: 1_900, duration: 2_500), host, rotation, true, false), nowMs: 300);
        Assert.True(rotation.Calls > callsBefore);
        Assert.True(scheduler.LastWindow.ClosedForCycle);
        Assert.Empty(scheduler.Attempts);

        // GCD 周期翻页：关闸自动放行，plan 这一步当帧打出去。
        // 帧间隔保持在一帧的量级——步骤预算按"这一步能动却没用"的墙钟时间计费，跳时间等于凭空烧预算。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(400, gcd: 2_400, duration: 2_500, cycle: 2), host, rotation, true, false), nowMs: 400);
        Assert.False(scheduler.LastWindow.ClosedForCycle);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, scheduler.Attempts[0].ActualId);
    }

    [Fact]
    public void CancellingTheHoldingPlanReleasesTheCycle()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new ScriptedPlanRotation([PlanStepResult.Execute(Intent(10) with { HoldGcdCycle = true })]);
        RegisterPlan(scheduler, "opener", "start");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("opener", "test")));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(200, gcd: 2_000, duration: 2_500), host, rotation, true, false), nowMs: 200);
        Assert.True(scheduler.LastWindow.ClosedForCycle);

        // 关闸属于那次 plan 激活：plan 被取消后关闸立刻失效，不能白空一个 GCD 周期。
        scheduler.CancelPlan(PlanCancellationReason.DeathOrStopCondition, 300);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(300, gcd: 1_900, duration: 2_500), host, rotation, true, false), nowMs: 300);
        Assert.False(scheduler.LastWindow.ClosedForCycle);
    }

    // 3.0s GCD（物理容 3 插）下确认两发 oGCD，把本周期推到"只剩第三插"的状态。
    private static void ConfirmTwoWeaves(CombatScheduler scheduler, Host host)
    {
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 3_000, duration: 3_000, maxWeaves: 3, allowTriple: true), host, new TestRotation(Intent(10)), true, false));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110, gcd: 3_000, duration: 3_000, maxWeaves: 3, allowTriple: true), host, null, true, false), [new(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1)], 110);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(111, gcd: 3_000, duration: 3_000, maxWeaves: 3, allowTriple: true), host, new TestRotation(Intent(11)), true, false));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(120, gcd: 3_000, duration: 3_000, maxWeaves: 3, allowTriple: true), host, null, true, false), [new(CombatEventKind.ActionEffect, 7, 11, 120, 1, 2)], 120);
    }

    [Fact]
    public void DeadlineAndWindowBlockersCreateNoAttemptAndDoNotRetry()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var expired = Intent(10) with { DeadlineMs = 99 };
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, new TestRotation(expired), true, false));
        Assert.Equal(ContractErrorCode.DeadlineExpired, scheduler.LastResult.ErrorCode);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
    }

    [Fact]
    public void DynamicPlanExecutesWaitsConfirmsAndCompletes()
    {
        var scheduler = new CombatScheduler();
        var rotation = new PlanRotation([PlanStepResult.Execute(Intent(10)), PlanStepResult.Wait, PlanStepResult.Complete]);
        RegisterPlan(scheduler, "burst", "hit", "done");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("burst", "test")));
        Assert.Equal(PlanRequestResult.Busy, scheduler.RequestPlan(new("burst", "second")));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), new Host(), rotation, true, false), [new(CombatEventKind.ActionEffect, 7, 10, 110, 1, 1)], 110);
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(111), new Host(), rotation, true, false), nowMs: 111);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    [Fact]
    public void OutOfCombatFramesSkipPlanAdvanceAndResolversButKeepUpdateAndUtility()
    {
        var harness = new HeadlessCombatHarness();
        harness.Encounter = new EncounterSnapshot(false, 0, null, null, null, DutyState.None, null, false, false, false, null);
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        var rotation = new CountingRotation(Intent(10));
        harness.Execute(scheduler, new HarnessExecutionHost(), rotation);
        // 战斗外（无倒计时）：Plan 推进与 Resolver 都不运行，OnUpdate 照常（与是否在战斗中无关），无提交。
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, rotation.Calls);
        Assert.Equal(1, rotation.Updates);
        // 显式发起的宿主 utility 不被战斗相关性 gate 拦截。
        Assert.True(scheduler.RequestUtility(Intent(11)).Succeeded);
        harness.Execute(scheduler, new HarnessExecutionHost(), rotation);
        Assert.Single(scheduler.Attempts);
    }

    [Theory]
    [InlineData(true, false, null, true)]
    [InlineData(true, false, 5_000L, true)]
    [InlineData(false, true, null, false)]
    [InlineData(null, true, null, false)]
    public void OnlyTheCurrentTargetsCombatStateCanStartResolversBeforeThePlayerEntersCombat(
        bool? currentInCombat, bool otherInCombat, long? countdownMs, bool shouldAttack)
    {
        var harness = new HeadlessCombatHarness();
        harness.Encounter = harness.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = countdownMs };
        harness.Player = harness.Player!.Value with { InCombat = false };
        harness.Entities[0] = harness.Entities[0] with { InCombat = currentInCombat };
        harness.Entities.Add(harness.Entities[0] with { ObjectId = 8, InCombat = otherInCombat });
        var scheduler = new CombatScheduler();
        var rotation = new CountingRotation(Intent(11));

        harness.Execute(scheduler, new HarnessExecutionHost(), rotation);

        Assert.Equal(shouldAttack ? 1 : 0, rotation.Calls);
        Assert.Equal(shouldAttack ? 1 : 0, scheduler.Attempts.Count);
        Assert.Null(scheduler.LastWindow.PrePullOpenMs);
        Assert.False(scheduler.LastFrame.Encounter.InCombat);
        Assert.False(scheduler.LastFrame.Player.InCombat);
    }

    [Fact]
    public void CountdownWindowRunsPlansAndOnlyAcceptsPrePullFromResolvers()
    {
        var harness = new HeadlessCombatHarness();
        harness.Encounter = new EncounterSnapshot(false, null, 15_000, 1, null, DutyState.InProgress, null, false, true, false, null);
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "plan", "step");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("plan", "test")));
        var planRotation = new PlanRotation([PlanStepResult.Execute(Intent(10))]);
        harness.Execute(scheduler, new HarnessExecutionHost(), planRotation);
        // 倒计时窗口视为战斗相关：Plan（opener）照常推进并提交。
        Assert.Single(scheduler.Attempts);
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, harness.OpenState().ActorId, 10, harness.NowMs, 2, 1));

        // 倒计时窗口内仍调用 Resolver（Calls == 1），但仅声明 `PrePull` 的意图允许提交。
        var resolverRotation = new CountingRotation(Intent(11));
        harness.Execute(scheduler, new HarnessExecutionHost(), resolverRotation);
        harness.Events.Clear();
        Assert.Equal(1, resolverRotation.Calls);
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void CountdownWindowAcceptsPrePullIntentButNotAPlainOne()
    {
        // `PrePullOpenMs` 覆盖整个倒计时而不设固定提前量上限；宿主仅区分是否声明预拉。
        var near = new HeadlessCombatHarness();
        near.Encounter = new EncounterSnapshot(false, null, 1_200, 1, null, DutyState.InProgress, null, false, true, false, null);
        var farOut = new HeadlessCombatHarness();
        farOut.Encounter = new EncounterSnapshot(false, null, 15_000, 1, null, DutyState.InProgress, null, false, true, false, null);

        // 非预拉：两个窗口都一颗不提交。
        var nearPlainScheduler = new CombatScheduler();
        var nearPlain = new CountingRotation(Intent(11));
        near.Execute(nearPlainScheduler, new HarnessExecutionHost(), nearPlain);
        Assert.Equal(1, nearPlain.Calls);
        Assert.Empty(nearPlainScheduler.Attempts);

        var farPlainScheduler = new CombatScheduler();
        var farPlain = new CountingRotation(Intent(11));
        farOut.Execute(farPlainScheduler, new HarnessExecutionHost(), farPlain);
        Assert.Equal(1, farPlain.Calls);
        Assert.Empty(farPlainScheduler.Attempts);

        // 预拉：两个窗口都放行——宿主不再替规划器决定"太早了"。
        var nearPrePullScheduler = new CombatScheduler();
        var nearPrePull = new CountingRotation(Intent(12) with { PrePull = true });
        near.Execute(nearPrePullScheduler, new HarnessExecutionHost(), nearPrePull);
        Assert.Equal(1, nearPrePull.Calls);
        Assert.Single(nearPrePullScheduler.Attempts);

        var farPrePullScheduler = new CombatScheduler();
        var farPrePull = new CountingRotation(Intent(13) with { PrePull = true });
        farOut.Execute(farPrePullScheduler, new HarnessExecutionHost(), farPrePull);
        Assert.Equal(1, farPrePull.Calls);
        Assert.Single(farPrePullScheduler.Attempts);
    }

    [Fact]
    public void ResolverPlanRequestActivatesPlanAndSequenceOwnsNextFrame()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "burst", "hit");
        var rotation = new TriggerPlanRotation(ResolverResult.RequestPlan(new("burst", "trigger")));
        // 帧 1：触发规则命中 → RequestPlan Accepted → 本帧不再出动作。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Empty(scheduler.Attempts);
        Assert.Contains(scheduler.Diagnostics, x => x == "Plan:burst:Accepted");
        // 帧 2：序列先于 resolver 推进并提交首步。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110), new Host(), rotation, true, false), nowMs: 110);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(new("action-10"), attempt.ActionKey);
        // 帧 3：确认后序列完成。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(111), new Host(), rotation, true, false), [new(CombatEventKind.ActionEffect, 7, 10, 111, 1, 1)], 111);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    [Fact]
    public void BusyPlanRequestFallsThroughToSubsequentRules()
    {
        var scheduler = new CombatScheduler();
        RegisterPlan(scheduler, "burst", "hit");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("burst", "test")));
        // 已有 plan 激活时触发规则 → Busy 结构化拒绝 → 同 lane 后续规则照常出动作。
        var rotation = new ScriptedRotation([new("trigger", ResolverLane.Ogcd), new("fallback", ResolverLane.Ogcd)],
        [
            ResolverResult.RequestPlan(new("burst", "trigger")),
            ResolverResult.Execute(Intent(11))
        ]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Contains(scheduler.Diagnostics, x => x == "Plan:burst:Busy");
        Assert.Equal(PlanState.Active, scheduler.PlanState);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(new("action-11"), attempt.ActionKey);
    }

    [Fact]
    public void UnknownPlanRequestIsRejectedAndLaneContinues()
    {
        var scheduler = new CombatScheduler();
        var rotation = new ScriptedRotation([new("trigger", ResolverLane.Ogcd), new("fallback", ResolverLane.Ogcd)],
        [
            ResolverResult.RequestPlan(new("missing", "trigger")),
            ResolverResult.Execute(Intent(11))
        ]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Contains(scheduler.Diagnostics, x => x == "Plan:missing:UnknownPlan");
        Assert.Single(scheduler.Attempts);
    }

    [Fact]
    public void ClosedWindowsSkipResolversAndFinalValidationIsRechecked()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new TestRotation(Intent(10));
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, animationLock: 1000, casting: true), host, rotation, true, false));
        Assert.Equal(0, rotation.Calls);
        host.Validation = ContractErrorCode.WindowUnavailable;
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101), host, rotation, true, false), nowMs: 101);
        Assert.Equal(ContractErrorCode.WindowUnavailable, scheduler.LastResult.ErrorCode);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void ResolverOrderingStopsLaneAndThrowingResolverIsSkipped()
    {
        var scheduler = new CombatScheduler();
        // 异常 resolver 在 registry 边界吞掉并视为 NoDecision，不 sticky 禁用，后续候选仍每帧尝试。
        var rotation = new ScriptedRotation(
            [new("first", ResolverLane.Ogcd), new("late", ResolverLane.Ogcd), new("last", ResolverLane.Ogcd)],
            [null, ResolverResult.StopLane, ResolverResult.Execute(Intent(20))]);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, false));
        Assert.Equal(2, rotation.Calls);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101), new Host(), rotation, true, false), nowMs: 101);
        // results 数组跨帧消费：帧1 消耗 null(抛→NoDecision)+StopLane；帧2 消耗 Execute。
        Assert.Equal(["first", "late", "first"], rotation.Keys);
        Assert.Equal(3, rotation.Calls);
    }

    [Fact]
    public void PlanRequestsAndNamedCommandsHaveClosedOutcomes()
    {
        var scheduler = new CombatScheduler();
        var rotation = new NamedRotation();
        scheduler.InstallPublication(rotation);
        // plan 只能由 ACR 自己的代码按 plan key 请求——这里直接走那条内部路径；没有"按外部名字请求"的入口。
        Assert.Equal(PlanRequestResult.UnknownPlan, scheduler.RequestPlan(new("unknown-plan", "resolver")));
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("burst-plan", "resolver")));
        Assert.Equal(PlanRequestResult.Busy, scheduler.RequestPlan(new("burst-plan", "resolver")));
        WithFrame(frame =>
        {
            Assert.Equal(NamedCommandOutcome.Completed, scheduler.InvokeNamedCommand("complete", frame, rotation).Outcome);
            Assert.Equal(NamedCommandOutcome.Rejected, scheduler.InvokeNamedCommand("reject", frame, rotation).Outcome);
            Assert.Equal(NamedCommandOutcome.Rejected, scheduler.InvokeNamedCommand("request", frame, rotation).Outcome);
            // Execute 原样交回调用方去包装成 forced 请求（包装要用会话身份，调度器这里没有）。
            var execute = scheduler.InvokeNamedCommand("execute", frame, rotation);
            Assert.Equal(NamedCommandOutcome.Execute, execute.Outcome);
            Assert.Equal("burst-plan", execute.Intent.ActionKey.Value);
        });
        Assert.Throws<ArgumentException>(() => scheduler.InstallPublication(new DuplicateCommandRotation()));
        Assert.Equal(PlanRequestResult.Busy, scheduler.RequestPlan(new("burst-plan", "resolver")));
    }

    [Fact]
    public void NamedCommandsSurviveStopAndResume()
    {
        var scheduler = new CombatScheduler();
        var rotation = new NamedRotation();
        scheduler.InstallPublication(rotation);
        WithFrame(frame =>
        {
            scheduler.Stop(rotation, frame);
            scheduler.Resume();
            // 停止/恢复不换包，作者声明的命名命令仍然有效——作废队列不该顺手清掉命令名集合，
            // 否则绑到热键的命名命令会静默变成 no-op（全链路不报日志）。
            Assert.Equal(NamedCommandOutcome.Completed, scheduler.InvokeNamedCommand("complete", frame, rotation).Outcome);
        });
    }

    [Fact]
    public void UnloadPublicationClearsStateCancelsAttemptsAndAdvancesEpoch()
    {
        var scheduler = new CombatScheduler();
        var rotation = new NamedRotation();
        scheduler.InstallPublication(rotation);
        Assert.True(scheduler.RequestUtility(Intent(10)).Succeeded);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), null, true, false));
        var epoch = scheduler.Epoch;
        scheduler.UnloadPublication();
        Assert.Equal(epoch + 1, scheduler.Epoch);
        Assert.Equal(PlanRequestResult.UnknownPlan, scheduler.RequestPlan(new("burst-plan", "resolver")));
        Assert.Contains(scheduler.Attempts, x => x.State == ActionAttemptState.Cancelled);
    }

    [Fact]
    public void UtilityAndResolverSubmitAtMostOncePerFrameAndReentrancyIsBlocked()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        host.OnRequest = () => scheduler.RequestUtility(Intent(99));
        Assert.True(scheduler.RequestUtility(Intent(10)).Succeeded);
        Assert.False(scheduler.RequestUtility(Intent(11)).Succeeded);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, new TestRotation(Intent(12)), true, false));
        Assert.Equal(1, host.Requests);
        Assert.Single(scheduler.Attempts);
        Assert.True(scheduler.RequestUtility(Intent(13)).Succeeded);
    }

    [Fact]
    public void PauseStopResumeAndRestartPreserveLifecycleRules()
    {
        var scheduler = new CombatScheduler();
        var rotation = new EventRotation(Intent(10));
        scheduler.Enter(rotation);
        scheduler.Enter(rotation);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), new Host(), rotation, true, true));
        Assert.Empty(scheduler.Attempts);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(101), new Host(), rotation, true, false), nowMs: 101);
        WithFrame(frame => { scheduler.Stop(rotation, frame); scheduler.Stop(rotation, frame); }, nowMs: 102);
        Assert.Equal(ActionAttemptState.Cancelled, scheduler.Attempts[0].State);
        var epoch = scheduler.Epoch;
        scheduler.Restart(rotation);
        scheduler.Restart(rotation);
        Assert.Equal(epoch + 1, scheduler.Epoch);
        // Stop 只投 Exit，Reset 不是独立时机，所以顺序里没有它。
        Assert.Equal(["Enter", "Submitted", "Cancelled", "Exit", "Enter"], rotation.Events);
    }

    [Fact]
    public void StopResumeAndRestartPreserveAcrSwiftcastDeclarationForVariantRaise()
    {
        AEAssist4.Framework.MemApi.PhantomActionSlots slots = default;
        slots[0] = 29731u;
        var actions = DispatchProxyStub.Create<AEAssist4.Framework.MemApi.IMemApiAction>((method, args) => method.Name switch
        {
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.ReadPhantomActions) => slots,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.IsReady) => true,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.IsReadyOnTarget) => true,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.IsLevelEnough) => true,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.IsUnlocked) => true,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.GetActionRange) => 30f,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.GetCooldownMs) => 0f,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.IsResourceSufficient) => true,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.CheckActionRange) => AEAssist4.Framework.MemApi.ActionRangeCheck.Ok,
            nameof(AEAssist4.Framework.MemApi.IMemApiAction.GetCastTimeMs) => 8000L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var duty = DispatchProxyStub.Create<AEAssist4.Framework.MemApi.IMemApiDuty>((method, _) =>
            method.Name == nameof(AEAssist4.Framework.MemApi.IMemApiDuty.InVariantCriterionDungeon)
                ? true
                : DispatchProxyStub.Default(method.ReturnType));
        var settings = new AEAssist4.Config.CombatRoutineSettings { IsEnabled = true, AutoRaise = true };
        var variantSettings = new AEAssist4.Config.DutyActionSettings
        {
            AutoUseVariantActions = true,
            VariantRaiseAllowHardcast = true,
            VariantRaiseUseSwiftcast = true
        };
        var frameworkDecision = new AEAssist4.Actions.FrameworkActionDecision(settings, actions, dutyActions: variantSettings, duty: duty);
        var scheduler = new CombatScheduler(settings, aoeActions: null, diagnosticsEnabled: false, frameworkActionDecision: frameworkDecision);
        using var rotation = new SwiftcastDeclaringRotation();
        scheduler.InstallPublication(rotation);

        var deadMember = CombatRoutineServiceFixture.Member(2, 2) with
        {
            CurrentHp = 0,
            MaxHp = 1000,
            IsDead = true,
            IsTargetable = true,
            PositionYalms = new System.Numerics.Vector3(2, 0, 0)
        };
        var self = CombatRoutineServiceFixture.Friendly(1, 0) with
        {
            PositionYalms = System.Numerics.Vector3.Zero,
            IsTargetable = true
        };
        var partyMember = new PartyMemberSnapshot(2, 2, JobId.WhiteMage, 100, 0, 1000, 0, 0, true)
        {
            IsTargetable = true,
            Role = JobRole.Healer,
            PositionYalms = new System.Numerics.Vector3(2, 0, 0)
        };
        CombatFrame VariantFrame(long nowMs) => new()
        {
            Header = new(nowMs, 100, 1),
            Player = new(1, JobId.BlackMage, 100, System.Numerics.Vector3.Zero, 0, 100, 100, 10_000, 10_000,
                IsMoving: false, IsDead: false, InCombat: true),
            Party = new[] { partyMember },
            Entities = new[] { self, deadMember },
            Encounter = new() { InCombat = true, IsPvp = false }
        };

        // Stop -> Resume 不卸载包，必须保留 _acrDeclaresSwiftcast，多变复活不得抢占即刻咏唱（7561）。
        var frame1 = VariantFrame(1_000);
        scheduler.Stop(rotation, frame1);
        scheduler.Resume();
        scheduler.ExecuteFrame(frame1, State(1_000, gcd: 0, cycle: 1), new Host(), rotation, true, false);
        Assert.Equal(29731u, Assert.Single(scheduler.Attempts).ActualId);

        // Restart 同样不卸载包，仍不得提交 7561。
        scheduler.Restart(rotation);
        var frame2 = VariantFrame(2_000);
        scheduler.ExecuteFrame(frame2, State(2_000, gcd: 0, cycle: 2), new Host(), rotation, true, false);
        Assert.Equal(29731u, Assert.Single(scheduler.Attempts).ActualId);
    }

    [Fact]
    public void ObserveScopeClearsPendingMechanicActionAndHardPonrCancel()
    {
        var scheduler = new CombatScheduler();
        var request = new MechanicActionScheduleRequest(
            ActionId: 29732u,
            DutyActionSlot: 0,
            EarliestMs: 100,
            PonrMs: 500,
            DeadlineMs: 1_000,
            Priority: SprintSchedulePriority.MandatoryHard);
        Assert.True(scheduler.RequestMechanicActionScheduled(request).Succeeded);

        CombatFrame ScopeFrame(long nowMs, uint territoryId, ulong runtimeSessionId, JobId jobId) => new()
        {
            Header = new(nowMs, territoryId, runtimeSessionId),
            Player = new(7, jobId, 100, System.Numerics.Vector3.Zero, 0, 100, 100, 10_000, 10_000,
                IsMoving: false, IsDead: false, InCombat: true),
            Encounter = new() { InCombat = true, IsPvp = false }
        };

        var inPonr = ScopeFrame(400, territoryId: 100, runtimeSessionId: 1, JobId.Bard);
        // 保持读条中（casting: true），确保本帧只进入 Hard PONR 抢救检测而不会被 TrySelectMechanicDutyAction 提交清掉，
        // 后续切图/切职业/换会话也用 casting: true，防止提交路径掩盖 ObserveScope 未清理的回归。
        scheduler.ExecuteFrame(inPonr, State(400, gcd: 0, cycle: 1, casting: true), new Host(), null, true, false);
        Assert.NotNull(scheduler.PendingScheduledMechanicAction);
        Assert.True(scheduler.RequiresHardPonrCastCancel(inPonr));

        // 切地图：清空 PendingMechanicAction 并解除 Hard PONR 打断。
        var nextTerritory = ScopeFrame(450, territoryId: 101, runtimeSessionId: 1, JobId.Bard);
        scheduler.ExecuteFrame(nextTerritory, State(450, gcd: 0, cycle: 2, casting: true), new Host(), null, true, false);
        Assert.Null(scheduler.PendingScheduledMechanicAction);
        Assert.False(scheduler.RequiresHardPonrCastCancel(nextTerritory));

        // 切职业：同样清空。
        Assert.True(scheduler.RequestMechanicActionScheduled(request).Succeeded);
        var nextJob = ScopeFrame(460, territoryId: 101, runtimeSessionId: 1, JobId.Machinist);
        scheduler.ExecuteFrame(nextJob, State(460, gcd: 0, cycle: 3, casting: true), new Host(), null, true, false);
        Assert.Null(scheduler.PendingScheduledMechanicAction);

        // 换运行时会话：同样清空。
        Assert.True(scheduler.RequestMechanicActionScheduled(request).Succeeded);
        var nextSession = ScopeFrame(470, territoryId: 101, runtimeSessionId: 2, JobId.Machinist);
        scheduler.ExecuteFrame(nextSession, State(470, gcd: 0, cycle: 4, casting: true), new Host(), null, true, false);
        Assert.Null(scheduler.PendingScheduledMechanicAction);
    }

    /// <summary>
    /// B03 反例转目标行为：暂停/无 ACR 时机关技与必要疾跑同时到期（硬截止相同），
    /// 同一次 Update 只能发一次游戏动作请求，且明确选择优先机关技（不依赖“疾跑先到”的生产调用顺序）。
    /// 任一直发入口的返回结果都不允许本次再发另一项；直发不创建包侧 attempt。
    /// </summary>
    [Fact]
    public void PausedMechanicAndSprintDueTogetherInOneUpdate_RequestsOnlyMechanic()
    {
        var usedActionIds = new List<uint>();
        AEAssist4.Framework.MemApi.ActionUseResult RecordUse(uint actionId)
        {
            usedActionIds.Add(actionId);
            return AEAssist4.Framework.MemApi.ActionUseResult.Success;
        }

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!),
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        using var fixture = new CombatRoutineServiceFixture(dataId: 100, action: actions);
        var service = fixture.Service;
        service.IsPaused = true;
        fixture.NowMs = 1_000;

        var sprint = new SprintScheduleRequest(
            EarliestMs: 1_000L,
            PonrMs: 1_000L,
            DeadlineMs: 3_000L,
            Priority: SprintSchedulePriority.MandatoryHard,
            Source: "mechanics.sprint");
        var mechanic = new MechanicActionScheduleRequest(
            ActionId: 29732u,
            DutyActionSlot: 0,
            EarliestMs: 1_000L,
            PonrMs: 1_000L,
            DeadlineMs: 3_000L,
            Priority: SprintSchedulePriority.MandatoryHard);

        // 同一 Update：两项都已登记为待直发候选。按生产顺序先疾跑后机关技，选择逻辑仍只放行机关技。
        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            Assert.True(service.RequestSprintScheduled(in sprint).Succeeded);
            Assert.True(service.RequestMechanicActionScheduled(in mechanic).Succeeded);
            Assert.False(service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            Assert.True(service.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false));
        }

        Assert.Equal([29732u], usedActionIds);
        Assert.Empty(service.Snapshot.Attempts);
    }

    [Fact]
    public void HardPonrSprint_RespectsSlidecastWindowAndDoesNotCancelNearFinishedCast()
    {
        var cancelCount = 0;
        var actionsStub = DispatchProxyStub.Create<IMemApiAction>((method, _) =>
        {
            if (method.Name == nameof(IMemApiAction.TryCancelCast))
            {
                cancelCount++;
                return true;
            }
            return method.Name switch
            {
                nameof(IMemApiAction.IsActionOffCooldown) => true,
                nameof(IMemApiAction.GetCooldownMs) => 0f,
                _ => DispatchProxyStub.Default(method.ReturnType)
            };
        });

        var scheduler = new CombatScheduler(
            new CombatRoutineSettings { IsEnabled = true },
            aoeActions: null,
            diagnosticsEnabled: true,
            actions: actionsStub);

        Assert.True(scheduler.RequestSprintScheduled(new SprintScheduleRequest(
            EarliestMs: 1_000L,
            PonrMs: 1_000L,
            DeadlineMs: 3_000L,
            Priority: SprintSchedulePriority.MandatoryHard,
            Source: "mechanics.sprint")).Succeeded);

        // 1. 读条进入滑步末窗（CastRemainingMs = 300 <= 450）：Hard PONR 冲刺不得强断读条。
        var slidecastFrame = new CombatFrame
        {
            Header = new(1_000L, 100u, 1UL),
            Player = new(7, JobId.BlackMage, 100, System.Numerics.Vector3.Zero, 0, 100, 100, 10_000, 10_000,
                IsMoving: false, IsDead: false, InCombat: true, IsCasting: true, CastActionId: 36989u, CastRemainingMs: 300L),
            Encounter = new() { InCombat = true, IsPvp = false }
        };
        Assert.False(scheduler.RequiresHardPonrCastCancel(in slidecastFrame));
        scheduler.ExecuteFrame(in slidecastFrame, State(1_000L, gcd: 300, cycle: 1, casting: true), new Host(), null, true, false);
        Assert.Equal(0, cancelCount);

        // 2. 读条尚早（CastRemainingMs = 1200 > 450）：Hard PONR 冲刺正常请求强断。
        var midCastFrame = slidecastFrame with
        {
            Header = new(1_050L, 100u, 1UL),
            Player = slidecastFrame.Player with { CastRemainingMs = 1_200L }
        };
        Assert.True(scheduler.RequiresHardPonrCastCancel(in midCastFrame));
        scheduler.ExecuteFrame(in midCastFrame, State(1_050L, gcd: 1_200, cycle: 1, casting: true), new Host(), null, true, false);
        Assert.Equal(1, cancelCount);
    }

    private sealed class SwiftcastDeclaringRotation : IRotationCallbackHost
    {
        public string Name => "swiftcast-test";
        public string Author => "test";
        public ActionCatalog ActionCatalog { get; } = new([
            new ActionCatalogEntry(new("swiftcast"), ActionKind.Ogcd, 7561u, ActionTargetCompatibility.Self, false)
        ]);
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

}

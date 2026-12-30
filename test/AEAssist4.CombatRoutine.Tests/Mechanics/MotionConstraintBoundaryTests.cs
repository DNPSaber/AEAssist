using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// B08 运动约束、停步意图与起步锁存边界：
/// 同源纯驻留/滑步信用/额外位置锁、800ms 净余量、快照缓冲遮蔽 RTT、未知与逃生保守回退、
/// 150/151ms 异步过期与连续两秒刷新、800ms 起步锁存一次性与提前解除。
/// </summary>
public sealed class MotionConstraintBoundaryTests
{
    private const long SampledAtMs = 10_000L;

    // ── 1) 纯驻留边界与滑步信用（100/101ms、位置锁、额外锁） ──

    [Fact]
    public void PureStationaryBoundary_StartDelay100Fits_101DoesNot_AndPositionLockHasNoSlideCredit()
    {
        var snapshot = Stationary(stationaryMs: 1_000, startDelayMs: 100, legacyMs: 1_500);

        // 可站 1000ms、起手等待 100ms、读条 1300ms、有效滑步 400ms：可用 900ms，必要静止 900ms 恰好可行。
        var at100 = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(1_300, slideEligible: true, slideMs: 400));
        Assert.True(at100.Allowed);
        Assert.True(at100.UsedSlideCredit);
        Assert.Equal(400, at100.CreditedMs);
        Assert.Equal(900, at100.RequiredStillMs);
        Assert.Equal(900, at100.AvailableStillMs);

        // 多等 1ms：可用 899ms < 必要静止 900ms，不可行；不给额外信用续命。
        var delayed = Stationary(stationaryMs: 1_000, startDelayMs: 101, legacyMs: 1_500);
        var at101 = MotionConstraintBudget.EvaluateCast(in delayed, Cast(1_300, slideEligible: true, slideMs: 400));
        Assert.False(at101.Allowed);
        Assert.Equal(MotionCastBlockReason.StationaryWindow, at101.BlockReason);

        // 另有 1200ms 位置锁：存在位置锁时不授予滑步信用，诊断字段与无信用评估完全一致。
        var locked = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(1_300, slideEligible: true, slideMs: 400, positionLockMs: 1_200));
        var lockedUncredited = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(1_300, slideEligible: false, slideMs: 0, positionLockMs: 1_200));
        Assert.False(locked.Allowed);
        Assert.Equal(MotionCastBlockReason.PositionLock, locked.BlockReason);
        Assert.Equal(1_300, locked.RequiredStillMs);
        Assert.False(locked.UsedSlideCredit);
        Assert.Equal(0, locked.CreditedMs);
        Assert.Equal(900, locked.AllowedCastLimitMs);
        Assert.Equal(lockedUncredited, locked);

        // 位置锁大于读条本身时 RequiredStillMs 由位置锁主导，同样无滑步信用。
        var lockDominated = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(900, slideEligible: true, slideMs: 400, positionLockMs: 1_200));
        Assert.False(lockDominated.Allowed);
        Assert.Equal(MotionCastBlockReason.PositionLock, lockDominated.BlockReason);
        Assert.Equal(1_200, lockDominated.RequiredStillMs);
        Assert.False(lockDominated.UsedSlideCredit);
        Assert.Equal(0, lockDominated.CreditedMs);
        Assert.Equal(900, lockDominated.AllowedCastLimitMs);

        // 引导/读条后额外锁定同样不享受滑步信用，且诊断字段与无信用评估一致。
        var channel = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(1_300, slideEligible: true, slideMs: 400, channelMs: 1_000));
        Assert.False(channel.Allowed);
        Assert.Equal(MotionCastBlockReason.Channel, channel.BlockReason);
        Assert.False(channel.UsedSlideCredit);
        Assert.Equal(0, channel.CreditedMs);
        Assert.Equal(900, channel.AllowedCastLimitMs);

        var postLock = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(900, slideEligible: true, slideMs: 400, postCastPositionLockMs: 400));
        Assert.False(postLock.Allowed);
        Assert.Equal(1_300, postLock.RequiredStillMs);
        Assert.False(postLock.UsedSlideCredit);
        Assert.Equal(0, postLock.CreditedMs);
        Assert.Equal(900, postLock.AllowedCastLimitMs);

        // 普通瞬发不因驻留拟合失败自动被封（仍受硬危险/停手约束）。
        var instant = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(0, slideEligible: false, slideMs: 0));
        Assert.True(instant.Allowed);
    }

    [Fact]
    public void NetSlack800ms_IsNotLoosenedBy400msSlideCredit_AndIsDeductedOnce()
    {
        // 判定还剩 3000ms，净路径 9y、速度 6y/s、必等 250ms、退出预算 450ms：纯驻留 = 3000-1500-250-450 = 800ms。
        MotionConstraintContext Context(long exitMs, long snapshotCushionMs) => new()
        {
            SampledAtMs = 0L,
            DeadlineAtMs = 3_000L,
            ValidatedPathYalms = 9f,
            EffectiveSpeedYps = 6f,
            MandatoryWaitMs = 250,
            ExitMarginMs = exitMs,
            SnapshotCushionMs = snapshotCushionMs,
            LegacyMaxCastTimeMs = 2_550
        };

        var fastRtt = MotionConstraintBudget.Compute(Context(exitMs: 70, snapshotCushionMs: 450));
        var slowRtt = MotionConstraintBudget.Compute(Context(exitMs: 200, snapshotCushionMs: 450));

        Assert.True(fastRtt.IsKnown);
        Assert.Equal(800, fastRtt.MaxStationaryMs);
        Assert.Equal(1_500, fastRtt.TravelMs);
        Assert.Equal(250, fastRtt.WaitMs);
        Assert.Equal(450, fastRtt.ExitMarginMs);
        Assert.Equal(800, fastRtt.NetSlackMs);

        // 快照缓冲 450ms 主导：RTT 70ms → 200ms 被遮蔽，两次都只扣一次退出预算，不重复相加。
        Assert.Equal(800, slowRtt.MaxStationaryMs);
        Assert.Equal(800, slowRtt.NetSlackMs);

        // 即便能滑步 400ms，1300ms 读条需要 900ms 纯驻留，放不下（800ms 净余量）。
        var tooLong = MotionConstraintBudget.EvaluateCast(in fastRtt, Cast(1_300, slideEligible: true, slideMs: 400));
        Assert.False(tooLong.Allowed);
        Assert.Equal(900, tooLong.RequiredStillMs);
        Assert.Equal(800, tooLong.AvailableStillMs);

        // 同一算例能放下的较短读条应恰好放行。
        var shortCast = MotionConstraintBudget.EvaluateCast(in fastRtt, Cast(500, slideEligible: true, slideMs: 400));
        Assert.True(shortCast.Allowed);

        // 已求解的净 slack 直接输入时不得再扣行程/等待/退出。
        var netInput = new MotionConstraintContext
        {
            SampledAtMs = 0L,
            DeadlineAtMs = 800L,
            DeadlineIsNetSlack = true,
            ValidatedPathYalms = 9f,
            EffectiveSpeedYps = 6f,
            MandatoryWaitMs = 250,
            ExitMarginMs = 450,
            SnapshotCushionMs = 450,
            LegacyMaxCastTimeMs = 2_550
        };
        var netSnapshot = MotionConstraintBudget.Compute(in netInput);
        Assert.Equal(800, netSnapshot.MaxStationaryMs);
        Assert.Equal(0, netSnapshot.TravelMs);
        Assert.Equal(0, netSnapshot.WaitMs);
        Assert.Equal(0, netSnapshot.ExitMarginMs);
    }

    [Fact]
    public void KnownHorizon2900ms_Allows3200Slidecast_ButNever3200PositionLockChannelOrLegacyTenChiJin()
    {
        var context = new MotionConstraintContext
        {
            SampledAtMs = 0L,
            DeadlineAtMs = null,
            IsIndefiniteSoftPreference = true,
            SafeDwellHereMs = 2_900,
            LegacyMaxCastTimeMs = 2_900
        };
        var snapshot = MotionConstraintBudget.Compute(in context);
        Assert.True(snapshot.IsKnown);
        Assert.Equal(2_900, snapshot.MaxStationaryMs);
        Assert.Equal(2_900, snapshot.MaxCastTimeMs);

        // 2900ms 纯驻留 + 400ms 滑步可放行 3200ms 可滑步读条（必要静止 2800ms）。
        var slidecast = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(3_200, slideEligible: true, slideMs: 400));
        Assert.True(slidecast.Allowed);
        Assert.True(slidecast.UsedSlideCredit);

        // 同一动作若不允许滑步，或改为 3200ms 位置锁/引导（天地人定身语义），都不可放行。
        var noCredit = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(3_200, slideEligible: false, slideMs: 400));
        Assert.False(noCredit.Allowed);
        Assert.Equal(MotionCastBlockReason.StationaryWindow, noCredit.BlockReason);

        var positionLock = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(3_200, slideEligible: true, slideMs: 400, positionLockMs: 3_200));
        Assert.False(positionLock.Allowed);
        Assert.Equal(MotionCastBlockReason.PositionLock, positionLock.BlockReason);

        var channel = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(3_200, slideEligible: true, slideMs: 400, channelMs: 3_200));
        Assert.False(channel.Allowed);
        Assert.Equal(MotionCastBlockReason.Channel, channel.BlockReason);

        // 旧帧仅旧字段（无纯驻留预算）：不得因滑步信用放宽 3200ms 读条/定身。
        var legacyOnly = MotionConstraintBudget.FromLegacy(2_900, holdCasts: false);
        var legacy3200 = MotionConstraintBudget.EvaluateCast(in legacyOnly, Cast(3_200, slideEligible: true, slideMs: 400));
        Assert.False(legacy3200.Allowed);
        Assert.False(legacy3200.UsedSlideCredit);
        Assert.True(legacy3200.UsedLegacyGate);
        Assert.Equal(MotionCastBlockReason.LegacyLimit, legacy3200.BlockReason);

        // 驻留未知（仅旧字段 0）：不获批新读条、不补滑步。
        var unknown = MotionConstraintBudget.FromLegacy(0, holdCasts: false);
        var unknown1300 = MotionConstraintBudget.EvaluateCast(in unknown, Cast(1_300, slideEligible: true, slideMs: 400));
        Assert.False(unknown1300.Allowed);
        Assert.Equal(MotionCastBlockReason.UnknownSafety, unknown1300.BlockReason);
        Assert.Equal(0, unknown1300.CreditedMs);
    }

    [Fact]
    public void UnknownSpeedNoSolutionUnreachableEscapeAndHardDanger_RestoreConservativeFallback()
    {
        MotionConstraintContext Base() => new()
        {
            SampledAtMs = 0L,
            DeadlineAtMs = 3_000L,
            ValidatedPathYalms = 9f,
            EffectiveSpeedYps = 6f,
            MandatoryWaitMs = 250,
            ExitMarginMs = 450,
            SnapshotCushionMs = 450,
            LegacyMaxCastTimeMs = 2_550
        };

        // 未知速度：不计算行程/滑步，恢复旧保守上限 2550ms；3200ms 读条仍被拒。
        var unknownSpeed = MotionConstraintBudget.Compute(Base() with { EffectiveSpeedYps = 0f });
        Assert.False(unknownSpeed.IsKnown);
        Assert.True(unknownSpeed.IsConservativeFallback);
        Assert.Null(unknownSpeed.MaxStationaryMs);
        Assert.Equal(2_550, unknownSpeed.MaxCastTimeMs);
        var unknownCast = MotionConstraintBudget.EvaluateCast(in unknownSpeed, Cast(3_200, slideEligible: true, slideMs: 400));
        Assert.False(unknownCast.Allowed);
        Assert.False(unknownCast.UsedSlideCredit);
        Assert.Equal(MotionCastBlockReason.LegacyLimit, unknownCast.BlockReason);

        // 无解/不可达/已触发逃生/硬危险：一律 0 驻留、0 读条上限，不批新读条。
        foreach (var blocked in new[]
                 {
                     Base() with { NoSolution = true },
                     Base() with { Unreachable = true },
                     Base() with { TriggeredEscape = true },
                     Base() with { HasHardDanger = true },
                     Base() with { ActionLocked = true },
                     Base() with { HoldCasts = true },
                     Base() with { SafeDwellHereMs = -1 }
                 })
        {
            var snapshot = MotionConstraintBudget.Compute(in blocked);
            Assert.True(snapshot.IsHardBlocked || snapshot.HoldCasts);
            Assert.Equal(0, snapshot.MaxStationaryMs);
            Assert.Equal(0, snapshot.MaxCastTimeMs);
            var decision = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(1_000, slideEligible: true, slideMs: 400));
            Assert.False(decision.Allowed);
            Assert.Equal(0, decision.CreditedMs);
        }

        // 无期限软偏好：不制造硬截止；无安全驻留时未知不补滑步，也不凭未知扩大许可。
        var soft = MotionConstraintBudget.Compute(new MotionConstraintContext
        {
            SampledAtMs = 0L,
            IsIndefiniteSoftPreference = true,
            LegacyMaxCastTimeMs = null
        });
        Assert.False(soft.IsHardBlocked);
        Assert.Null(soft.MaxStationaryMs);
        Assert.False(soft.MaxCastTimeMs.HasValue);
        var softInstant = MotionConstraintBudget.EvaluateCast(in soft, Cast(0, slideEligible: false, slideMs: 0));
        Assert.True(softInstant.Allowed);
        var softCast = MotionConstraintBudget.EvaluateCast(in soft, Cast(1_300, slideEligible: true, slideMs: 400));
        Assert.True(softCast.Allowed);
        Assert.False(softCast.UsedSlideCredit);
    }

    // ── 2) 适配器与提交门同源：800ms 净余量、2900ms 天地人、位置锁 ──

    [Fact]
    public void AdapterAndSubmissionGate_ShareSameOriginBudget_For800msNetMargin()
    {
        var result = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            Tier = SolveTier.L0Analytic,
            TimeUntilMandatoryMoveSec = 2.55f,
            SlackToDeadlineSec = 0.8f,
            EarliestThreatSec = 3.0f,
            PathLengthYalms = 9f
        };
        var output = MechanicsSolverHintsAdapter.Convert(
            in result,
            MechanicsSolverHintsContext.Create(SampledAtMs) with { EffectiveMoveSpeedYalmsPerSec = 6f });

        // 旧字段保留保守值 2550ms；同源纯驻留是扣除行程/必等/退出后的 800ms。
        Assert.Equal(2_550, output.WorldHints.MaxCastTimeMs);
        Assert.Equal(800, output.WorldHints.MaxStationaryMs);
        Assert.False(output.HoldCasts);

        var gate = new CastSubmissionGate(
            holdCasts: output.HoldCasts,
            maxCastTimeMs: output.WorldHints.MaxCastTimeMs,
            diagnostics: null,
            atMs: SampledAtMs,
            forceCancelCast: false,
            slackToDeadlineSec: 2.55f,
            maxStationaryMs: output.WorldHints.MaxStationaryMs,
            startDelayMs: 0,
            externalHardCapMs: null,
            measuredMoving: false);
        var key = new ActionCatalogKey("b08.hardcast");

        // 1300ms 读条即使可滑步 400ms 仍需 900ms > 800ms：提交门拒绝。
        Assert.True(gate.Blocks(ActionKind.Gcd, 1_300, key, 0));
        // 500ms 读条在 800ms 净余量内：提交门放行。
        Assert.False(gate.Blocks(ActionKind.Gcd, 500, key, 0));
        // 瞬发不受驻留预算影响。
        Assert.False(gate.Blocks(ActionKind.Gcd, 0, key, 0));
    }

    [Fact]
    public void AdapterAndSubmissionGate_2900msDwell_NoCreditForPositionLockAndOldFrameStaysConservative()
    {
        var stay = new SolverResult
        {
            NeedsMove = false,
            PlanNeedsMove = false,
            TimeUntilMandatoryMoveSec = float.PositiveInfinity,
            Tier = SolveTier.L0Stay
        };
        var output = MechanicsSolverHintsAdapter.Convert(
            in stay,
            MechanicsSolverHintsContext.Create(SampledAtMs) with { ExpectedSafeDwellAtCurrentMs = 2_900 });
        Assert.Equal(2_900, output.WorldHints.MaxStationaryMs);
        Assert.Equal(2_900, output.WorldHints.MaxCastTimeMs);
        Assert.False(output.HoldCasts);

        var gate = new CastSubmissionGate(
            holdCasts: output.HoldCasts,
            maxCastTimeMs: output.WorldHints.MaxCastTimeMs,
            diagnostics: null,
            atMs: SampledAtMs,
            forceCancelCast: false,
            slackToDeadlineSec: 2.9f,
            maxStationaryMs: output.WorldHints.MaxStationaryMs,
            startDelayMs: 0,
            externalHardCapMs: null,
            measuredMoving: false);
        var key = new ActionCatalogKey("b08.next-cast");

        // 可滑步的 3200ms 读条：2900ms 纯驻留 + 450ms 滑步信用可放行。
        Assert.False(gate.Blocks(ActionKind.Gcd, 3_200, key, 150u));
        // 位置锁定技能（Chimatsuri 3.67s）不享受滑步信用，3200ms+ 定身被拒。
        Assert.True(gate.Blocks(ActionKind.Gcd, 3_670, key, 4243u));

        // 旧帧（无同源纯驻留预算，只能读旧字段 2900ms）：3200ms 读条保持拒绝，旧字段不被全局放宽。
        var oldFrameGate = new CastSubmissionGate(
            holdCasts: false,
            maxCastTimeMs: 2_900,
            diagnostics: null,
            atMs: SampledAtMs,
            forceCancelCast: false,
            slackToDeadlineSec: 2.9f);
        Assert.True(oldFrameGate.Blocks(ActionKind.Gcd, 3_200, key, 150u));
    }

    // ── 3) 实测移动与起步锁存：到期不放行真实移动、瞬发不被拦、暂停/手操/撤销立即解除 ──

    [Fact]
    public void MeasuredMovementStillBlocksHardcastsAfterLatchExpiry_WhileInstantPasses()
    {
        var snapshot = MotionConstraintBudget.FromStationary(2_900, 0, externalHardCapMs: null, holdCasts: false, hardBlocked: false);
        var hardcast = MotionConstraintBudget.EvaluateCast(in snapshot, Cast(1_300, slideEligible: true, slideMs: 450));
        Assert.True(hardcast.Allowed);

        // 起步锁存到期后不再 HoldCasts，但实测仍在移动：提交门必须继续拦截读条，瞬发照常放行。
        var movingGate = new CastSubmissionGate(
            holdCasts: false,
            maxCastTimeMs: 2_900,
            diagnostics: null,
            atMs: SampledAtMs,
            forceCancelCast: false,
            slackToDeadlineSec: 2.9f,
            maxStationaryMs: 2_900,
            startDelayMs: 0,
            externalHardCapMs: null,
            measuredMoving: true);
        var key = new ActionCatalogKey("b08.moving");
        Assert.True(movingGate.Blocks(ActionKind.Gcd, 1_300, key, 150u));
        Assert.False(movingGate.Blocks(ActionKind.Gcd, 0, key, 150u));
    }

    [Fact]
    public void StartLatch_OneShotAt800ms_799DoesNotRefresh_800And801DoNotRearmSameSignal()
    {
        var latch = new MovementStartLatch();
        Assert.True(latch.Evaluate(1000, active: true, starvationRising: true, movementRequestActive: true, requestKey: 7, sessionKey: 1, targetKey: 2, manualTakeover: false, arrivedAndReleased: false));
        Assert.True(latch.IsActive);
        Assert.Equal(1_800, latch.DeadlineMs);

        // 同一请求在 0/400/799ms 连续被观察：保持原期限，不续期。
        Assert.True(latch.Evaluate(1400, true, true, true, 7, 1, 2, false, false));
        Assert.True(latch.Evaluate(1799, true, true, true, 7, 1, 2, false, false));
        Assert.Equal(1_800, latch.DeadlineMs);
        Assert.Equal(1, latch.ArmCount);

        // 800ms 到期：解除且同一持续信号不再重新武装；801ms 仍保持解除。
        Assert.False(latch.Evaluate(1800, true, true, true, 7, 1, 2, false, false));
        Assert.False(latch.IsActive);
        Assert.Equal(MovementStartLatchRelease.Expired, latch.ReleaseReason);
        Assert.False(latch.Evaluate(1801, true, true, true, 7, 1, 2, false, false));
        Assert.Equal(1, latch.ArmCount);

        // 饥饿解除后再次触发（或新请求）才允许重新建立一次上限。
        Assert.False(latch.Evaluate(1802, true, starvationRising: false, movementRequestActive: true, requestKey: 7, sessionKey: 1, targetKey: 2, manualTakeover: false, arrivedAndReleased: false));
        Assert.True(latch.Evaluate(1803, true, true, true, 7, 1, 2, false, false));
        Assert.Equal(2_603, latch.DeadlineMs);
        Assert.Equal(2, latch.ArmCount);
    }

    [Fact]
    public void StartLatch_EarlyRelease_180msArrival_ManualTakeover_Pause_RequestRevoked_GenerationChange()
    {
        MovementStartLatch Armed()
        {
            var latch = new MovementStartLatch();
            Assert.True(latch.Evaluate(1000, true, true, true, 7, 1, 2, false, false));
            return latch;
        }

        // 180ms 到达且驱动释放：立即解除，不等剩余 620ms。
        var arrived = Armed();
        Assert.False(arrived.Evaluate(1180, true, true, movementRequestActive: true, requestKey: 7, sessionKey: 1, targetKey: 2, manualTakeover: false, arrivedAndReleased: true));
        Assert.False(arrived.IsActive);
        Assert.Equal(MovementStartLatchRelease.ArrivedAndReleased, arrived.ReleaseReason);
        Assert.Equal(1, arrived.EarlyReleaseCount);

        // P11 手动接管：立即让权并清除；真实移动仍由实测速度在提交门拦截。
        var manual = Armed();
        Assert.False(manual.Evaluate(1100, true, true, true, 7, 1, 2, manualTakeover: true, arrivedAndReleased: false));
        Assert.False(manual.IsActive);
        Assert.Equal(MovementStartLatchRelease.ManualTakeover, manual.ReleaseReason);

        // 暂停/停止/停手：执行不活跃立即解除。
        var paused = Armed();
        Assert.False(paused.Evaluate(1100, active: false, true, true, 7, 1, 2, false, false));
        Assert.False(paused.IsActive);
        Assert.Equal(MovementStartLatchRelease.Inactive, paused.ReleaseReason);

        // 请求撤销/目标失效：立即解除。
        var revoked = Armed();
        Assert.False(revoked.Evaluate(1100, true, true, movementRequestActive: false, requestKey: 0, sessionKey: 1, targetKey: 2, false, false));
        Assert.False(revoked.IsActive);
        Assert.Equal(MovementStartLatchRelease.RequestRevoked, revoked.ReleaseReason);

        // 换代或目标切换：立即解除且不继承旧期限。
        var generation = Armed();
        Assert.False(generation.Evaluate(1100, true, true, true, 7, sessionKey: 2, targetKey: 2, false, false));
        Assert.False(generation.IsActive);
        Assert.Equal(MovementStartLatchRelease.GenerationOrTargetChanged, generation.ReleaseReason);

        var targetChanged = Armed();
        Assert.False(targetChanged.Evaluate(1100, true, true, true, 7, 1, targetKey: 3, false, false));
        Assert.False(targetChanged.IsActive);
        Assert.Equal(MovementStartLatchRelease.GenerationOrTargetChanged, targetChanged.ReleaseReason);
    }

    // ── 4) 异步结果保鲜：150/151ms 过期安全回退、连续两秒行走持续刷新 ──

    [Fact]
    public void SyncRealtimeGuard_150msAllowed_151msStaleFallback_AndOldSampleIsNotRenewed()
    {
        var guard = new SyncRealtimeGuard();
        var plan = BuildWalkPlan(sampledAtMs: 1_000);
        Assert.True(guard.AdoptSyncPlan(plan, currentEpoch: 1));

        RealtimeGuardDecision Evaluate(long ageMs)
        {
            var input = new RealtimeGuardInput
            {
                CurrentEpoch = 1,
                SampledAtMs = 1_000 + ageMs,
                NowSec = 0.1f + (ageMs * 0.001f),
                SelfPositionXZ = Vector2.Zero,
                SelfFacingRad = 0f,
                MoveSpeedYalmsPerSec = 6f,
                LatencyBudget = LatencyBudgetModel.Default,
                WalkableDomain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 50f)),
                Goal = GoalSpec.None(),
                SkipReflexSolve = true
            };
            return guard.Evaluate(in input, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        }

        // 原输入时刻 150ms 内仍可跟踪已承诺轨迹。
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, Evaluate(150).Reason);
        // 超过 150ms（151ms）安全回退，且旧采样未被续命。
        var stale = Evaluate(151);
        Assert.Equal(RealtimeGuardReason.PlanStaleFallback, stale.Reason);
        Assert.False(guard.TryGetActivePlan(out _));
        // 下一帧仍不能沿用旧采样重新跟踪。
        var next = Evaluate(152);
        Assert.NotEqual(RealtimeGuardReason.TrackingCommittedPlan, next.Reason);
        Assert.False(guard.TryGetActivePlan(out _));
    }

    [Fact]
    public void AsyncRefresh_ContinuousTwoSecondWalk_WithoutJobEvents_KeepsFreshAsyncResults()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = true;
        using var dispatcher = new MechanicsSolveDispatcher(config, new StopwatchComputeClock());
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 8f, startSec: 2.0f, endSec: 8.0f)
        ];

        void Step(int index, bool assertFresh)
        {
            var nowSec = index * 0.1f;
            var player = SolverPlayerState.Standing(new Vector2(-0.6f * index, 0f), 6f);
            var inDanger = (-0.6f * index) < 8.2f;
            var sampledAtMs = 1_000L + (index * 100L);
            var before = dispatcher.GetStats().CompletedSolveCount;
            _ = dispatcher.SolveFrame(
                in domain,
                in arena,
                hazards,
                GoalSpec.None(),
                in player,
                nowSec,
                sampledAtMs: sampledAtMs,
                selfVelocityXZ: new Vector2(-6f, 0f),
                selfFacingRad: 0f,
                allies: ReadOnlySpan<TacticalAllyPose>.Empty,
                playerInDangerHint: inDanger,
                turretModeEnabled: false);
            Assert.True(
                SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > before, millisecondsTimeout: 3_000),
                $"Background solver did not refresh at frame {index} (no job preference events were supplied).");

            if (!assertFresh)
                return;

            // 同一采样瞬间再评估一次：消费本帧后台产出的新结果，证明连续行走期间每帧都有新鲜异步结果可用，
            // 而非依赖职业偏好/事件更新或沿用旧采样。
            var beforeSecond = dispatcher.GetStats().CompletedSolveCount;
            _ = dispatcher.SolveFrame(
                in domain,
                in arena,
                hazards,
                GoalSpec.None(),
                in player,
                nowSec,
                sampledAtMs: sampledAtMs,
                selfVelocityXZ: new Vector2(-6f, 0f),
                selfFacingRad: 0f,
                allies: ReadOnlySpan<TacticalAllyPose>.Empty,
                playerInDangerHint: inDanger,
                turretModeEnabled: false);
            var stats = dispatcher.GetStats();
            Assert.True(
                stats.SolveMode == MechanicsSolveMode.AsyncCommitted,
                $"frame={index} mode={stats.SolveMode} guard={stats.LastGuardReason} fallbacks={stats.GuardFallbackCount} completed={stats.CompletedSolveCount} resultMove={stats.LastResult.NeedsMove} slack={stats.LastResult.SlackToDeadlineSec:F2} tier={stats.LastResult.Tier}");
            Assert.NotEqual(RealtimeGuardReason.PlanStaleFallback, stats.LastGuardReason);
            Assert.NotEqual(RealtimeGuardReason.TrackingDeviationFallback, stats.LastGuardReason);
            // 等待本次再评估提交的尾随异步快照完成，避免下一帧的 CompletedSolveCount 增量误计入上一帧快照导致陈旧回退竞态。
            Assert.True(
                SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > beforeSecond, millisecondsTimeout: 3_000),
                $"Trailing background solve did not complete at frame {index}.");
        }

        // 预热两帧，排除启动期异步首帧回退。
        Step(0, assertFresh: false);
        Step(1, assertFresh: false);
        var warmupFallbacks = dispatcher.GetStats().GuardFallbackCount;

        // 连续 2 秒（20 帧）持续行走：没有职业偏好/事件更新，仍按输入新鲜度周期刷新异步结果，不因无职业事件误过期。
        for (var i = 2; i <= 20; i++)
            Step(i, assertFresh: true);

        var final = dispatcher.GetStats();
        Assert.True(final.CompletedSolveCount > 20, $"Expected continuous async refreshes, got {final.CompletedSolveCount}.");
        Assert.Equal(warmupFallbacks, final.GuardFallbackCount);
    }

    [Fact]
    public void HoldCastsAndZeroStationary_AllowTrueInstantGcdAndOgcd_WhileBlockingLocksChannelsAndHardcasts()
    {
        var gate = new CastSubmissionGate(
            holdCasts: true,
            maxCastTimeMs: 0L,
            diagnostics: null,
            atMs: SampledAtMs,
            forceCancelCast: false,
            slackToDeadlineSec: 0f,
            maxStationaryMs: 0L,
            startDelayMs: 0L,
            externalHardCapMs: null,
            measuredMoving: false);

        var instantGcd = new ActionCatalogKey("test.instant-gcd");
        var instantOgcd = new ActionCatalogKey("test.instant-ogcd");
        var hardcast = new ActionCatalogKey("test.hardcast");
        var jump = new ActionCatalogKey("drg.jump");
        var tcj = new ActionCatalogKey("nin.tcj");
        var meditate = new ActionCatalogKey("sam.meditate");
        var poa = new ActionCatalogKey("pld.poa");
        var flamethrower = new ActionCatalogKey("mch.flamethrower");

        // 真瞬发 GCD/oGCD 不受 HoldCasts / MaxStationaryMs=0 / ForceCancelCast 拦截。
        Assert.False(gate.Blocks(ActionKind.Gcd, 0L, instantGcd, 150u));
        Assert.False(gate.Blocks(ActionKind.Ogcd, 0L, instantOgcd, 151u));
        var cancelGate = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: 0L, forceCancelCast: true, maxStationaryMs: 0L);
        Assert.False(cancelGate.Blocks(ActionKind.Gcd, 0L, instantGcd, 150u));
        Assert.False(cancelGate.Blocks(ActionKind.Ogcd, 0L, instantOgcd, 151u));

        // 读条、位置锁（DRG Jump）、引导（天地人/默想/武装戍卫/火焰喷射器）仍被拦截。
        Assert.True(gate.Blocks(ActionKind.Gcd, 1_300L, hardcast, 152u));
        Assert.True(gate.Blocks(ActionKind.Ogcd, 0L, jump, 92u));
        Assert.True(gate.Blocks(ActionKind.Ogcd, 0L, tcj, 7403u));
        Assert.True(gate.Blocks(ActionKind.Ogcd, 0L, meditate, 7497u));
        Assert.True(gate.Blocks(ActionKind.Ogcd, 0L, poa, 7385u));
        Assert.True(gate.Blocks(ActionKind.Ogcd, 0L, flamethrower, 7418u));

        // 有 2900ms 驻留时：天地人（3200ms 引导）与默想（3000ms 引导）因引导时长不足被拒。
        var dwellGate = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: 2_900L, maxStationaryMs: 2_900L);
        Assert.True(dwellGate.TryPreviewBlock(ActionKind.Ogcd, 0L, 7403u, out var tcjReason));
        Assert.Equal(MotionCastBlockReason.Channel, tcjReason);
        Assert.True(dwellGate.TryPreviewBlock(ActionKind.Ogcd, 0L, 7497u, out var medReason));
        Assert.Equal(MotionCastBlockReason.Channel, medReason);
    }

    [Fact]
    public void SafeDwellWithoutNetDeadline_DeductsEvacuationTravelAndBlocksWhenInsufficient()
    {
        var evacResult = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = false,
            Tier = SolveTier.L0Analytic,
            TimeUntilMandatoryMoveSec = float.PositiveInfinity,
            PathLengthYalms = 6f, // 6y / 6y/s = 1000ms 撤离耗时
            RequiredMoveDistanceYalms = 6f
        };
        var sufficient = MechanicsSolverHintsAdapter.Convert(
            in evacResult,
            MechanicsSolverHintsContext.Create(SampledAtMs) with
            {
                EffectiveMoveSpeedYalmsPerSec = 6f,
                ExpectedSafeDwellAtCurrentMs = 2_000
            });
        // 静态安全停留 2000ms - 撤离耗时 1000ms = 1000ms 纯驻留预算。
        Assert.Equal(1_000L, sufficient.WorldHints.MaxStationaryMs);
        Assert.Equal(1_000L, sufficient.WorldHints.MaxCastTimeMs);

        // 撤离耗时（2000ms）>= 静态安全停留（1800ms）：判定为已不安全（0），绝不返回 null（未知）。
        var longerEvac = evacResult with { PathLengthYalms = 12f, RequiredMoveDistanceYalms = 12f };
        var insufficient = MechanicsSolverHintsAdapter.Convert(
            in longerEvac,
            MechanicsSolverHintsContext.Create(SampledAtMs) with
            {
                EffectiveMoveSpeedYalmsPerSec = 6f,
                ExpectedSafeDwellAtCurrentMs = 1_800
            });
        Assert.Equal(0L, insufficient.WorldHints.MaxStationaryMs);
        Assert.Equal(0L, insufficient.WorldHints.MaxCastTimeMs);
    }

    [Fact]
    public void NonPositiveEffectiveStationary_NeverAllowsShortSlidecast_WhileTrueInstantStillPasses()
    {
        var shortSlideQuery = Cast(castMs: 300, slideEligible: true, slideMs: 450);
        var instantQuery = Cast(castMs: 0, slideEligible: false, slideMs: 0);

        // (1) MaxStationaryMs == 0：0 < CastTimeMs <= VerifiedSlideMs 绝不可借滑步信用通过。
        var zeroStationary = MotionConstraintBudget.FromStationary(0L, startDelayMs: 0L, externalHardCapMs: null, holdCasts: false, hardBlocked: false);
        var zeroDecision = MotionConstraintBudget.EvaluateCast(in zeroStationary, in shortSlideQuery);
        Assert.False(zeroDecision.Allowed);
        Assert.Equal(MotionCastBlockReason.StationaryWindow, zeroDecision.BlockReason);
        Assert.False(zeroDecision.UsedSlideCredit);
        Assert.Equal(0L, zeroDecision.CreditedMs);
        Assert.Equal(0L, zeroDecision.AllowedCastLimitMs);
        Assert.Equal(300L, zeroDecision.RequiredStillMs);
        Assert.True(MotionConstraintBudget.EvaluateCast(in zeroStationary, in instantQuery).Allowed);

        // (2) StartDelayMs == MaxStationaryMs 与 StartDelayMs > MaxStationaryMs：扣除起手等待后可用为 0，同样拒绝短读条。
        var equalDelay = MotionConstraintBudget.FromStationary(500L, startDelayMs: 500L, externalHardCapMs: null, holdCasts: false, hardBlocked: false);
        var equalDecision = MotionConstraintBudget.EvaluateCast(in equalDelay, in shortSlideQuery);
        Assert.False(equalDecision.Allowed);
        Assert.Equal(MotionCastBlockReason.StationaryWindow, equalDecision.BlockReason);
        Assert.False(equalDecision.UsedSlideCredit);
        Assert.Equal(0L, equalDecision.CreditedMs);
        Assert.Equal(0L, equalDecision.AllowedCastLimitMs);

        var greaterDelay = MotionConstraintBudget.FromStationary(500L, startDelayMs: 650L, externalHardCapMs: null, holdCasts: false, hardBlocked: false);
        var greaterDecision = MotionConstraintBudget.EvaluateCast(in greaterDelay, in shortSlideQuery);
        Assert.False(greaterDecision.Allowed);
        Assert.Equal(MotionCastBlockReason.StationaryWindow, greaterDecision.BlockReason);
        Assert.False(greaterDecision.UsedSlideCredit);
        Assert.Equal(0L, greaterDecision.CreditedMs);
        Assert.Equal(0L, greaterDecision.AllowedCastLimitMs);

        // (3) ExternalHardCapMs <= 0（0 与负数）：有效可用上限为 0，不得凭滑步信用突破外部硬上限。
        foreach (var hardCap in new[] { 0L, -50L })
        {
            var capped = MotionConstraintBudget.FromStationary(1_200L, startDelayMs: 0L, externalHardCapMs: hardCap, holdCasts: false, hardBlocked: false);
            var cappedDecision = MotionConstraintBudget.EvaluateCast(in capped, in shortSlideQuery);
            Assert.False(cappedDecision.Allowed);
            Assert.Equal(MotionCastBlockReason.ExternalCap, cappedDecision.BlockReason);
            Assert.False(cappedDecision.UsedSlideCredit);
            Assert.Equal(0L, cappedDecision.CreditedMs);
            Assert.Equal(0L, cappedDecision.AllowedCastLimitMs);
            Assert.True(MotionConstraintBudget.EvaluateCast(in capped, in instantQuery).Allowed);
        }
    }

    [Fact]
    public void LocksAndChannel_NeverReceiveSlideCredit_AndMatchUncreditedEvaluationExactly()
    {
        // 可用纯驻留 1000ms：若错误授予 400ms 滑步信用，1200ms 读条 + 500ms 锁/引导会被误判为 800ms <= 1000ms 放行。
        var snapshot = MotionConstraintBudget.FromStationary(1_000L, startDelayMs: 0L, externalHardCapMs: null, holdCasts: false, hardBlocked: false);

        MotionConstraintCastQuery[] lockedQueries =
        [
            Cast(1_200, slideEligible: true, slideMs: 400, positionLockMs: 500),
            Cast(1_200, slideEligible: true, slideMs: 400, channelMs: 500),
            Cast(700, slideEligible: true, slideMs: 400, postCastPositionLockMs: 200),
            Cast(900, slideEligible: true, slideMs: 400, postCastPositionLockMs: 200)
        ];

        foreach (var query in lockedQueries)
        {
            var withSlideFlag = MotionConstraintBudget.EvaluateCast(in snapshot, in query);
            var uncredited = MotionConstraintBudget.EvaluateCast(in snapshot, query with { SlidecastEligible = false, VerifiedSlideMs = 0L });

            Assert.False(withSlideFlag.UsedSlideCredit);
            Assert.Equal(0L, withSlideFlag.CreditedMs);
            Assert.Equal(1_000L, withSlideFlag.AllowedCastLimitMs);
            Assert.Equal(uncredited, withSlideFlag);
        }
    }

    [Fact]
    public void ExtremeLongInputs_SaturateWithoutOverflowWraparound()
    {
        // 1) Compute(DeadlineIsNetSlack=true)：deadlineAtMs - SampledAtMs 正负两端饱和不回绕。
        var underflowNet = MotionConstraintBudget.Compute(new MotionConstraintContext
        {
            SampledAtMs = 50_000L,
            DeadlineAtMs = long.MinValue + 10_000L,
            DeadlineIsNetSlack = true
        });
        Assert.True(underflowNet.HoldCasts);
        Assert.Equal(long.MinValue, underflowNet.NetSlackMs);
        Assert.Equal(0L, underflowNet.MaxStationaryMs);

        var overflowNet = MotionConstraintBudget.Compute(new MotionConstraintContext
        {
            SampledAtMs = -50_000L,
            DeadlineAtMs = long.MaxValue - 10_000L,
            DeadlineIsNetSlack = true
        });
        Assert.False(overflowNet.HoldCasts);
        Assert.Equal(long.MaxValue, overflowNet.NetSlackMs);
        Assert.Equal(long.MaxValue, overflowNet.MaxStationaryMs);

        // 2) Compute(常规路径)：极大负截止 / 极大等待余量 / float.MaxValue 路径耗时均饱和不翻转符号。
        var underflowFull = MotionConstraintBudget.Compute(new MotionConstraintContext
        {
            SampledAtMs = 10_000L,
            DeadlineAtMs = long.MinValue + 1_000L,
            ValidatedPathYalms = float.MaxValue,
            EffectiveSpeedYps = 0.2f,
            MandatoryWaitMs = long.MaxValue,
            ExitMarginMs = long.MaxValue
        });
        Assert.True(underflowFull.HoldCasts);
        Assert.Equal(600_000L, underflowFull.TravelMs);
        Assert.Equal(long.MinValue, underflowFull.NetSlackMs);
        Assert.Equal(0L, underflowFull.MaxStationaryMs);

        // 3) EvaluateCast：castTime + postLock 与 effectiveAvailable + credit 接近 long.MaxValue 时饱和不回绕为负数或 0。
        var maxSnapshot = MotionConstraintBudget.FromStationary(long.MaxValue, startDelayMs: 0L, externalHardCapMs: null, holdCasts: false, hardBlocked: false);
        var maxSlideCast = MotionConstraintBudget.EvaluateCast(in maxSnapshot, Cast(1_500L, slideEligible: true, slideMs: 450L));
        Assert.True(maxSlideCast.Allowed);
        Assert.Equal(long.MaxValue, maxSlideCast.AllowedCastLimitMs);

        var finiteSnapshot = MotionConstraintBudget.FromStationary(2_500L, startDelayMs: 0L, externalHardCapMs: null, holdCasts: false, hardBlocked: false);
        var hugePostLock = MotionConstraintBudget.EvaluateCast(
            in finiteSnapshot,
            Cast(long.MaxValue - 100L, slideEligible: false, slideMs: 0L, postCastPositionLockMs: 500L));
        Assert.False(hugePostLock.Allowed);
        Assert.Equal(MotionCastBlockReason.StationaryWindow, hugePostLock.BlockReason);
        Assert.Equal(long.MaxValue, hugePostLock.RequiredStillMs);
    }

    // ── 辅助 ──

    private static MotionConstraintSnapshot Stationary(long stationaryMs, long startDelayMs, long? legacyMs)
        => MotionConstraintBudget.FromStationary(stationaryMs, startDelayMs, externalHardCapMs: null, holdCasts: false, hardBlocked: false) with
        {
            LegacyMaxCastTimeMs = legacyMs
        };

    private static MotionConstraintCastQuery Cast(
        long castMs,
        bool slideEligible,
        long slideMs,
        long positionLockMs = 0,
        long channelMs = 0,
        long postCastPositionLockMs = 0) => new()
    {
        CastTimeMs = castMs,
        SlidecastEligible = slideEligible,
        VerifiedSlideMs = slideMs,
        PositionLockMs = positionLockMs,
        ChannelMs = channelMs,
        PostCastPositionLockMs = postCastPositionLockMs
    };

    private static CommittedTrajectoryPlan BuildWalkPlan(long sampledAtMs)
    {
        var plan = new CommittedTrajectoryPlan
        {
            SegmentCount = 1,
            TargetPointXZ = Vector2.Zero,
            NextWaypointXZ = Vector2.Zero,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Tier = SolveTier.L0Analytic,
            Epoch = 1,
            Generation = 1,
            InputSampledAtMs = sampledAtMs,
            IsValid = true,
            SolvedAtSec = 0f,
            CommitAtSec = 0f,
            TimeUntilMandatoryMoveSec = 10f,
            SlackToDeadlineSec = 10f,
            EarliestThreatSec = 10f,
            PathLengthYalms = 0f,
            EstimatedTravelSec = 0f,
            RequiredMoveDistanceYalms = 0f
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = Vector2.Zero,
            ArriveAtSec = 1f,
            DepartAtSec = 0f,
            MoveMode = TrajectoryMoveMode.Run,
            StageIndex = 0,
            DeadlineSec = 10f,
            SlackSec = 10f,
            StartY = 0f,
            EndY = 0f
        };
        return plan;
    }
}

using CsCheck;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// MotionConstraintBudget 同源运动约束属性测试：
/// 覆盖预算收紧与读条/锁定负载增大的单调性、未知安全时长保守回退（零滑步信用且不越过旧上限）、
/// 位置锁/引导/读条后锁对滑步信用的隔离性，以及 Compute -> FromStationary 重建与提交门收紧一致性。
/// </summary>
public sealed class MotionConstraintPropertyTests
{
    private const string DefaultSeed = "000000000031";
    private const long MaxClockMs = 10_000_000L;

    private static string ResolveSeed(string fallback) =>
        Environment.GetEnvironmentVariable("AE4_CSCHECK_SEED") is { Length: > 0 } env ? env : fallback;

    [Fact]
    public void EvaluateCast_MonotonicWhenTighteningStationaryBudgetOrIncreasingActionDemands()
    {
        var gen = Gen.Select(
            BuildContextGen(),
            BuildQueryGen(),
            Gen.Long[0L, 4_000L],
            Gen.Long[0L, 4_000L],
            Gen.Long[0L, 2_500L],
            Gen.Long[0L, 1_500L]);

        gen.Sample((ctx, query, budgetCutMs, capMs, extraDemandMs, slideCutMs) =>
        {
            var snap = MotionConstraintBudget.Compute(in ctx);
            var baseDecision = MotionConstraintBudget.EvaluateCast(in snap, in query);

            // 1. 增加起手等待、延长读条、增加位置锁/引导/读条后锁、削减滑步信用或取消滑步资格，均不得把 Allowed 从 false 翻转为 true。
            if (!baseDecision.Allowed)
            {
                var heavierCast = query with { CastTimeMs = query.CastTimeMs + extraDemandMs };
                Assert.False(MotionConstraintBudget.EvaluateCast(in snap, in heavierCast).Allowed);

                var heavierPosLock = query with { PositionLockMs = query.PositionLockMs + extraDemandMs };
                Assert.False(MotionConstraintBudget.EvaluateCast(in snap, in heavierPosLock).Allowed);

                var heavierChannel = query with { ChannelMs = query.ChannelMs + extraDemandMs };
                Assert.False(MotionConstraintBudget.EvaluateCast(in snap, in heavierChannel).Allowed);

                var heavierPostLock = query with { PostCastPositionLockMs = query.PostCastPositionLockMs + extraDemandMs };
                Assert.False(MotionConstraintBudget.EvaluateCast(in snap, in heavierPostLock).Allowed);

                var tighterSlide = query with
                {
                    VerifiedSlideMs = Math.Max(0L, query.VerifiedSlideMs - slideCutMs)
                };
                Assert.False(MotionConstraintBudget.EvaluateCast(in snap, in tighterSlide).Allowed);

                var disabledSlide = query with { SlidecastEligible = false };
                Assert.False(MotionConstraintBudget.EvaluateCast(in snap, in disabledSlide).Allowed);

                var delayedCtx = ctx with { StartDelayMs = ctx.StartDelayMs + extraDemandMs };
                var delayedSnap = MotionConstraintBudget.Compute(in delayedCtx);
                Assert.False(MotionConstraintBudget.EvaluateCast(in delayedSnap, in query).Allowed);

                var tighterCap = ctx.ExternalHardCapMs is { } existingCap
                    ? Math.Min(existingCap, capMs)
                    : capMs;
                var cappedCtx = ctx with { ExternalHardCapMs = tighterCap };
                var cappedSnap = MotionConstraintBudget.Compute(in cappedCtx);
                Assert.False(MotionConstraintBudget.EvaluateCast(in cappedSnap, in query).Allowed);

                var holdCtx = ctx with { HoldCasts = true };
                Assert.False(MotionConstraintBudget.EvaluateCast(MotionConstraintBudget.Compute(in holdCtx), in query).Allowed);
            }

            // 2. FromStationary 直接收紧 MaxStationaryMs / ExternalHardCapMs 或增大 StartDelayMs 时同样严格单调。
            var stationaryBase = snap.MaxStationaryMs ?? 2_500L;
            var sLoose = MotionConstraintBudget.FromStationary(
                maxStationaryMs: stationaryBase + budgetCutMs,
                startDelayMs: ctx.StartDelayMs,
                externalHardCapMs: ctx.ExternalHardCapMs,
                holdCasts: snap.HoldCasts,
                hardBlocked: snap.IsHardBlocked);
            var sTight = MotionConstraintBudget.FromStationary(
                maxStationaryMs: stationaryBase,
                startDelayMs: ctx.StartDelayMs + extraDemandMs,
                externalHardCapMs: ctx.ExternalHardCapMs is { } eCap ? Math.Min(eCap, capMs) : capMs,
                holdCasts: snap.HoldCasts,
                hardBlocked: snap.IsHardBlocked);

            var looseDec = MotionConstraintBudget.EvaluateCast(in sLoose, in query);
            var tightDec = MotionConstraintBudget.EvaluateCast(in sTight, in query);
            if (!looseDec.Allowed)
                Assert.False(tightDec.Allowed);
        }, seed: ResolveSeed(DefaultSeed), iter: 250, time: -1, threads: 1);
    }

    [Fact]
    public void UnknownSafetyConservatism_NeverGrantsSlideCreditOrExceedsLegacyMaxCastTime()
    {
        var legacyGen = Gen.OneOf(
            Gen.Const((long?)0L),
            Gen.Long[1L, 5_000L].Select(v => (long?)v),
            Gen.Const((long?)null));

        var unknownModeGen = Gen.Int[0, 2];

        var gen = Gen.Select(
            unknownModeGen,
            Gen.Long[0L, MaxClockMs - 100_000L],
            Gen.Long[100L, 15_000L],
            legacyGen,
            Gen.OneOf(Gen.Const((long?)null), Gen.Long[0L, 5_000L].Select(v => (long?)v)),
            Gen.Long[0L, 1_000L],
            Gen.Bool,
            BuildQueryGen());

        gen.Sample((mode, sampledAt, horizonDelta, legacyCap, externalCap, startDelay, isSoft, query) =>
        {
            MotionConstraintSnapshot snap = mode switch
            {
                0 => MotionConstraintBudget.FromLegacy(legacyCap, holdCasts: false, hardBlocked: false),
                1 => MotionConstraintBudget.Compute(new MotionConstraintContext
                {
                    // 无硬截止（或无限期软偏好）且 SafeDwellHereMs == 0（未知安全驻留）
                    SampledAtMs = sampledAt,
                    DeadlineAtMs = isSoft ? sampledAt + horizonDelta : null,
                    IsIndefiniteSoftPreference = isSoft,
                    SafeDwellHereMs = 0,
                    LegacyMaxCastTimeMs = legacyCap,
                    ExternalHardCapMs = externalCap,
                    StartDelayMs = startDelay
                }),
                _ => MotionConstraintBudget.Compute(new MotionConstraintContext
                {
                    // 有硬截止但有效移速未知（<= 0.1f）
                    SampledAtMs = sampledAt,
                    DeadlineAtMs = sampledAt + horizonDelta,
                    DeadlineIsNetSlack = false,
                    ValidatedPathYalms = 8f,
                    EffectiveSpeedYps = 0f,
                    SafeDwellHereMs = 0,
                    LegacyMaxCastTimeMs = legacyCap,
                    ExternalHardCapMs = externalCap,
                    StartDelayMs = startDelay
                })
            };

            Assert.False(snap.IsKnown);
            Assert.True(snap.IsConservativeFallback);

            if (legacyCap is { } expectedLegacy)
            {
                Assert.True(snap.MaxCastTimeMs.HasValue);
                Assert.True(snap.MaxCastTimeMs!.Value <= expectedLegacy);
            }

            var decision = MotionConstraintBudget.EvaluateCast(in snap, in query);
            Assert.False(decision.HasKnownStationaryBudget);
            Assert.False(decision.UsedSlideCredit);
            Assert.Equal(0L, decision.CreditedMs);

            var isTrueInstant = query.CastTimeMs <= 0L
                && query.PositionLockMs <= 0L
                && query.ChannelMs <= 0L
                && query.PostCastPositionLockMs <= 0L;

            if (!isTrueInstant && legacyCap is { } capVal)
            {
                if (capVal <= 0L)
                {
                    Assert.False(decision.Allowed);
                    Assert.Equal(MotionCastBlockReason.UnknownSafety, decision.BlockReason);
                }
                else if (decision.Allowed)
                {
                    Assert.True(query.CastTimeMs <= capVal);
                    Assert.True(query.PositionLockMs <= capVal);
                    Assert.True(query.ChannelMs <= capVal);
                    Assert.True(decision.RequiredStillMs <= capVal);
                    Assert.True(decision.AllowedCastLimitMs <= capVal);
                }
            }
        }, seed: ResolveSeed("000000000032"), iter: 250, time: -1, threads: 1);
    }

    [Fact]
    public void LockAndChannelIsolation_ChangingVerifiedSlideMsNeverAltersAllowed()
    {
        var lockKindGen = Gen.Int[0, 2]; // 0 = PositionLock, 1 = Channel, 2 = PostCastPositionLock

        var gen = Gen.Select(
            BuildContextGen(),
            lockKindGen,
            Gen.Long[0L, 4_000L],
            Gen.Long[1L, 4_000L],
            Gen.Long[0L, 2_000L],
            Gen.Long[0L, 2_000L],
            Gen.Bool);

        gen.Sample((ctx, lockKind, castTime, lockDuration, slideA, slideB, rawSlideFlag) =>
        {
            var snap = MotionConstraintBudget.Compute(in ctx);

            // 1. 宿主提交门契约（ExecutionWindowGates 口径：PositionLockMs > 0 或 ChannelMs > 0 时 SlidecastEligible=false；
            //    PostCastPositionLockMs > 0 时即使 SlidecastEligible=true 读条后锁也完全遮蔽滑步抵扣）：
            MotionConstraintCastQuery hostStyleQuery = lockKind switch
            {
                0 => new MotionConstraintCastQuery
                {
                    CastTimeMs = castTime,
                    PositionLockMs = lockDuration,
                    SlidecastEligible = false,
                    VerifiedSlideMs = slideA
                },
                1 => new MotionConstraintCastQuery
                {
                    CastTimeMs = castTime,
                    ChannelMs = lockDuration,
                    SlidecastEligible = false,
                    VerifiedSlideMs = slideA
                },
                _ => new MotionConstraintCastQuery
                {
                    CastTimeMs = castTime,
                    PostCastPositionLockMs = lockDuration,
                    SlidecastEligible = rawSlideFlag,
                    VerifiedSlideMs = slideA
                }
            };

            var hostStyleOther = hostStyleQuery with { VerifiedSlideMs = slideB };
            var decA = MotionConstraintBudget.EvaluateCast(in snap, in hostStyleQuery);
            var decB = MotionConstraintBudget.EvaluateCast(in snap, in hostStyleOther);
            Assert.Equal(decA.Allowed, decB.Allowed);
            Assert.Equal(decA.BlockReason, decB.BlockReason);
            Assert.Equal(decA.RequiredStillMs, decB.RequiredStillMs);

            // 2. 直接调用纯库且强制传 SlidecastEligible = true：
            //    全时段定身/引导（PositionLockMs >= CastTimeMs 或 ChannelMs >= CastTimeMs）及任意 PostCastPositionLockMs > 0 时，
            //    VerifiedSlideMs 的任意变化均绝不改变 Allowed 与 RequiredStillMs。
            var fullLockDur = Math.Max(castTime, lockDuration);
            MotionConstraintCastQuery rawFullLockQuery = lockKind switch
            {
                0 => new MotionConstraintCastQuery
                {
                    CastTimeMs = castTime,
                    PositionLockMs = fullLockDur,
                    SlidecastEligible = true,
                    VerifiedSlideMs = slideA
                },
                1 => new MotionConstraintCastQuery
                {
                    CastTimeMs = castTime,
                    ChannelMs = fullLockDur,
                    SlidecastEligible = true,
                    VerifiedSlideMs = slideA
                },
                _ => new MotionConstraintCastQuery
                {
                    CastTimeMs = castTime,
                    PostCastPositionLockMs = lockDuration,
                    SlidecastEligible = true,
                    VerifiedSlideMs = slideA
                }
            };

            var rawFullLockOther = rawFullLockQuery with { VerifiedSlideMs = slideB };
            var rawDecA = MotionConstraintBudget.EvaluateCast(in snap, in rawFullLockQuery);
            var rawDecB = MotionConstraintBudget.EvaluateCast(in snap, in rawFullLockOther);
            Assert.Equal(rawDecA.Allowed, rawDecB.Allowed);
            Assert.Equal(rawDecA.BlockReason, rawDecB.BlockReason);
            Assert.Equal(rawDecA.RequiredStillMs, rawDecB.RequiredStillMs);
        }, seed: ResolveSeed("000000000033"), iter: 250, time: -1, threads: 1);
    }

    [Fact]
    public void ComputeToFromStationary_ExactReconstructionTighteningRefinementAndSingleNetSlackDeduction()
    {
        var gen = Gen.Select(
            BuildContextGen(),
            BuildQueryGen(),
            Gen.Long[0L, 1_500L],
            Gen.Long[0L, 1_500L],
            Gen.Long[0L, 3_000L],
            Gen.Bool,
            Gen.Bool);

        gen.Sample((ctx, query, stationaryShrink, extraDelay, tighterCapVal, extraHold, extraHardBlock) =>
        {
            var snap = MotionConstraintBudget.Compute(in ctx);

            // 真瞬发且零锁/零引导动作在任意快照下均保持放行（完整禁动由 ActionsSuppressed 单独门控）
            var instantDecision = MotionConstraintBudget.EvaluateCast(in snap, default);
            Assert.True(instantDecision.Allowed);
            Assert.Equal(MotionCastBlockReason.None, instantDecision.BlockReason);

            if (snap.IsKnown && snap.MaxStationaryMs is { } maxStat)
            {
                // 1. 等参重建完全一致
                var reconstructed = MotionConstraintBudget.FromStationary(
                    maxStationaryMs: maxStat,
                    startDelayMs: snap.StartDelayMs,
                    externalHardCapMs: snap.ExternalHardCapMs,
                    holdCasts: snap.HoldCasts,
                    hardBlocked: snap.IsHardBlocked);

                var origDec = MotionConstraintBudget.EvaluateCast(in snap, in query);
                var reconDec = MotionConstraintBudget.EvaluateCast(in reconstructed, in query);
                Assert.Equal(origDec, reconDec);

                // 2. 提交门二次收紧（更小纯驻留、更大起手延迟、更紧外部硬上限或附加停手/硬阻塞）绝不扩大许可
                var refinedCap = snap.ExternalHardCapMs is { } curCap
                    ? Math.Min(curCap, tighterCapVal)
                    : tighterCapVal;
                var refined = MotionConstraintBudget.FromStationary(
                    maxStationaryMs: Math.Max(0L, maxStat - stationaryShrink),
                    startDelayMs: snap.StartDelayMs + extraDelay,
                    externalHardCapMs: refinedCap,
                    holdCasts: snap.HoldCasts || extraHold,
                    hardBlocked: snap.IsHardBlocked || extraHardBlock);

                var refinedDec = MotionConstraintBudget.EvaluateCast(in refined, in query);
                if (refinedDec.Allowed)
                    Assert.True(origDec.Allowed);
            }

            // 3. 已求解净余量 DeadlineIsNetSlack=true 不重复扣除行程/等待/退出，且快照缓冲与退出余量只取 max 扣一次
            if (!snap.IsHardBlocked && snap.IsKnown && snap.HasKnownDeadline && !ctx.DeadlineIsNetSlack)
            {
                var netCtx = ctx with
                {
                    DeadlineAtMs = ctx.SampledAtMs + snap.NetSlackMs,
                    DeadlineIsNetSlack = true,
                    ValidatedPathYalms = ctx.ValidatedPathYalms + 20f,
                    MandatoryWaitMs = ctx.MandatoryWaitMs + 1_500L,
                    ExitMarginMs = ctx.ExitMarginMs + 900L,
                    SnapshotCushionMs = ctx.SnapshotCushionMs + 900L
                };
                var netSnap = MotionConstraintBudget.Compute(in netCtx);
                Assert.Equal(snap.NetSlackMs, netSnap.NetSlackMs);
                Assert.Equal(snap.MaxStationaryMs, netSnap.MaxStationaryMs);
                Assert.Equal(snap.AvailableStationaryMs, netSnap.AvailableStationaryMs);
                Assert.Equal(0L, netSnap.TravelMs);
                Assert.Equal(0L, netSnap.WaitMs);
                Assert.Equal(0L, netSnap.ExitMarginMs);
                Assert.Equal(
                    MotionConstraintBudget.EvaluateCast(in snap, in query),
                    MotionConstraintBudget.EvaluateCast(in netSnap, in query));
            }
        }, seed: ResolveSeed("000000000034"), iter: 250, time: -1, threads: 1);
    }

    private static Gen<MotionConstraintContext> BuildContextGen()
    {
        var nullableCapGen = Gen.OneOf(
            Gen.Const((long?)null),
            Gen.Const((long?)0L),
            Gen.Long[100L, 6_000L].Select(v => (long?)v));

        var deadlineOffsetGen = Gen.OneOf(
            Gen.Const((long?)null),
            Gen.Long[-1_000L, 12_000L].Select(v => (long?)v));

        var speedGen = Gen.OneOf(
            Gen.Const(0f),
            Gen.Const(6.0f),
            Gen.Float[0.5f, 12.0f]);

        var safeDwellGen = Gen.OneOf(
            Gen.Const(-1),
            Gen.Const(0),
            Gen.Int[100, 8_000]);

        var flagsByteGen = Gen.Byte[0, 63];

        return Gen.Select(
            Gen.Long[0L, MaxClockMs - 100_000L],
            deadlineOffsetGen,
            Gen.Bool,
            Gen.Select(Gen.Float[0f, 30f], speedGen, Gen.Float[0f, 1.5f]),
            Gen.Select(Gen.Long[0L, 1_500L], Gen.Long[0L, 800L], Gen.Long[0L, 800L], Gen.Long[0L, 1_200L]),
            safeDwellGen,
            Gen.Select(nullableCapGen, nullableCapGen),
            flagsByteGen,
            (sampledAt, deadlineDelta, isNetSlack, kinematics, margins, safeDwell, caps, flags) =>
            {
                // 降低硬阻塞随机占比（仅在低概率位命中时开启），让大部分样本深入测试纯驻留/滑步/旧回退数值分支
                var hardFlag = (flags & 0b11_1111) == 0b10_1010;
                return new MotionConstraintContext
                {
                    SampledAtMs = sampledAt,
                    DeadlineAtMs = deadlineDelta.HasValue ? sampledAt + deadlineDelta.Value : null,
                    DeadlineIsNetSlack = isNetSlack,
                    ValidatedPathYalms = kinematics.Item1,
                    EffectiveSpeedYps = kinematics.Item2,
                    ArrivalDeadbandYalms = kinematics.Item3,
                    MandatoryWaitMs = margins.Item1,
                    ExitMarginMs = margins.Item2,
                    SnapshotCushionMs = margins.Item3,
                    StartDelayMs = margins.Item4,
                    SafeDwellHereMs = safeDwell,
                    LegacyMaxCastTimeMs = caps.Item1,
                    ExternalHardCapMs = caps.Item2,
                    IsIndefiniteSoftPreference = (flags & 1) != 0,
                    HoldCasts = (flags & 0b11_0000) == 0b11_0000,
                    TriggeredEscape = hardFlag,
                    NoSolution = (flags & 0b11_1111) == 0b01_0101,
                    Unreachable = false,
                    HasHardDanger = false,
                    ActionLocked = false
                };
            });
    }

    private static Gen<MotionConstraintCastQuery> BuildQueryGen()
    {
        var msGen = Gen.OneOf(Gen.Const(0L), Gen.Long[100L, 3_500L]);
        var optLockGen = Gen.OneOf(Gen.Const(0L), Gen.Const(0L), Gen.Long[100L, 3_200L]);

        return Gen.Select(
            msGen,
            Gen.Bool,
            Gen.OneOf(Gen.Const(0L), Gen.Const(400L), Gen.Long[50L, 800L]),
            optLockGen,
            optLockGen,
            optLockGen,
            (castMs, slideEligible, slideMs, posLock, channel, postLock) => new MotionConstraintCastQuery
            {
                CastTimeMs = castMs,
                SlidecastEligible = slideEligible,
                VerifiedSlideMs = slideMs,
                PositionLockMs = posLock,
                ChannelMs = channel,
                PostCastPositionLockMs = postLock
            });
    }
}

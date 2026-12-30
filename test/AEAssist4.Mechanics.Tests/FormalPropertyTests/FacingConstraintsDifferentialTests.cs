using CsCheck;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// EffectiveFacingConstraints 与离散化角度/时间暴力参考预言机的差分属性测试：
/// 覆盖 ±π 跨缝回绕、同观测键宽窄同心弧去重与不延展、异观测键/无身份保留、锁向冲突无解以及动作转向角半宽不确定度。
/// </summary>
public sealed class FacingConstraintsDifferentialTests
{
    private const string DefaultSeed = "000000000001";

    private static string ResolveSeed(string fallback) =>
        Environment.GetEnvironmentVariable("AE4_CSCHECK_SEED") is { Length: > 0 } env ? env : fallback;

    private readonly record struct RawFacingScenario(
        float SampledAtSec,
        LatencyBudgetModel Budget,
        FacingArcObservation[] Arcs,
        FacingLockObservation[] Locks,
        FacingActionPreview Preview);

    [Fact]
    public void Evaluate_MatchesDiscretizedBruteForceOracleAcrossWrapAroundKeysLocksAndHalfWidth()
    {
        var scenarioGen = BuildScenarioGen();
        scenarioGen.Sample(scenario =>
        {
            var snapshot = BuildSealedSnapshot(in scenario);
            Assert.False(snapshot.HasUnresolvedInput);

            var result = snapshot.Evaluate(scenario.Preview);
            Assert.NotEqual(FacingGateVerdict.Unknown, result.Verdict);

            var wStart = (double)scenario.Preview.StartSec;
            var wEnd = Math.Max((double)scenario.Preview.EndSec, wStart + 0.001d);
            var sampleTimes = BuildOracleSampleTimes(in scenario, wStart, wEnd);

            if (result.Verdict == FacingGateVerdict.Safe)
            {
                var bearingAngles = BuildBearingSampleAngles(in scenario);
                foreach (var t in sampleTimes)
                {
                    foreach (var theta in bearingAngles)
                    {
                        Assert.False(
                            IsStrictlyForbiddenByRawOracle(in scenario, t, theta, marginRad: 1.5e-3),
                            $"Safe verdict violated raw constraint at t={t:F6}, theta={theta:F6}, bearing={scenario.Preview.TargetBearingRad:F6}, half={scenario.Preview.AngularHalfWidthRad:F6}; {DescribeScenario(in scenario)}");
                    }
                }
            }
            else if (result.Verdict == FacingGateVerdict.NoSafeArc)
            {
                Assert.NotEqual(FacingConstraintReasonMask.None, result.BlockingReasons);
                Assert.InRange(result.BlockedAtSec, (float)wStart - 5e-3f, (float)wEnd + 5e-3f);

                var circleAngles = BuildFullCircleProbeAngles(in scenario);
                var foundUnsolvableSlice = false;
                foreach (var t in sampleTimes)
                {
                    var anySafeAngleAtT = false;
                    foreach (var theta in circleAngles)
                    {
                        if (!IsViolatingOrNearBoundaryByRawOracle(in scenario, t, theta, marginRad: 1.5e-3))
                        {
                            anySafeAngleAtT = true;
                            break;
                        }
                    }

                    if (!anySafeAngleAtT)
                    {
                        foundUnsolvableSlice = true;
                        break;
                    }
                }

                Assert.True(
                    foundUnsolvableSlice,
                    $"NoSafeArc verdict emitted when discretized oracle found safe angle across every time slice; {DescribeScenario(in scenario)}");
            }
            else if (result.Verdict == FacingGateVerdict.Forbidden)
            {
                Assert.NotEqual(FacingConstraintReasonMask.None, result.BlockingReasons);
                Assert.InRange(result.BlockedAtSec, (float)wStart - 5e-3f, (float)wEnd + 5e-3f);

                var bearingAngles = BuildBearingSampleAngles(in scenario);
                var sawBearingViolation = false;
                foreach (var t in sampleTimes)
                {
                    foreach (var theta in bearingAngles)
                    {
                        if (IsViolatingOrNearBoundaryByRawOracle(in scenario, t, theta, marginRad: 1.5e-3))
                        {
                            sawBearingViolation = true;
                            break;
                        }
                    }

                    if (sawBearingViolation)
                        break;
                }

                Assert.True(sawBearingViolation, "Forbidden verdict emitted when entire bearing cone stayed strictly clear of all raw constraints.");
            }
        }, seed: ResolveSeed(DefaultSeed), iter: 150, time: -1, threads: 1);
    }

    [Fact]
    public void WrapAroundRotationInvariance_RotatingAllAnglesAcrossPiSeamPreservesVerdictAndReasons()
    {
        var gen = Gen.Select(
            BuildScenarioGen(),
            Gen.Float[-MathF.Tau * 2f, MathF.Tau * 2f]);

        gen.Sample((scenario, deltaRad) =>
        {
            // 过滤掉恰好贴在 1e-4 弧度浮点切片边界上的退化样本，避免旋转后跨过 epsilon 阈值翻转。
            if (IsNearAngularBoundary(in scenario, thresholdRad: 2e-3))
                return;

            var baseSnapshot = BuildSealedSnapshot(in scenario);
            var baseResult = baseSnapshot.Evaluate(scenario.Preview);

            var rotatedArcs = new FacingArcObservation[scenario.Arcs.Length];
            for (var i = 0; i < scenario.Arcs.Length; i++)
            {
                var a = scenario.Arcs[i];
                rotatedArcs[i] = new FacingArcObservation
                {
                    CenterAngleRad = a.CenterAngleRad + deltaRad,
                    HalfAngleRad = a.HalfAngleRad,
                    ActivateAtSec = a.ActivateAtSec,
                    ExpireAtSec = a.ExpireAtSec,
                    IsReturnStun = a.IsReturnStun,
                    Reason = a.Reason,
                    ObservationKey = a.ObservationKey
                };
            }

            var rotatedLocks = new FacingLockObservation[scenario.Locks.Length];
            for (var i = 0; i < scenario.Locks.Length; i++)
            {
                var l = scenario.Locks[i];
                rotatedLocks[i] = new FacingLockObservation
                {
                    RequiredFacingRad = l.RequiredFacingRad + deltaRad,
                    ToleranceRad = l.ToleranceRad,
                    StartSec = l.StartSec,
                    EndSec = l.EndSec,
                    Reason = l.Reason,
                    ObservationKey = l.ObservationKey
                };
            }

            var rotatedPreview = new FacingActionPreview
            {
                TurnKind = scenario.Preview.TurnKind,
                TargetBearingRad = scenario.Preview.TargetBearingRad + deltaRad,
                AngularHalfWidthRad = scenario.Preview.AngularHalfWidthRad,
                StartSec = scenario.Preview.StartSec,
                EndSec = scenario.Preview.EndSec,
                DirectionKnown = scenario.Preview.DirectionKnown,
                IsGroundTarget = scenario.Preview.IsGroundTarget
            };

            var rotatedScenario = new RawFacingScenario(
                scenario.SampledAtSec,
                scenario.Budget,
                rotatedArcs,
                rotatedLocks,
                rotatedPreview);

            var rotatedSnapshot = BuildSealedSnapshot(in rotatedScenario);
            var rotatedResult = rotatedSnapshot.Evaluate(rotatedPreview);

            Assert.True(
                baseResult.Verdict == rotatedResult.Verdict,
                $"Rotation delta={deltaRad:F4} changed {baseResult.Verdict} -> {rotatedResult.Verdict}; {DescribeScenario(in scenario)}");
            Assert.Equal(baseResult.BlockingReasons, rotatedResult.BlockingReasons);
            if (baseResult.IsBlocked)
                Assert.Equal(baseResult.BlockedAtSec, rotatedResult.BlockedAtSec, 1e-3f);
        }, seed: ResolveSeed("000000000002"), iter: 130, time: -1, threads: 1);
    }

    [Fact]
    public void ConcentricWideAndNarrowArcs_SameKeyDeduplicatesWithoutExtendingWideWindow_DistinctKeysRetainCounts()
    {
        var gen = Gen.Select(
            Gen.Float[-MathF.PI * 1.5f, MathF.PI * 1.5f],
            Gen.Float[0.15f, 0.70f],
            Gen.Float[0.95f, 2.20f],
            Gen.Float[10f, 5000f],
            Gen.Float[0f, 150f],
            Gen.Bool);

        gen.Sample((center, narrowHalf, wideHalf, baseSec, rttMs, returnStun) =>
        {
            var budget = new LatencyBudgetModel(rttMs, hasRttSample: true);
            var preLock = budget.ComputeFacingPreLockSec(returnStun);

            // 窄弧持续 [base+1, base+6]，宽弧仅持续 [base+2.5, base+3.5]
            var narrow = new FacingArcObservation
            {
                CenterAngleRad = center,
                HalfAngleRad = narrowHalf,
                ActivateAtSec = baseSec + 1.0f,
                ExpireAtSec = baseSec + 6.0f,
                IsReturnStun = returnStun,
                Reason = FacingConstraintReason.Gaze,
                ObservationKey = 0xABCD_0001UL
            };
            var wideSameKey = new FacingArcObservation
            {
                CenterAngleRad = center,
                HalfAngleRad = wideHalf,
                ActivateAtSec = baseSec + 2.5f,
                ExpireAtSec = baseSec + 3.5f,
                IsReturnStun = returnStun,
                Reason = FacingConstraintReason.Gaze,
                ObservationKey = 0xABCD_0001UL
            };
            var wideDistinctKey = new FacingArcObservation
            {
                CenterAngleRad = center,
                HalfAngleRad = wideHalf,
                ActivateAtSec = baseSec + 2.5f,
                ExpireAtSec = baseSec + 3.5f,
                IsReturnStun = returnStun,
                Reason = FacingConstraintReason.NonEyeSameDirection,
                ObservationKey = 0xABCD_0002UL
            };

            var sameSnap = new FacingConstraintSnapshot();
            sameSnap.Begin(baseSec);
            Assert.True(sameSnap.TryAddArc(in narrow));
            Assert.True(sameSnap.TryAddArc(in wideSameKey));
            sameSnap.Seal(budget);

            var distinctSnap = new FacingConstraintSnapshot();
            distinctSnap.Begin(baseSec);
            Assert.True(distinctSnap.TryAddArc(in narrow));
            Assert.True(distinctSnap.TryAddArc(in wideDistinctKey));
            distinctSnap.Seal(budget);

            // 同观测键每个有效弧切片 ObservationCount 恒为 1，且重叠时刻在中心方向只命中 1 条去重切片（异观测键命中 2 条）。
            for (var i = 0; i < sameSnap.EffectiveArcs.Length; i++)
                Assert.Equal(1, sameSnap.EffectiveArcs[i].ObservationCount);
            var overlapMid = baseSec + 3.0f;
            var sameActiveOverlap = CountActiveArcObservationsCovering(sameSnap, overlapMid, center);
            var distinctActiveOverlap = CountActiveArcObservationsCovering(distinctSnap, overlapMid, center);
            Assert.Equal(1, sameActiveOverlap);
            Assert.Equal(2, distinctActiveOverlap);

            // 在宽弧已过期但窄弧仍生效的窗口 [base+4.2, base+5.2]，介于 (narrowHalf, wideHalf) 中点的朝向必须放行（宽弧未延展）。
            var midAngle = center + ((narrowHalf + wideHalf) * 0.5f);
            var afterWidePreview = new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                DirectionKnown = true,
                TargetBearingRad = midAngle,
                AngularHalfWidthRad = (wideHalf - narrowHalf) * 0.2f,
                StartSec = baseSec + 4.2f,
                EndSec = baseSec + 5.0f
            };
            Assert.Equal(FacingGateVerdict.Safe, sameSnap.Evaluate(in afterWidePreview).Verdict);
            Assert.Equal(FacingGateVerdict.Safe, distinctSnap.Evaluate(in afterWidePreview).Verdict);

            // 在宽弧提前锁向生效窗内，同一朝向必须被判定为 Forbidden。
            var insideWidePreview = new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                DirectionKnown = true,
                TargetBearingRad = midAngle,
                AngularHalfWidthRad = 0.01f,
                StartSec = (baseSec + 2.5f - preLock) + 0.05f,
                EndSec = baseSec + 3.2f
            };
            var sameBlocked = sameSnap.Evaluate(in insideWidePreview);
            var distinctBlocked = distinctSnap.Evaluate(in insideWidePreview);
            Assert.Equal(FacingGateVerdict.Forbidden, sameBlocked.Verdict);
            Assert.Equal(FacingGateVerdict.Forbidden, distinctBlocked.Verdict);
            Assert.Equal(FacingConstraintReasonMask.Gaze, sameBlocked.BlockingReasons);
            Assert.Equal(FacingConstraintReasonMask.Gaze | FacingConstraintReasonMask.NonEyeSameDirection, distinctBlocked.BlockingReasons);
        }, seed: ResolveSeed("000000000003"), iter: 120, time: -1, threads: 1);
    }

    [Fact]
    public void ConflictingLocksAndIncreasingAngularHalfWidth_YieldNoSafeArcAndMonotoneBlocking()
    {
        var gen = Gen.Select(
            Gen.Float[-MathF.Tau, MathF.Tau],
            Gen.Float[0.10f, 0.80f],
            Gen.Float[0.10f, 0.80f],
            Gen.Float[0.15f, 1.20f],
            Gen.Bool,
            Gen.Float[0f, 0.60f],
            Gen.Float[0f, 0.80f]);

        gen.Sample((baseAngle, tol1, tol2, extraGap, sameKey, halfSmall, halfDelta) =>
        {
            // 构造两个允许锥完全不相交的必保持朝向（中心角差 = tol1 + tol2 + extraGap，且不超过 2π - (tol1 + tol2 + 0.1)）
            var maxSep = MathF.PI;
            var neededSep = tol1 + tol2 + 0.08f;
            if (neededSep < maxSep - 0.05f)
            {
                var sep = Math.Clamp(tol1 + tol2 + extraGap, neededSep, maxSep);
                var lockA = new FacingLockObservation
                {
                    RequiredFacingRad = baseAngle,
                    ToleranceRad = tol1,
                    StartSec = 5.0f,
                    EndSec = 8.0f,
                    Reason = FacingConstraintReason.ThinIce,
                    ObservationKey = sameKey ? 42UL : 42UL
                };
                var lockB = new FacingLockObservation
                {
                    RequiredFacingRad = baseAngle + sep,
                    ToleranceRad = tol2,
                    StartSec = 6.0f,
                    EndSec = 9.0f,
                    Reason = FacingConstraintReason.ForcedMove,
                    ObservationKey = sameKey ? 42UL : 99UL
                };

                var conflictSnap = new FacingConstraintSnapshot();
                conflictSnap.Begin(4.0f);
                Assert.True(conflictSnap.TryAddLock(in lockA));
                Assert.True(conflictSnap.TryAddLock(in lockB));
                conflictSnap.Seal();

                var overlapQuery = new FacingActionPreview
                {
                    TurnKind = FacingActionTurnKind.TargetFacing,
                    DirectionKnown = true,
                    TargetBearingRad = baseAngle,
                    AngularHalfWidthRad = 0f,
                    StartSec = 5.5f,
                    EndSec = 6.5f
                };
                var conflictVerdict = conflictSnap.Evaluate(in overlapQuery);
                Assert.Equal(FacingGateVerdict.NoSafeArc, conflictVerdict.Verdict);
                Assert.Equal(
                    FacingConstraintReasonMask.ThinIce | FacingConstraintReasonMask.ForcedMove,
                    conflictVerdict.BlockingReasons);
            }

            // 单锁 + 单禁弧下，扩大动作转向角半宽 AngularHalfWidthRad 满足单调性：Forbidden 绝不因扩大半宽变 Safe。
            var monoSnap = new FacingConstraintSnapshot();
            monoSnap.Begin(1.0f);
            monoSnap.TryAddLock(new FacingLockObservation
            {
                RequiredFacingRad = baseAngle,
                ToleranceRad = MathF.Max(0.35f, tol1),
                StartSec = 1.0f,
                EndSec = 5.0f,
                Reason = FacingConstraintReason.ExplicitLock,
                ObservationKey = 7UL
            });
            monoSnap.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = baseAngle + MathF.PI,
                HalfAngleRad = 0.8f,
                ActivateAtSec = 2.0f,
                ExpireAtSec = 5.0f,
                Reason = FacingConstraintReason.Gaze,
                ObservationKey = 8UL
            });
            monoSnap.Seal();

            var narrowPreview = new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                DirectionKnown = true,
                TargetBearingRad = baseAngle + 0.15f,
                AngularHalfWidthRad = halfSmall,
                StartSec = 2.2f,
                EndSec = 3.0f
            };
            var widePreview = new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                DirectionKnown = true,
                TargetBearingRad = narrowPreview.TargetBearingRad,
                AngularHalfWidthRad = halfSmall + halfDelta,
                StartSec = 2.2f,
                EndSec = 3.0f
            };

            var narrowRes = monoSnap.Evaluate(in narrowPreview);
            var wideRes = monoSnap.Evaluate(in widePreview);
            if (narrowRes.Verdict == FacingGateVerdict.Forbidden)
                Assert.Equal(FacingGateVerdict.Forbidden, wideRes.Verdict);
            if (wideRes.Verdict == FacingGateVerdict.Safe)
                Assert.Equal(FacingGateVerdict.Safe, narrowRes.Verdict);
        }, seed: ResolveSeed("000000000004"), iter: 130, time: -1, threads: 1);
    }

    [Theory]
    [InlineData(-2.90f)]
    [InlineData(2.90f)]
    [InlineData(3.2857f)]
    public void UnidentifiedWrapAroundArc_BlocksBothSidesOfPiSeamAndDetectsFullCircleNoSafeArc(float wrappedCenterRad)
    {
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(sampledAtSec: 10f, available: true);
        Assert.True(snapshot.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = wrappedCenterRad,
            HalfAngleRad = 0.65f,
            ActivateAtSec = 11f,
            ExpireAtSec = 15f,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 0UL
        }));
        snapshot.Seal();

        // 无论中心落在 -π 侧还是 +π 侧，跨 ±π 缝隙后的负半轴（-3.00 rad）与正半轴（+3.00 rad）均必须被拦截。
        foreach (var probeBearing in new[] { -3.05f, -2.95f, 2.95f, 3.05f, MathF.PI, -MathF.PI })
        {
            var res = snapshot.Evaluate(new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                DirectionKnown = true,
                TargetBearingRad = probeBearing,
                AngularHalfWidthRad = 0f,
                StartSec = 11.5f,
                EndSec = 12.0f
            });
            Assert.Equal(FacingGateVerdict.Forbidden, res.Verdict);
            Assert.Equal(FacingConstraintReasonMask.Gaze, res.BlockingReasons);
        }

        // 正前方 0 rad 远离 ±π 禁弧，应正常放行。
        var safeFront = snapshot.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = 0f,
            AngularHalfWidthRad = 0.20f,
            StartSec = 11.5f,
            EndSec = 12.0f
        });
        Assert.Equal(FacingGateVerdict.Safe, safeFront.Verdict);

        // 再叠加一条覆盖其余整圆的禁弧后，整圆无安全角，必须返回 NoSafeArc 而非因漏减 [-π, low] 退化为 Forbidden。
        var fullBlocked = new FacingConstraintSnapshot();
        fullBlocked.Begin(sampledAtSec: 10f, available: true);
        Assert.True(fullBlocked.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = wrappedCenterRad,
            HalfAngleRad = 0.85f,
            ActivateAtSec = 11f,
            ExpireAtSec = 15f,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 0UL
        }));
        Assert.True(fullBlocked.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = 0f,
            HalfAngleRad = 2.75f,
            ActivateAtSec = 11f,
            ExpireAtSec = 15f,
            Reason = FacingConstraintReason.ReverseGaze,
            ObservationKey = 1UL
        }));
        fullBlocked.Seal();

        var noSafe = fullBlocked.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = -3.00f,
            AngularHalfWidthRad = 0f,
            StartSec = 11.5f,
            EndSec = 12.0f
        });
        Assert.Equal(FacingGateVerdict.NoSafeArc, noSafe.Verdict);
        Assert.Equal(FacingConstraintReasonMask.Gaze | FacingConstraintReasonMask.ReverseGaze, noSafe.BlockingReasons);
    }

    [Fact]
    public void WrapAroundFacingLockCombinedWithWrapAroundArc_EvaluatesBothLobesAndSeamCrossingAccurately()
    {
        // 锁向允许锥跨 ±π（中心 3.05 rad，半宽 0.55 rad => 允许 [2.50, π] ∪ [-π, -2.683]），
        // 同时无身份禁弧（ObservationKey=0）切掉负侧 [-π, -2.60]，仅剩正侧 [2.50, 3.08] 安全。
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(sampledAtSec: 20f, available: true);
        Assert.True(snapshot.TryAddLock(new FacingLockObservation
        {
            RequiredFacingRad = 3.05f,
            ToleranceRad = 0.55f,
            StartSec = 21f,
            EndSec = 25f,
            Reason = FacingConstraintReason.ForcedMove,
            ObservationKey = 0UL
        }));
        Assert.True(snapshot.TryAddArc(new FacingArcObservation
        {
            CenterAngleRad = -2.90f,
            HalfAngleRad = 0.30f,
            ActivateAtSec = 21.5f,
            ExpireAtSec = 25f,
            Reason = FacingConstraintReason.Gaze,
            ObservationKey = 0UL
        }));
        snapshot.Seal();

        // 落在锁向负侧但已被无身份跨缝禁弧切除的 -2.85 rad 必须阻断
        var blockedNegLobe = snapshot.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = -2.85f,
            AngularHalfWidthRad = 0.02f,
            StartSec = 22f,
            EndSec = 23f
        });
        Assert.Equal(FacingGateVerdict.Forbidden, blockedNegLobe.Verdict);

        // 落在锁向正侧幸存区的 +2.75 rad（且未跨入负侧禁弧）必须放行
        var safePosLobe = snapshot.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = 2.75f,
            AngularHalfWidthRad = 0.15f,
            StartSec = 22f,
            EndSec = 23f
        });
        Assert.Equal(FacingGateVerdict.Safe, safePosLobe.Verdict);

        // 当移除禁弧、仅保留两条均跨 ±π 的锁向交集时，跨 ±π 缝隙的不确定角区间 [3.08, 3.20]（跨 +π 至 -3.08）必须完整放行
        var dualWrapLockSnap = new FacingConstraintSnapshot();
        dualWrapLockSnap.Begin(sampledAtSec: 20f, available: true);
        Assert.True(dualWrapLockSnap.TryAddLock(new FacingLockObservation
        {
            RequiredFacingRad = 3.05f,
            ToleranceRad = 0.45f,
            StartSec = 21f,
            EndSec = 25f,
            Reason = FacingConstraintReason.ThinIce,
            ObservationKey = 0UL
        }));
        Assert.True(dualWrapLockSnap.TryAddLock(new FacingLockObservation
        {
            RequiredFacingRad = -3.05f,
            ToleranceRad = 0.45f,
            StartSec = 21f,
            EndSec = 25f,
            Reason = FacingConstraintReason.ForcedMove,
            ObservationKey = 0UL
        }));
        dualWrapLockSnap.Seal();

        var crossSeamSafe = dualWrapLockSnap.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = MathF.PI,
            AngularHalfWidthRad = 0.20f,
            StartSec = 22f,
            EndSec = 23f
        });
        Assert.Equal(FacingGateVerdict.Safe, crossSeamSafe.Verdict);

        // 两条超半圆同观测键锁向（2.7333 + 2.6825 > π）在圆周两侧形成不连通双允许瓣时，不得丢失跨 ±π 第二允许瓣而误报 NoSafeArc
        var twoLobeSameKeySnap = new FacingConstraintSnapshot();
        twoLobeSameKeySnap.Begin(sampledAtSec: 1f, available: true);
        Assert.True(twoLobeSameKeySnap.TryAddLock(new FacingLockObservation
        {
            RequiredFacingRad = 1.3333f,
            ToleranceRad = 2.7333f,
            StartSec = 1f,
            EndSec = 3.2f,
            Reason = FacingConstraintReason.ThinIce,
            ObservationKey = 2UL
        }));
        Assert.True(twoLobeSameKeySnap.TryAddLock(new FacingLockObservation
        {
            RequiredFacingRad = 0f,
            ToleranceRad = 2.6825f,
            StartSec = 1f,
            EndSec = 3.3f,
            Reason = FacingConstraintReason.ThinIce,
            ObservationKey = 2UL
        }));
        Assert.True(twoLobeSameKeySnap.TryAddLock(new FacingLockObservation
        {
            RequiredFacingRad = -3.0000f,
            ToleranceRad = 0.3630f,
            StartSec = 1.1f,
            EndSec = 3.6f,
            Reason = FacingConstraintReason.ForcedMove,
            ObservationKey = 0UL
        }));
        twoLobeSameKeySnap.Seal();

        var secondLobeExact = twoLobeSameKeySnap.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = -2.660f,
            AngularHalfWidthRad = 0.01f,
            StartSec = 1.911f,
            EndSec = 1.911f
        });
        Assert.Equal(FacingGateVerdict.Safe, secondLobeExact.Verdict);

        var secondLobeFullCircle = twoLobeSameKeySnap.Evaluate(new FacingActionPreview
        {
            TurnKind = FacingActionTurnKind.TargetFacing,
            DirectionKnown = true,
            TargetBearingRad = 2.3327f,
            AngularHalfWidthRad = 5.6418f,
            StartSec = 1.911f,
            EndSec = 1.911f
        });
        Assert.Equal(FacingGateVerdict.Forbidden, secondLobeFullCircle.Verdict);
    }

    private static Gen<RawFacingScenario> BuildScenarioGen()
    {
        var angleGen = Gen.OneOf(
            Gen.Float[-MathF.PI, MathF.PI],
            Gen.Float[MathF.PI - 0.35f, MathF.PI + 0.35f],
            Gen.Float[-MathF.PI - 0.35f, -MathF.PI + 0.35f],
            Gen.Float[-MathF.Tau * 1.5f, MathF.Tau * 1.5f]);

        var reasonGen = Gen.OneOf(
            FacingConstraintReason.Gaze,
            FacingConstraintReason.ReverseGaze,
            FacingConstraintReason.NonEyeSameDirection,
            FacingConstraintReason.DirectionalParry,
            FacingConstraintReason.GlobalForbidden);

        var lockReasonGen = Gen.OneOf(
            FacingConstraintReason.ThinIce,
            FacingConstraintReason.ForcedMove,
            FacingConstraintReason.ExplicitLock);

        var keyGen = Gen.OneOf(0UL, 1UL, 2UL, 3UL);

        var arcRelGen = Gen.Select(
            angleGen,
            Gen.Float[0.08f, MathF.PI + 0.1f],
            Gen.Float[0.25f, 4.0f],
            Gen.Float[0.20f, 3.5f],
            Gen.Bool,
            reasonGen,
            keyGen);

        var lockRelGen = Gen.Select(
            angleGen,
            Gen.Float[0.08f, MathF.PI],
            Gen.Float[0.0f, 3.5f],
            Gen.Float[0.25f, 3.5f],
            lockReasonGen,
            keyGen);

        var originGen = Gen.OneOf(
            Gen.Float[0f, 120f],
            Gen.Float[35_000f, 45_000f]);

        return Gen.Select(
            originGen,
            Gen.Float[0f, 180f],
            Gen.Bool,
            arcRelGen.Array[0, 6],
            lockRelGen.Array[0, 3],
            angleGen,
            Gen.OneOf(Gen.Const(0f), Gen.Float[0.01f, 1.10f], Gen.Float[MathF.PI, MathF.Tau]),
            Gen.Select(Gen.Float[0.0f, 4.5f], Gen.OneOf(Gen.Const(0f), Gen.Float[0.05f, 2.5f])),
            (origin, rttMs, hasRtt, rawArcs, rawLocks, bearing, halfWidth, win) =>
            {
                var budget = new LatencyBudgetModel(rttMs, hasRtt);
                var arcs = new FacingArcObservation[rawArcs.Length];
                for (var i = 0; i < rawArcs.Length; i++)
                {
                    var (c, h, actOffset, dur, retStun, reason, key) = rawArcs[i];
                    var act = origin + actOffset;
                    arcs[i] = new FacingArcObservation
                    {
                        CenterAngleRad = c,
                        HalfAngleRad = h,
                        ActivateAtSec = act,
                        ExpireAtSec = act + dur,
                        IsReturnStun = retStun,
                        Reason = reason,
                        ObservationKey = key
                    };
                }

                var locks = new FacingLockObservation[rawLocks.Length];
                for (var i = 0; i < rawLocks.Length; i++)
                {
                    var (req, tol, sOff, dur, reason, key) = rawLocks[i];
                    var st = origin + sOff;
                    locks[i] = new FacingLockObservation
                    {
                        RequiredFacingRad = req,
                        ToleranceRad = tol,
                        StartSec = st,
                        EndSec = st + dur,
                        Reason = reason,
                        ObservationKey = key
                    };
                }

                var pStart = origin + win.Item1;
                var preview = new FacingActionPreview
                {
                    TurnKind = FacingActionTurnKind.TargetFacing,
                    DirectionKnown = true,
                    TargetBearingRad = bearing,
                    AngularHalfWidthRad = halfWidth,
                    StartSec = pStart,
                    EndSec = pStart + win.Item2
                };

                return new RawFacingScenario(origin, budget, arcs, locks, preview);
            });
    }

    private static FacingConstraintSnapshot BuildSealedSnapshot(in RawFacingScenario scenario)
    {
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(scenario.SampledAtSec, available: true);
        for (var i = 0; i < scenario.Arcs.Length; i++)
            snapshot.TryAddArc(in scenario.Arcs[i]);
        for (var i = 0; i < scenario.Locks.Length; i++)
            snapshot.TryAddLock(in scenario.Locks[i]);
        snapshot.Seal(scenario.Budget);
        return snapshot;
    }

    private static string DescribeScenario(in RawFacingScenario s)
    {
        var arcs = string.Join(", ", s.Arcs.Select(a => $"Arc(c={a.CenterAngleRad:F4},h={a.HalfAngleRad:F4},act={a.ActivateAtSec:F3},exp={a.ExpireAtSec:F3},key={a.ObservationKey},ret={a.IsReturnStun})"));
        var locks = string.Join(", ", s.Locks.Select(l => $"Lock(r={l.RequiredFacingRad:F4},tol={l.ToleranceRad:F4},s={l.StartSec:F3},e={l.EndSec:F3},key={l.ObservationKey})"));
        return $"Preview=[{s.Preview.StartSec:F3},{s.Preview.EndSec:F3}] b={s.Preview.TargetBearingRad:F4}+-{s.Preview.AngularHalfWidthRad:F4}; Arcs=[{arcs}]; Locks=[{locks}]";
    }

    private static int CountActiveArcObservationsCovering(FacingConstraintSnapshot snapshot, float timeSec, float angleRad)
    {
        var total = 0;
        var arcs = snapshot.EffectiveArcs;
        for (var i = 0; i < arcs.Length; i++)
        {
            if (arcs[i].StartSec <= timeSec - 1e-4f
                && arcs[i].EndSec >= timeSec + 1e-4f
                && ShortestAngularDist(angleRad, arcs[i].CenterAngleRad) <= arcs[i].HalfAngleRad + 1e-4)
            {
                total += arcs[i].ObservationCount;
            }
        }

        return total;
    }

    private static double ShortestAngularDist(double a, double b) =>
        Math.Abs(Math.Atan2(Math.Sin(a - b), Math.Cos(a - b)));

    private static List<double> BuildOracleSampleTimes(in RawFacingScenario scenario, double wStart, double wEnd)
    {
        var events = new List<double>(32) { wStart, wEnd };
        for (var i = 0; i < scenario.Arcs.Length; i++)
        {
            var a = scenario.Arcs[i];
            var gs = (double)a.ActivateAtSec - scenario.Budget.ComputeFacingPreLockSec(a.IsReturnStun);
            var ge = (double)a.ExpireAtSec;
            if (gs > wStart && gs < wEnd) events.Add(gs);
            if (ge > wStart && ge < wEnd) events.Add(ge);
        }

        for (var i = 0; i < scenario.Locks.Length; i++)
        {
            var l = scenario.Locks[i];
            double ls = l.StartSec;
            double le = l.EndSec;
            if (ls > wStart && ls < wEnd) events.Add(ls);
            if (le > wStart && le < wEnd) events.Add(le);
        }

        events.Sort();
        var samples = new List<double>(96);
        for (var i = 0; i + 1 < events.Count; i++)
        {
            var a = events[i];
            var b = events[i + 1];
            if (b - a <= 4e-5d)
                continue;
            samples.Add((a + b) * 0.5d);
            if (b - a > 2e-3d)
            {
                samples.Add(a + ((b - a) * 0.25d));
                samples.Add(a + ((b - a) * 0.75d));
            }
        }

        const int uniformSteps = 32;
        for (var k = 1; k < uniformSteps; k++)
        {
            var t = wStart + ((wEnd - wStart) * k / uniformSteps);
            if (!IsNearAnyTimestamp(events, t, 3e-5d))
                samples.Add(t);
        }

        if (samples.Count == 0)
            samples.Add((wStart + wEnd) * 0.5d);
        return samples;
    }

    private static bool IsNearAnyTimestamp(List<double> timestamps, double t, double eps)
    {
        for (var i = 0; i < timestamps.Count; i++)
        {
            if (Math.Abs(timestamps[i] - t) <= eps)
                return true;
        }

        return false;
    }

    private static double[] BuildBearingSampleAngles(in RawFacingScenario scenario)
    {
        double center = scenario.Preview.TargetBearingRad;
        double half = scenario.Preview.AngularHalfWidthRad;
        if (half <= 1e-6d)
            return [center];

        var span = Math.Min(half, Math.PI);
        const int count = 129;
        var list = new List<double>(count + 24);
        for (var i = 0; i < count; i++)
        {
            var frac = -1.0 + (2.0 * i / (count - 1));
            list.Add(center + (frac * span));
        }

        // 把落入动作转向扇区内的原始禁弧中心与锁向反方向加入探针，防止窄禁弧夹在均匀角度采样点之间。
        for (var i = 0; i < scenario.Arcs.Length; i++)
        {
            double ac = scenario.Arcs[i].CenterAngleRad;
            if (ShortestAngularDist(ac, center) <= span)
                list.Add(ac);
        }

        for (var i = 0; i < scenario.Locks.Length; i++)
        {
            double opp = (double)scenario.Locks[i].RequiredFacingRad + Math.PI;
            if (ShortestAngularDist(opp, center) <= span)
                list.Add(opp);
        }

        return list.ToArray();
    }

    private static double[] BuildFullCircleProbeAngles(in RawFacingScenario scenario)
    {
        const int gridCount = 720;
        var list = new List<double>(gridCount + 64);
        for (var i = 0; i < gridCount; i++)
            list.Add(-Math.PI + (2.0 * Math.PI * i / gridCount));

        for (var i = 0; i < scenario.Arcs.Length; i++)
        {
            double c = scenario.Arcs[i].CenterAngleRad;
            double h = Math.Min(scenario.Arcs[i].HalfAngleRad, MathF.PI);
            list.Add(c + h + 4e-4d);
            list.Add(c - h - 4e-4d);
        }

        for (var i = 0; i < scenario.Locks.Length; i++)
        {
            double r = scenario.Locks[i].RequiredFacingRad;
            double tol = Math.Min(scenario.Locks[i].ToleranceRad, MathF.PI);
            list.Add(r);
            if (tol > 4e-4d)
            {
                list.Add(r + tol - 4e-4d);
                list.Add(r - tol + 4e-4d);
            }
        }

        return list.ToArray();
    }

    private static bool IsStrictlyForbiddenByRawOracle(in RawFacingScenario scenario, double t, double theta, double marginRad)
    {
        const double timeMargin = 3e-5d;
        for (var i = 0; i < scenario.Arcs.Length; i++)
        {
            var a = scenario.Arcs[i];
            var gs = (double)a.ActivateAtSec - scenario.Budget.ComputeFacingPreLockSec(a.IsReturnStun);
            var ge = (double)a.ExpireAtSec;
            if (t <= gs + timeMargin || t >= ge - timeMargin)
                continue;
            var half = Math.Min((double)a.HalfAngleRad, Math.PI);
            if (half >= Math.PI - 1e-5d || ShortestAngularDist(theta, a.CenterAngleRad) < half - marginRad)
                return true;
        }

        for (var i = 0; i < scenario.Locks.Length; i++)
        {
            var l = scenario.Locks[i];
            if (t <= l.StartSec + timeMargin || t >= l.EndSec - timeMargin)
                continue;
            var tol = Math.Min((double)l.ToleranceRad, Math.PI);
            if (tol < Math.PI - 1e-5d && ShortestAngularDist(theta, l.RequiredFacingRad) > tol + marginRad)
                return true;
        }

        return false;
    }

    private static bool IsViolatingOrNearBoundaryByRawOracle(in RawFacingScenario scenario, double t, double theta, double marginRad)
    {
        const double timeMargin = 3e-5d;
        for (var i = 0; i < scenario.Arcs.Length; i++)
        {
            var a = scenario.Arcs[i];
            var gs = (double)a.ActivateAtSec - scenario.Budget.ComputeFacingPreLockSec(a.IsReturnStun);
            var ge = (double)a.ExpireAtSec;
            if (t < gs - timeMargin || t > ge + timeMargin)
                continue;
            var half = Math.Min((double)a.HalfAngleRad, Math.PI);
            if (half >= Math.PI - 1e-5d || ShortestAngularDist(theta, a.CenterAngleRad) <= half + marginRad)
                return true;
        }

        for (var i = 0; i < scenario.Locks.Length; i++)
        {
            var l = scenario.Locks[i];
            if (t < l.StartSec - timeMargin || t > l.EndSec + timeMargin)
                continue;
            var tol = Math.Min((double)l.ToleranceRad, Math.PI);
            if (tol < Math.PI - 1e-5d && ShortestAngularDist(theta, l.RequiredFacingRad) >= tol - marginRad)
                return true;
        }

        return false;
    }

    private static bool IsNearAngularBoundary(in RawFacingScenario scenario, double thresholdRad)
    {
        double b = scenario.Preview.TargetBearingRad;
        double hw = Math.Min((double)scenario.Preview.AngularHalfWidthRad, Math.PI);
        double bLo = b - hw;
        double bHi = b + hw;

        for (var i = 0; i < scenario.Arcs.Length; i++)
        {
            double c = scenario.Arcs[i].CenterAngleRad;
            double h = Math.Min((double)scenario.Arcs[i].HalfAngleRad, Math.PI);
            if (Math.Abs(ShortestAngularDist(bLo, c) - h) < thresholdRad
                || Math.Abs(ShortestAngularDist(bHi, c) - h) < thresholdRad
                || Math.Abs(h - Math.PI) < thresholdRad)
            {
                return true;
            }

            for (var j = i + 1; j < scenario.Arcs.Length; j++)
            {
                double c2 = scenario.Arcs[j].CenterAngleRad;
                double h2 = Math.Min((double)scenario.Arcs[j].HalfAngleRad, Math.PI);
                var dist = ShortestAngularDist(c, c2);
                if (Math.Abs((h + h2) - Math.PI * 2.0 + (Math.PI * 2.0 - dist)) < thresholdRad * 2.0
                    || Math.Abs(dist - (h + h2)) < thresholdRad * 2.0)
                {
                    return true;
                }
            }
        }

        for (var i = 0; i < scenario.Locks.Length; i++)
        {
            double r = scenario.Locks[i].RequiredFacingRad;
            double tol = Math.Min((double)scenario.Locks[i].ToleranceRad, Math.PI);
            if (Math.Abs(ShortestAngularDist(bLo, r) - tol) < thresholdRad
                || Math.Abs(ShortestAngularDist(bHi, r) - tol) < thresholdRad
                || Math.Abs(tol - Math.PI) < thresholdRad)
            {
                return true;
            }

            for (var j = i + 1; j < scenario.Locks.Length; j++)
            {
                double r2 = scenario.Locks[j].RequiredFacingRad;
                double tol2 = Math.Min((double)scenario.Locks[j].ToleranceRad, Math.PI);
                var dist = ShortestAngularDist(r, r2);
                if (Math.Abs(dist - (tol + tol2)) < thresholdRad * 2.0
                    || Math.Abs(dist - Math.PI) < thresholdRad * 2.0)
                {
                    return true;
                }
            }

            for (var j = 0; j < scenario.Arcs.Length; j++)
            {
                double c = scenario.Arcs[j].CenterAngleRad;
                double h = Math.Min((double)scenario.Arcs[j].HalfAngleRad, Math.PI);
                var dist = ShortestAngularDist(r, c);
                if (Math.Abs(dist - Math.Abs(h - tol)) < thresholdRad * 2.0
                    || Math.Abs(dist - (h + tol)) < thresholdRad * 2.0)
                {
                    return true;
                }
            }
        }

        return false;
    }
}

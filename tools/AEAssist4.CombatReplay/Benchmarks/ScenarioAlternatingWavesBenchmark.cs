using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 场景 1（交替半场 + 钢铁月环连续 AOE）：
/// 端到端驱动 <see cref="HybridAvoidanceSolver"/> 与 <see cref="TacticalPipelineKernel"/>，
/// 对照单步贪心基线与开启多波 <c>FutureHazards</c> + Aftermath + <see cref="CombatValueField"/> 候选方案，
/// 分别在近战（武士）与法系（黑魔）两条轨道上量化验证总移动距离显著降低、近战超距下降与法系断条显著下降。
/// </summary>
internal static class ScenarioAlternatingWavesBenchmark
{
    private const long StepMs = 50L;
    private const float StepSec = 0.05f;
    private const float WalkSpeedYps = 6.0f;
    private const float BossHitboxRadius = 2.0f;
    private const float MeleeMaxRangeYalms = BossHitboxRadius + 3.0f;

    /// <summary>运行场景 1 的近战（武士）与法系（黑魔）两条对照基准轨道。</summary>
    public static IReadOnlyList<FourAxisBenchmarkScenarioResult> Run()
    {
        return
        [
            RunMeleeTrack(),
            RunCasterTrack(),
        ];
    }

    private static FourAxisBenchmarkScenarioResult RunMeleeTrack()
    {
        var sw = Stopwatch.StartNew();
        var baseline = SimulateMeleeSequence(enableMultiWaveAndValueField: false, out _);
        var candidate = SimulateMeleeSequence(enableMultiWaveAndValueField: true, out var aftermathTriggered);

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.85,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.16,
            MinPositionalHitRate = 0.80,
            MaxTotalMovedYalms = 24.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
        };

        var gateResult = FourAxisBenchmarkGate.Evaluate(candidate, thresholds, isMeleeOrTankRoleOverride: true);
        var comparison = FourAxisBenchmarkGate.Compare(
            baseline,
            candidate,
            new FourAxisComparisonGatePolicy
            {
                RequireMechanismZeroRegression = true,
                RequireCandidateMechanismZeroError = true,
                MinMoveDistanceReductionPct = 15.0,
                MinOutOfMeleeReductionPct = 25.0,
                MaxGcdUptimeRegressionRatio = 0.0,
            },
            scenarioId: "S1A_AlternatingWaves_Melee",
            baselineLabel: "greedy-single-step",
            candidateLabel: "multiwave-aftermath-cvf");

        var invariantFailures = new List<string>();
        if (!aftermathTriggered)
            invariantFailures.Add("expected_aftermath_wait_and_step_in_not_triggered");

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"moveDist={baseline.Movement.TotalMoveDistanceYalms:F2}y->{candidate.Movement.TotalMoveDistanceYalms:F2}y (reduction={comparison.Delta.MoveDistanceReductionPct:F1}%)"),
            string.Create(inv, $"meleeOor={baseline.Output.OutOfMeleeRangeRatio:P1}->{candidate.Output.OutOfMeleeRangeRatio:P1} (reduction={comparison.Delta.OutOfMeleeReductionPct:F1}%)"),
            string.Create(inv, $"aftermathUsed={aftermathTriggered} positionalHit={candidate.Output.PositionalHitRate:P0}"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S1A_AlternatingWaves_Melee",
            ScenarioGroup = "S1",
            Title = "Alternating Half-Rooms + Chariot/Dynamo + Aftermath (Melee)",
            PerspectiveJob = "Samurai",
            Role = nameof(JobRole.MeleeDps),
            Passed = gateResult.Passed && comparison.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = gateResult,
            Comparison = comparison,
            Highlights = highlights,
            InvariantFailures = invariantFailures,
        };
    }

    private static FourAxisBenchmarkScenarioResult RunCasterTrack()
    {
        var sw = Stopwatch.StartNew();
        var baseline = SimulateCasterSequence(enableTurretAndLookahead: false);
        var candidate = SimulateCasterSequence(enableTurretAndLookahead: true);

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.90,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.05, // 非近战职业由门禁自动跳过。
            MinPositionalHitRate = 0.0,
            MaxTotalMovedYalms = 12.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
        };

        var gateResult = FourAxisBenchmarkGate.Evaluate(candidate, thresholds);
        var comparison = FourAxisBenchmarkGate.Compare(
            baseline,
            candidate,
            new FourAxisComparisonGatePolicy
            {
                RequireMechanismZeroRegression = true,
                RequireCandidateMechanismZeroError = true,
                MinMoveDistanceReductionPct = 15.0,
                MinCastInterruptReductionCount = 2,
                MaxGcdUptimeRegressionRatio = 0.0,
            },
            scenarioId: "S1B_AlternatingWaves_Caster",
            baselineLabel: "greedy-no-turret",
            candidateLabel: "caster-turret-multiwave");

        var invariantFailures = new List<string>();
        if (gateResult.EvaluatedAsMeleeOrTank)
            invariantFailures.Add("caster_must_not_be_evaluated_as_melee_role");
        if (candidate.Output.OutOfMeleeRangeMs != 0L)
            invariantFailures.Add("caster_out_of_melee_range_ms_must_be_zero");

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"castInterrupts={baseline.Output.InvoluntaryCastInterrupts}->{candidate.Output.InvoluntaryCastInterrupts} (reduced={comparison.Delta.CastInterruptReductionCount})"),
            string.Create(inv, $"moveDist={baseline.Movement.TotalMoveDistanceYalms:F2}y->{candidate.Movement.TotalMoveDistanceYalms:F2}y (reduction={comparison.Delta.MoveDistanceReductionPct:F1}%)"),
            string.Create(inv, $"gcdUptime={baseline.Output.GcdUptimeRatio:P1}->{candidate.Output.GcdUptimeRatio:P1}"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S1B_AlternatingWaves_Caster",
            ScenarioGroup = "S1",
            Title = "Alternating Half-Rooms + Chariot Zero-DPS-Loss (Caster)",
            PerspectiveJob = "BlackMage",
            Role = nameof(JobRole.MagicDps),
            Passed = gateResult.Passed && comparison.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = gateResult,
            Comparison = comparison,
            Highlights = highlights,
            InvariantFailures = invariantFailures,
        };
    }

    private static FourAxisEvaluationReport SimulateMeleeSequence(bool enableMultiWaveAndValueField, out bool aftermathTriggered)
    {
        aftermathTriggered = false;
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 定义三段连续多波机制（18.0s 全程无瞬移连续跑位）。
        // 波段 1 (t=0.0..4.6s)：西半场 (X <= 0) 接 北半场 (Z <= 0)。
        var wave1West = HazardPrimitive.CreateRect(new Vector2(-8f, 0f), 0f, 16f, 8f, 16f, startSec: 2.0f, endSec: 2.8f, id: 101u);
        var wave1North = HazardPrimitive.CreateRect(new Vector2(0f, -8f), 0f, 8f, 16f, 8f, startSec: 3.6f, endSec: 4.6f, id: 102u);

        // 波段 2 (t=6.2..9.8s)：脚下钢铁 (r=7.0, 1.3s 预警) 接 月环 (5.5..18.0) + 东半场 (X >= 0)。
        var wave2Chariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 7.0f, startSec: 7.5f, endSec: 8.1f, id: 103u);
        var wave2Dynamo = HazardPrimitive.CreateDonut(Vector2.Zero, innerRadiusYalms: 5.5f, outerRadiusYalms: 18.0f, startSec: 9.0f, endSec: 9.8f, id: 104u);
        var wave2East = HazardPrimitive.CreateRect(new Vector2(9f, 0f), 0f, 18f, 9f, 18f, startSec: 9.0f, endSec: 9.8f, id: 105u);

        // 波段 3 (t=10.5..14.7s)：错峰双半场（东半场 X >= 0 于 11.7s 结束；宽西半场 -11 <= X <= 0 于 13.3s 判定）。
        var wave3EastExpiring = HazardPrimitive.CreateRect(new Vector2(8f, 0f), 0f, 16f, 8f, 16f, startSec: 10.5f, endSec: 11.7f, id: 106u);
        var wave3EastGreedyUnion = wave3EastExpiring with { EndSec = 14.7f };
        var wave3WestLater = HazardPrimitive.CreateRect(new Vector2(-5.5f, 0f), 0f, 16f, 5.5f, 16f, startSec: 13.3f, endSec: 14.7f, id: 107u);

        HazardPrimitive[] adjudicateHazards = [wave1West, wave1North, wave2Chariot, wave2Dynamo, wave2East, wave3EastExpiring, wave3WestLater];
        var adjudicated = new bool[adjudicateHazards.Length];

        var tracker = new FourAxisMetricsTracker();
        var pos = new Vector2(-3.0f, -3.5f);
        var meleeValue = CombatValueField.CreateMelee(
            Vector2.Zero,
            targetHitboxRadiusYalms: BossHitboxRadius,
            targetFacingRad: 0f,
            desiredPositional: PositionalSide.Rear,
            trueNorthAvailableWeight: 0.25f);

        var activeBuf = new HazardPrimitive[4];
        var futureBuf = new HazardPrimitive[4];
        var trueNorthCharges = 2;
        long nextPositionalAtMs = 2_500L;
        long nextGcdAtMs = 0L;

        for (long atMs = 0L; atMs <= 18_000L; atMs += StepMs)
        {
            var nowSec = atMs * 0.001f;
            var activeCount = 0;
            var futureCount = 0;

            if (nowSec < 2.8f)
            {
                activeBuf[activeCount++] = wave1West;
                if (enableMultiWaveAndValueField)
                    futureBuf[futureCount++] = wave1North;
            }
            else if (nowSec < 4.6f)
            {
                activeBuf[activeCount++] = wave1North;
            }
            else if (nowSec >= 6.2f && nowSec < 8.1f)
            {
                activeBuf[activeCount++] = wave2Chariot;
                if (enableMultiWaveAndValueField)
                {
                    futureBuf[futureCount++] = wave2Dynamo;
                    futureBuf[futureCount++] = wave2East;
                }
            }
            else if (nowSec >= 8.1f && nowSec < 9.8f)
            {
                activeBuf[activeCount++] = wave2Dynamo;
                activeBuf[activeCount++] = wave2East;
            }
            else if (nowSec >= 10.5f && nowSec < 14.7f)
            {
                if (enableMultiWaveAndValueField)
                {
                    if (nowSec < 11.7f)
                        activeBuf[activeCount++] = wave3EastExpiring;
                    activeBuf[activeCount++] = wave3WestLater;
                }
                else
                {
                    // 单步贪心基线缺乏火中取栗时间窗推理：按当前可见危险静态并集直接逃离。
                    if (nowSec < 11.7f)
                        activeBuf[activeCount++] = wave3EastGreedyUnion;
                    activeBuf[activeCount++] = wave3WestLater;
                }
            }

            var player = SolverPlayerState.Standing(pos, WalkSpeedYps);
            var cv = enableMultiWaveAndValueField ? meleeValue : CombatValueField.None;
            var res = solver.Solve(
                ws,
                in domain,
                activeBuf.AsSpan(0, activeCount),
                HardConstraintBuffer.Empty,
                in cv,
                in player,
                nowSec,
                in cfg,
                futureBuf.AsSpan(0, futureCount));

            if (res.UsedAftermathCandidate)
                aftermathTriggered = true;

            // 执行求解器输出的移动指令（遵循 SIPP 等待点语义）。
            if (res.NeedsMove && res.MovePermittedNow)
            {
                var moveTarget = res.HasSippWait && res.WaitDurationSec > StepSec
                    ? res.WaitPoint
                    : res.NextWaypoint;
                pos = StepTowards(pos, moveTarget, WalkSpeedYps * StepSec);
            }

            // 真实几何快照受击裁决。
            for (var hi = 0; hi < adjudicateHazards.Length; hi++)
            {
                if (adjudicated[hi])
                    continue;
                if (nowSec + 1e-4f >= adjudicateHazards[hi].StartSec)
                {
                    adjudicated[hi] = true;
                    if (adjudicateHazards[hi].SignedDistance(pos) < 0f)
                        tracker.RecordUnplannedHit(isFatal: false);
                }
            }

            var distToBoss = Vector2.Distance(pos, Vector2.Zero);
            var outOfMelee = distToBoss > MeleeMaxRangeYalms + 0.05f;
            var gcdActive = !outOfMelee;

            if (gcdActive && atMs >= nextGcdAtMs)
            {
                tracker.RecordCompletedGcd();
                nextGcdAtMs = atMs + 2_500L;
            }

            if (gcdActive && atMs >= nextPositionalAtMs)
            {
                var hitNaturally = meleeValue.IsWithinPositionalSector(pos);
                var coveredByTn = false;
                if (!hitNaturally && trueNorthCharges > 0)
                {
                    trueNorthCharges--;
                    coveredByTn = true;
                }

                tracker.RecordPositionalOutcome(hitNaturally, coveredByTn);
                nextPositionalAtMs = atMs + 2_500L;
            }

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: StepMs,
                PlayerX: pos.X,
                PlayerZ: pos.Y,
                BossTargetable: true,
                GcdActiveThisFrame: gcdActive,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee));
        }

        return tracker.FinalizeReport(
            fightKey: enableMultiWaveAndValueField ? "S1A_MELEE_CANDIDATE" : "S1A_MELEE_BASELINE",
            encounterKey: "bench-s1-alternating-waves",
            perspectiveJob: "Samurai",
            strategyPresetId: enableMultiWaveAndValueField ? "multiwave-cvf" : "greedy-single-step");
    }

    private static FourAxisEvaluationReport SimulateCasterSequence(bool enableTurretAndLookahead)
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        var cfg = enableTurretAndLookahead
            ? SolverConfig.CasterTurret with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f }
            : SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };

        // 波段 1 (t=0.0..2.8s)：钢铁 r=4.2y（快照 2.2..2.8s），法系初始站在 (0, 3.80y)（圈内 0.4y）：
        // 候选版借零 DPS 损失软余量收敛与滑步窗仅微调 ~0.85y 至 4.65y 且零断条；基线立即断条并被软余量推出至 5.65y。
        var wave1Chariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 4.2f, startSec: 2.2f, endSec: 2.8f, id: 201u);
        // 波段 2 (t=3.2..10.4s)：连续交替半场（西侧 X <= 2.5y 接 南侧 Z >= 1.5y），候选版多波前瞻 + 滑步棘轮斜插零断条且大幅缩短总路程。
        var wave2West = HazardPrimitive.CreateRect(new Vector2(-8.75f, 0f), 0f, 20f, 11.25f, 20f, startSec: 7.4f, endSec: 8.0f, id: 202u);
        var wave2SouthEdge = HazardPrimitive.CreateRect(new Vector2(0f, 10.75f), 0f, 9.25f, 20f, 9.25f, startSec: 10.0f, endSec: 10.8f, id: 203u);

        HazardPrimitive[] adjudicateHazards = [wave1Chariot, wave2West, wave2SouthEdge];
        var adjudicated = new bool[adjudicateHazards.Length];

        var tracker = new FourAxisMetricsTracker();
        var pos = new Vector2(0f, 3.80f);
        var leyLinesCenter = new Vector2(0f, 3.80f);
        var activeBuf = new HazardPrimitive[4];
        var futureBuf = new HazardPrimitive[4];

        // 连续法系读条状态机：2000ms 读条（最后 450ms 为滑步窗）+ 500ms 瞬发/GCD 收尾 = 2500ms 周期。
        const long castTotalMs = 2_000L;
        const long slidecastWindowMs = 450L;
        const long gcdCycleMs = 2_500L;

        var isCasting = true;
        var castRemainMs = castTotalMs;
        var gcdCooldownMs = 0L;

        for (long atMs = 0L; atMs <= 11_500L; atMs += StepMs)
        {
            var nowSec = atMs * 0.001f;
            var activeCount = 0;
            var futureCount = 0;

            if (nowSec < 2.8f)
            {
                activeBuf[activeCount++] = wave1Chariot;
            }
            else if (nowSec >= 3.2f && nowSec < 8.0f)
            {
                activeBuf[activeCount++] = wave2West;
                if (enableTurretAndLookahead)
                    futureBuf[futureCount++] = wave2SouthEdge;
            }
            else if (nowSec >= 8.0f && nowSec < 10.8f)
            {
                activeBuf[activeCount++] = wave2SouthEdge;
            }

            var slidecastOpen = isCasting && castRemainMs <= slidecastWindowMs;
            var zones = SpatialValueZoneSet.Empty;
            if (nowSec < 2.8f)
            {
                var z = SpatialValueZone.CreateCircle(
                    1u,
                    leyLinesCenter,
                    radiusYalms: 2.85f,
                    leaveCliffPenalty: 30f,
                    ZonePriorityLayer.SelfAnchor,
                    ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance | ZoneFlags.RelaxNonExactGoal,
                    edgeSoftWeightScale: 0.15f,
                    safeHorizonSec: 10f,
                    boundarySampleCount: 12);
                zones.TryAdd(in z);
            }

            var player = new SolverPlayerState
            {
                Position = pos,
                MoveSpeedYalmsPerSec = WalkSpeedYps,
                IsCasting = isCasting,
                RemainingCastSec = isCasting ? castRemainMs * 0.001f : 0f,
                SlidecastWindowActive = slidecastOpen,
                EffectiveGcdSec = 2.5f,
                CurrentCastTotalSec = isCasting ? castTotalMs * 0.001f : 0f,
                NextCastDurationSec = castTotalMs * 0.001f,
                ValueZones = zones,
            };

            // 按距最近威胁的剩余可滑步周期数估算总滑步预算（单步 0.45s * 6y/s = 2.7y，双步棘轮 5.4y）。
            var earliestActiveStart = float.PositiveInfinity;
            for (var ai = 0; ai < activeCount; ai++)
                earliestActiveStart = MathF.Min(earliestActiveStart, activeBuf[ai].StartSec);
            var availableRatchetSteps = float.IsFinite(earliestActiveStart)
                ? Math.Clamp((int)MathF.Floor(MathF.Max(0f, earliestActiveStart - nowSec - cfg.SnapshotCushionSec) / 2.5f) + 1, 1, 2)
                : 1;
            var slidecastReach = 2.7f * availableRatchetSteps;

            var cv = enableTurretAndLookahead
                ? CombatValueField.CreateCaster(
                    Vector2.Zero,
                    targetHitboxRadiusYalms: BossHitboxRadius,
                    isCasting: isCasting,
                    remainingCastSec: player.RemainingCastSec,
                    slidecastReachYalms: slidecastReach,
                    valueZones: zones)
                : CombatValueField.None;

            var res = solver.Solve(
                ws,
                in domain,
                activeBuf.AsSpan(0, activeCount),
                HardConstraintBuffer.Empty,
                in cv,
                in player,
                nowSec,
                in cfg,
                futureBuf.AsSpan(0, futureCount));

            var prevPos = pos;
            if (res.NeedsMove && res.MovePermittedNow)
                pos = StepTowards(pos, res.NextWaypoint, WalkSpeedYps * StepSec);

            var movedDist = Vector2.Distance(prevPos, pos);
            var gcdActiveThisFrame = true;

            if (movedDist > 0.02f && isCasting && !slidecastOpen)
            {
                // 非滑步窗内发生位移导致非自愿断条，损失该读条进度并重开下一咏唱。
                tracker.RecordCastInterrupt(isInvoluntary: true, isUnforced: !res.MustInterruptCast);
                isCasting = false;
                castRemainMs = 0L;
                gcdCooldownMs = 300L;
                gcdActiveThisFrame = false;
            }
            else if (isCasting)
            {
                castRemainMs -= StepMs;
                if (castRemainMs <= 0L)
                {
                    tracker.RecordCompletedGcd();
                    isCasting = false;
                    gcdCooldownMs = gcdCycleMs - castTotalMs;
                }
            }
            else
            {
                gcdCooldownMs -= StepMs;
                if (gcdCooldownMs <= 0L)
                {
                    isCasting = true;
                    castRemainMs = castTotalMs;
                }
            }

            // 真实几何快照受击裁决。
            for (var hi = 0; hi < adjudicateHazards.Length; hi++)
            {
                if (adjudicated[hi])
                    continue;
                if (nowSec + 1e-4f >= adjudicateHazards[hi].StartSec)
                {
                    adjudicated[hi] = true;
                    if (adjudicateHazards[hi].SignedDistance(pos) < 0f)
                        tracker.RecordUnplannedHit(isFatal: false);
                }
            }

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: StepMs,
                PlayerX: pos.X,
                PlayerZ: pos.Y,
                BossTargetable: true,
                GcdActiveThisFrame: gcdActiveThisFrame,
                IsMeleeRole: false,
                OutOfMeleeRange: false));
        }

        return tracker.FinalizeReport(
            fightKey: enableTurretAndLookahead ? "S1B_CASTER_CANDIDATE" : "S1B_CASTER_BASELINE",
            encounterKey: "bench-s1-alternating-waves",
            perspectiveJob: "BlackMage",
            strategyPresetId: enableTurretAndLookahead ? "caster-turret-multiwave" : "greedy-no-turret");
    }

    private static Vector2 StepTowards(Vector2 current, Vector2 target, float maxStep)
    {
        var delta = target - current;
        var dist = delta.Length();
        if (!float.IsFinite(dist) || dist <= 1e-5f)
            return current;
        return dist <= maxStep ? target : current + (delta / dist) * maxStep;
    }
}

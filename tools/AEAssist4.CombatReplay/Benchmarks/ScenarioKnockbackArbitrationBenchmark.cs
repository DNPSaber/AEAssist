using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 场景 3（击退 + 近战输出：有防击退 Plan A vs 无防击退/倒计时 &lt;1.2s 回退 Plan B）：
/// 端到端驱动 <see cref="KnockbackArbitrator"/>、<see cref="KnockbackPreImage"/> 与 <see cref="HybridAvoidanceSolver"/>，
/// 在坦克（战士）近战输出视角下验证：
/// 1. Plan A（防击退就绪并观测上身）100% 保持近战环与零多余位移；
/// 2. Plan B（防击退冷却中 + 倒计时 &lt;1.2s 未观测免疫 Buff 强制回退预定位）零非计划吃伤与零掉崖。
/// </summary>
internal static class ScenarioKnockbackArbitrationBenchmark
{
    private const long StepMs = 50L;
    private const float StepSec = 0.05f;
    private const float WalkSpeedYps = 6.0f;
    private const float ArenaRadius = 16.0f;
    private const float BossHitboxRadius = 2.0f;
    private const float MeleeMaxRangeYalms = BossHitboxRadius + 3.0f;

    /// <summary>运行场景 3 击退仲裁双方案验证基准。</summary>
    public static FourAxisBenchmarkScenarioResult Run()
    {
        var sw = Stopwatch.StartNew();
        var invariantFailures = new List<string>();

        var planAReport = SimulatePlanA(invariantFailures, out var planASavedMoveYalms, out var planASavedGcds);
        var planBReport = SimulatePlanBAndTimeoutFallback(invariantFailures, out var fallbackTriggeredUnder1Point2Sec);

        // Plan A（主方案）门禁：100% 近战零超距、零多余位移、机制零失误。
        var planAThresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.99,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.0,
            MinPositionalHitRate = 0.0,
            MaxTotalMovedYalms = 0.05,
            MaxOscillationRatio = 0.0,
            MaxWastedMobilityActions = 0,
        };

        // Plan B（无防击退 + <1.2s 回退次级路径）门禁：严守零非计划吃伤与零掉崖。
        var planBThresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.60,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.45,
            MinPositionalHitRate = 0.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
        };

        var gateA = FourAxisBenchmarkGate.Evaluate(planAReport, planAThresholds, isMeleeOrTankRoleOverride: true);
        var gateB = FourAxisBenchmarkGate.Evaluate(planBReport, planBThresholds, isMeleeOrTankRoleOverride: true);

        // 对照基线（无防击退强制 Plan B 预定位与击退离场）vs 候选（Plan A 防击退留场）：移动距离与超距均下降 100%。
        var comparison = FourAxisBenchmarkGate.Compare(
            baseline: planBReport,
            candidate: planAReport,
            new FourAxisComparisonGatePolicy
            {
                RequireMechanismZeroRegression = true,
                RequireCandidateMechanismZeroError = true,
                MinMoveDistanceReductionPct = 95.0,
                MinOutOfMeleeReductionPct = 95.0,
                MaxGcdUptimeRegressionRatio = 0.0,
            },
            scenarioId: "S3_KnockbackArbitration_Tank",
            baselineLabel: "planB-preposition-fallback",
            candidateLabel: "planA-anti-kb-stay");

        if (!fallbackTriggeredUnder1Point2Sec)
            invariantFailures.Add("knockback_fallback_under_1_2s_without_buff_not_triggered");
        if (planASavedMoveYalms < 8.0f)
            invariantFailures.Add("planA_net_saved_move_below_8y");
        if (planASavedGcds < 0.5f)
            invariantFailures.Add("planA_net_saved_gcds_below_0_5");

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"planA: move={planAReport.Movement.TotalMoveDistanceYalms:F2}y oor={planAReport.Output.OutOfMeleeRangeRatio:P1} savedEst={planASavedMoveYalms:F1}y/{planASavedGcds:F2}gcd"),
            string.Create(inv, $"planB+fallback(<1.2s): hits={planBReport.Mechanism.UnplannedHits} fatal={planBReport.Mechanism.FatalViolations} goals={planBReport.Mechanism.MandatoryGoalsSucceeded}/{planBReport.Mechanism.MandatoryGoalsTotal} fallbackTriggered={fallbackTriggeredUnder1Point2Sec}"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S3_KnockbackArbitration_Tank",
            ScenarioGroup = "S3",
            Title = "Knockback Plan A (Anti-KB Melee Stay) vs Plan B / <1.2s Fallback (Tank)",
            PerspectiveJob = "Warrior",
            Role = nameof(JobRole.Tank),
            Passed = gateA.Passed && gateB.Passed && comparison.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = gateA,
            SecondaryGateResult = gateB,
            Comparison = comparison,
            Highlights = highlights,
            InvariantFailures = invariantFailures,
        };
    }

    private static FourAxisEvaluationReport SimulatePlanA(
        List<string> invariantFailures,
        out float maxSavedMoveYalms,
        out float maxSavedGcds)
    {
        maxSavedMoveYalms = 0f;
        maxSavedGcds = 0f;

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, ArenaRadius);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 两次连续径向 14y 击退（分别在 t=3.0s 与 t=8.0s 判定），站在 r=3.5y 若无防击退会被推至 17.5y > 16y 掉崖。
        var kb1 = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 14.0f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var kb2 = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 14.0f, impactSec: 8.0f, canBePreventedByAntiKnockback: true);
        var meleeValue = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: BossHitboxRadius, targetFacingRad: 0f);

        var tracker = new FourAxisMetricsTracker();
        var pos = new Vector2(0f, 3.5f);
        var kb1Resolved = false;
        var kb2Resolved = false;
        var planASelected = false;
        var alreadyImmuneSelected = false;
        var hazardBuf = new HazardPrimitive[1];

        for (long atMs = 0L; atMs <= 10_000L; atMs += StepMs)
        {
            var nowSec = atMs * 0.001f;
            KnockbackPreImage? activeKb = nowSec <= 3.1f ? kb1 : (nowSec >= 5.0f && nowSec <= 8.1f ? kb2 : null);

            var hasObservedBuff = (nowSec >= 1.2f && nowSec <= 3.5f) || (nowSec >= 6.2f && nowSec <= 8.5f);
            var buffRemSec = hasObservedBuff ? 4.5f : 0f;

            var hazardCount = 0;
            if (activeKb.HasValue)
            {
                var kb = activeKb.Value;
                var arbInput = new KnockbackArbitrationInput
                {
                    Knockback = kb,
                    PlayerPositionXZ = pos,
                    PlayerMoveSpeedYps = WalkSpeedYps,
                    EffectiveGcdSec = 2.5f,
                    NowSec = nowSec,
                    HasObservedImmunityBuff = hasObservedBuff,
                    ObservedImmunityRemainingSec = buffRemSec,
                    IsAntiKnockbackSkillReady = !hasObservedBuff,
                    IsAntiKnockbackScheduled = !hasObservedBuff,
                    CombatValue = meleeValue,
                };
                var arbPlan = KnockbackArbitrator.Evaluate(in arbInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
                if (arbPlan.Mode == KnockbackArbitrationMode.PlanA_UseAntiKnockback)
                {
                    planASelected = true;
                    maxSavedMoveYalms = MathF.Max(maxSavedMoveYalms, arbPlan.NetSavedMoveDistanceYalms);
                    maxSavedGcds = MathF.Max(maxSavedGcds, arbPlan.NetSavedGcds);
                }
                else if (arbPlan.Mode == KnockbackArbitrationMode.AlreadyImmuneStay)
                {
                    alreadyImmuneSelected = true;
                }

                if (!arbPlan.SuppressKnockbackPreImage)
                {
                    hazardBuf[0] = kb.ToHazardPrimitive(in arena, id: 301u);
                    hazardCount = 1;
                }
            }

            var player = new SolverPlayerState
            {
                Position = pos,
                MoveSpeedYalmsPerSec = WalkSpeedYps,
                HasObservedAntiKnockbackImmunity = hasObservedBuff,
                AntiKnockbackImmunityRemainingSec = buffRemSec,
                EffectiveGcdSec = 2.5f,
            };

            var res = solver.Solve(ws, in domain, hazardBuf.AsSpan(0, hazardCount), HardConstraintBuffer.Empty, in meleeValue, in player, nowSec, in cfg);
            if (res.NeedsMove && res.MovePermittedNow)
                pos = StepTowards(pos, res.NextWaypoint, WalkSpeedYps * StepSec);

            if (!kb1Resolved && nowSec + 1e-4f >= kb1.ImpactSec)
            {
                kb1Resolved = true;
                AdjudicateKnockback(in kb1, in arena, ref pos, hasObservedBuff, buffRemSec, nowSec, tracker);
            }

            if (!kb2Resolved && nowSec + 1e-4f >= kb2.ImpactSec)
            {
                kb2Resolved = true;
                AdjudicateKnockback(in kb2, in arena, ref pos, hasObservedBuff, buffRemSec, nowSec, tracker);
            }

            var outOfMelee = Vector2.Distance(pos, Vector2.Zero) > MeleeMaxRangeYalms + 0.05f;
            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: StepMs,
                PlayerX: pos.X,
                PlayerZ: pos.Y,
                BossTargetable: true,
                GcdActiveThisFrame: !outOfMelee,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee));
        }

        if (!planASelected)
            invariantFailures.Add("planA_anti_knockback_mode_never_selected");
        if (!alreadyImmuneSelected)
            invariantFailures.Add("planA_already_immune_stay_never_observed");

        return tracker.FinalizeReport(
            fightKey: "S3_KNOCKBACK_PLAN_A",
            encounterKey: "bench-s3-knockback-arbitration",
            perspectiveJob: "Warrior",
            strategyPresetId: "planA-anti-kb-stay",
            totalGcdCountOverride: 4);
    }

    private static FourAxisEvaluationReport SimulatePlanBAndTimeoutFallback(
        List<string> invariantFailures,
        out bool fallbackTriggeredUnder1Point2Sec)
    {
        fallbackTriggeredUnder1Point2Sec = false;

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, ArenaRadius);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 波次 1 (t=0..3.0s)：防击退技能冷却中 -> PlanB_PrePositionMandatory，提前走入逆像安全区。
        // 波次 2 (t=5.5..8.5s)：防击退已排程但在倒计时跌破 1.2s (剩余 1.15s) 时仍未观测到 Buff -> 立刻切换 PlanA_FallbackPrePosition 保命！
        var kb1 = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 14.0f, impactSec: 3.0f, canBePreventedByAntiKnockback: true);
        var kb2 = KnockbackPreImage.CreateRadial(Vector2.Zero, distanceYalms: 14.0f, impactSec: 8.5f, canBePreventedByAntiKnockback: true);
        var meleeValue = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: BossHitboxRadius, targetFacingRad: 0f);

        var tracker = new FourAxisMetricsTracker();
        var pos = new Vector2(0f, 3.5f);
        var kb1Resolved = false;
        var kb2Resolved = false;
        var mandatoryPlanBSelected = false;
        var hazardBuf = new HazardPrimitive[1];

        for (long atMs = 0L; atMs <= 10_000L; atMs += StepMs)
        {
            var nowSec = atMs * 0.001f;
            var isWave1 = nowSec <= 3.05f;
            var isWave2 = nowSec >= 5.5f && nowSec <= 8.55f;

            var hazardCount = 0;
            if (isWave1 || isWave2)
            {
                var kb = isWave1 ? kb1 : kb2;
                var arbInput = new KnockbackArbitrationInput
                {
                    Knockback = kb,
                    PlayerPositionXZ = pos,
                    PlayerMoveSpeedYps = WalkSpeedYps,
                    EffectiveGcdSec = 2.5f,
                    NowSec = nowSec,
                    HasObservedImmunityBuff = false,
                    ObservedImmunityRemainingSec = 0f,
                    IsAntiKnockbackSkillReady = isWave2,
                    IsAntiKnockbackScheduled = isWave2,
                    CombatValue = meleeValue,
                };
                var arbPlan = KnockbackArbitrator.Evaluate(in arbInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
                if (isWave1 && arbPlan.Mode == KnockbackArbitrationMode.PlanB_PrePositionMandatory)
                    mandatoryPlanBSelected = true;
                if (isWave2 && arbPlan.Mode == KnockbackArbitrationMode.PlanA_FallbackPrePosition && arbPlan.ShouldFallbackToAvoidance)
                    fallbackTriggeredUnder1Point2Sec = true;

                if (!arbPlan.SuppressKnockbackPreImage)
                {
                    hazardBuf[0] = kb.ToHazardPrimitive(in arena, id: isWave1 ? 302u : 303u);
                    hazardCount = 1;
                }
            }

            var player = SolverPlayerState.Standing(pos, WalkSpeedYps);
            var res = solver.Solve(ws, in domain, hazardBuf.AsSpan(0, hazardCount), HardConstraintBuffer.Empty, in meleeValue, in player, nowSec, in cfg);
            if (res.NeedsMove && res.MovePermittedNow)
                pos = StepTowards(pos, res.NextWaypoint, WalkSpeedYps * StepSec);

            if (!kb1Resolved && nowSec + 1e-4f >= kb1.ImpactSec)
            {
                kb1Resolved = true;
                AdjudicateKnockback(in kb1, in arena, ref pos, hasObservedBuff: false, buffRemSec: 0f, nowSec, tracker);
            }

            if (!kb2Resolved && nowSec + 1e-4f >= kb2.ImpactSec)
            {
                kb2Resolved = true;
                AdjudicateKnockback(in kb2, in arena, ref pos, hasObservedBuff: false, buffRemSec: 0f, nowSec, tracker);
            }

            var outOfMelee = Vector2.Distance(pos, Vector2.Zero) > MeleeMaxRangeYalms + 0.05f;
            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: StepMs,
                PlayerX: pos.X,
                PlayerZ: pos.Y,
                BossTargetable: true,
                GcdActiveThisFrame: !outOfMelee,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee));
        }

        if (!mandatoryPlanBSelected)
            invariantFailures.Add("planB_mandatory_preposition_never_selected_when_on_cd");

        return tracker.FinalizeReport(
            fightKey: "S3_KNOCKBACK_PLAN_B_FALLBACK",
            encounterKey: "bench-s3-knockback-arbitration",
            perspectiveJob: "Warrior",
            strategyPresetId: "planB-preposition-fallback",
            totalGcdCountOverride: 3);
    }

    private static void AdjudicateKnockback(
        in KnockbackPreImage kb,
        in ArenaBounds arena,
        ref Vector2 pos,
        bool hasObservedBuff,
        float buffRemSec,
        float nowSec,
        FourAxisMetricsTracker tracker)
    {
        if (kb.IsExemptByImmunity(hasObservedBuff, buffRemSec, nowSec))
        {
            tracker.RecordMandatoryGoalOutcome(succeeded: true);
            return;
        }

        var safety = KnockbackPreImage.EvaluateLandingSafety(
            in kb,
            pos,
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec,
            out var landing,
            out var clampedLanding,
            safetyMarginYalms: 0.25f);

        if (safety == KnockbackLandingSafety.Safe)
        {
            pos = landing;
            tracker.NotifyTeleportPosition(pos.X, pos.Y);
            tracker.RecordMandatoryGoalOutcome(succeeded: true);
        }
        else
        {
            pos = clampedLanding;
            tracker.NotifyTeleportPosition(pos.X, pos.Y);
            tracker.RecordUnplannedHit(isFatal: safety == KnockbackLandingSafety.OutOfBounds);
            tracker.RecordMandatoryGoalOutcome(succeeded: false);
        }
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

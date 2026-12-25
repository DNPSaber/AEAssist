using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>
/// 四轴基准自动化门禁验收器：
/// 对 <see cref="FourAxisEvaluationReport"/> 执行四大终极目标的显式阈值断言与逐项归因，
/// 并支持双版本（Baseline vs Candidate）差值计算与机制零退化硬门禁校验。
/// </summary>
public static class FourAxisBenchmarkGate
{
    private const double Epsilon = 1e-9;

    /// <summary>按阈值配置评估单份四轴评测报告，返回逐轴状态与逐项失败归因。</summary>
    public static FourAxisGateResult Evaluate(
        FourAxisEvaluationReport report,
        FourAxisGateThresholds? thresholds = null,
        bool? isMeleeOrTankRoleOverride = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        var cfg = thresholds ?? FourAxisGateThresholds.Default;
        var isMeleeOrTank = isMeleeOrTankRoleOverride ?? IsMeleeOrTankJob(report.PerspectiveJob);

        var checks = new List<FourAxisGateCheckResult>(20);

        // ──────────────── 轴 1：机制零失误 ────────────────
        var m = report.Mechanism;
        AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "mechanism.unplannedHits", m.UnplannedHits, cfg.MaxUnplannedHits, "unplanned_hits_exceeded");
        AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "mechanism.fatalViolations", m.FatalViolations, cfg.MaxFatalViolations, "fatal_violations_exceeded");
        AddMinCheck(checks, FourAxisGateAxis.Mechanism, "mechanism.mandatoryGoalSuccessRate", m.MandatoryGoalSuccessRate, cfg.MinMandatoryGoalSuccessRate, "mandatory_goal_rate_below_threshold");
        AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "mechanism.stayStillViolations", m.StayStillViolations, cfg.MaxStayStillViolations, "stay_still_violations_exceeded");
        AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "mechanism.lookAwayViolations", m.LookAwayViolations, cfg.MaxLookAwayViolations, "look_away_violations_exceeded");

        // ──────────────── 轴 2：输出保持 ────────────────
        var o = report.Output;
        if (o.BossTargetableMs > 0L)
        {
            AddMinCheck(checks, FourAxisGateAxis.Output, "output.gcdUptimeRatio", o.GcdUptimeRatio, cfg.MinGcdUptimeRatio, "gcd_uptime_below_threshold");
        }
        else
        {
            AddSkippedCheck(checks, FourAxisGateAxis.Output, "output.gcdUptimeRatio", o.GcdUptimeRatio, cfg.MinGcdUptimeRatio, ">=", "skipped_no_targetable_window");
        }

        AddMaxCheck(checks, FourAxisGateAxis.Output, "output.involuntaryCastInterrupts", o.InvoluntaryCastInterrupts, cfg.MaxInvoluntaryCastInterrupts, "involuntary_cast_interrupts_exceeded");

        if (cfg.MaxUnforcedCastInterrupts.HasValue)
        {
            AddMaxCheck(checks, FourAxisGateAxis.Output, "output.unforcedCastInterrupts", o.UnforcedCastInterrupts, cfg.MaxUnforcedCastInterrupts.Value, "unforced_cast_interrupts_exceeded");
        }

        if (cfg.MaxOutOfMeleeRangeRatio.HasValue)
        {
            if (isMeleeOrTank && o.BossTargetableMs > 0L)
            {
                AddMaxCheck(checks, FourAxisGateAxis.Output, "output.outOfMeleeRangeRatio", o.OutOfMeleeRangeRatio, cfg.MaxOutOfMeleeRangeRatio.Value, "out_of_melee_range_ratio_exceeded");
            }
            else
            {
                var skipReason = !isMeleeOrTank ? "skipped_non_melee_role" : "skipped_no_targetable_window";
                AddSkippedCheck(checks, FourAxisGateAxis.Output, "output.outOfMeleeRangeRatio", o.OutOfMeleeRangeRatio, cfg.MaxOutOfMeleeRangeRatio.Value, "<=", skipReason);
            }
        }

        if (o.PositionalAttempts > 0)
        {
            AddMinCheck(checks, FourAxisGateAxis.Output, "output.positionalHitRate", o.PositionalHitRate, cfg.MinPositionalHitRate, "positional_hit_rate_below_threshold");
        }
        else
        {
            AddSkippedCheck(checks, FourAxisGateAxis.Output, "output.positionalHitRate", o.PositionalHitRate, cfg.MinPositionalHitRate, ">=", "skipped_no_positional_attempts");
        }

        // ──────────────── 轴 3：极速转火 ────────────────
        var t = report.TargetSwitch;
        if (t.PriorityTargetWindows > 0)
        {
            AddMaxCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.missedWindows", t.MissedWindows, cfg.MaxMissedPriorityWindows, "missed_priority_target_windows_exceeded");

            if (t.SwitchedWindows > 0)
            {
                AddMaxCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.switchLatencyP95Ms", t.SwitchLatencyP95Ms, cfg.MaxTargetSwitchP95Ms, "target_switch_p95_exceeded");
                AddMaxCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.switchLatencyMaxMs", t.SwitchLatencyMaxMs, cfg.MaxTargetSwitchMaxMs, "target_switch_max_exceeded");
            }
            else
            {
                checks.Add(new FourAxisGateCheckResult
                {
                    Axis = FourAxisGateAxis.TargetSwitch,
                    MetricKey = "targetSwitch.switchedWindows",
                    Passed = false,
                    Skipped = false,
                    ActualValue = 0.0,
                    ThresholdValue = t.PriorityTargetWindows,
                    Comparator = ">=",
                    ReasonCode = "no_priority_target_switched",
                });
            }

            if (cfg.MaxFirstHitLatencyP95Ms.HasValue)
            {
                if (t.HitWindows > 0)
                    AddMaxCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.firstHitLatencyP95Ms", t.FirstHitLatencyP95Ms, cfg.MaxFirstHitLatencyP95Ms.Value, "first_hit_p95_exceeded");
                else
                    AddSkippedCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.firstHitLatencyP95Ms", t.FirstHitLatencyP95Ms, cfg.MaxFirstHitLatencyP95Ms.Value, "<=", "skipped_no_hit_samples");
            }

            if (cfg.MaxFirstHitLatencyMaxMs.HasValue)
            {
                if (t.HitWindows > 0)
                    AddMaxCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.firstHitLatencyMaxMs", t.FirstHitLatencyMaxMs, cfg.MaxFirstHitLatencyMaxMs.Value, "first_hit_max_exceeded");
                else
                    AddSkippedCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.firstHitLatencyMaxMs", t.FirstHitLatencyMaxMs, cfg.MaxFirstHitLatencyMaxMs.Value, "<=", "skipped_no_hit_samples");
            }
        }
        else
        {
            AddSkippedCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.switchLatencyP95Ms", t.SwitchLatencyP95Ms, cfg.MaxTargetSwitchP95Ms, "<=", "skipped_no_priority_targets");
            AddSkippedCheck(checks, FourAxisGateAxis.TargetSwitch, "targetSwitch.switchLatencyMaxMs", t.SwitchLatencyMaxMs, cfg.MaxTargetSwitchMaxMs, "<=", "skipped_no_priority_targets");
        }

        // ──────────────── 轴 4：移动精简与位移收益 ────────────────
        var mv = report.Movement;
        if (cfg.MaxTotalMovedYalms.HasValue)
        {
            AddMaxCheck(checks, FourAxisGateAxis.Movement, "movement.totalMoveDistanceYalms", mv.TotalMoveDistanceYalms, cfg.MaxTotalMovedYalms.Value, "total_moved_yalms_exceeded");
        }

        AddMaxCheck(checks, FourAxisGateAxis.Movement, "movement.oscillationRatio", mv.OscillationRatio, cfg.MaxOscillationRatio, "oscillation_ratio_exceeded");
        AddMaxCheck(checks, FourAxisGateAxis.Movement, "movement.wastedMobilityActionCount", mv.WastedMobilityActionCount, cfg.MaxWastedMobilityActions, "wasted_mobility_actions_exceeded");

        if (cfg.MinEstimatedWalkDistanceSavedYalms.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.Movement, "movement.estimatedWalkDistanceSavedYalms", mv.EstimatedWalkDistanceSavedYalms, cfg.MinEstimatedWalkDistanceSavedYalms.Value, "walk_distance_saved_below_threshold");
        }

        if (cfg.MinEstimatedGcdsSaved.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.Movement, "movement.estimatedGcdsSaved", mv.EstimatedGcdsSaved, cfg.MinEstimatedGcdsSaved.Value, "gcds_saved_below_threshold");
        }

        var verdicts = BuildAxisVerdicts(checks);
        var failures = checks.Where(static c => !c.Passed).ToArray();
        var mechPass = verdicts[0].Passed;
        var outPass = verdicts[1].Passed;
        var swPass = verdicts[2].Passed;
        var movPass = verdicts[3].Passed;

        return new FourAxisGateResult
        {
            FightKey = report.FightKey,
            PerspectiveJob = report.PerspectiveJob,
            EvaluatedAsMeleeOrTank = isMeleeOrTank,
            Passed = failures.Length == 0,
            MechanismPassed = mechPass,
            OutputPassed = outPass,
            TargetSwitchPassed = swPass,
            MovementPassed = movPass,
            AxisVerdicts = verdicts,
            Checks = checks,
            Failures = failures,
            Thresholds = cfg,
            Report = report,
        };
    }

    /// <summary>对比基线版本与候选版本的四轴报告，生成差值报告并执行机制零退化与改善门禁校验。</summary>
    public static FourAxisComparisonReport Compare(
        FourAxisEvaluationReport baseline,
        FourAxisEvaluationReport candidate,
        FourAxisComparisonGatePolicy? policy = null,
        string scenarioId = "",
        string baselineLabel = "baseline",
        string candidateLabel = "candidate")
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        var cfg = policy ?? FourAxisComparisonGatePolicy.Default;

        var moveReductionPct = ComputeReductionPct(baseline.Movement.TotalMoveDistanceYalms, candidate.Movement.TotalMoveDistanceYalms);
        var oorReductionPct = ComputeReductionPct(baseline.Output.OutOfMeleeRangeRatio, candidate.Output.OutOfMeleeRangeRatio);
        var swP95ReductionMs = Math.Round(baseline.TargetSwitch.SwitchLatencyP95Ms - candidate.TargetSwitch.SwitchLatencyP95Ms, 2);
        var swMaxReductionMs = baseline.TargetSwitch.SwitchLatencyMaxMs - candidate.TargetSwitch.SwitchLatencyMaxMs;
        var hitP95ReductionMs = Math.Round(baseline.TargetSwitch.FirstHitLatencyP95Ms - candidate.TargetSwitch.FirstHitLatencyP95Ms, 2);
        var intrReduction = baseline.Output.InvoluntaryCastInterrupts - candidate.Output.InvoluntaryCastInterrupts;

        var delta = new FourAxisComparisonDelta
        {
            UnplannedHitsDelta = candidate.Mechanism.UnplannedHits - baseline.Mechanism.UnplannedHits,
            FatalViolationsDelta = candidate.Mechanism.FatalViolations - baseline.Mechanism.FatalViolations,
            MandatoryGoalSuccessRateDelta = Math.Round(candidate.Mechanism.MandatoryGoalSuccessRate - baseline.Mechanism.MandatoryGoalSuccessRate, 6),
            StayStillViolationsDelta = candidate.Mechanism.StayStillViolations - baseline.Mechanism.StayStillViolations,
            LookAwayViolationsDelta = candidate.Mechanism.LookAwayViolations - baseline.Mechanism.LookAwayViolations,
            GcdUptimeRatioDelta = Math.Round(candidate.Output.GcdUptimeRatio - baseline.Output.GcdUptimeRatio, 6),
            InvoluntaryCastInterruptsDelta = candidate.Output.InvoluntaryCastInterrupts - baseline.Output.InvoluntaryCastInterrupts,
            CastInterruptReductionCount = intrReduction,
            OutOfMeleeRangeMsDelta = candidate.Output.OutOfMeleeRangeMs - baseline.Output.OutOfMeleeRangeMs,
            OutOfMeleeRangeRatioDelta = Math.Round(candidate.Output.OutOfMeleeRangeRatio - baseline.Output.OutOfMeleeRangeRatio, 6),
            OutOfMeleeReductionPct = Math.Round(oorReductionPct, 2),
            PositionalHitRateDelta = Math.Round(candidate.Output.PositionalHitRate - baseline.Output.PositionalHitRate, 6),
            TargetSwitchP95DeltaMs = Math.Round(candidate.TargetSwitch.SwitchLatencyP95Ms - baseline.TargetSwitch.SwitchLatencyP95Ms, 2),
            TargetSwitchP95ReductionMs = swP95ReductionMs,
            TargetSwitchMaxDeltaMs = candidate.TargetSwitch.SwitchLatencyMaxMs - baseline.TargetSwitch.SwitchLatencyMaxMs,
            TargetSwitchMaxReductionMs = swMaxReductionMs,
            FirstHitP95ReductionMs = hitP95ReductionMs,
            TotalMovedDeltaYalms = Math.Round(candidate.Movement.TotalMoveDistanceYalms - baseline.Movement.TotalMoveDistanceYalms, 4),
            MoveDistanceReductionPct = Math.Round(moveReductionPct, 2),
            OscillationRatioDelta = Math.Round(candidate.Movement.OscillationRatio - baseline.Movement.OscillationRatio, 6),
            EstimatedWalkDistanceSavedDeltaYalms = Math.Round(candidate.Movement.EstimatedWalkDistanceSavedYalms - baseline.Movement.EstimatedWalkDistanceSavedYalms, 4),
            EstimatedGcdsSavedDelta = Math.Round(candidate.Movement.EstimatedGcdsSaved - baseline.Movement.EstimatedGcdsSaved, 4),
        };

        var checks = new List<FourAxisGateCheckResult>(12);
        var mechZeroRegOk = true;

        if (cfg.RequireMechanismZeroRegression)
        {
            mechZeroRegOk &= AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "compare.unplannedHitsDelta", delta.UnplannedHitsDelta, 0.0, "mechanism_unplanned_hits_regressed");
            mechZeroRegOk &= AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "compare.fatalViolationsDelta", delta.FatalViolationsDelta, 0.0, "mechanism_fatal_violations_regressed");
            mechZeroRegOk &= AddMinCheck(checks, FourAxisGateAxis.Mechanism, "compare.mandatoryGoalSuccessRateDelta", delta.MandatoryGoalSuccessRateDelta, 0.0, "mechanism_mandatory_goal_regressed");
            mechZeroRegOk &= AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "compare.stayStillViolationsDelta", delta.StayStillViolationsDelta, 0.0, "mechanism_stay_still_regressed");
            mechZeroRegOk &= AddMaxCheck(checks, FourAxisGateAxis.Mechanism, "compare.lookAwayViolationsDelta", delta.LookAwayViolationsDelta, 0.0, "mechanism_look_away_regressed");
        }

        if (cfg.RequireCandidateMechanismZeroError)
        {
            var zeroOk = candidate.Mechanism.PassedZeroErrorGate;
            mechZeroRegOk &= zeroOk;
            checks.Add(new FourAxisGateCheckResult
            {
                Axis = FourAxisGateAxis.Mechanism,
                MetricKey = "compare.candidateZeroErrorGate",
                Passed = zeroOk,
                Skipped = false,
                ActualValue = zeroOk ? 1.0 : 0.0,
                ThresholdValue = 1.0,
                Comparator = "==",
                ReasonCode = zeroOk ? "ok" : "candidate_mechanism_zero_error_failed",
            });
        }

        if (cfg.MinMoveDistanceReductionPct.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.Movement, "compare.moveDistanceReductionPct", delta.MoveDistanceReductionPct, cfg.MinMoveDistanceReductionPct.Value, "move_distance_reduction_below_target");
        }

        if (cfg.MinOutOfMeleeReductionPct.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.Output, "compare.outOfMeleeReductionPct", delta.OutOfMeleeReductionPct, cfg.MinOutOfMeleeReductionPct.Value, "out_of_melee_reduction_below_target");
        }

        if (cfg.MinCastInterruptReductionCount.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.Output, "compare.castInterruptReductionCount", delta.CastInterruptReductionCount, cfg.MinCastInterruptReductionCount.Value, "cast_interrupt_reduction_below_target");
        }

        if (cfg.MinTargetSwitchP95ReductionMs.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.TargetSwitch, "compare.targetSwitchP95ReductionMs", delta.TargetSwitchP95ReductionMs, cfg.MinTargetSwitchP95ReductionMs.Value, "target_switch_p95_reduction_below_target");
        }

        if (cfg.MaxGcdUptimeRegressionRatio.HasValue)
        {
            var minDelta = -Math.Abs(cfg.MaxGcdUptimeRegressionRatio.Value);
            AddMinCheck(checks, FourAxisGateAxis.Output, "compare.gcdUptimeRatioDelta", delta.GcdUptimeRatioDelta, minDelta, "gcd_uptime_regressed");
        }

        if (cfg.MaxOscillationRatioIncrease.HasValue)
        {
            AddMaxCheck(checks, FourAxisGateAxis.Movement, "compare.oscillationRatioDelta", delta.OscillationRatioDelta, cfg.MaxOscillationRatioIncrease.Value, "oscillation_ratio_regressed");
        }

        if (cfg.MinWalkDistanceSavedGainYalms.HasValue)
        {
            AddMinCheck(checks, FourAxisGateAxis.Movement, "compare.estimatedWalkDistanceSavedDeltaYalms", delta.EstimatedWalkDistanceSavedDeltaYalms, cfg.MinWalkDistanceSavedGainYalms.Value, "walk_distance_saved_gain_below_target");
        }

        var failures = checks.Where(static c => !c.Passed).ToArray();

        return new FourAxisComparisonReport
        {
            ScenarioId = string.IsNullOrWhiteSpace(scenarioId) ? candidate.FightKey : scenarioId,
            BaselineLabel = string.IsNullOrWhiteSpace(baselineLabel) ? "baseline" : baselineLabel,
            CandidateLabel = string.IsNullOrWhiteSpace(candidateLabel) ? "candidate" : candidateLabel,
            Baseline = baseline,
            Candidate = candidate,
            Delta = delta,
            Passed = failures.Length == 0,
            MechanismZeroRegressionPassed = mechZeroRegOk,
            Checks = checks,
            Failures = failures,
        };
    }

    /// <summary>按受测职业名判断是否属于近战输出或坦克职能（用于门控近战超距指标，与回放口径保持一致）。</summary>
    public static bool IsMeleeOrTankJob(string? perspectiveJob)
    {
        if (string.IsNullOrWhiteSpace(perspectiveJob))
            return false;

        var trimmed = perspectiveJob.Trim();
        if (Enum.TryParse<JobId>(trimmed, ignoreCase: true, out var parsedJob) && parsedJob != default)
        {
            var role = ReplayInputLoader.ResolveJobRole(parsedJob);
            return role is JobRole.MeleeDps or JobRole.Tank;
        }

        return trimmed.ToUpperInvariant() switch
        {
            "PLD" or "WAR" or "DRK" or "GNB" or "GLA" or "MRD" => true,
            "MNK" or "DRG" or "NIN" or "SAM" or "RPR" or "VPR" or "PGL" or "LNC" or "ROG" => true,
            _ => false,
        };
    }

    private static double ComputeReductionPct(double baselineValue, double candidateValue)
    {
        if (!double.IsFinite(baselineValue) || !double.IsFinite(candidateValue))
            return double.NaN;
        if (baselineValue <= Epsilon)
            return candidateValue <= Epsilon ? 0.0 : -100.0;
        return ((baselineValue - candidateValue) / baselineValue) * 100.0;
    }

    private static bool AddMaxCheck(
        List<FourAxisGateCheckResult> checks,
        FourAxisGateAxis axis,
        string metricKey,
        double actual,
        double maxAllowed,
        string failReason)
    {
        var passed = double.IsFinite(actual) && double.IsFinite(maxAllowed) && actual <= maxAllowed + Epsilon;
        checks.Add(new FourAxisGateCheckResult
        {
            Axis = axis,
            MetricKey = metricKey,
            Passed = passed,
            Skipped = false,
            ActualValue = actual,
            ThresholdValue = maxAllowed,
            Comparator = "<=",
            ReasonCode = passed ? "ok" : failReason,
        });
        return passed;
    }

    private static bool AddMinCheck(
        List<FourAxisGateCheckResult> checks,
        FourAxisGateAxis axis,
        string metricKey,
        double actual,
        double minRequired,
        string failReason)
    {
        var passed = double.IsFinite(actual) && double.IsFinite(minRequired) && actual + Epsilon >= minRequired;
        checks.Add(new FourAxisGateCheckResult
        {
            Axis = axis,
            MetricKey = metricKey,
            Passed = passed,
            Skipped = false,
            ActualValue = actual,
            ThresholdValue = minRequired,
            Comparator = ">=",
            ReasonCode = passed ? "ok" : failReason,
        });
        return passed;
    }

    private static void AddSkippedCheck(
        List<FourAxisGateCheckResult> checks,
        FourAxisGateAxis axis,
        string metricKey,
        double actual,
        double threshold,
        string comparator,
        string reasonCode)
    {
        checks.Add(new FourAxisGateCheckResult
        {
            Axis = axis,
            MetricKey = metricKey,
            Passed = true,
            Skipped = true,
            ActualValue = actual,
            ThresholdValue = threshold,
            Comparator = comparator,
            ReasonCode = reasonCode,
        });
    }

    private static FourAxisAxisVerdict[] BuildAxisVerdicts(List<FourAxisGateCheckResult> checks)
    {
        FourAxisGateAxis[] axes =
        [
            FourAxisGateAxis.Mechanism,
            FourAxisGateAxis.Output,
            FourAxisGateAxis.TargetSwitch,
            FourAxisGateAxis.Movement,
        ];

        var result = new FourAxisAxisVerdict[axes.Length];
        for (var i = 0; i < axes.Length; i++)
        {
            var axis = axes[i];
            var passedCount = 0;
            var failedCount = 0;
            var skippedCount = 0;
            for (var j = 0; j < checks.Count; j++)
            {
                var c = checks[j];
                if (c.Axis != axis)
                    continue;
                if (c.Skipped)
                    skippedCount++;
                else if (c.Passed)
                    passedCount++;
                else
                    failedCount++;
            }

            result[i] = new FourAxisAxisVerdict
            {
                Axis = axis,
                Passed = failedCount == 0,
                PassedCount = passedCount,
                FailedCount = failedCount,
                SkippedCount = skippedCount,
            };
        }

        return result;
    }
}

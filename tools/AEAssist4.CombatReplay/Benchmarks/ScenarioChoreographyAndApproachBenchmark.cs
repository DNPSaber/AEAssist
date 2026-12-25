using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 场景 6（战斗内脱距自动回贴与时间轴阶段编排软漂移 → 动态 PONR 硬承诺）：
/// <list type="bullet">
///   <item><description><b>S6A</b>：关闭 DutyFlow（<c>DutyFlow = false</c>）时 Boss 中途跳远 14y；验证近战脱距自动回贴消融（开启 OOR &lt; 20%，关闭 OOR &gt; 75%，0 受击）。</description></item>
///   <item><description><b>S6B</b>：基于 <see cref="PhaseChoreographyPlanner"/> 与 <see cref="CombatValueField.WithSoftDriftZone"/> 驱动 <c>game8</c> vs <c>cn-pug</c> 双攻略 <c>p1</c> 编排：
///   D1 武士在早期软漂移窗（<c>t=2.0..5.8s</c>）保持 6.0y 近战环内（0 早期超距），黑魔滑步窗顺滑位移（0 打断），双方均在 <c>t=8.0s</c> 前落位到相反锚点且 0 受击。</description></item>
/// </list>
/// </summary>
internal static class ScenarioChoreographyAndApproachBenchmark
{
    private const long StepMs = 50L;
    private const float StepSec = 0.05f;
    private const float WalkSpeedYps = 6.0f;
    private const float BossHitboxRadius = 3.0f;
    private const float MeleeMaxRangeYalms = 6.0f;
    private const float ArenaRadius = 20.0f;
    private const float SafetyMarginYalms = 0.25f;

    /// <summary>运行 S6A 与 S6B 两项场景基准。</summary>
    public static IReadOnlyList<FourAxisBenchmarkScenarioResult> Run() =>
    [
        RunS6ABossRepositionApproach(),
        RunS6BTimelineChoreographySoftDrift(),
    ];

    /// <summary>S6A：Boss 跳远 14y，验证战斗内自动回贴近战环（DutyFlow 关闭）。</summary>
    private static FourAxisBenchmarkScenarioResult RunS6ABossRepositionApproach()
    {
        var sw = Stopwatch.StartNew();
        var invariantFailures = new List<string>();

        var baseline = SimulateBossRepositionFight(new MechanicsSettings { AutoApproachTargetInCombat = false });
        var candidate = SimulateBossRepositionFight(new MechanicsSettings { AutoApproachTargetInCombat = true });

        if (baseline.Output.OutOfMeleeRangeRatio <= 0.75)
            invariantFailures.Add(string.Create(CultureInfo.InvariantCulture, $"s6a_baseline_oor_too_low:{baseline.Output.OutOfMeleeRangeRatio:F3}"));
        if (candidate.Output.OutOfMeleeRangeRatio >= 0.20)
            invariantFailures.Add(string.Create(CultureInfo.InvariantCulture, $"s6a_candidate_oor_too_high:{candidate.Output.OutOfMeleeRangeRatio:F3}"));

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.80,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.20,
            MinPositionalHitRate = 0.0,
            MaxOscillationRatio = 0.10,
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
                MinOutOfMeleeReductionPct = 55.0,
                MaxGcdUptimeRegressionRatio = 0.0,
            },
            scenarioId: "S6A_BossRepositionApproach_Melee",
            baselineLabel: "no-combat-approach",
            candidateLabel: "auto-combat-approach");

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"bossJump14y(dutyFlow=false): oor={baseline.Output.OutOfMeleeRangeRatio:P1}->{candidate.Output.OutOfMeleeRangeRatio:P1}"),
            string.Create(inv, $"uptime={baseline.Output.GcdUptimeRatio:P1}->{candidate.Output.GcdUptimeRatio:P1} move={candidate.Movement.TotalMoveDistanceYalms:F2}y osc={candidate.Movement.OscillationRatio:P1}"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S6A_BossRepositionApproach_Melee",
            ScenarioGroup = "S6",
            Title = "Boss 14y Reposition Re-Approach Ablation (DutyFlow Off, Samurai)",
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

    /// <summary>S6B：game8 vs cn-pug 双攻略 p1 阶段编排软漂移 → 动态 PONR 硬承诺。</summary>
    private static FourAxisBenchmarkScenarioResult RunS6BTimelineChoreographySoftDrift()
    {
        var sw = Stopwatch.StartNew();
        var invariantFailures = new List<string>();

        var game8D1 = new Vector2(-9.5f, 4.0f);
        var cnPugD1 = new Vector2(9.5f, 4.0f);
        var game8D4 = new Vector2(9.5f, -4.0f);
        var cnPugD4 = new Vector2(-9.5f, -4.0f);

        var game8Strat = BuildChoreographyStrategy("game8", game8D1, game8D4);
        var cnPugStrat = BuildChoreographyStrategy("cn-pug", cnPugD1, cnPugD4);

        var enabledSettings = new MechanicsSettings { EnableTimelineChoreography = true };
        var game8Sam = SimulateChoreographyMelee(game8Strat, game8D1, "game8", enabledSettings, out var g8EarlyOorMs, out var g8FinalDist, out var g8SawSoft, out var g8SawHard);
        var cnPugSam = SimulateChoreographyMelee(cnPugStrat, cnPugD1, "cn-pug", enabledSettings, out var cnEarlyOorMs, out var cnFinalDist, out var cnSawSoft, out var cnSawHard);
        var game8Blm = SimulateChoreographyCaster(game8Strat, game8D4, "game8", enabledSettings, out var g8BlmDist, out var g8BlmSlideMoves, out var g8BlmInterrupts);
        var cnPugBlm = SimulateChoreographyCaster(cnPugStrat, cnPugD4, "cn-pug", enabledSettings, out var cnBlmDist, out var cnBlmSlideMoves, out var cnBlmInterrupts);

        if (g8EarlyOorMs > 0L)
            invariantFailures.Add($"s6b_game8_d1_early_oor_ms:{g8EarlyOorMs}");
        if (cnEarlyOorMs > 0L)
            invariantFailures.Add($"s6b_cnpug_d1_early_oor_ms:{cnEarlyOorMs}");
        if (!g8SawSoft || !g8SawHard)
            invariantFailures.Add($"s6b_game8_d1_missing_stage:soft={g8SawSoft},hard={g8SawHard}");
        if (!cnSawSoft || !cnSawHard)
            invariantFailures.Add($"s6b_cnpug_d1_missing_stage:soft={cnSawSoft},hard={cnSawHard}");
        if (g8FinalDist > 1.25f)
            invariantFailures.Add(string.Create(CultureInfo.InvariantCulture, $"s6b_game8_d1_missed_spot:{g8FinalDist:F2}y"));
        if (cnFinalDist > 1.25f)
            invariantFailures.Add(string.Create(CultureInfo.InvariantCulture, $"s6b_cnpug_d1_missed_spot:{cnFinalDist:F2}y"));
        if (g8BlmDist > 1.25f)
            invariantFailures.Add(string.Create(CultureInfo.InvariantCulture, $"s6b_game8_d4_missed_spot:{g8BlmDist:F2}y"));
        if (cnBlmDist > 1.25f)
            invariantFailures.Add(string.Create(CultureInfo.InvariantCulture, $"s6b_cnpug_d4_missed_spot:{cnBlmDist:F2}y"));
        if (g8BlmInterrupts > 0 || cnBlmInterrupts > 0)
            invariantFailures.Add($"s6b_blm_cast_interrupts:game8={g8BlmInterrupts},cnpug={cnBlmInterrupts}");
        if (g8BlmSlideMoves == 0 || cnBlmSlideMoves == 0)
            invariantFailures.Add($"s6b_blm_missing_slidecast_glide:game8={g8BlmSlideMoves},cnpug={cnBlmSlideMoves}");

        var oppositeSpan = Vector2.Distance(game8D1, cnPugD1);
        if (oppositeSpan < 15.0f)
            invariantFailures.Add("s6b_strategies_not_opposite");

        var meleeThresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.70,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.35,
            MinPositionalHitRate = 0.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
        };

        var casterThresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.85,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 1.0,
            MinPositionalHitRate = 0.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
        };

        var primaryGate = FourAxisBenchmarkGate.Evaluate(game8Sam, meleeThresholds, isMeleeOrTankRoleOverride: true);
        var secondaryGate = FourAxisBenchmarkGate.Evaluate(game8Blm, casterThresholds, isMeleeOrTankRoleOverride: false);
        var cnPugSamGate = FourAxisBenchmarkGate.Evaluate(cnPugSam, meleeThresholds, isMeleeOrTankRoleOverride: true);
        var cnPugBlmGate = FourAxisBenchmarkGate.Evaluate(cnPugBlm, casterThresholds, isMeleeOrTankRoleOverride: false);

        if (!cnPugSamGate.Passed)
            invariantFailures.Add("s6b_cnpug_sam_gate_failed");
        if (!cnPugBlmGate.Passed)
            invariantFailures.Add("s6b_cnpug_blm_gate_failed");

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"D1 game8: earlyOOR={g8EarlyOorMs}ms finalDist={g8FinalDist:F2}y stages=(soft={g8SawSoft},hard={g8SawHard}) hits={game8Sam.Mechanism.UnplannedHits}"),
            string.Create(inv, $"D1 cn-pug: earlyOOR={cnEarlyOorMs}ms finalDist={cnFinalDist:F2}y stages=(soft={cnSawSoft},hard={cnSawHard}) hits={cnPugSam.Mechanism.UnplannedHits}"),
            string.Create(inv, $"D4 BLM slidecast: game8=(dist={g8BlmDist:F2}y,glides={g8BlmSlideMoves},int={g8BlmInterrupts}) cn-pug=(dist={cnBlmDist:F2}y,glides={cnBlmSlideMoves},int={cnBlmInterrupts})"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S6B_TimelineChoreographySoftDrift_CasterMelee",
            ScenarioGroup = "S6",
            Title = "game8 vs cn-pug p1 Choreography Soft Drift -> PONR Hard Commit (SAM + BLM)",
            PerspectiveJob = "Samurai",
            Role = nameof(JobRole.MeleeDps),
            Passed = primaryGate.Passed && secondaryGate.Passed && cnPugSamGate.Passed && cnPugBlmGate.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = primaryGate,
            SecondaryGateResult = secondaryGate,
            Highlights = highlights,
            InvariantFailures = invariantFailures,
        };
    }

    private static FourAxisEvaluationReport SimulateBossRepositionFight(MechanicsSettings settings)
    {
        var autoApproachInCombat = settings.AutoApproachTargetInCombat;
        const long durationMs = 10_000L;
        const long jumpAtMs = 1_000L;

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, ArenaRadius));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var tracker = new FourAxisMetricsTracker();

        var playerPos = new Vector2(0f, -4.5f);
        var playerFacing = MathF.PI;

        for (long elapsedMs = 0L; elapsedMs <= durationMs; elapsedMs += StepMs)
        {
            var nowSec = elapsedMs * 0.001f;
            var bossPos = elapsedMs < jumpAtMs ? Vector2.Zero : new Vector2(0f, -14.0f);
            var distToBoss = Vector2.Distance(playerPos, bossPos);
            var outOfMelee = distToBoss > MeleeMaxRangeYalms + 0.05f;
            var gcdActive = !outOfMelee;

            if (autoApproachInCombat && outOfMelee)
            {
                var combatValue = CombatValueField.CreateMelee(bossPos, targetHitboxRadiusYalms: BossHitboxRadius);

                var pState = SolverPlayerState.Standing(playerPos, WalkSpeedYps);
                var result = solver.Solve(
                    ws,
                    in domain,
                    ReadOnlySpan<HazardPrimitive>.Empty,
                    HardConstraintBuffer.Empty,
                    in combatValue,
                    in pState,
                    nowSec,
                    in cfg);

                if (result.NeedsMove && result.MovePermittedNow && Vector2.Distance(result.TargetPoint, playerPos) > 0.05f)
                {
                    var dir = Vector2.Normalize(result.TargetPoint - playerPos);
                    var step = MathF.Min(WalkSpeedYps * StepSec, Vector2.Distance(result.TargetPoint, playerPos));
                    playerPos += dir * step;
                    playerFacing = MathF.Atan2(dir.X, dir.Y);
                }
            }

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: elapsedMs,
                StepMs: StepMs,
                PlayerX: playerPos.X,
                PlayerZ: playerPos.Y,
                PlayerFacingRad: playerFacing,
                BossTargetable: true,
                GcdActiveThisFrame: gcdActive,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee));
        }

        return tracker.FinalizeReport(
            fightKey: autoApproachInCombat ? "S6A_APPROACH_ON" : "S6A_APPROACH_OFF",
            encounterKey: "s6a-boss-reposition",
            perspectiveJob: "Samurai",
            strategyPresetId: "default");
    }

    private static DutyStrategyRuntime BuildChoreographyStrategy(string strategyId, Vector2 d1Spot, Vector2 d4Spot)
    {
        var profile = new DutyStrategyProfile
        {
            DutyKey = "s6b_choreography",
            StrategyId = strategyId,
            DisplayName = strategyId,
            Choreography =
            [
                new StrategyChoreographyCueDto
                {
                    Id = $"{strategyId}_p1_spread",
                    PhaseId = "p1",
                    ResolveOffsetMs = 8_000L,
                    PreMoveLeadMs = 6_000,
                    HardCommitLeadMs = 1_500,
                    HoldAfterResolveMs = 500,
                    Kind = "FixedRoleAnchor",
                    SoftStartWeight = 0.8f,
                    SoftPeakWeight = 4.5f,
                    YieldOnDynamicSlot = true,
                    Assignments =
                    [
                        new ChoreographyRoleAssignmentDto
                        {
                            Roles = ["D1"],
                            Anchor = new ChoreographyAnchorDto
                            {
                                Frame = "ArenaWorld",
                                X = d1Spot.X,
                                Z = d1Spot.Y,
                                ToleranceYalms = 1.0f,
                            },
                        },
                        new ChoreographyRoleAssignmentDto
                        {
                            Roles = ["D4"],
                            Anchor = new ChoreographyAnchorDto
                            {
                                Frame = "ArenaWorld",
                                X = d4Spot.X,
                                Z = d4Spot.Y,
                                ToleranceYalms = 1.0f,
                            },
                        },
                    ],
                },
            ],
        };

        var catalog = new DutyStrategyCatalog([profile]);
        return catalog.CreateRuntime(new DutyStrategySelection { StrategyId = strategyId }, waymarks: null);
    }

    private static FourAxisEvaluationReport SimulateChoreographyMelee(
        DutyStrategyRuntime strategy,
        Vector2 expectedAnchorXZ,
        string strategyLabel,
        MechanicsSettings settings,
        out long earlyOorMs,
        out float finalDistToAnchor,
        out bool sawSoftDrift,
        out bool sawHardCommit)
    {
        const long durationMs = 8_000L;
        earlyOorMs = 0L;
        sawSoftDrift = false;
        sawHardCommit = false;

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, ArenaRadius));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var tracker = new FourAxisMetricsTracker();

        var playerPos = new Vector2(0f, 4.5f);
        var playerFacing = MathF.PI;
        var bossPos = Vector2.Zero;

        for (long elapsedMs = 0L; elapsedMs <= durationMs; elapsedMs += StepMs)
        {
            var nowSec = elapsedMs * 0.001f;
            var choreoInput = new PhaseChoreographyInput
            {
                NowSec = nowSec,
                CombatElapsedMs = elapsedMs,
                TimelinePhaseId = "p1",
                TimelinePhaseElapsedMs = elapsedMs,
                LocalPartyPosition = PartyPosition.D1,
                PlayerXZ = playerPos,
                MoveSpeedYalmsPerSec = WalkSpeedYps,
                SnapshotCushionSec = 0.2f,
                SafetyMarginYalms = SafetyMarginYalms,
                ArenaCenterXZ = Vector2.Zero,
                HasTarget = true,
                TargetXZ = bossPos,
                TargetFacingRad = 0f,
                TargetHitboxRadiusYalms = BossHitboxRadius,
            };

            var choreo = settings.EnableTimelineChoreography
                ? PhaseChoreographyPlanner.Evaluate(strategy, in choreoInput, in domain, ReadOnlySpan<HazardPrimitive>.Empty)
                : default;
            var hardConstraints = HardConstraintBuffer.Empty;
            var combatValue = CombatValueField.CreateMelee(bossPos, targetHitboxRadiusYalms: BossHitboxRadius);

            if (choreo.Stage == ChoreographyStage.SoftDrift)
            {
                sawSoftDrift = true;
                combatValue = combatValue.WithSoftDriftZone(4u, choreo.ResolvedAnchorXZ, choreo.ToleranceYalms, choreo.EffectiveSoftWeight);
            }
            else if (choreo.Stage == ChoreographyStage.HardCommit)
            {
                sawHardCommit = true;
                var goal = choreo.HardGoal;
                hardConstraints = HardConstraintBuffer.Empty;
                hardConstraints.TryAddGoal(in goal);
            }

            var pState = SolverPlayerState.Standing(playerPos, WalkSpeedYps);
            var result = solver.Solve(
                ws,
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                in hardConstraints,
                in combatValue,
                in pState,
                nowSec,
                in cfg);

            if (result.NeedsMove && result.MovePermittedNow && Vector2.Distance(result.TargetPoint, playerPos) > 0.05f)
            {
                var dir = Vector2.Normalize(result.TargetPoint - playerPos);
                var step = MathF.Min(WalkSpeedYps * StepSec, Vector2.Distance(result.TargetPoint, playerPos));
                playerPos += dir * step;
                playerFacing = MathF.Atan2(dir.X, dir.Y);
            }

            var outOfMelee = Vector2.Distance(playerPos, bossPos) > MeleeMaxRangeYalms + 0.05f;
            if (elapsedMs >= 2_000L && elapsedMs <= 5_800L && choreo.Stage == ChoreographyStage.SoftDrift && outOfMelee)
                earlyOorMs += StepMs;

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: elapsedMs,
                StepMs: StepMs,
                PlayerX: playerPos.X,
                PlayerZ: playerPos.Y,
                PlayerFacingRad: playerFacing,
                BossTargetable: true,
                GcdActiveThisFrame: !outOfMelee,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee));
        }

        finalDistToAnchor = Vector2.Distance(playerPos, expectedAnchorXZ);
        tracker.RecordMandatoryGoalOutcome(finalDistToAnchor <= 1.25f);

        return tracker.FinalizeReport(
            fightKey: $"S6B_SAM_{strategyLabel.ToUpperInvariant()}",
            encounterKey: "s6b-choreography",
            perspectiveJob: "Samurai",
            strategyPresetId: strategyLabel);
    }

    private static FourAxisEvaluationReport SimulateChoreographyCaster(
        DutyStrategyRuntime strategy,
        Vector2 expectedAnchorXZ,
        string strategyLabel,
        MechanicsSettings settings,
        out float finalDistToAnchor,
        out int slidecastGlides,
        out int castInterrupts)
    {
        const long durationMs = 8_000L;
        const long castPeriodMs = 2_500L;
        const long slidecastLeadMs = 500L;

        slidecastGlides = 0;
        castInterrupts = 0;

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, ArenaRadius));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var tracker = new FourAxisMetricsTracker();

        var playerPos = new Vector2(0f, -4.0f);
        var playerFacing = 0f;
        var bossPos = Vector2.Zero;

        for (long elapsedMs = 0L; elapsedMs <= durationMs; elapsedMs += StepMs)
        {
            var nowSec = elapsedMs * 0.001f;
            var castLocalMs = elapsedMs % castPeriodMs;
            var remainingCastSec = (castPeriodMs - castLocalMs) * 0.001f;
            var inSlidecast = remainingCastSec <= (slidecastLeadMs * 0.001f);

            var choreoInput = new PhaseChoreographyInput
            {
                NowSec = nowSec,
                CombatElapsedMs = elapsedMs,
                TimelinePhaseId = "p1",
                TimelinePhaseElapsedMs = elapsedMs,
                LocalPartyPosition = PartyPosition.D4,
                PlayerXZ = playerPos,
                MoveSpeedYalmsPerSec = WalkSpeedYps,
                SnapshotCushionSec = 0.2f,
                SafetyMarginYalms = SafetyMarginYalms,
                ArenaCenterXZ = Vector2.Zero,
                HasTarget = true,
                TargetXZ = bossPos,
                TargetFacingRad = 0f,
                TargetHitboxRadiusYalms = BossHitboxRadius,
            };

            var choreo = settings.EnableTimelineChoreography
                ? PhaseChoreographyPlanner.Evaluate(strategy, in choreoInput, in domain, ReadOnlySpan<HazardPrimitive>.Empty)
                : default;
            // SoftDrift 期间模拟黑魔持续咏唱（仅末 0.5s 滑步窗可移，验证零打断）；
            // 进入 HardCommit（PONR）后模拟切瞬发（如异言/三连咏唱）保证准时落位。
            var isCastingThisFrame = choreo.Stage != ChoreographyStage.HardCommit;
            var hardConstraints = HardConstraintBuffer.Empty;
            var slidecastReach = isCastingThisFrame && inSlidecast ? WalkSpeedYps * remainingCastSec : 0f;
            var combatValue = CombatValueField.CreateCaster(
                bossPos,
                targetHitboxRadiusYalms: BossHitboxRadius,
                isCasting: isCastingThisFrame,
                remainingCastSec: isCastingThisFrame ? remainingCastSec : 0f,
                slidecastReachYalms: slidecastReach);

            if (choreo.Stage == ChoreographyStage.SoftDrift)
            {
                combatValue = combatValue.WithSoftDriftZone(4u, choreo.ResolvedAnchorXZ, choreo.ToleranceYalms, choreo.EffectiveSoftWeight);
            }
            else if (choreo.Stage == ChoreographyStage.HardCommit)
            {
                var goal = choreo.HardGoal;
                hardConstraints = HardConstraintBuffer.Empty;
                hardConstraints.TryAddGoal(in goal);
            }

            var pState = new SolverPlayerState
            {
                Position = playerPos,
                MoveSpeedYalmsPerSec = WalkSpeedYps,
                IsCasting = isCastingThisFrame,
                RemainingCastSec = isCastingThisFrame ? remainingCastSec : 0f,
                SlidecastWindowActive = isCastingThisFrame && inSlidecast,
            };

            var result = solver.Solve(
                ws,
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                in hardConstraints,
                in combatValue,
                in pState,
                nowSec,
                in cfg);

            var movedThisFrame = false;
            if (result.NeedsMove && result.MovePermittedNow && Vector2.Distance(result.TargetPoint, playerPos) > 0.05f)
            {
                var dir = Vector2.Normalize(result.TargetPoint - playerPos);
                var step = MathF.Min(WalkSpeedYps * StepSec, Vector2.Distance(result.TargetPoint, playerPos));
                playerPos += dir * step;
                playerFacing = MathF.Atan2(dir.X, dir.Y);
                movedThisFrame = true;
            }

            if (movedThisFrame && isCastingThisFrame)
            {
                if (inSlidecast)
                    slidecastGlides++;
                else
                {
                    castInterrupts++;
                    tracker.RecordCastInterrupt(isInvoluntary: true, isUnforced: true);
                }
            }

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: elapsedMs,
                StepMs: StepMs,
                PlayerX: playerPos.X,
                PlayerZ: playerPos.Y,
                PlayerFacingRad: playerFacing,
                BossTargetable: true,
                GcdActiveThisFrame: true,
                IsMeleeRole: false,
                OutOfMeleeRange: false));
        }

        finalDistToAnchor = Vector2.Distance(playerPos, expectedAnchorXZ);
        tracker.RecordMandatoryGoalOutcome(finalDistToAnchor <= 1.25f);

        return tracker.FinalizeReport(
            fightKey: $"S6B_BLM_{strategyLabel.ToUpperInvariant()}",
            encounterKey: "s6b-choreography",
            perspectiveJob: "BlackMage",
            strategyPresetId: strategyLabel);
    }
}

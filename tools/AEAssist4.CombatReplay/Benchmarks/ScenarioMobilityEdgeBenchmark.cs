using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 场景 4（致命大范围逃生 + 转火远距小怪返场突进）：
/// 端到端驱动 <see cref="JobMobilityProfile"/>、<see cref="MobilityLeaseArbiter"/>、
/// <see cref="MobilityEdgePlanner"/>（经 <see cref="HybridAvoidanceSolver"/>）与冲刺加速，
/// 验证 <c>SlideDash</c> 绝不穿火墙、<c>Blink</c> 越墙救命、Tier 0 位移与冲刺净节省步行距离与 GCD。
/// </summary>
internal static class ScenarioMobilityEdgeBenchmark
{
    private const long StepMs = 50L;
    private const float StepSec = 0.05f;
    private const float WalkSpeedYps = 6.0f;
    private const float SprintSpeedYps = 7.8f;

    /// <summary>运行场景 4 离散位移边与冲刺净收益基准。</summary>
    public static FourAxisBenchmarkScenarioResult Run()
    {
        var sw = Stopwatch.StartNew();
        var invariantFailures = new List<string>();

        // 1. 专项运动学与租约校验：SlideDash 绝不穿火墙 + Tier 2 保守拒绝/租约放行。
        VerifyFireWallAndLeaseInvariants(invariantFailures, out var slideWallRejected, out var blinkWallCleared, out var tier2GatedByLease);

        // 2. 完整实战闭环：致命火墙/大范围钢铁逃生 + 长距冲刺转场 + 远距小怪 Tier 0 返场突进。
        var baseline = SimulateMobilityFight(enableMobilityAndSprint: false, invariantFailures, out _);
        var candidate = SimulateMobilityFight(enableMobilityAndSprint: true, invariantFailures, out var reEngageNetSavedGcds);

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.70,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.30,
            MinPositionalHitRate = 0.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
            MinEstimatedWalkDistanceSavedYalms = 20.0,
            MinEstimatedGcdsSaved = 1.20,
        };

        var gateResult = FourAxisBenchmarkGate.Evaluate(candidate, thresholds, isMeleeOrTankRoleOverride: true);
        var comparison = FourAxisBenchmarkGate.Compare(
            baseline,
            candidate,
            new FourAxisComparisonGatePolicy
            {
                RequireMechanismZeroRegression = true,
                RequireCandidateMechanismZeroError = true,
                MinOutOfMeleeReductionPct = 20.0,
                MaxGcdUptimeRegressionRatio = 0.0,
                MinWalkDistanceSavedGainYalms = 20.0,
            },
            scenarioId: "S4_MobilityEdgeAndSprint_Melee",
            baselineLabel: "walk-only-no-sprint",
            candidateLabel: "tier0-mobility-edge-sprint");

        if (candidate.Movement.Tier0MobilityCount < 2)
            invariantFailures.Add("expected_at_least_2_tier0_mobility_actions");
        if (candidate.Movement.SprintTriggerCount < 1)
            invariantFailures.Add("expected_at_least_1_sprint_trigger");
        if (baseline.Mechanism.UnplannedHits == 0)
            invariantFailures.Add("walk_only_baseline_should_fail_lethal_wide_escape");

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"fireWall: slideDashRejected={slideWallRejected} blinkRescued={blinkWallCleared} tier2LeaseGated={tier2GatedByLease}"),
            string.Create(inv, $"mobility: T0={candidate.Movement.Tier0MobilityCount} sprint={candidate.Movement.SprintTriggerCount} wasted={candidate.Movement.WastedMobilityActionCount} savedDist={candidate.Movement.EstimatedWalkDistanceSavedYalms:F2}y savedGcds={candidate.Movement.EstimatedGcdsSaved:F2}"),
            string.Create(inv, $"reEngageSavedGcds={reEngageNetSavedGcds:F2} meleeOor={baseline.Output.OutOfMeleeRangeRatio:P1}->{candidate.Output.OutOfMeleeRangeRatio:P1}"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S4_MobilityEdgeAndSprint_Melee",
            ScenarioGroup = "S4",
            Title = "FireWall Safety + Wide Lethal Escape + Sprint + Far-Add Re-Engage (Melee)",
            PerspectiveJob = "Ninja",
            Role = nameof(JobRole.MeleeDps),
            Passed = gateResult.Passed && comparison.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = gateResult,
            Comparison = comparison,
            Highlights = highlights,
            InvariantFailures = invariantFailures,
        };
    }

    private static void VerifyFireWallAndLeaseInvariants(
        List<string> invariantFailures,
        out bool slideWallRejected,
        out bool blinkWallCleared,
        out bool tier2GatedByLease)
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 持续火墙横跨 Z ∈ [2, 6] + 南侧 Z <= 2 即死 AoE（t=1.0..2.5s），困住 (0, 0) 玩家。
        var fireWall = HazardPrimitive.CreateRect(new Vector2(0f, 4f), 0f, 2f, 15f, 2f, startSec: 0f, endSec: 10f, id: 401u);
        var southTrap = HazardPrimitive.CreateRect(new Vector2(0f, -6.5f), 0f, 8.5f, 15f, 8.5f, startSec: 1.0f, endSec: 2.5f, id: 402u);
        ReadOnlySpan<HazardPrimitive> hazards = [fireWall, southTrap];
        var player = SolverPlayerState.Standing(Vector2.Zero, WalkSpeedYps);

        // A. 从 JobMobilityProfile + MobilityLeaseArbiter 查询镰刀 Tier 0 SlideDash（地狱入境 24401）。
        var reaperCands = new JobMobilityAbilityCandidate[4];
        var reaperEnv = new JobMobilityEnvironmentState(
            HasValidEnemyTarget: true,
            HasSafeAllyTarget: true,
            HasSelfStationAnchor: false,
            HasHellsGateAnchor: false,
            IsNoMovementActive: false);
        var noLease = default(MobilityLease);
        var reaperCount = JobMobilityProfile.QueryAvailable(
            JobId.Reaper,
            playerLevel: 100,
            requestedUsage: MobilityUsageFlags.Evade,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.MandatoryHard,
            lease: in noLease,
            nowMs: 1_000L,
            runtimeStates: ReadOnlySpan<JobMobilityActionRuntime>.Empty,
            activePlayerStatusIds: ReadOnlySpan<uint>.Empty,
            environment: in reaperEnv,
            destination: reaperCands,
            assumeReadyWhenUnlisted: true);

        var slideBuffer = MobilityOptionBuffer.Empty;
        for (var i = 0; i < reaperCount; i++)
        {
            if (reaperCands[i].Spec.Kinematics == MobilityKinematicsKind.SlideDash)
                slideBuffer.TryAdd(ToMobilityEdgeOption(in reaperCands[i], MobilityUsageFlags.Evade, targetEntityId: 0UL, targetPosXZ: Vector2.Zero, targetHitboxRadius: 0f));
        }

        if (slideBuffer.Count == 0)
            invariantFailures.Add("reaper_tier0_slide_dash_missing_from_job_mobility_profile");

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resSlide = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in slideBuffer);
        slideWallRejected = !resSlide.PlannedMobility.HasAction;
        if (!slideWallRejected)
            invariantFailures.Add("slide_dash_crossed_active_fire_wall");

        // B. 从 JobMobilityProfile + MobilityLeaseArbiter 查询忍者 Tier 0 Blink（缩地 2262）。
        var ninjaCands = new JobMobilityAbilityCandidate[4];
        var ninjaCount = JobMobilityProfile.QueryAvailable(
            JobId.Ninja,
            playerLevel: 100,
            requestedUsage: MobilityUsageFlags.Evade,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.MandatoryHard,
            lease: in noLease,
            nowMs: 1_000L,
            runtimeStates: ReadOnlySpan<JobMobilityActionRuntime>.Empty,
            activePlayerStatusIds: ReadOnlySpan<uint>.Empty,
            environment: in reaperEnv,
            destination: ninjaCands,
            assumeReadyWhenUnlisted: true);

        var blinkBuffer = MobilityOptionBuffer.Empty;
        for (var i = 0; i < ninjaCount; i++)
        {
            if (ninjaCands[i].Spec.Kinematics == MobilityKinematicsKind.Blink)
                blinkBuffer.TryAdd(ToMobilityEdgeOption(in ninjaCands[i], MobilityUsageFlags.Evade, targetEntityId: 0UL, targetPosXZ: Vector2.Zero, targetHitboxRadius: 0f));
        }

        solver.ResetHysteresis();
        var resBlink = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in blinkBuffer);
        blinkWallCleared = resBlink.PlannedMobility.HasAction
            && resBlink.PlannedMobility.ActionId == 2262u
            && resBlink.PlannedMobility.LandingPosXZ.Y > 6.2f
            && resBlink.PlannedMobility.IsSurvivalMandatory;
        if (!blinkWallCleared)
            invariantFailures.Add("blink_failed_to_jump_over_fire_wall_to_safety");

        // C. 校验 MobilityLeaseArbiter 对 Tier 2 带威力位移（如忍者月影雷兽爪 25777）默认保守拒绝、租约放行。
        var deniedNoLease = MobilityLeaseArbiter.Evaluate(
            actionId: 25777u,
            tier: MobilityTier.Tier2Damaging,
            actionSupportedUsage: MobilityUsageFlags.ReEngage,
            requestedUsage: MobilityUsageFlags.ReEngage,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.Routine,
            availableCharges: 1,
            maxCharges: 1,
            isUnlockedAndReady: true,
            preconditionsMet: true,
            lease: in noLease,
            nowMs: 1_000L);

        var grantedLease = MobilityLease.Grant(
            actionId: 25777u,
            allowedUsage: MobilityUsageFlags.ReEngage,
            validWindowMs: 10_000,
            issuedAtMs: 1_000L,
            maxChargesToConsume: 1,
            minChargesToReserve: 0,
            maxAllowedTier: MobilityTier.Tier2Damaging,
            allowEarlyDamagingConsumption: true,
            allowLastCharge: true);

        var allowedWithLease = MobilityLeaseArbiter.Evaluate(
            actionId: 25777u,
            tier: MobilityTier.Tier2Damaging,
            actionSupportedUsage: MobilityUsageFlags.ReEngage,
            requestedUsage: MobilityUsageFlags.ReEngage,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.Routine,
            availableCharges: 1,
            maxCharges: 1,
            isUnlockedAndReady: true,
            preconditionsMet: true,
            lease: in grantedLease,
            nowMs: 1_000L);

        tier2GatedByLease = !deniedNoLease.IsAllowed && allowedWithLease.IsAllowed && allowedWithLease.UsedLease;
        if (!tier2GatedByLease)
            invariantFailures.Add("tier2_mobility_lease_arbitration_invariant_failed");
    }

    private static FourAxisEvaluationReport SimulateMobilityFight(
        bool enableMobilityAndSprint,
        List<string> invariantFailures,
        out float reEngageNetSavedGcds)
    {
        reEngageNetSavedGcds = 0f;

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 阶段 1 (t=0.0..1.65s)：致命大钢铁 r=12.0y（start=1.0s, end=1.6s），玩家在 (0, 0) 纯步行死局，必须用 Tier 0 缩地救命逃出！
        var lethalChariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 12.0f, startSec: 1.0f, endSec: 1.6f, id: 410u);
        var chariotAdjudicated = false;

        // 阶段 2 (t=1.65..4.5s)：钢铁结束立刻开冲刺（7.8 y/s）返中场回 Boss 近战环继续输出。
        // 阶段 3 (t=4.5..10.0s)：远距小怪刷在 (0, -14)（hitbox=1.5y，近战环 4.5y），候选版用 Tier 0 位移立即 Re-Engage 突进！
        var farAddPos = new Vector2(0f, -14.0f);
        const ulong farAddId = 0x4000_0099UL;
        const float addHitboxRadius = 1.5f;

        var tracker = new FourAxisMetricsTracker();
        var pos = Vector2.Zero;
        byte shukuchiCharges = 2;
        var evadeExecuted = false;
        var sprintActive = false;
        var sprintTriggered = false;
        var reEngageExecuted = false;
        var addWindowOpened = false;
        var deadUntilSec = -1f;
        var candsBuf = new JobMobilityAbilityCandidate[4];
        var noLease = default(MobilityLease);

        var env = new JobMobilityEnvironmentState(
            HasValidEnemyTarget: true,
            HasSafeAllyTarget: true,
            HasSelfStationAnchor: false,
            HasHellsGateAnchor: false,
            IsNoMovementActive: false);

        for (long atMs = 0L; atMs <= 10_000L; atMs += StepMs)
        {
            var nowSec = atMs * 0.001f;
            var isPhase1 = nowSec < 1.65f;
            var isPhase2 = nowSec >= 1.65f && nowSec < 4.5f;
            var isPhase3 = nowSec >= 4.5f;

            var activeTargetPos = isPhase3 ? farAddPos : Vector2.Zero;
            var activeHitbox = isPhase3 ? addHitboxRadius : 2.0f;
            var activeMeleeMax = activeHitbox + 3.0f;
            var combatValue = CombatValueField.CreateMelee(activeTargetPos, targetHitboxRadiusYalms: activeHitbox);

            if (isPhase3 && !addWindowOpened)
            {
                addWindowOpened = true;
                tracker.RecordPriorityTargetBecameAttackable(farAddId, atMs, "FarAdd");
                tracker.RecordPlayerTargetChanged(farAddId, atMs);
            }

            if (isPhase2 && enableMobilityAndSprint && !sprintTriggered)
            {
                sprintTriggered = true;
                sprintActive = true;
                tracker.RecordSprintTriggered();
            }
            else if (isPhase3)
            {
                sprintActive = false;
            }

            var currentSpeed = sprintActive ? SprintSpeedYps : WalkSpeedYps;
            var mobBuffer = MobilityOptionBuffer.Empty;
            if (enableMobilityAndSprint && shukuchiCharges > 0 && ((isPhase1 && !evadeExecuted) || (isPhase3 && !reEngageExecuted)))
            {
                var usage = isPhase1 ? MobilityUsageFlags.Evade : MobilityUsageFlags.ReEngage;
                var urgency = isPhase1 ? MobilityUrgency.MandatoryHard : MobilityUrgency.Routine;
                ReadOnlySpan<JobMobilityActionRuntime> runtimes =
                [
                    new JobMobilityActionRuntime(2262u, IsUnlocked: true, IsUsable: true, CurrentCharges: shukuchiCharges, CooldownRemainingMs: 0L, HasSufficientResource: true),
                ];
                var count = JobMobilityProfile.QueryAvailable(
                    JobId.Ninja,
                    playerLevel: 100,
                    requestedUsage: usage,
                    policy: MobilityExecutionPolicy.Conservative,
                    urgency: urgency,
                    lease: in noLease,
                    nowMs: atMs,
                    runtimeStates: runtimes,
                    activePlayerStatusIds: ReadOnlySpan<uint>.Empty,
                    environment: in env,
                    destination: candsBuf,
                    assumeReadyWhenUnlisted: false);

                for (var i = 0; i < count; i++)
                {
                    mobBuffer.TryAdd(ToMobilityEdgeOption(
                        in candsBuf[i],
                        usage,
                        targetEntityId: isPhase3 ? farAddId : 0UL,
                        targetPosXZ: activeTargetPos,
                        targetHitboxRadius: activeHitbox));
                }
            }

            var hazards = isPhase1 && nowSec < lethalChariot.EndSec
                ? new ReadOnlySpan<HazardPrimitive>(in lethalChariot)
                : ReadOnlySpan<HazardPrimitive>.Empty;

            var player = SolverPlayerState.Standing(pos, currentSpeed);
            var res = solver.Solve(
                ws,
                in domain,
                hazards,
                HardConstraintBuffer.Empty,
                in combatValue,
                in player,
                nowSec,
                in cfg,
                ReadOnlySpan<HazardPrimitive>.Empty,
                in mobBuffer);

            if (res.PlannedMobility.HasAction && res.PlannedMobility.ExecuteAtSec <= nowSec + 0.01f && shukuchiCharges > 0)
            {
                var landing = res.PlannedMobility.LandingPosXZ;
                var dispDist = Vector2.Distance(pos, landing);
                var landedInActiveHazard = isPhase1 && nowSec < lethalChariot.EndSec && lethalChariot.SignedDistance(landing) < 0f;
                shukuchiCharges--;
                pos = landing;
                tracker.RecordMobilityAction(
                    MobilityTier.Tier0PureUtility,
                    dispDist,
                    wasWasted: landedInActiveHazard,
                    newPlayerX: pos.X,
                    newPlayerZ: pos.Y);

                if (res.PlannedMobility.EdgeKind == PlannedMobilityEdgeKind.Evade)
                    evadeExecuted = true;
                else if (res.PlannedMobility.EdgeKind == PlannedMobilityEdgeKind.ReEngage)
                {
                    reEngageExecuted = true;
                    reEngageNetSavedGcds = res.PlannedMobility.NetSavedGcds;
                }
            }
            else if (nowSec >= deadUntilSec && res.NeedsMove && res.MovePermittedNow)
            {
                pos = StepTowards(pos, res.NextWaypoint, currentSpeed * StepSec);
            }
            else if (nowSec >= deadUntilSec && isPhase2 && Vector2.Distance(pos, Vector2.Zero) > 0.5f)
            {
                // 阶段 2 冲刺返中场集合走位（12y 奔袭）。
                pos = StepTowards(pos, Vector2.Zero, currentSpeed * StepSec);
            }

            if (!chariotAdjudicated && nowSec + 1e-4f >= lethalChariot.StartSec)
            {
                chariotAdjudicated = true;
                var hit = lethalChariot.SignedDistance(pos) < 0f;
                if (hit)
                {
                    tracker.RecordUnplannedHit(isFatal: true);
                    // 致死吃伤后进入 3.5s 倒地/复活硬直（无法近战输出，复活回圈外安全缘后需徒步返场）。
                    deadUntilSec = nowSec + 3.5f;
                    pos = new Vector2(0f, 12.6f);
                    tracker.NotifyTeleportPosition(pos.X, pos.Y);
                }
                tracker.RecordMandatoryGoalOutcome(succeeded: !hit);
            }

            var isDeadNow = nowSec < deadUntilSec;
            var distToTarget = Vector2.Distance(pos, activeTargetPos);
            var outOfMelee = isDeadNow || distToTarget > activeMeleeMax + 0.05f;
            if (!isDeadNow && isPhase3 && !outOfMelee)
                tracker.RecordPlayerActionHitOnTarget(farAddId, atMs);

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: StepMs,
                PlayerX: pos.X,
                PlayerZ: pos.Y,
                BossTargetable: true,
                GcdActiveThisFrame: !isDeadNow && !outOfMelee,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee,
                SprintActive: sprintActive && !isDeadNow,
                CurrentTargetObjectId: isPhase3 ? farAddId : 10UL));
        }

        if (addWindowOpened)
            tracker.RecordPriorityTargetEnded(farAddId, 10_000L);

        if (enableMobilityAndSprint && !reEngageExecuted)
            invariantFailures.Add("tier0_re_engage_edge_not_triggered_on_far_add");

        return tracker.FinalizeReport(
            fightKey: enableMobilityAndSprint ? "S4_MOBILITY_CANDIDATE" : "S4_MOBILITY_BASELINE",
            encounterKey: "bench-s4-mobility-edge",
            perspectiveJob: "Ninja",
            strategyPresetId: enableMobilityAndSprint ? "tier0-mobility-edge-sprint" : "walk-only-no-sprint",
            totalGcdCountOverride: enableMobilityAndSprint ? 3 : 2);
    }

    private static MobilityEdgeOption ToMobilityEdgeOption(
        in JobMobilityAbilityCandidate candidate,
        MobilityUsageFlags requestedUsage,
        ulong targetEntityId,
        Vector2 targetPosXZ,
        float targetHitboxRadius)
    {
        var spec = candidate.Spec;
        var mode = spec.TargetMode switch
        {
            MobilityTargetMode.GroundTarget => MobilityEdgeTargetMode.GroundTarget,
            MobilityTargetMode.SelfForward => MobilityEdgeTargetMode.SelfForward,
            MobilityTargetMode.SelfBackward => MobilityEdgeTargetMode.SelfBackward,
            MobilityTargetMode.AnchorReturn => MobilityEdgeTargetMode.AnchorReturn,
            MobilityTargetMode.TargetAlly => MobilityEdgeTargetMode.TargetAlly,
            _ => MobilityEdgeTargetMode.TargetEnemy,
        };

        var kin = spec.Kinematics == MobilityKinematicsKind.Blink
            ? MobilityEdgeKinematics.Blink
            : MobilityEdgeKinematics.SlideDash;

        var effectiveUsage = spec.Usage & requestedUsage;
        var flags = MobilityEdgeUsageFlags.None;
        if ((effectiveUsage & MobilityUsageFlags.Evade) != 0)
            flags |= MobilityEdgeUsageFlags.Evade;
        if ((effectiveUsage & MobilityUsageFlags.ReEngage) != 0)
            flags |= MobilityEdgeUsageFlags.ReEngage;
        if ((effectiveUsage & MobilityUsageFlags.Backstep) != 0)
            flags |= MobilityEdgeUsageFlags.Backstep;
        if ((effectiveUsage & MobilityUsageFlags.ReturnToAnchor) != 0)
            flags |= MobilityEdgeUsageFlags.AnchorReturn;

        return new MobilityEdgeOption
        {
            ActionId = spec.ActionId,
            TargetEntityId = targetEntityId,
            FixedTargetPosXZ = targetPosXZ,
            TargetHitboxRadiusYalms = targetHitboxRadius,
            TargetMode = mode,
            KinematicsKind = kin,
            MaxRangeYalms = spec.CastRangeYalms > 0f ? spec.CastRangeYalms : spec.TravelDistanceYalms,
            FixedDistanceYalms = spec.IsFixedDistance ? spec.TravelDistanceYalms : 0f,
            AnimationLockSec = MathF.Max(0.4f, spec.AnimationLockMs * 0.001f),
            UsageCostPenaltyYalms = spec.Tier == MobilityTier.Tier0PureUtility ? 2.0f : 4.0f,
            UsageFlags = flags,
        };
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

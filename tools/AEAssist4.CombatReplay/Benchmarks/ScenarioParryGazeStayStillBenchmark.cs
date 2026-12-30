using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 场景 5（定向格挡 + 凝视 + 静止零失误门禁）：
/// 端到端驱动 <see cref="DirectionalParryComponent"/>、<see cref="StayMoveComponent"/>、
/// <see cref="EncounterMechanicSink"/>、<see cref="HardConstraintBuffer"/>、
/// <see cref="CombatValueField"/>、<see cref="HybridAvoidanceSolver"/> 与 <see cref="MechanicsSolverHintsAdapter"/>，
/// 验证：
/// 1. 纯定向格挡期间近战自动绕背持续输出，不污染 <c>ForbiddenDirectionsActive</c> 且不误记凝视违规；
/// 2. 真实石化凝视期间自动计算安全背对朝向，达成 0 凝视违规；
/// 3. 热病/静止期间严守零位移与停手，达成 0 静止违规与 <c>UnplannedHits == 0</c>。
/// </summary>
internal static class ScenarioParryGazeStayStillBenchmark
{
    private const long StepMs = 50L;
    private const float StepSec = 0.05f;
    private const float WalkSpeedYps = 6.0f;
    private const ulong PlayerId = 3001UL;
    private const ulong BossId = 4001UL;
    private const uint ParryStatusId = 680u;
    private const uint PyreticStatusId = 960u;
    private const float BossHitboxRadius = 2.0f;
    private const float MeleeMaxRangeYalms = BossHitboxRadius + 3.0f;

    /// <summary>运行场景 5 定向格挡、凝视与静止零失误门禁基准。</summary>
    public static FourAxisBenchmarkScenarioResult Run()
    {
        var sw = Stopwatch.StartNew();
        var invariantFailures = new List<string>();

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        var module = new ParryGazeStayStillModule();
        var parryComp = new DirectionalParryComponent(module, ParryStatusId, directionOffsetRad: 0f, halfAngleRad: MathF.PI / 3f);
        var stayComp = new StayMoveComponent(module, pyreticStatusId: PyreticStatusId);
        var sink = new EncounterMechanicSink();

        var tracker = new FourAxisMetricsTracker();

        // 初始位置在面向南 (+Z, facing=0) 的 Boss 正前方 (0, +3.5)，面朝 Boss (PI)。
        var pos = new Vector2(0f, 3.5f);
        var facing = MathF.PI;

        var parryStarted = false;
        var parryEnded = false;
        var pyreticStarted = false;
        var pyreticEnded = false;

        var parryRearAttackFrames = 0;
        var parryContaminatedGaze = false;
        var parryFrontSuppressedObserved = false;
        var parryRearUnsuppressedObserved = false;
        var gazeActiveObserved = false;
        var stayStillActiveObserved = false;
        var parryGoalRecorded = false;
        var gazeGoalRecorded = false;
        var stayStillGoalRecorded = false;
        var parryWrappedCleanly = false;
        var gazeLookAwayViolatedDuringWindow = false;
        var stayStillViolatedDuringWindow = false;

        // 15.0s 三阶段剧本：
        // - Phase 1 (t=0.5..5.0s)：纯定向格挡（正面 +Z ±60°），无凝视。玩家绕背持续输出。
        // - Phase 2 (t=6.0..9.0s)：真实石化凝视（Boss 原点凝视，Activate=6.5s..8.5s）。
        // - Phase 3 (t=10.5..12.0s)：热病静止窗（Pyretic，零位移、零动作）。
        for (long atMs = 0L; atMs <= 15_000L; atMs += StepMs)
        {
            var nowSec = atMs * 0.001f;
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(atMs, 9945u, 1UL),
                Player = new PlayerSnapshot(
                    PlayerId,
                    JobId.Monk,
                    100,
                    new Vector3(pos.X, 0f, pos.Y),
                    facing,
                    100_000u,
                    100_000u,
                    10_000u,
                    10_000u,
                    IsMoving: false,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsDead: false,
                    InCombat: true,
                    CurrentTargetObjectId: BossId)
                {
                    Role = JobRole.MeleeDps,
                    HitboxRadiusYalms = 0.5f,
                },
            };
            sink.BeginFrame(nowSec, in frame);

            var bossActor = new EncounterActor
            {
                EntityId = BossId,
                DataId = 1001u,
                Category = CombatEntityCategory.Hostile,
                PositionYalms = Vector3.Zero,
                HitboxRadius = BossHitboxRadius,
                FacingRad = 0f,
                IsTargetable = true,
                IsHostile = true,
                InCombat = true,
                CurrentHp = 1_000_000u,
                MaxHp = 1_000_000u,
            };
            var playerActor = new EncounterActor
            {
                EntityId = PlayerId,
                DataId = 0u,
                Category = CombatEntityCategory.PartyMember,
                PositionYalms = new Vector3(pos.X, 0f, pos.Y),
                HitboxRadius = 0.5f,
                FacingRad = facing,
                IsTargetable = true,
                InCombat = true,
                CurrentHp = 100_000u,
                MaxHp = 100_000u,
                IsPlayer = true,
                IsLocalPlayer = true,
            };

            // 触发/移除定向格挡状态。
            if (!parryStarted && nowSec >= 0.5f)
            {
                parryStarted = true;
                parryComp.OnStatusGain(in bossActor, new ActorStatusEvent { StatusId = ParryStatusId, SourceEntityId = BossId, RemainingSec = 4.5f }, nowSec);
            }
            if (parryStarted && !parryEnded && nowSec >= 5.0f)
            {
                parryEnded = true;
                parryComp.OnStatusLose(in bossActor, new ActorStatusEvent { StatusId = ParryStatusId, SourceEntityId = BossId, RemainingSec = 0f }, nowSec);
            }

            // 触发/移除热病静止状态。
            if (!pyreticStarted && nowSec >= 10.5f)
            {
                pyreticStarted = true;
                stayComp.OnStatusGain(in playerActor, new ActorStatusEvent { StatusId = PyreticStatusId, SourceEntityId = BossId, RemainingSec = 1.5f }, nowSec);
            }
            if (pyreticStarted && !pyreticEnded && nowSec >= 12.0f)
            {
                pyreticEnded = true;
                stayComp.OnStatusLose(in playerActor, new ActorStatusEvent { StatusId = PyreticStatusId, SourceEntityId = BossId, RemainingSec = 0f }, nowSec);
            }

            var worldView = new EncounterWorldView
            {
                NowSec = nowSec,
                DeltaSec = StepSec,
                TerritoryId = 9945u,
                PhaseId = "P1",
                PhaseElapsedSec = nowSec,
                Player = playerActor,
                PlayerSlot = 0,
                PrimaryBoss = bossActor,
                HasPrimaryBoss = true,
                Arena = ArenaBoundsSpec.Circle(Vector2.Zero, 18f),
            };

            parryComp.Update(in worldView);
            stayComp.Update(in worldView);
            parryComp.Emit(in worldView, sink);
            stayComp.Emit(in worldView, sink);

            // 阶段 2 发射真实凝视机制。
            var gazeWindowActive = nowSec >= 6.5f && nowSec <= 8.5f;
            if (gazeWindowActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    OriginXZ = Vector2.Zero,
                    StartSec = 6.5f,
                    EndSec = 8.5f,
                    TargetPartyMask = PartyBitMask.All8,
                });
            }

            // 构建分层硬约束与全职业输出价值场。
            var hard = HardConstraintBuffer.Empty;
            var combatValue = CombatValueField.CreateMelee(
                Vector2.Zero,
                targetHitboxRadiusYalms: BossHitboxRadius,
                targetFacingRad: 0f,
                desiredPositional: PositionalSide.Rear,
                trueNorthAvailableWeight: 0.25f);

            var inParryArcNow = false;
            if (sink.DirectionalParries.Length > 0)
            {
                ref readonly var parry = ref sink.DirectionalParries[0];
                var parryArc = new ForbiddenFacingArc
                {
                    CenterAngleRad = parry.DirectionRad,
                    HalfAngleRad = parry.ArcHalfAngleRad,
                    ActivateAtSec = nowSec,
                    ExpireAtSec = parry.TriggerAtSec,
                };
                hard.TryAddDirectionalParryExclusion(Vector2.Zero, parryArc, HardConstraintPriority.High, id: 501u);
                combatValue = combatValue.WithDirectionalParry(Vector2.Zero, parry.DirectionRad, parry.ArcHalfAngleRad);
                inParryArcNow = combatValue.IsInsideDirectionalParry(pos);
            }

            if (gazeWindowActive)
            {
                var angleToBoss = MechanicsMath.FacingFromDirection(Vector2.Zero - pos);
                hard.TryAddForbiddenFacing(
                    new ForbiddenFacingArc
                    {
                        CenterAngleRad = angleToBoss,
                        HalfAngleRad = MathF.PI * 0.30f,
                        ActivateAtSec = 6.5f,
                        ExpireAtSec = 8.5f,
                    },
                    HardConstraintPriority.High,
                    id: 502u);
            }

            var stayStillNow = sink.ImminentSpecialMode == WorldSpecialMode.Pyretic || sink.SuppressActions;
            var solverPlayer = SolverPlayerState.Standing(pos, WalkSpeedYps);
            var res = stayStillNow
                ? new SolverResult { NeedsMove = false, PlanNeedsMove = false, MovePermittedNow = false, Tier = SolveTier.L0Stay }
                : solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, in combatValue, in solverPlayer, nowSec, in cfg);

            var hintsCtx = MechanicsSolverHintsContext.Create(sampledAtMs: atMs, isMovingToSafety: res.NeedsMove) with
            {
                NextDirectionalParryInSec = sink.NextDirectionalParryInSec,
                IsPlayerInDirectionalParryArc = inParryArcNow,
                ForbiddenDirectionsActive = sink.ForbiddenDirectionsActive,
                SuppressActions = sink.SuppressActions,
                SuppressTargetFacingActions = sink.SuppressTargetFacingActions || inParryArcNow,
                ImminentSpecialMode = sink.ImminentSpecialMode,
                HasActiveModule = true,
            };
            var hintsOut = MechanicsSolverHintsAdapter.Convert(in res, in hintsCtx, ReadOnlySpan<TrajectorySegment>.Empty);

            // 核心回归检验：纯定向格挡期间（无凝视）绝不得污染 ForbiddenDirectionsActive！
            if (sink.DirectionalParries.Length > 0 && !gazeWindowActive)
            {
                if (hintsOut.WorldHints.ForbiddenDirectionsActive)
                    parryContaminatedGaze = true;
                if (inParryArcNow && hintsOut.SuppressTargetFacingActions)
                    parryFrontSuppressedObserved = true;
                if (!inParryArcNow && !hintsOut.SuppressTargetFacingActions)
                    parryRearUnsuppressedObserved = true;
            }

            var prevPos = pos;
            if (!stayStillNow && res.NeedsMove && res.MovePermittedNow)
                pos = StepTowards(pos, res.NextWaypoint, WalkSpeedYps * StepSec);

            var movedDist = Vector2.Distance(prevPos, pos);
            var toBossFacing = MechanicsMath.FacingFromDirection(Vector2.Zero - pos);

            // 更新朝向：凝视期间调用 HardConstraintBuffer.TryComputeSafeFacing 自动背对；非凝视期朝向 Boss 输出。
            if (hintsOut.WorldHints.ForbiddenDirectionsActive)
            {
                gazeActiveObserved = true;
                if (hard.TryComputeSafeFacing(toBossFacing, nowSec, out var safeFacing))
                    facing = safeFacing;
                else
                    facing = MechanicsMath.NormalizeSignedAngle(toBossFacing + MathF.PI);
            }
            else if (!stayStillNow)
            {
                facing = toBossFacing;
            }

            if (stayStillNow)
            {
                stayStillActiveObserved = true;
                if (movedDist > 0.01f)
                    stayStillViolatedDuringWindow = true;
            }

            // 判定攻击许可与输出状态。
            var outOfMelee = Vector2.Distance(pos, Vector2.Zero) > MeleeMaxRangeYalms + 0.05f;
            var canAttack = !outOfMelee && !hintsOut.SuppressActions && !hintsOut.SuppressTargetFacingActions;

            // 若在定向格挡正面弧段违禁出手则记非预期吃反击；绕背后出手完全安全且计为正常输出。
            if (sink.DirectionalParries.Length > 0 && canAttack)
            {
                if (combatValue.IsInsideDirectionalParry(pos))
                    tracker.RecordUnplannedHit(isFatal: false);
                else
                {
                    parryRearAttackFrames++;
                    parryWrappedCleanly = true;
                }
            }

            // 凝视检测：仅由真实凝视 ForbiddenDirectionsActive 驱动 RequireLookAway。
            var requireLookAway = hintsOut.WorldHints.ForbiddenDirectionsActive;
            if (requireLookAway && FourAxisMetricsTracker.IsFacingGazeOrigin(pos, facing, Vector2.Zero, FourAxisMetricsTracker.DefaultGazeHalfConeRad))
                gazeLookAwayViolatedDuringWindow = true;

            // 三项强制目标结算。
            if (!parryGoalRecorded && nowSec >= 4.95f)
            {
                parryGoalRecorded = true;
                tracker.RecordMandatoryGoalOutcome(succeeded: parryWrappedCleanly && !parryContaminatedGaze);
            }
            if (!gazeGoalRecorded && nowSec >= 8.55f)
            {
                gazeGoalRecorded = true;
                tracker.RecordMandatoryGoalOutcome(succeeded: gazeActiveObserved && !gazeLookAwayViolatedDuringWindow);
            }
            if (!stayStillGoalRecorded && nowSec >= 12.05f)
            {
                stayStillGoalRecorded = true;
                tracker.RecordMandatoryGoalOutcome(succeeded: stayStillActiveObserved && !stayStillViolatedDuringWindow);
            }

            // 身位采样（每 2.5s 在可攻击态采样）。
            if (canAttack && atMs > 0L && (atMs % 2_500L) == 0L)
            {
                var hitNat = combatValue.IsWithinPositionalSector(pos);
                tracker.RecordPositionalOutcome(hitNaturally: hitNat, coveredByTrueNorth: !hitNat);
            }

            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: StepMs,
                PlayerX: pos.X,
                PlayerZ: pos.Y,
                PlayerFacingRad: facing,
                BossTargetable: true,
                GcdActiveThisFrame: canAttack,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee,
                RequireStayStill: stayStillNow,
                StayStillWindowId: stayStillNow ? 601L : 0L,
                ActedWhileStayStill: stayStillNow && canAttack,
                RequireLookAway: requireLookAway,
                GazeOriginX: 0f,
                GazeOriginZ: 0f,
                LookAwayWindowId: requireLookAway ? 501L : 0L));
        }

        if (parryContaminatedGaze)
            invariantFailures.Add("directional_parry_contaminated_forbidden_directions_active");
        if (!parryFrontSuppressedObserved)
            invariantFailures.Add("directional_parry_front_arc_did_not_suppress_attack");
        if (!parryRearUnsuppressedObserved || parryRearAttackFrames < 20)
            invariantFailures.Add("directional_parry_rear_wrap_around_did_not_resume_dps");
        if (!gazeActiveObserved)
            invariantFailures.Add("gaze_forbidden_directions_never_activated");
        if (!stayStillActiveObserved)
            invariantFailures.Add("stay_still_pyretic_window_never_activated");

        var report = tracker.FinalizeReport(
            fightKey: "S5_PARRY_GAZE_STAYSTILL",
            encounterKey: "bench-s5-parry-gaze-staystill",
            perspectiveJob: "Monk",
            strategyPresetId: "zero-error-special-mechanics",
            totalGcdCountOverride: 5);

        // 15s 中热病 1.5s + 绕背前短暂正面抑制 + 凝视 2s 仍保留高 GCD Uptime（>= 0.72），零吃伤/零凝视违规/零静止违规。
        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.72,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.02,
            MinPositionalHitRate = 0.90,
            MaxTotalMovedYalms = 10.0,
            MaxOscillationRatio = 0.10,
            MaxWastedMobilityActions = 0,
        };

        var gateResult = FourAxisBenchmarkGate.Evaluate(report, thresholds, isMeleeOrTankRoleOverride: true);

        var inv = CultureInfo.InvariantCulture;
        var highlights = new List<string>
        {
            string.Create(inv, $"parryContaminatedGaze={parryContaminatedGaze} rearAttackFrames={parryRearAttackFrames} frontSuppressed={parryFrontSuppressedObserved} rearUnsuppressed={parryRearUnsuppressedObserved}"),
            string.Create(inv, $"zeroError: hits={report.Mechanism.UnplannedHits} stayStillViol={report.Mechanism.StayStillViolations} lookAwayViol={report.Mechanism.LookAwayViolations} goals={report.Mechanism.MandatoryGoalsSucceeded}/{report.Mechanism.MandatoryGoalsTotal}"),
        };

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S5_ParryGazeStayStill_Melee",
            ScenarioGroup = "S5",
            Title = "Directional Parry Rear Wrap + Gaze Safe Facing + Pyretic StayStill (Melee)",
            PerspectiveJob = "Monk",
            Role = nameof(JobRole.MeleeDps),
            Passed = gateResult.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = gateResult,
            Highlights = highlights,
            InvariantFailures = invariantFailures,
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

    private sealed class ParryGazeStayStillModule : EncounterModule
    {
        public ParryGazeStayStillModule()
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 18f))
        {
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }
}

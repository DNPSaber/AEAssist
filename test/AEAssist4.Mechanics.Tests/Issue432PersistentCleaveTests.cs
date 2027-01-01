using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 回归测试（issue #432 常驻顺劈 Review 修订）：非读条常驻顺劈维持 StartSec=nowSec 持续危险语义（路径/SIPP/护栏/Wave0 全程避障不横穿），
/// 并通过 IsContinuousAvoidance 原语标记让求解器在 L0/L2 已求得单调脱出路径时返回普通 L0Analytic/L2AnalyticRefined 与 PlannedInstant，
/// 不判 Unavoidable、不进 TurretHold、不触发 survival 疾跑。
/// </summary>
public sealed class Issue432PersistentCleaveTests
{
    private const uint BossOid = 0x1996u;
    private const uint CleaveActionId = 7744u;
    private const ulong PlayerId = 0x1000_0001UL;
    private const ulong TankId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;

    private sealed class TestModule(ArenaBoundsSpec bounds) : EncounterModule(bounds)
    {
    }

    private static HazardPrimitive EmitPersistentBossCleave(
        Vector2 playerPos,
        Vector2 bossPos,
        Vector2 tankPos,
        float nowSec,
        float coneLength = 37.4f,
        float halfAngle = 0.785f)
    {
        var module = new TestModule(ArenaBoundsSpec.Circle(Vector2.Zero, 25f));
        var cleave = new Cleave(module, CleaveActionId, HazardShape.Cone, coneLength, halfAngle, activeOnlyDuringCast: false, enemyOids: [BossOid]);
        var sink = new RecordingMechanicSink();
        cleave.Emit(BuildWorld(bossPos, tankPos, playerPos, nowSec), sink);
        return Assert.Single(sink.Hazards).ToPrimitive();
    }

    private static EncounterWorldView BuildWorld(Vector2 bossPos, Vector2 tankPos, Vector2 playerPos, float nowSec)
    {
        EncounterActor[] party =
        [
            new() { EntityId = PlayerId, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y), IsPlayer = true, Role = JobRole.MeleeDps },
            new() { EntityId = TankId, PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y), Role = JobRole.Tank }
        ];
        EncounterActor[] actors =
        [
            new() { EntityId = BossId, DataId = BossOid, PositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y), TargetId = TankId, IsHostile = true, IsTargetable = true },
            new() { EntityId = TankId, PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y), Role = JobRole.Tank },
            new() { EntityId = PlayerId, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y), IsPlayer = true, Role = JobRole.MeleeDps }
        ];
        return new EncounterWorldView
        {
            NowSec = nowSec,
            Player = new EncounterActor { EntityId = PlayerId, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y), IsPlayer = true, Role = JobRole.MeleeDps },
            PlayerSlot = 1,
            HasPrimaryBoss = true,
            PrimaryBoss = new EncounterActor { EntityId = BossId, DataId = BossOid, PositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y), TargetId = TankId, IsHostile = true, IsTargetable = true },
            Party = party,
            Actors = actors
        };
    }

    [Fact]
    public void PersistentCleave_UsesNowStartAndContinuousFlag_WhileCastCleaveKeepsSnapshotSemantics()
    {
        const float nowSec = 10f;
        var bossPos = new Vector2(0f, 0f);
        var tankPos = new Vector2(0f, 12f);
        var playerPos = new Vector2(-1f, 14f);
        var module = new TestModule(ArenaBoundsSpec.Circle(Vector2.Zero, 25f));
        var cleave = new Cleave(module, CleaveActionId, HazardShape.Cone, 37.4f, 0.785f, activeOnlyDuringCast: false, enemyOids: [BossOid]);

        var sink = new RecordingMechanicSink();
        cleave.Emit(BuildWorld(bossPos, tankPos, playerPos, nowSec), sink);
        var spec = Assert.Single(sink.Hazards);
        Assert.Equal(nowSec, spec.StartSec, precision: 3);
        Assert.Equal(nowSec + 3600f, spec.EndSec, precision: 1);
        Assert.True(spec.IsContinuousAvoidance, "Non-cast persistent cleave must opt into IsContinuousAvoidance.");
        Assert.True(spec.ToPrimitive().IsContinuousAvoidance, "ToPrimitive must preserve IsContinuousAvoidance.");

        // SoA cold-storage round trip must also preserve the flag.
        var soa = new HazardGeometrySoa(capacity: 2);
        soa.CopyFrom([spec.ToPrimitive()]);
        Assert.True(soa.ReadPrimitive(0).IsContinuousAvoidance);

        // Ordinary voidzone / ground puddle hazards default to false (existing emergency behavior unchanged).
        Assert.False(HazardSpec.Circle(Vector2.Zero, 5f, nowSec, nowSec + 30f).ToPrimitive().IsContinuousAvoidance);

        // Enabled switch and Reset default remain available for script gating.
        cleave.Enabled = false;
        var disabledSink = new RecordingMechanicSink();
        cleave.Emit(BuildWorld(bossPos, tankPos, playerPos, nowSec), disabledSink);
        Assert.Empty(disabledSink.Hazards);
        cleave.Reset();
        Assert.True(cleave.Enabled);

        // Cast-bound cleave keeps snapshot StartSec = max(now, castEnd - 0.35) and no continuous flag.
        var castCleave = new Cleave(module, CleaveActionId, HazardShape.Cone, 30f, 0.785f, activeOnlyDuringCast: true);
        castCleave.OnCastStarted(
            new EncounterActor { EntityId = BossId, DataId = BossOid, PositionYalms = Vector3.Zero, TargetId = TankId, IsHostile = true },
            new ActorCastInfo { ActionId = CleaveActionId, StartSec = nowSec, EndSec = nowSec + 3f },
            nowSec);
        var castSink = new RecordingMechanicSink();
        castCleave.Emit(BuildWorld(bossPos, tankPos, playerPos, nowSec), castSink);
        var castSpec = Assert.Single(castSink.Hazards);
        Assert.Equal(nowSec + 3f - 0.35f, castSpec.StartSec, precision: 3);
        Assert.False(castSpec.IsContinuousAvoidance);
    }

    [Fact]
    public void ContinuousCleave_WhenNonTargetInsideOpeningCone_EscapesWithoutUnavoidableOrSurvivalSprint()
    {
        // Real opening-pull coordinates from T637 MNK log.
        var bossPos = new Vector2(-0.015f, -0.015f);
        var tankPos = new Vector2(-0.65f, 12.63f);
        var startPos = new Vector2(-0.626f, 14.49f);
        const float startSec = 10.0f;
        var prim = EmitPersistentBossCleave(startPos, bossPos, tankPos, startSec);
        Assert.True(prim.StartSec <= startSec + 1e-4f);
        Assert.True(prim.IsContinuousAvoidance);
        Assert.True(prim.SignedDistance(startPos) < 0f, "Precondition: player must start inside the cleave cone.");

        foreach (var cfg in new[] { SolverConfig.Default, SolverConfig.CasterTurret })
        {
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
            var playerPos = startPos;
            var workspace = new SolverWorkspace();
            var solver = new HybridAvoidanceSolver();
            var now = startSec;

            for (var step = 0; step < 50; step++)
            {
                var playerState = new SolverPlayerState { Position = playerPos, MoveSpeedYalmsPerSec = 6.0f };
                var res = solver.Solve(workspace, in domain, [prim], GoalSpec.None(), in playerState, now, in cfg);

                Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
                Assert.False(res.WantSprint, $"Frame {step} must not request sprint.");
                Assert.NotEqual(GuideUrgencyTier.SprintRequired, res.UrgencyTier);
                Assert.NotEqual(GuideUrgencyTier.Unavoidable, res.UrgencyTier);
                Assert.True(domain.Arena.ContainsPlayer(res.TargetPoint));
                Assert.True(prim.SignedDistance(res.TargetPoint) >= 0f,
                    $"Frame {step} escape target must be outside cleave, got {res.TargetPoint}.");

                if (prim.SignedDistance(playerPos) >= 0.3f)
                    break;

                Assert.True(res.NeedsMove && res.MovePermittedNow, $"Frame {step} inside cone must move immediately, regime={res.Regime}.");
                var toTarget = res.NextWaypoint - playerPos;
                var len = toTarget.Length();
                playerPos = len <= 0.6f ? res.NextWaypoint : playerPos + (toTarget / len * 0.6f);
                now += 0.1f;
            }

            Assert.True(prim.SignedDistance(playerPos) >= 0.3f, $"Player failed to exit live cleave cone, ended at {playerPos}.");
        }
    }

    [Fact]
    public void PersistentCleave_ShortDetourAroundLiveCone_DoesNotCutThroughCone()
    {
        // Review regression 1: chord from (-5.5, 3) to (5.5, 3) is 11y (< 12.3y cross-cut budget) straight through the cone axis.
        var bossPos = Vector2.Zero;
        var tankPos = new Vector2(0f, 12f);
        var startPos = new Vector2(-5.5f, 3f);
        var goalPos = new Vector2(5.5f, 3f);
        const float nowSec = 20f;
        var prim = EmitPersistentBossCleave(startPos, bossPos, tankPos, nowSec);
        Assert.True(prim.SignedDistance(startPos) > 0.2f, $"Start must be outside cone, sdf={prim.SignedDistance(startPos)}.");
        Assert.True(prim.SignedDistance(goalPos) > 0.2f, $"Goal must be outside cone, sdf={prim.SignedDistance(goalPos)}.");
        Assert.True(prim.SignedDistance(new Vector2(0f, 3f)) < -1f, "Midpoint chord must cross live cone interior.");

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var goal = GoalSpec.CreatePointAnchor(goalPos, deadbandYalms: 0.35f, anchorWeight: 12f);
        var cfg = SolverConfig.Default;
        var playerPos = startPos;
        var workspace = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var reached = false;
        var now = nowSec;

        for (var step = 0; step < 140; step++)
        {
            var playerState = new SolverPlayerState { Position = playerPos, MoveSpeedYalmsPerSec = 6.0f };
            var res = solver.Solve(workspace, in domain, [prim], goal, in playerState, now, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);

            if (Vector2.Distance(playerPos, goalPos) <= 0.6f)
            {
                reached = true;
                break;
            }

            // Segment from current position to the published next waypoint must never cross the live cone.
            for (var s = 0; s <= 16; s++)
            {
                var sample = Vector2.Lerp(playerPos, res.NextWaypoint, s / 16f);
                Assert.True(prim.SignedDistance(sample) >= -0.05f,
                    $"Step {step} next waypoint segment entered live cleave at {sample} (sdf={prim.SignedDistance(sample):F2}).");
            }

            var toWp = res.NextWaypoint - playerPos;
            var dist = toWp.Length();
            var moveDist = MathF.Min(0.6f, dist);
            playerPos = dist > 1e-4f ? playerPos + (toWp / dist * moveDist) : playerPos;
            now += 0.1f;
            Assert.True(prim.SignedDistance(playerPos) >= -0.05f,
                $"Step {step} player position entered live cleave at {playerPos} (sdf={prim.SignedDistance(playerPos):F2}).");
        }

        Assert.True(reached, $"Player failed to reach goal {goalPos} around live cone (ended at {playerPos}).");
    }

    [Fact]
    public void PersistentCleave_TurretCasterInsideLiveCone_ImmediatelyEvacuatesWithoutTurretHoldOrSurvivalSprint()
    {
        // Review regression 2: ~4y inside cone safety edge, 1.5s hardcast. Fake StartSec=now+2.5 gave slack~1.4s and held TurretHold forever.
        var bossPos = Vector2.Zero;
        var tankPos = new Vector2(0f, 12f);
        var insidePos = new Vector2(9.0f, 14.66f);
        const float nowSec = 30f;
        var prim = EmitPersistentBossCleave(insidePos, bossPos, tankPos, nowSec, coneLength: 40f);
        Assert.InRange(prim.SignedDistance(insidePos), -5.5f, -2.5f);

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var turretCfg = SolverConfig.CasterTurret;

        // A. Turret caster between hardcasts (NextCastDurationSec=1.5s, slidecast eligible -> requiredStill=1.05s).
        var nextCastPlayer = new SolverPlayerState
        {
            Position = insidePos,
            MoveSpeedYalmsPerSec = 6.0f,
            NextCastDurationSec = 1.5f,
            NextCastSlidecastEligible = true
        };
        var resA = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [prim], GoalSpec.None(), in nextCastPlayer, nowSec, in turretCfg);
        AssertPlannedInstantEvacuation(resA, prim, insidePos, "turret next-cast");

        // B. Turret caster currently mid-hardcast outside slidecast window.
        var midCastPlayer = new SolverPlayerState
        {
            Position = insidePos,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.2f,
            CurrentCastTotalSec = 1.5f,
            NextCastDurationSec = 1.5f
        };
        var resB = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [prim], GoalSpec.None(), in midCastPlayer, nowSec, in turretCfg);
        AssertPlannedInstantEvacuation(resB, prim, insidePos, "turret mid-cast");

        // C. Non-turret caster mid-hardcast with active combatValue: holdingNonEmergencyCast must not pin player inside live cleave.
        var defaultCfg = SolverConfig.Default;
        var combatValue = CombatValueField.CreateCaster(
            targetPosXZ: new Vector2(0f, 14f),
            targetHitboxRadiusYalms: 1.5f,
            isCasting: true,
            remainingCastSec: 1.2f,
            slidecastReachYalms: 1.5f);
        var hardConstraints = HardConstraintBuffer.Empty;
        var resC = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, [prim], in hardConstraints, in combatValue, in midCastPlayer, nowSec, in defaultCfg);
        AssertPlannedInstantEvacuation(resC, prim, insidePos, "non-turret combatValue mid-cast");
    }

    [Fact]
    public void PersistentCleave_WithConcurrentNearAoEs_StaysInWave0AndNeverRoutesIntoLiveCone()
    {
        // Review regression 3: wave0CutoffSec <= now + 1.5 must never push live cleave into wave0FutureHazards or route into it.
        var bossPos = Vector2.Zero;
        var tankPos = new Vector2(0f, 12f);
        var startPos = new Vector2(1.2f, 10.5f); // inside cleave near one flank
        const float nowSec = 40f;
        var cleavePrim = EmitPersistentBossCleave(startPos, bossPos, tankPos, nowSec);
        Assert.True(cleavePrim.SignedDistance(startPos) < 0f);
        Assert.True(cleavePrim.StartSec <= nowSec + 1.0f);

        var hazards = new[]
        {
            cleavePrim,
            HazardSpec.Circle(new Vector2(-2.5f, 8.5f), 3.2f, nowSec + 0.8f, nowSec + 2.2f, id: 901u, actionId: 9001u).ToPrimitive(),
            HazardSpec.Circle(new Vector2(4.2f, 11.0f), 3.0f, nowSec + 1.1f, nowSec + 3.5f, id: 902u, actionId: 9002u).ToPrimitive(),
            HazardSpec.Circle(new Vector2(0.0f, 14.0f), 3.5f, nowSec + 2.8f, nowSec + 4.6f, id: 903u, actionId: 9003u).ToPrimitive()
        };

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var workspace = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var playerPos = startPos;
        var now = nowSec;
        var cfg = SolverConfig.Default;

        for (var step = 0; step < 60; step++)
        {
            var playerState = new SolverPlayerState { Position = playerPos, MoveSpeedYalmsPerSec = 6.0f };
            var res = solver.Solve(workspace, in domain, hazards, GoalSpec.None(), in playerState, now, in cfg);
            Assert.True(cleavePrim.SignedDistance(res.TargetPoint) >= -0.05f,
                $"Step {step} target {res.TargetPoint} entered live cleave cone.");
            var prevSdf = cleavePrim.SignedDistance(playerPos);
            for (var s = 1; s <= 12; s++)
            {
                var sample = Vector2.Lerp(playerPos, res.NextWaypoint, s / 12f);
                var sdf = cleavePrim.SignedDistance(sample);
                Assert.True(sdf >= prevSdf - 0.05f,
                    $"Step {step} segment moved deeper into live cleave at {sample} (sdf={sdf:F2} < prev={prevSdf:F2}).");
                prevSdf = sdf;
            }

            var toWp = res.NextWaypoint - playerPos;
            var len = toWp.Length();
            playerPos = len <= 0.3f ? playerPos : playerPos + (toWp / len * MathF.Min(0.3f, len));
            now += 0.05f;
        }
    }

    [Fact]
    public void PersistentCleave_WithConcurrentUrgentDiscreteAoE_PreservesCastBreakAndSurvivalSprint()
    {
        // Review round 2 must-fix: continuous cleave PlannedInstant override must NOT suppress EmergencyBreak/MustInterruptCast
        // or survival WantSprint when a concurrent discrete AoE imposes an urgent finite deadline outside SnapshotCushionSec.
        var insidePos = new Vector2(3.2f, 10f);
        const float nowSec = 50f;
        var cleave = EmitPersistentBossCleave(insidePos, Vector2.Zero, new Vector2(0f, 12f), nowSec, coneLength: 40f, halfAngle: 0.5f);
        Assert.True(cleave.SignedDistance(insidePos) < -1f, $"Expected player inside cleave, sdf={cleave.SignedDistance(insidePos):F2}.");

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var aoeCirclePos = new Vector2(4.5f, 10f);

        // 1. Concurrent discrete AoE starting in 0.85s (> 0.45s SnapshotCushionSec so alreadyMissedSnapshot=false): mid-cast must break & interrupt.
        var aoeForBreak = HazardSpec.Circle(aoeCirclePos, 2.8f, nowSec + 0.85f, nowSec + 4f, id: 1201u, actionId: 9101u).ToPrimitive();
        Assert.True(aoeForBreak.SignedDistance(insidePos) < 0f);
        var midCast = new SolverPlayerState
        {
            Position = insidePos,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f,
            CurrentCastTotalSec = 1.5f
        };
        var aoeBreakHazards = new[] { cleave, aoeForBreak };
        foreach (var cfg in new[] { SolverConfig.Default, SolverConfig.CasterTurret })
        {
            var res = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, aoeBreakHazards, GoalSpec.None(), in midCast, nowSec, in cfg);
            Assert.True(res.Tier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined, $"Expected L0/L2 escape for concurrent AoE, got {res.Tier}.");
            Assert.Equal(CasterMovementRegime.EmergencyBreak, res.Regime);
            Assert.True(res.MustInterruptCast, $"Expected MustInterruptCast=true (turret={cfg.TurretModeEnabled}).");
            Assert.True(aoeForBreak.SignedDistance(res.TargetPoint) >= 0f,
                $"Escape target {res.TargetPoint} still inside discrete AoE (sdf={aoeForBreak.SignedDistance(res.TargetPoint):F2}).");
        }

        // 2. Non-casting player with discrete deadline where walk misses budget margin but sprint saves: WantSprint=true and SprintRequired.
        var aoeForSprint = HazardSpec.Circle(aoeCirclePos, 2.8f, nowSec + 0.95f, nowSec + 4f, id: 1202u, actionId: 9102u).ToPrimitive();
        var standing = new SolverPlayerState { Position = insidePos, MoveSpeedYalmsPerSec = 6.0f };
        var sprintHazards = new[] { cleave, aoeForSprint };
        var defaultCfg = SolverConfig.Default;
        var sprintRes = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, sprintHazards, GoalSpec.None(), in standing, nowSec, in defaultCfg);
        Assert.True(aoeForSprint.SignedDistance(sprintRes.TargetPoint) >= 0f);
        Assert.True(sprintRes.WantSprint,
            $"Expected survival WantSprint=true, got pathLen={sprintRes.PathLengthYalms:F2}, slack={sprintRes.SlackToDeadlineSec:F2}, urgency={sprintRes.UrgencyTier}, tier={sprintRes.Tier}.");
        Assert.Equal(GuideUrgencyTier.SprintRequired, sprintRes.UrgencyTier);

        // 3. Far non-urgent finite goal (14s ice tower): still PlannedInstant immediate escape, does not fall back to TurretHold.
        var farGoal = GoalSpec.CreatePointAnchor(new Vector2(12f, 0f), 1.0f) with { DeadlineSec = nowSec + 14f };
        var nextCastPlayer = new SolverPlayerState { Position = insidePos, MoveSpeedYalmsPerSec = 6.0f, NextCastDurationSec = 1.5f };
        var farHazards = new[] { cleave };
        var turretCfg = SolverConfig.CasterTurret;
        var farRes = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, farHazards, farGoal, in nextCastPlayer, nowSec, in turretCfg);
        Assert.Equal(CasterMovementRegime.PlannedInstant, farRes.Regime);
        Assert.True(farRes.NeedsMove && farRes.MovePermittedNow);
    }

    private static void AssertPlannedInstantEvacuation(in SolverResult res, in HazardPrimitive cleave, Vector2 startPos, string label)
    {
        Assert.True(res.Tier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined,
            $"{label}: expected L0/L2 tier, got {res.Tier}.");
        Assert.Equal(CasterMovementRegime.PlannedInstant, res.Regime);
        Assert.True(res.NeedsMove, $"{label}: expected NeedsMove=true.");
        Assert.True(res.MovePermittedNow, $"{label}: expected MovePermittedNow=true.");
        Assert.False(res.MustInterruptCast, $"{label}: continuous cleave must not force cast interruption.");
        Assert.False(res.WantSprint, $"{label}: continuous cleave must not request WantSprint.");
        Assert.NotEqual(GuideUrgencyTier.SprintRequired, res.UrgencyTier);
        Assert.NotEqual(GuideUrgencyTier.Unavoidable, res.UrgencyTier);
        Assert.True(res.TimeUntilMandatoryMoveSec <= 0.05f, $"{label}: expected immediate move deadline, got {res.TimeUntilMandatoryMoveSec}.");
        Assert.True(cleave.SignedDistance(res.TargetPoint) >= 0f,
            $"{label}: target {res.TargetPoint} must be outside cleave (started inside at sdf={cleave.SignedDistance(startPos):F2}).");
    }
}

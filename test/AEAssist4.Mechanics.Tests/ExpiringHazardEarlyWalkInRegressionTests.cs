using System.Numerics;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 临近结算危险区禁止提前跨界与重叠多矩形防乒乓回归测试。
/// 对应 Stage 3 审查中的 Armadillo 15592 / Demon Tome 3989 提前 300-350ms 跨入边缘受击，以及 d032 多矩形翻转。
/// </summary>
public sealed class ExpiringHazardEarlyWalkInRegressionTests
{
    [Fact]
    public void Solver_FromSafeCellWithExpiringBarrier_WaitsUntilHazardExpiresBeforeEntering()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var cfg = SolverConfig.Default with
        {
            CoarseResolutionYalms = 1.5f,
            SafetyMarginYalms = 0.25f,
            TimeStepSec = 0.1f,
            SnapshotCushionSec = 0.0f
        };

        var startPos = new Vector2(0f, 9.5f);
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 9.0f, startSec: 0f, endSec: 0.30f, id: 15592u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];
        var goal = GoalSpec.CreatePointAnchor(new Vector2(0f, 2.0f), deadbandYalms: 0.5f, anchorWeight: 8f);
        var player = SolverPlayerState.Standing(startPos, 6.0f);

        var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(
            Vector2.Distance(res.NextWaypoint, Vector2.Zero) >= 9.0f - 1e-3f,
            $"Expected solver to hold outside active Circle(r=9) before EndSec, got NextWaypoint={res.NextWaypoint}.");
        Assert.True(
            !res.HasSippWait || res.WaitDurationSec >= hazard.EndSec - 1e-3f,
            $"Expected SIPP wait duration >= {hazard.EndSec:F3}s, got {res.WaitDurationSec:F3}s.");
    }

    [Fact]
    public void Solver_ActiveCircleWith030sRemaining_StaysOutsideUntilEndSecThenEnters()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var bossPos = Vector2.Zero;
        var playerPos = new Vector2(0f, 9.35f);
        var hazard = HazardPrimitive.CreateCircle(bossPos, radiusYalms: 9.0f, startSec: 0f, endSec: 0.30f, id: 15592u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var combatValue = CombatValueField.CreateMelee(
            bossPos, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Any);
        var hardConstraints = HardConstraintBuffer.Empty;
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, SnapshotCushionSec = 0.0f };
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);

        // 结束前每 50ms 采样：不得向内跨入危险半径（>= 9.0y）。
        for (var tick = 0; tick < 6; tick++)
        {
            var nowSec = tick * 0.05f;
            var res = solver.Solve(ws, in domain, hazards, in hardConstraints, in combatValue, in player, nowSec, in cfg);
            var nextDist = Vector2.Distance(res.NextWaypoint, bossPos);
            Assert.True(
                nextDist >= 9.0f - 1e-3f,
                $"t={nowSec:F2}s: expected NextWaypoint outside active Circle(r=9), got {res.NextWaypoint} (dist={nextDist:F3}y).");
        }

        // 结束时刻及之后：允许进入近战攻击环。
        var after = solver.Solve(ws, in domain, hazards, in hardConstraints, in combatValue, in player, nowSec: 0.35f, in cfg);
        Assert.True(after.NeedsMove);
        Assert.True(
            Vector2.Distance(after.NextWaypoint, bossPos) < 9.0f,
            $"t=0.35s: expected NextWaypoint to move inward after Circle expiry, got {after.NextWaypoint}.");
    }

    [Fact]
    public void Solver_ActiveCapsuleWith030sRemaining_StaysOutsideUntilEndSecThenEnters()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var bossPos = Vector2.Zero;
        var playerPos = new Vector2(0f, 9.35f);
        var hazard = HazardPrimitive.CreateCapsule(
            start: new Vector2(-1f, 0f),
            end: new Vector2(1f, 0f),
            halfWidthYalms: 9.0f,
            startSec: 0f,
            endSec: 0.30f,
            id: 15592u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var combatValue = CombatValueField.CreateMelee(
            bossPos, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f,
            desiredPositional: PositionalSide.Any);
        var hardConstraints = HardConstraintBuffer.Empty;
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, SnapshotCushionSec = 0.0f };
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);

        for (var tick = 0; tick < 6; tick++)
        {
            var nowSec = tick * 0.05f;
            var res = solver.Solve(ws, in domain, hazards, in hardConstraints, in combatValue, in player, nowSec, in cfg);
            var nextDist = Vector2.Distance(res.NextWaypoint, bossPos);
            Assert.True(
                nextDist >= 9.0f - 1e-3f,
                $"t={nowSec:F2}s: expected NextWaypoint outside active Capsule(r=9), got {res.NextWaypoint} (dist={nextDist:F3}y).");
        }

        var after = solver.Solve(ws, in domain, hazards, in hardConstraints, in combatValue, in player, nowSec: 0.35f, in cfg);
        Assert.True(after.NeedsMove);
        Assert.True(
            Vector2.Distance(after.NextWaypoint, bossPos) < 9.0f,
            $"t=0.35s: expected NextWaypoint to move inward after Capsule expiry, got {after.NextWaypoint}.");
    }

    [Fact]
    public void Solver_FromInsideActiveHazard_StillEscapesImmediatelyWithoutWaiting()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var cfg = SolverConfig.Default with
        {
            CoarseResolutionYalms = 1.5f,
            SafetyMarginYalms = 0.25f,
            TimeStepSec = 0.1f,
            SnapshotCushionSec = 0.0f
        };

        var startPos = Vector2.Zero;
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 5.0f, startSec: 0f, endSec: 2.0f, id: 99u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(startPos, 6.0f), nowSec: 0f, in cfg);
        Assert.True(res.NeedsMove);
        Assert.True(
            Vector2.Distance(res.NextWaypoint, startPos) > 0.5f,
            $"Expected immediate escape waypoint from inside active hazard, got {res.NextWaypoint}.");
        Assert.False(res.HasSippWait);
    }

    [Fact]
    public void Solver_SymmetricOverlappingRects_DoesNotFlipTargetBackAndForth()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f));
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };

        // 两道交叉矩形几乎对称切过原点，略微漂移玩家坐标时不得在正负 X 两侧间往复翻转。
        var r1 = HazardPrimitive.CreateRect(new Vector2(0f, -18f), 0f, 36f, 3.0f, 0f, 0f, 3.0f, id: 38660u);
        var r2 = HazardPrimitive.CreateRect(new Vector2(-18f, 0f), MathF.PI * 0.5f, 36f, 3.0f, 0f, 0f, 3.0f, id: 38661u);
        ReadOnlySpan<HazardPrimitive> hazards = [r1, r2];

        var p0 = new Vector2(0.05f, 0.05f);
        var first = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(p0, 6f), 0f, in cfg);
        Assert.True(first.NeedsMove);
        var initialDir = Vector2.Normalize(first.NextWaypoint - p0);

        // 随后玩家处于微弱反向偏差位点，迟滞应锁住首帧逃生象限而非反转到对侧。
        var p1 = new Vector2(-0.12f, -0.12f);
        var second = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(p1, 6f), 0.1f, in cfg);
        Assert.True(second.NeedsMove);
        var secondDir = Vector2.Normalize(second.NextWaypoint - p1);
        Assert.True(
            Vector2.Dot(initialDir, secondDir) > 0f,
            $"Expected solver to stay committed to initial escape quadrant ({initialDir}), got reversal ({secondDir}).");
    }

    [Fact]
    public void Solver_TightAlternatingAoE_WhereCurrentCellExpiresBeforeNeighborOpens_StillEscapesSafely()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f));
        var cfg = SolverConfig.Default with
        {
            CoarseResolutionYalms = 1.5f,
            SafetyMarginYalms = 0.25f,
            TimeStepSec = 0.1f,
            SnapshotCushionSec = 0.0f
        };

        // 紧凑交替机制：左侧格在 t=0.55s..3.0s 变为危险（离散 curEnd=0.50s），右侧格在 t=0.0s..0.50s 危险（离散 safeIv.StartSec=0.60s）。
        // 当前站位安全但将于离散 safeIv.StartSec 前失效（curEnd < safeIv.StartSec），不得因等待剪枝而无解跌落 Unavoidable。
        var startPos = new Vector2(-1.5f, 0f);
        var wave1Right = HazardPrimitive.CreateRect(new Vector2(0.0f, 0f), MathF.PI * 0.5f, 15f, 16f, 0f, 0.0f, 0.50f, id: 42110u);
        var wave2Left = HazardPrimitive.CreateRect(new Vector2(-0.5f, 0f), -MathF.PI * 0.5f, 15f, 16f, 0f, 0.55f, 3.0f, id: 42112u);
        ReadOnlySpan<HazardPrimitive> hazards = [wave1Right, wave2Left];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(startPos, 6.0f), nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(
            res.TargetPoint.X >= 0.0f,
            $"Expected solver to transition into right-side safe region after wave1 expires, got {res.TargetPoint} (tier={res.Tier}).");
    }

    [Fact]
    public void Solver_M3s37866_WithOverlappingCones_StaysOutsideUntilEndSec()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var boss = new Vector2(100f, 100f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(boss, 20f));
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f, SnapshotCushionSec = 0.45f };
        var startPos = new Vector2(97.13f, 109.93f);
        var player = SolverPlayerState.Standing(startPos, 6.0f);
        var cv = CombatValueField.CreateMelee(boss, 4.0f, -3.13f, PositionalSide.Any);

        // 复现 m3s 37866（t=37.90s，距结算 38.205s 剩 305ms）叠加 3 条 37853 扇形（EndSec=39.005s）。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(boss, 10f, 32.5f, 38.205f, id: 37866u, dangerWeight: 3f),
            HazardPrimitive.CreateCone(boss, -2.357977f, 40f, 0.17453292f, 32.5f, 39.005f, id: 378531u, dangerWeight: 2f),
            HazardPrimitive.CreateCone(boss, 0.7638078f, 40f, 0.17453292f, 32.5f, 39.005f, id: 378532u, dangerWeight: 2f),
            HazardPrimitive.CreateCone(boss, 2.3548434f, 40f, 0.17453292f, 32.5f, 39.005f, id: 378533u, dangerWeight: 2f),
        ];

        for (var tick = 0; tick < 6; tick++)
        {
            var nowSec = 37.90f + (tick * 0.05f);
            var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in cv, in player, nowSec, in cfg);
            var nextDist = Vector2.Distance(res.NextWaypoint, boss);
            Assert.True(
                nextDist >= 10.0f - 1e-3f,
                $"t={nowSec:F2}s: tier={res.Tier} needs={res.NeedsMove} hasWait={res.HasSippWait} waitDur={res.WaitDurationSec:F3} after={res.UsedAftermathCandidate} tgt={res.TargetPoint} next={res.NextWaypoint} (dist={nextDist:F3}y) wp={res.WaypointCount}.");
        }
    }

    [Fact]
    public void KernelAndGuard_M3s37866_WithAftermathWait_HoldsOutsideUntilEndSec()
    {
        var boss = new Vector2(100f, 100f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(boss, 20f));
        var startPos = new Vector2(97.13f, 109.93f);
        var cv = CombatValueField.CreateMelee(boss, 4.0f, -3.13f, PositionalSide.Any);
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(boss, 10f, 32.5f, 38.205f, id: 37866u, dangerWeight: 3f),
            HazardPrimitive.CreateCone(boss, -2.357977f, 40f, 0.17453292f, 32.5f, 39.005f, id: 378531u, dangerWeight: 2f),
            HazardPrimitive.CreateCone(boss, 0.7638078f, 40f, 0.17453292f, 32.5f, 39.005f, id: 378532u, dangerWeight: 2f),
            HazardPrimitive.CreateCone(boss, 2.3548434f, 40f, 0.17453292f, 32.5f, 39.005f, id: 378533u, dangerWeight: 2f),
        ];

        var clock = new StubComputeClock();
        var kernel = new TacticalPipelineKernel(clock);
        var guard = new SyncRealtimeGuard();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f, SnapshotCushionSec = 0.45f };
        var budget = LatencyBudgetModel.Default;
        var pos = startPos;

        for (var tick = 0; tick < 6; tick++)
        {
            var nowSec = 37.90f + (tick * 0.05f);
            var nowMs = (long)(nowSec * 1000f);
            var input = new TacticalInputSlot
            {
                Epoch = 1UL,
                Generation = (long)(tick + 1),
                InputSampledAtMs = nowMs,
                NowSec = nowSec,
                SolverConfig = cfg,
                LatencyBudget = budget,
                ArenaSummary = new TacticalArenaSummary { Arena = domain.Arena },
                Goal = GoalSpec.None(),
                HardConstraints = HardConstraintBuffer.Empty,
                CombatValue = cv,
                SelfPositionXZ = pos,
                MoveSpeedYalmsPerSec = 6.0f,
                HazardCount = hazards.Length
            };
            Array.Copy(hazards, input.Hazards, hazards.Length);

            var plan = new CommittedTrajectoryPlan();
            var cancel = default(SolveCancellationToken);
            kernel.Solve(input, plan, ref cancel);
            Assert.True(plan.IsValid);

            var guardInput = new RealtimeGuardInput
            {
                CurrentEpoch = 1UL,
                SampledAtMs = nowMs,
                NowSec = nowSec,
                SelfPositionXZ = pos,
                MoveSpeedYalmsPerSec = 6.0f,
                LatencyBudget = budget,
                WalkableDomain = domain,
                Goal = GoalSpec.None(),
                SolverConfig = cfg,
                SkipReflexSolve = true
            };
            var dec = guard.Evaluate(in guardInput, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
            if (dec.NeedsMove)
            {
                var delta = dec.TargetPointXZ - pos;
                var d = delta.Length();
                if (d > 1e-4f)
                    pos += (delta / d) * MathF.Min(d, 0.30f);
            }
            var dist = Vector2.Distance(pos, boss);
            Assert.True(
                dist >= 10.0f - 1e-3f,
                $"t={nowSec:F2}s: reason={dec.Reason} needs={dec.NeedsMove} decTgt={dec.TargetPointXZ} planTgt={plan.TargetPointXZ} planNext={plan.NextWaypointXZ} hasWait={plan.HasSippWait} waitDur={plan.WaitDurationSec:F3} seg0={plan.Segments[0].MoveMode}({plan.Segments[0].ArriveAtSec:F2}..{plan.Segments[0].DepartAtSec:F2}) pos={pos} dist={dist:F3}y.");
        }
    }
}

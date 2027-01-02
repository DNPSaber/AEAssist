using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 冻结（Freezing）连续防冻移动方向记忆与绕圈切向前瞻回归测试。
/// 对应 Stage 3 审查中的 1062 Wandil（osc=65.19% / 191 rev）与 1195 Valigarmanda FreezingDust 微抖。
/// </summary>
public sealed class FreezingContinuousMoveOrbitTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(1f, 0f)]
    public void TryPickContinuousMoveTarget_40TicksNearEastCircularBoundary_ZeroReversalsAndAlwaysSafe(float initDirX, float initDirZ)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, radiusYalms: 20f));
        var playerPos = new Vector2(18.2f, 0f);
        var preferredDir = new Vector2(initDirX, initDirZ);
        var prevDir = Vector2.Zero;
        var hasPrevDir = false;
        const float safetyMargin = 0.25f;
        const float stepPerTick = 0.30f; // 6.0 y/s * 0.05s
        var totalMoved = 0f;
        var reversals = 0;

        for (var tick = 0; tick < 40; tick++)
        {
            var nowSec = tick * 0.05f;
            var ok = StopAndGuardGateSystem.TryPickContinuousMoveTarget(
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                playerPos,
                nowSec,
                safetyMargin,
                ref preferredDir,
                out var targetXZ);

            Assert.True(ok, $"Tick {tick}: expected a valid continuous move target at {playerPos}.");
            Assert.True(domain.ContainsWalkable(targetXZ, nowSec), $"Tick {tick}: target {targetXZ} must stay inside walkable arena.");

            var delta = targetXZ - playerPos;
            Assert.True(delta.Length() > 0.5f, $"Tick {tick}: expected non-trivial continuous target offset.");
            var dir = Vector2.Normalize(delta);

            if (hasPrevDir && Vector2.Dot(dir, prevDir) < -0.2f)
                reversals++;

            prevDir = dir;
            hasPrevDir = true;

            playerPos += dir * stepPerTick;
            totalMoved += stepPerTick;
            Assert.True(domain.ContainsWalkable(playerPos, nowSec), $"Tick {tick}: stepped player {playerPos} must remain walkable.");
        }

        Assert.Equal(0, reversals);
        Assert.True(totalMoved >= 11.5f, $"Expected continuous movement over 40 ticks, got {totalMoved:F2}y.");
    }

    [Fact]
    public void TryPickContinuousMoveTarget_AvoidsHazardAlongOrbitWithoutReversing()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, radiusYalms: 20f));
        var hz = HazardPrimitive.CreateCircle(new Vector2(18.0f, 3.0f), radiusYalms: 2.0f, startSec: 0f, endSec: 5f, id: 36177u);
        ReadOnlySpan<HazardPrimitive> hazards = [hz];

        var playerPos = new Vector2(18.0f, 0f);
        var preferredDir = Vector2.UnitY;
        var prevDir = preferredDir;
        var reversals = 0;

        for (var tick = 0; tick < 25; tick++)
        {
            var nowSec = tick * 0.05f;
            Assert.True(StopAndGuardGateSystem.TryPickContinuousMoveTarget(
                in domain, hazards, playerPos, nowSec, safetyMargin: 0.25f, ref preferredDir, out var targetXZ));
            Assert.True(domain.ContainsWalkable(targetXZ, nowSec));
            Assert.False(CombatObjectiveBuilder.IsPointInsideAnyHazard(hazards, targetXZ, nowSec, 0.25f));

            var dir = Vector2.Normalize(targetXZ - playerPos);
            if (Vector2.Dot(dir, prevDir) < -0.2f)
                reversals++;
            prevDir = dir;
            playerPos += dir * 0.30f;
        }

        Assert.Equal(0, reversals);
    }

    [Fact]
    public void WalkAndFacingArbiterSystem_PersistsPreferredDirAcrossFreezingCalls()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, radiusYalms: 20f));
        var preferredDir = new Vector2(1f, 0f);
        var perception = new PerceptionFrameSnapshot
        {
            NowSec = 1.0f,
            PlayerPos3D = new Vector3(18.2f, 0f, 0f),
            PlayerXZ = new Vector2(18.2f, 0f)
        };
        var objective = default(CombatObjectiveFrameOutput);
        var solveOut = new TacticalSolveFrameOutput
        {
            Result = new SolverResult { NeedsMove = false, TargetPoint = perception.PlayerXZ, NextWaypoint = perception.PlayerXZ },
            Domain = domain
        };
        var gate = new GuardGateOutput { EffectiveSpecialMode = WorldSpecialMode.Freezing };
        var budget = LatencyBudgetModel.Default;
        var actuationOut = default(MechanicsActuationOutput);

        var req = WalkAndFacingArbiterSystem.BuildMicroRequest(
            in perception,
            in objective,
            in solveOut,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            in budget,
            in gate,
            in actuationOut,
            controlMove: true,
            takeoverActive: false,
            hasActiveHazardOrBranch: false,
            hasActiveBranchMask: false,
            mobilityRequestedPreFacing: false,
            holdPositionForPreFacing: false,
            effectiveLockedFacingRad: null,
            safetyMarginYalms: 0.25f,
            ref preferredDir);

        Assert.True(req.IsActive);
        Assert.True(req.AllowMoveWhileCasting);
        Assert.False(req.HoldPosition);
        // 东墙边界下应向切向偏转而非继续撞向 +X 墙外。
        Assert.True(MathF.Abs(preferredDir.Y) > 0.4f, $"Expected tangent deflection near east wall, got {preferredDir}.");
        Assert.True(domain.ContainsWalkable(new Vector2(req.TargetPoint3D.X, req.TargetPoint3D.Z), 1.0f));
    }

    [Fact]
    public void WalkAndFacingArbiterSystem_WandilOffCenterBossWithCombatApproach_ZeroReversalsAndRetainsMeleeRange()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, radiusYalms: 20f));
        var bossXZ = new Vector2(10f, 0f);
        const float hitboxRadius = 2.0f;
        const float maxMeleeRange = hitboxRadius + 3.0f; // 5.0y
        var playerPos = new Vector2(14.6f, 0f);
        var preferredDir = Vector2.Zero;
        var prevDir = Vector2.Zero;
        var hasPrevDir = false;
        var reversals = 0;
        var inRangeTicks = 0;
        const int totalTicks = 40;
        const float stepPerTick = 0.30f;

        var combatValue = CombatValueField.CreateMelee(
            bossXZ, targetHitboxRadiusYalms: hitboxRadius, targetFacingRad: 0f, desiredPositional: PositionalSide.Any);
        var objective = new CombatObjectiveFrameOutput
        {
            EffectiveCombatValue = combatValue,
            IsCombatRangeApproach = true,
            IntentKind = MicroIntentKind.CombatRangeApproach
        };
        var gate = new GuardGateOutput { EffectiveSpecialMode = WorldSpecialMode.Freezing };
        var budget = LatencyBudgetModel.Default;
        var actuationOut = default(MechanicsActuationOutput);

        for (var tick = 0; tick < totalTicks; tick++)
        {
            var nowSec = tick * 0.05f;
            var perception = new PerceptionFrameSnapshot
            {
                NowSec = nowSec,
                PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
                PlayerXZ = playerPos
            };
            // 模拟软贴近触发 NeedsMove=true（朝 Boss 直线回拉），Freezing 下不得被其取消导致 180° 乒乓。
            var solveOut = new TacticalSolveFrameOutput
            {
                Result = new SolverResult { NeedsMove = true, TargetPoint = bossXZ, NextWaypoint = bossXZ },
                Domain = domain
            };

            var req = WalkAndFacingArbiterSystem.BuildMicroRequest(
                in perception,
                in objective,
                in solveOut,
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                in budget,
                in gate,
                in actuationOut,
                controlMove: true,
                takeoverActive: true,
                hasActiveHazardOrBranch: false,
                hasActiveBranchMask: false,
                mobilityRequestedPreFacing: false,
                holdPositionForPreFacing: false,
                effectiveLockedFacingRad: null,
                safetyMarginYalms: 0.25f,
                ref preferredDir);

            Assert.True(req.IsActive, $"Tick {tick}: expected active Freezing orbit move.");
            Assert.False(req.HoldPosition);

            var targetXZ = new Vector2(req.TargetPoint3D.X, req.TargetPoint3D.Z);
            var dir = Vector2.Normalize(targetXZ - playerPos);
            if (hasPrevDir && Vector2.Dot(dir, prevDir) < -0.2f)
                reversals++;
            prevDir = dir;
            hasPrevDir = true;

            playerPos += dir * stepPerTick;
            Assert.True(domain.ContainsWalkable(playerPos, nowSec), $"Tick {tick}: player {playerPos} left walkable arena.");
            if (Vector2.Distance(playerPos, bossXZ) <= maxMeleeRange + 0.05f)
                inRangeTicks++;
        }

        Assert.Equal(0, reversals);
        Assert.Equal(totalTicks, inRangeTicks);
    }

    [Fact]
    public void WalkAndFacingArbiterSystem_T1195WallBossFreezing_OrbitsLocallyNearStartAwayFromWalls()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(
            new Vector2(100f, 100f),
            halfWidthYalms: 20f,
            halfLengthYalms: 15f));
        var bossXZ = new Vector2(100f, 85f);
        const float hitboxRadius = 20f;
        const float maxMeleeRange = hitboxRadius + 3.0f; // 23.0y
        var startPos = new Vector2(98.4f, 99.6f);
        var playerPos = startPos;
        var orbitState = default(FreezingOrbitState);
        var prevDir = Vector2.Zero;
        var hasPrevDir = false;
        var reversals = 0;
        var totalMoved = 0f;
        var maxDistFromStart = 0f;
        var minWallClearanceX = float.PositiveInfinity;
        const int totalTicks = 80; // 4.0s at 20Hz
        const float stepPerTick = 0.30f;

        var combatValue = CombatValueField.CreateMelee(
            bossXZ, targetHitboxRadiusYalms: hitboxRadius, targetFacingRad: 0f, desiredPositional: PositionalSide.Any);
        var objective = new CombatObjectiveFrameOutput
        {
            EffectiveCombatValue = combatValue
        };
        var gate = new GuardGateOutput { EffectiveSpecialMode = WorldSpecialMode.Freezing };
        var budget = LatencyBudgetModel.Default;
        var actuationOut = default(MechanicsActuationOutput);

        for (var tick = 0; tick < totalTicks; tick++)
        {
            var nowSec = tick * 0.05f;
            var perception = new PerceptionFrameSnapshot
            {
                NowSec = nowSec,
                PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
                PlayerXZ = playerPos
            };
            var solveOut = new TacticalSolveFrameOutput
            {
                Result = new SolverResult { NeedsMove = false, TargetPoint = playerPos, NextWaypoint = playerPos },
                Domain = domain
            };

            var req = WalkAndFacingArbiterSystem.BuildMicroRequest(
                in perception,
                in objective,
                in solveOut,
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                in budget,
                in gate,
                in actuationOut,
                controlMove: true,
                takeoverActive: false,
                hasActiveHazardOrBranch: false,
                hasActiveBranchMask: false,
                mobilityRequestedPreFacing: false,
                holdPositionForPreFacing: false,
                effectiveLockedFacingRad: null,
                safetyMarginYalms: 0.25f,
                ref orbitState);

            Assert.True(req.IsActive, $"Tick {tick}: expected active Freezing local-orbit move.");
            Assert.False(req.HoldPosition);

            var targetXZ = new Vector2(req.TargetPoint3D.X, req.TargetPoint3D.Z);
            var delta = targetXZ - playerPos;
            Assert.True(delta.Length() > 0.5f, $"Tick {tick}: expected continuous target offset > 0.5y, got {delta.Length():F2}y.");
            Assert.True(domain.ContainsWalkable(targetXZ, nowSec), $"Tick {tick}: target {targetXZ} must stay inside walkable arena.");

            var dir = Vector2.Normalize(delta);
            if (hasPrevDir && Vector2.Dot(dir, prevDir) < -0.2f)
                reversals++;
            prevDir = dir;
            hasPrevDir = true;

            playerPos += dir * stepPerTick;
            totalMoved += stepPerTick;

            Assert.True(domain.ContainsWalkable(playerPos, nowSec), $"Tick {tick}: player {playerPos} left walkable arena.");
            var distFromStart = Vector2.Distance(playerPos, startPos);
            if (distFromStart > maxDistFromStart)
                maxDistFromStart = distFromStart;

            var wallClearanceX = MathF.Min(playerPos.X - 80f, 120f - playerPos.X);
            if (wallClearanceX < minWallClearanceX)
                minWallClearanceX = wallClearanceX;

            Assert.True(distFromStart <= 6.0f, $"Tick {tick}: expected compact local orbit <= 6.0y from start, got {distFromStart:F2}y at {playerPos}.");
            Assert.True(wallClearanceX >= 5.0f, $"Tick {tick}: expected >= 5.0y clearance from West/East walls, got {wallClearanceX:F2}y at X={playerPos.X:F2}.");
            Assert.True(Vector2.Distance(playerPos, bossXZ) <= maxMeleeRange + 0.05f, $"Tick {tick}: player {playerPos} left wall-boss melee range.");
        }

        Assert.Equal(0, reversals);
        Assert.True(totalMoved >= 23.5f, $"Expected continuous movement over 80 ticks, got {totalMoved:F2}y.");
        Assert.True(maxDistFromStart <= 6.0f);
        Assert.True(minWallClearanceX >= 5.0f);
    }

    [Fact]
    public void TryPickContinuousMoveTarget_ReanchorsLocallyAfterHazardDisplacementWithoutReversal()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(
            new Vector2(100f, 100f),
            halfWidthYalms: 20f,
            halfLengthYalms: 15f));
        var orbitState = default(FreezingOrbitState);

        var posA = new Vector2(98.4f, 99.6f);
        Assert.True(StopAndGuardGateSystem.TryPickContinuousMoveTarget(
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            posA,
            nowSec: 0f,
            safetyMargin: 0.25f,
            ref orbitState,
            out _,
            hasCombatTarget: true,
            combatTargetXZ: new Vector2(100f, 85f),
            combatMaxRangeYalms: 23f));
        var anchorA = orbitState.OrbitCenterXZ;

        // 模拟中途真实危险区迫使玩家横向位移 8y 后恢复 Freezing 绕圈。
        var displacedStart = new Vector2(106.5f, 102.0f);
        var playerPos = displacedStart;
        var prevDir = orbitState.PreferredDir;
        var reversals = 0;

        for (var tick = 0; tick < 40; tick++)
        {
            var nowSec = 1.0f + (tick * 0.05f);
            Assert.True(StopAndGuardGateSystem.TryPickContinuousMoveTarget(
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                playerPos,
                nowSec,
                safetyMargin: 0.25f,
                ref orbitState,
                out var targetXZ,
                hasCombatTarget: true,
                combatTargetXZ: new Vector2(100f, 85f),
                combatMaxRangeYalms: 23f));

            var dir = Vector2.Normalize(targetXZ - playerPos);
            if (Vector2.Dot(dir, prevDir) < -0.2f)
                reversals++;
            prevDir = dir;
            playerPos += dir * 0.30f;

            Assert.True(Vector2.Distance(playerPos, displacedStart) <= 6.0f,
                $"Tick {tick}: expected re-anchored local orbit <= 6.0y from {displacedStart}, got {Vector2.Distance(playerPos, displacedStart):F2}y.");
        }

        Assert.NotEqual(anchorA, orbitState.OrbitCenterXZ);
        Assert.Equal(0, reversals);
    }
}

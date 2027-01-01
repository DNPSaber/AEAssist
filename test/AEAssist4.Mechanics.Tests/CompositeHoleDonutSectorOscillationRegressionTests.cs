using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Regression tests for Issue #495:
/// 1) Composite arena with center hole + DonutSector conduction tiles must not flip between L2 east escape
///    and Unavoidable west escape when crossing the coarse grid boundary (x = 98.25).
/// 2) TurretMode must transition Unavoidable results into EmergencyBreak with TimeUntilMandatoryMoveSec == 0.
/// </summary>
public sealed class CompositeHoleDonutSectorOscillationRegressionTests
{
    private static readonly Vector2 ArenaCenter = new(100f, 100f);
    private const float ArenaRadius = 16f;
    private const float CenterHoleRadius = 4f;
    private const float ThirtyDegRad = 0.5235988f;

    // Matches T04zeleniaEncounterScript sector angles: 0=N, 1=NE, 2=SE, 3=S, 4=SW, 5=NW.
    private static readonly float[] TileAnglesRad =
    [
        MathF.PI,
        MathF.PI * 2f / 3f,
        MathF.PI / 3f,
        0f,
        -MathF.PI / 3f,
        -MathF.PI * 2f / 3f
    ];

    private static WalkableDomain MakeCompositeArena()
    {
        var bounds = ArenaBoundsSpec.CustomDiff(ArenaCenter, ArenaRadius, 0f, ArenaCenter, CenterHoleRadius).ToArenaBounds();
        return WalkableDomain.FromArena(bounds);
    }

    private static HazardPrimitive[] MakeT257Hazards(float nowSec)
    {
        var startSec = nowSec + 1.014f;
        var endSec = nowSec + 1.364f;
        return
        [
            HazardPrimitive.CreateCircle(new Vector2(87.846f, 92.973f), 4f, startSec, endSec, dangerWeight: 2.5f),
            HazardPrimitive.CreateCircle(new Vector2(99.992f, 113.970f), 4f, startSec, endSec, dangerWeight: 2.5f),
            HazardPrimitive.CreateCircle(new Vector2(112.108f, 92.973f), 4f, startSec, endSec, dangerWeight: 2.5f),
            // Active connected sectors: NE(1), S(3), SW(4), NW(5). Safe sectors: N(0), SE(2).
            CreateDonutSector(TileAnglesRad[1], startSec, endSec),
            CreateDonutSector(TileAnglesRad[3], startSec, endSec),
            CreateDonutSector(TileAnglesRad[4], startSec, endSec),
            CreateDonutSector(TileAnglesRad[5], startSec, endSec)
        ];
    }

    private static HazardPrimitive CreateDonutSector(float facingRad, float startSec, float endSec) =>
        HazardPrimitive.CreateDonutSector(ArenaCenter, facingRad, CenterHoleRadius, ArenaRadius, ThirtyDegRad, startSec, endSec, dangerWeight: 4.5f);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CrossingCoarseGridBoundary_CompositeHoleDonutSectors_StaysEastInSafeSectorWithoutReversal(bool turretMode)
    {
        var domain = MakeCompositeArena();
        var nowSec = 257.27f;
        var hazards = MakeT257Hazards(nowSec);
        var goal = GoalSpec.None();
        var cfg = turretMode ? SolverConfig.CasterTurret : SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        Vector2? prevDir = null;
        for (var x = 98.15f; x <= 98.401f; x += 0.02f)
        {
            var pos = new Vector2(x, 104.25f);
            var player = new SolverPlayerState
            {
                Position = pos,
                MoveSpeedYalmsPerSec = 6.0f
            };
            var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec, in cfg);

            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(res.PlanNeedsMove, $"Expected move plan at x={x:F2}, got {res.Tier}.");
            Assert.True(
                res.TargetPoint.X > 102f && res.TargetPoint.Y > 100f,
                $"Expected target inside SE safe sector at x={x:F2}, got {res.TargetPoint} (tier={res.Tier}).");

            var dir = Vector2.Normalize(res.TargetPoint - pos);
            if (prevDir is { } pd)
            {
                var dot = Vector2.Dot(pd, dir);
                Assert.True(dot > 0.5f, $"Direction reversed at x={x:F2}: dot={dot:F3}, prev={pd}, cur={dir}, target={res.TargetPoint}.");
            }
            prevDir = dir;
        }
    }

    [Fact]
    public void TurretMode_UnavoidableShortEscape_EntersEmergencyBreakWithZeroMandatoryWait()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(ArenaCenter, ArenaRadius));
        var nowSec = 10.0f;
        // Player is deep inside an imminent unavoidable hazard with zero remaining slack.
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(ArenaCenter, 18f, startSec: nowSec + 0.05f, endSec: nowSec + 1.0f, dangerWeight: 5f)
        ];
        var goal = GoalSpec.None();
        var player = new SolverPlayerState
        {
            Position = new Vector2(101f, 100f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f
        };
        var cfg = SolverConfig.CasterTurret;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec, in cfg);

        Assert.Equal(SolveTier.Unavoidable, res.Tier);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, res.Regime);
        Assert.Equal(0f, res.TimeUntilMandatoryMoveSec);
        Assert.True(res.MovePermittedNow);
        Assert.True(res.NeedsMove);
    }
}

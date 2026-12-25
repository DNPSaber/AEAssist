using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 跨副本场地、走廊、排斥目标与 L1/L2 越界回归测试：
/// 1) <see cref="GoalKind.StayOutside"/> 正确沿外法向远离中心并在小场地安全贴边而不退化为 Unavoidable；
/// 2) 起点位于 0.5y 边缘内缩带时 <see cref="HybridAvoidanceSolver"/> / L2 线段校验仍禁止直线穿洞，同时保留 Round 2 场外返场；
/// 3) 40y×100y 超大型 M4S 转场场地 L1 SIPP 栅格自适应缩放步长，不截断南侧 P2 平台区域。
/// </summary>
public sealed class CrossDutyArenaAndGoalTests
{
    [Fact]
    public void StayOutsideGoal_PushesPlayerOutwardAndMaximizesDistanceInSmallArenaWithoutUnavoidable()
    {
        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var cfg = SolverConfig.CasterTurret;
        var combat = CombatValueField.None;

        // 1. EX71 核爆样式：20y×20y 场地，要求距中心 (100,100) 至少 15y。
        var ex71Arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f);
        var ex71Domain = WalkableDomain.FromArena(ex71Arena);
        var flareGoal = GoalSpec.CreateStayOutside(new Vector2(100f, 100f), minDistanceYalms: 15f, weight: 5f);
        var flareHc = HardConstraintBuffer.Empty;
        flareHc.TryAddGoal(in flareGoal, HardConstraintPriority.Critical, id: 1u);

        var pNearCenter = SolverPlayerState.Standing(new Vector2(103f, 100f), 6.0f);
        var r1 = solver.Solve(ws, in ex71Domain, ReadOnlySpan<HazardPrimitive>.Empty, in flareHc, in combat, in pNearCenter, nowSec: 10.0f, in cfg);
        Assert.True(r1.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, r1.Tier);
        Assert.True(Vector2.Distance(r1.TargetPoint, new Vector2(100f, 100f)) >= 14.95f,
            $"StayOutside must push player >= 15y from center, got {Vector2.Distance(r1.TargetPoint, new Vector2(100f, 100f)):F2}y at {r1.TargetPoint}");

        // 2. 已经在 16y 外时直接 L0Stay。
        var pAlreadyFar = SolverPlayerState.Standing(new Vector2(116f, 100f), 6.0f);
        var r2 = solver.Solve(ws, in ex71Domain, ReadOnlySpan<HazardPrimitive>.Empty, in flareHc, in combat, in pAlreadyFar, nowSec: 11.0f, in cfg);
        Assert.Equal(SolveTier.L0Stay, r2.Tier);
        Assert.False(r2.PlanNeedsMove);

        // 3. 深宫/M9S 样式：要求的远离半径 (22y) 大于圆形场地半径 (15y)，应平滑推至最远安全边缘而非 Unavoidable。
        var smallCircle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 15f);
        var smallDomain = WalkableDomain.FromArena(smallCircle);
        var bigRepel = GoalSpec.CreateStayOutside(new Vector2(100f, 100f), minDistanceYalms: 22f, weight: 5f);
        var bigHc = HardConstraintBuffer.Empty;
        bigHc.TryAddGoal(in bigRepel, HardConstraintPriority.Normal, id: 2u);

        var pMid = SolverPlayerState.Standing(new Vector2(102f, 100f), 6.0f);
        var r3 = solver.Solve(ws, in smallDomain, ReadOnlySpan<HazardPrimitive>.Empty, in bigHc, in combat, in pMid, nowSec: 12.0f, in cfg);
        Assert.True(r3.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, r3.Tier);
        Assert.True(Vector2.Distance(r3.TargetPoint, new Vector2(100f, 100f)) >= 13.5f,
            $"StayOutside in smaller arena should push toward outer rim (~14.5y), got {Vector2.Distance(r3.TargetPoint, new Vector2(100f, 100f)):F2}y");
    }

    [Fact]
    public void StayOutsideGoal_PreemptionEdgeHashChangesOnCenterAndRadius()
    {
        var slot = new TacticalInputSlot();
        slot.Clear();
        slot.Goal = GoalSpec.CreateStayOutside(new Vector2(100f, 100f), 15f);
        var h1 = slot.ComputePreemptionEdgeHash();

        slot.Goal = GoalSpec.CreateStayOutside(new Vector2(100f, 100f), 18.5f);
        var h2 = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(h1, h2);

        slot.Goal = GoalSpec.CreateStayOutside(new Vector2(104f, 100f), 15f);
        var h3 = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(h1, h3);
    }

    [Fact]
    public void DonutArena_StartingInEdgeInsetBand_DoesNotTakeStraightLineShortcutAcrossCenterHole()
    {
        // M8S/EX72 样式带中心洞圆形场地（外半径 20y，中心洞半径 8y）。
        var outer = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        ArenaBounds[] holes = [ArenaBounds.CreateCircle(new Vector2(100f, 100f), 8f)];
        var donut = ArenaBounds.CreateComposite(outer, holes);
        var domain = WalkableDomain.FromArena(donut);
        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var cfg = SolverConfig.Default;

        // 玩家立于北缘 0.3y 软内缩带内（ContainsRawPoint=true, ContainsPlayer=false -> startWalkable=false）。
        var startInRimBand = new Vector2(100f, 80.3f);
        Assert.True(donut.ContainsRawPoint(startInRimBand));
        Assert.False(domain.ContainsWalkable(startInRimBand, nowSec: 10f));

        // 必达目标位于正南侧 (100, 115)，直连线段正好贯穿中心 8y 死亡洞；求解器不得走 L0 直线穿洞，必须绕洞抵达。
        var southGoal = GoalSpec.CreateSoakDisk(new Vector2(100f, 115f), effectiveRadiusYalms: 2.0f);
        var hc = HardConstraintBuffer.Empty;
        hc.TryAddGoal(in southGoal, HardConstraintPriority.Critical, id: 1u);
        var player = SolverPlayerState.Standing(startInRimBand, 6.0f);

        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hc, CombatValueField.None, in player, nowSec: 10f, in cfg);
        Assert.True(res.PlanNeedsMove);
        Assert.NotEqual(SolveTier.L0Analytic, res.Tier);
        Assert.True(domain.ContainsWalkable(res.TargetPoint, nowSec: 16f));
        Assert.True(southGoal.IsSatisfiedAt(res.TargetPoint));

        var waypoints = ws.RefinedWaypoints;
        Assert.True(waypoints.Length >= 2, $"Expected multi-waypoint detour around center hole, got {waypoints.Length} waypoint(s).");
        var prev = startInRimBand;
        for (var i = 0; i < waypoints.Length; i++)
        {
            var next = waypoints[i];
            for (var s = 1; s <= 12; s++)
            {
                var sample = Vector2.Lerp(prev, next, s / 12f);
                Assert.True(Vector2.Distance(sample, new Vector2(100f, 100f)) >= 7.8f,
                    $"Waypoint segment [{prev} -> {next}] cut through center hole at {sample}");
            }
            prev = next;
        }
    }

    [Fact]
    public void OutsideBoundedArena_Round2Recovery_StillReturnsCleanlyIntoArena()
    {
        // T1200 样式 10×10 场地，玩家被击退至场外 (118, 118)，单调向内返场仍应立即解出可行返场路径。
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 10f, 10f);
        var domain = WalkableDomain.FromArena(arena);
        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var cfg = SolverConfig.CasterTurret;

        var outsideStart = new Vector2(118f, 118f);
        var player = SolverPlayerState.Standing(outsideStart, 6.0f);
        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in player, nowSec: 10f, in cfg);

        Assert.True(res.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(domain.ContainsWalkable(res.TargetPoint, nowSec: 13f));
    }

    [Fact]
    public void OversizedM4STransitionArena_L1SippCoversSouthPlatformWithoutTruncation()
    {
        // M4S TransitionBounds: Rect((100, 130), halfW=20, halfL=50) -> Z 跨度 100y [80..180]。
        var transitionArena = ArenaBounds.CreateRect(new Vector2(100f, 130f), 20f, 50f);
        var domain = WalkableDomain.FromArena(transitionArena);
        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var cfg = SolverConfig.Default;

        // 玩家位于南侧 P2 平台 (100, 165)，前方被横向障碍截断直达目标 (100, 176)，迫使 L1 SIPP 绕东侧通道抵达。
        var playerOnP2 = new Vector2(100f, 165f);
        ReadOnlySpan<HazardPrimitive> wall =
        [
            HazardPrimitive.CreateRect(new Vector2(96f, 171f), facingRadians: MathF.PI * 0.5f, lengthYalms: 15f, halfWidthYalms: 2.5f, backLengthYalms: 15f, startSec: 10f, endSec: 20f, id: 1u)
        ];
        var goalOnP2 = GoalSpec.CreatePointAnchor(new Vector2(100f, 177f), deadbandYalms: 1.0f);
        var hc = HardConstraintBuffer.Empty;
        hc.TryAddGoal(in goalOnP2, HardConstraintPriority.Critical, id: 1u);
        var player = SolverPlayerState.Standing(playerOnP2, 6.0f);

        var res = solver.Solve(ws, in domain, wall, in hc, CombatValueField.None, in player, nowSec: 10f, in cfg);

        var gridMaxX = ws.GridOrigin.X + (ws.GridCols * ws.GridResolution);
        var gridMaxZ = ws.GridOrigin.Y + (ws.GridRows * ws.GridResolution);
        Assert.True(ws.GridCols > 0 && ws.GridRows > 0);
        Assert.True(ws.GridCols * ws.GridRows <= SolverWorkspace.MaxCells);
        Assert.True(gridMaxX >= 120f, $"Expected SIPP grid to cover +X=120, got {gridMaxX:F2}");
        Assert.True(gridMaxZ >= 180f, $"Expected SIPP grid to cover +Z=180, got {gridMaxZ:F2}");
        Assert.True(res.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(goalOnP2.IsSatisfiedAt(res.TargetPoint),
            $"Expected L1/L2 to reach south P2 goal (100,177), got {res.TargetPoint} (tier={res.Tier}).");
    }
}

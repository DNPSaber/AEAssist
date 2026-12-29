using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>过度绕路安全余量回退、应急逃生防追墙与非炮台温和场边回避回归测试。</summary>
public sealed class DetourRelaxationAndEdgeBiasRegressionTests
{
    private const float DegToRad = MathF.PI / 180f;
    private const float T1195CardinalRotRad = -0.003f * DegToRad;
    private const float T1195IntercardinalRotRad = 44.998f * DegToRad;
    private const float T1195NorthernCrossRotRad = -126.875f * DegToRad;

    [Fact]
    public void T1195W6_ChillingCataclysm_DetourRelaxationPicksLocalSafePocketInsteadOfWestWall()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // T1195 W6 实录坐标：墙 Boss 在 (100,85) hitbox 20y，两颗奥术球在 (91,100)/(109,100) 各发射正十字+斜十字 39265。
        // 玩家在 (96.3,104.5)，ExtraSafetyClearanceYalms=1.0 会把 preferredMargin 推到 1.25y，
        // 拒掉 3.38y 外 sdf≈1.01y 的本地安全袋而跑 17.98y 撞西墙；放宽后必须就近落袋且不交疾跑。
        var sphereWest = new Vector2(91f, 100f);
        var sphereEast = new Vector2(109f, 100f);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCross(sphereWest, T1195CardinalRotRad, 40f, 2.5f, 5.2f, 5.6f, id: 1u),
            HazardPrimitive.CreateCross(sphereWest, T1195IntercardinalRotRad, 40f, 2.5f, 5.2f, 5.6f, id: 2u),
            HazardPrimitive.CreateCross(sphereEast, T1195CardinalRotRad, 40f, 2.5f, 5.2f, 5.6f, id: 3u),
            HazardPrimitive.CreateCross(sphereEast, T1195IntercardinalRotRad, 40f, 2.5f, 5.2f, 5.6f, id: 4u)
        ];

        var combat = CombatValueField.CreateMelee(new Vector2(100f, 85f), targetHitboxRadiusYalms: 20f, targetFacingRad: 0f);
        var cfg = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 1.0f,
            ArrivalDeadbandYalms = 0.30f
        };
        var player = SolverPlayerState.Standing(new Vector2(96.3f, 104.5f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.RequiredMoveDistanceYalms < 6.0f,
            $"Expected local safe pocket (<6y), got dist={res.RequiredMoveDistanceYalms:F2}y to {res.TargetPoint}.");
        Assert.True(arena.SignedDistanceInside(res.TargetPoint, applyPlayerInset: true) > 3.0f,
            $"Expected interior pocket instead of West wall, got {res.TargetPoint}.");
        Assert.True(combat.IsWithinAttackRange(res.TargetPoint));
        Assert.False(res.WantSprint, "Local pocket dodge must not burn Sprint.");
        foreach (var h in hazards)
        {
            var rawSdf = h.SignedDistance(res.TargetPoint);
            Assert.True(rawSdf >= cfg.SafetyMarginYalms + 0.08f,
                $"Expected safe clearance above hard margin at {res.TargetPoint}, got rawSdf={rawSdf:F2}y for hazard {h.Id}.");
        }
    }

    [Fact]
    public void T1195W13_NorthernCrossAndChillingCataclysm_DetourRelaxationPicksLocalPocket()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // T1195 W13 实录坐标：北十字星斜矩形 + 4 道 39265 十字；玩家在 (100.5,104.6)。
        // 附近 (100,96) 约 8.6y 处有 sdf≈1.04y 的安全袋，不得为凑 1.25y 横穿全场 20.61y。
        var sphereWest = new Vector2(91f, 100f);
        var sphereEast = new Vector2(109f, 100f);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateRect(new Vector2(116.472f, 127.977f), T1195NorthernCrossRotRad, 60f, 12.5f, 0f, 5.5f, 5.9f, id: 10u),
            HazardPrimitive.CreateCross(sphereWest, T1195CardinalRotRad, 40f, 2.5f, 5.5f, 5.9f, id: 11u),
            HazardPrimitive.CreateCross(sphereWest, T1195IntercardinalRotRad, 40f, 2.5f, 5.5f, 5.9f, id: 12u),
            HazardPrimitive.CreateCross(sphereEast, T1195CardinalRotRad, 40f, 2.5f, 5.5f, 5.9f, id: 13u),
            HazardPrimitive.CreateCross(sphereEast, T1195IntercardinalRotRad, 40f, 2.5f, 5.5f, 5.9f, id: 14u)
        ];

        var combat = CombatValueField.CreateMelee(new Vector2(100f, 85f), targetHitboxRadiusYalms: 20f, targetFacingRad: 0f);
        var cfg = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 1.0f,
            ArrivalDeadbandYalms = 0.30f
        };
        var player = SolverPlayerState.Standing(new Vector2(100.5f, 104.6f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.RequiredMoveDistanceYalms < 11.0f,
            $"Expected local pocket near (100,96) (<11y), got dist={res.RequiredMoveDistanceYalms:F2}y to {res.TargetPoint}.");
        Assert.True(combat.IsWithinAttackRange(res.TargetPoint));
        foreach (var h in hazards)
        {
            var rawSdf = h.SignedDistance(res.TargetPoint);
            Assert.True(rawSdf >= cfg.SafetyMarginYalms + 0.08f,
                $"Expected safe clearance above hard margin at {res.TargetPoint}, got rawSdf={rawSdf:F2}y for hazard {h.Id}.");
        }
    }

    [Fact]
    public void DetourRelaxation_ShortMovePreservesFullExtraSafetyClearance()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 正常短步（<6y）必须完整保留 ExtraSafetyClearanceYalms=1.0（总余量 >=1.25y）。
        var circle = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 4.0f, startSec: 2.5f, endSec: 3.0f, id: 20u);
        ReadOnlySpan<HazardPrimitive> hazards = [circle];

        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };
        var player = SolverPlayerState.Standing(new Vector2(0f, 3.0f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.RequiredMoveDistanceYalms < 6.0f);
        Assert.True(circle.SignedDistance(res.TargetPoint) >= 1.23f,
            $"Short move must keep full preferred margin (1.25y), got rawSdf={circle.SignedDistance(res.TargetPoint):F2}y.");
    }

    [Fact]
    public void DetourRelaxation_TightLocalPocketOnlyOpenAtHardMargin_RelaxesWhenMassiveSavings()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 20f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 两圆在 (3.0, ±5.35) 半径 5.0 -> 在 (3.0, 0) 处留出 rawSdf=0.35y 口袋（hardMargin=0.25y 尚余 0.10y，mid=0.75y/pref=1.25y 均封死）；
        // 玩家在 (0, 0) 踩中心圆 r=2.0；左右巨幅矩形封锁其余区域，使 pref/mid 必须绕行 >=15y，而 hard 只需走 ~3y。
        ReadOnlySpan<HazardPrimitive> tightPocketHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(0f, 0f), radiusYalms: 2.0f, startSec: 4.5f, endSec: 5.0f, id: 40u),
            HazardPrimitive.CreateCircle(new Vector2(3.0f, 5.35f), radiusYalms: 5.0f, startSec: 4.5f, endSec: 5.0f, id: 41u),
            HazardPrimitive.CreateCircle(new Vector2(3.0f, -5.35f), radiusYalms: 5.0f, startSec: 4.5f, endSec: 5.0f, id: 42u),
            HazardPrimitive.CreateRect(new Vector2(-10f, -15f), 0f, 30f, 12.0f, 0f, 4.5f, 5.0f, id: 43u),
            HazardPrimitive.CreateRect(new Vector2(9.0f, -15f), 0f, 30f, 5.0f, 0f, 4.5f, 5.0f, id: 44u)
        ];

        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        var res = solver.Solve(ws, in domain, tightPocketHazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.RequiredMoveDistanceYalms < 5.0f,
            $"Expected hard-margin relaxation into 3y pocket instead of 15y detour, got dist={res.RequiredMoveDistanceYalms:F2}y to {res.TargetPoint}.");
        foreach (var h in tightPocketHazards)
        {
            var rawSdf = h.SignedDistance(res.TargetPoint);
            Assert.True(rawSdf >= cfg.SafetyMarginYalms - 0.02f,
                $"Target {res.TargetPoint} violated hard safety margin ({rawSdf:F2}y) on hazard {h.Id}.");
        }
    }

    [Fact]
    public void DetourRelaxation_BossCenteredLargeAoe_RelaxesDetourEvenWhenBothLeaveMeleeRange()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 20f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // Boss 在 (0,0) hitbox 2.0y（近战环 5.0y），脚下 7.0y 大钢铁迫使所有档位都离开近战环；
        // 两颗外圈在 (8.0, ±5.95) 半径 5.0 夹出 (8.0, 0) 处 rawSdf=0.95y 的本地口袋（mid=0.75y 可进，pref=1.25y 封死），
        // 其余近处被矩形封锁，使 pref 必须绕远 >=15y。即便两档均 abandonedAttackRange，过度绕路规则仍须选择 8y 口袋。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 7.0f, startSec: 4.5f, endSec: 5.0f, id: 45u),
            HazardPrimitive.CreateCircle(new Vector2(8.0f, 5.95f), radiusYalms: 5.0f, startSec: 4.5f, endSec: 5.0f, id: 46u),
            HazardPrimitive.CreateCircle(new Vector2(8.0f, -5.95f), radiusYalms: 5.0f, startSec: 4.5f, endSec: 5.0f, id: 47u),
            HazardPrimitive.CreateRect(new Vector2(-10f, -15f), 0f, 30f, 12.0f, 0f, 4.5f, 5.0f, id: 48u),
            HazardPrimitive.CreateRect(new Vector2(13.0f, -15f), 0f, 30f, 4.0f, 0f, 4.5f, 5.0f, id: 49u)
        ];

        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f, targetFacingRad: 0f);
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };
        var player = SolverPlayerState.Standing(new Vector2(4.0f, 0f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.RequiredMoveDistanceYalms < 6.0f,
            $"Expected mid-margin local pocket (~4y move) even when both tiers leave melee range, got dist={res.RequiredMoveDistanceYalms:F2}y to {res.TargetPoint}.");
        foreach (var h in hazards)
        {
            var rawSdf = h.SignedDistance(res.TargetPoint);
            Assert.True(rawSdf >= 0.73f,
                $"Expected mid-margin clearance (>=0.75y) at {res.TargetPoint}, got rawSdf={rawSdf:F2}y for hazard {h.Id}.");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmergencyEscape_Unavoidable_PrefersCloserSafePointOverFarArenaEdge(bool reverseHazardOrder)
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 20f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 0.08s 后即刻结算 -> 玩家无法在窗口内跑出，触发 SolveTier.Unavoidable 与 ComputeEmergencyEscapePoint。
        // localCircle 向东退出至 X≈2.7（距玩家仅 ~2.6y 且对两圆均满足安全边距），
        // hugeWestCircle 与另一远端危险的投影可把人推向远端场边并获得超大 SDF；
        // 无论输入顺序如何，一旦存在安全边距内的近点，应急逃生都不得为了更大 SDF 追向场边。
        var localCircle = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 2.0f, startSec: 0.02f, endSec: 0.08f, id: 52u);
        var hugeWestCircle = HazardPrimitive.CreateCircle(new Vector2(-10.0f, 0f), radiusYalms: 10.5f, startSec: 0.02f, endSec: 0.08f, id: 53u);
        var farEastAnchor = HazardPrimitive.CreateRect(new Vector2(-19.5f, -15f), 0f, 30f, 0.5f, 0f, 0.02f, 0.08f, id: 54u);
        ReadOnlySpan<HazardPrimitive> hazards = reverseHazardOrder
            ? [farEastAnchor, hugeWestCircle, localCircle]
            : [localCircle, hugeWestCircle, farEastAnchor];

        var cfg = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0f,
            SnapshotCushionSec = 0.45f
        };
        var player = SolverPlayerState.Standing(new Vector2(0.1f, 0f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.Equal(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(localCircle.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
            $"Emergency target {res.TargetPoint} must be safe outside localCircle.");
        Assert.True(hugeWestCircle.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
            $"Emergency target {res.TargetPoint} must be safe outside hugeWestCircle.");
        var dist = Vector2.Distance(player.Position, res.TargetPoint);
        Assert.True(dist < 5.0f,
            $"Emergency escape must prefer closer safe point (<5y) instead of chasing arena wall, got dist={dist:F2}y to {res.TargetPoint}.");
    }

    [Fact]
    public void NonTurretTieBreak_PrefersInteriorSafeSpotOverEquidistantArenaEdge()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 10f, 10f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 矩形场地 X,Z∈[-10,10]（可走内缩 0.5y -> [-9.5,9.5]）。
        // 玩家在 (6.5, 0)，竖向矩形覆盖 X∈[4.5, 8.5]（半宽 2.0y）：
        // 向东贴墙退出与向西回场内退出的几何距离完全对称（~2.7y），非炮台温和场边回避必须将平局导向场内而非 0.5y 东墙。
        var verticalStrip = HazardPrimitive.CreateRect(
            origin: new Vector2(6.5f, -10f),
            facingRadians: 0f,
            lengthYalms: 20f,
            halfWidthYalms: 2.0f,
            backLengthYalms: 0f,
            startSec: 2.5f,
            endSec: 3.0f,
            id: 60u);
        ReadOnlySpan<HazardPrimitive> hazards = [verticalStrip];

        var cfg = SolverConfig.Default with
        {
            TurretModeEnabled = false,
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0f
        };
        var player = SolverPlayerState.Standing(new Vector2(6.5f, 0f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.TargetPoint.X < 5.0f,
            $"Non-turret tie-break should step inward (X < 5.0) instead of East arena rim, got {res.TargetPoint}.");
        Assert.True(arena.SignedDistanceInside(res.TargetPoint, applyPlayerInset: true) > 3.0f,
            $"Expected interior target (>3y from edge), got {res.TargetPoint}.");
    }

    [Fact]
    public void DetourRelaxation_DoesNotTradeInteriorSafeHalfForNarrowOuterRimSliver()
    {
        var arenaCenter = new Vector2(281f, -620f);
        var arena = ArenaBounds.CreateCircle(arenaCenter, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 西半场矩形覆盖 X∈[262, 280]（在西死墙边仅留约 1y 窄缝 [260.5, 262.0]），东半场 X>280 全开阔。
        // 过度绕路放宽不得把开阔场内安全区换成一个贴死墙窄缝。
        var westHalf = HazardPrimitive.CreateRect(
            origin: new Vector2(271f, -640f),
            facingRadians: 0f,
            lengthYalms: 40f,
            halfWidthYalms: 9f,
            backLengthYalms: 0f,
            startSec: 3.25f,
            endSec: 3.6f,
            id: 70u);
        ReadOnlySpan<HazardPrimitive> hazards = [westHalf];

        var cfg = SolverConfig.CasterTurret with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0.60f
        };
        var player = SolverPlayerState.Standing(new Vector2(268.83f, -620.91f), 6.0f);

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.TargetPoint.X > 280.25f,
            $"Detour relaxation must not squeeze into West deathwall sliver; expected X > 280.25, got {res.TargetPoint}.");
        Assert.True(arena.SignedDistanceInside(res.TargetPoint, applyPlayerInset: true) > 3.0f,
            $"Expected open interior target (>3y from edge), got {res.TargetPoint}.");
    }
}

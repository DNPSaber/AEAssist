using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 复现 Issue #391（T1371 寒风来临之时单人任务尾王）中安全站位玩家被应急回退/边缘内缩引导进活跃红圈的纯库回归测试。
/// </summary>
public sealed class Issue391SafeFallbackIntoHazardRegressionTests
{
    private static DynamicFloorGrid CreateUnboundedPlatformGrid(Vector2 centerXZ, int walkMinGx, int walkMaxGx, int walkMinGz, int walkMaxGz)
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(centerXZ, elevationY: 0f);
        for (var gz = walkMinGz; gz <= walkMaxGz; gz++)
        {
            for (var gx = walkMinGx; gx <= walkMaxGx; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY: 0f);
        }

        // 在四周边沿布置闭合阻断格，还原单人本雪地岩石/斜坡围合的无界动态地形拓扑（避免外侧 Unknown 格被视作开放前沿）。
        for (var gz = walkMinGz - 1; gz <= walkMaxGz + 1; gz++)
        {
            grid.SetCellState(walkMinGx - 1, gz, DynamicFloorCellState.Blocked, floorY: 0f);
            grid.SetCellState(walkMaxGx + 1, gz, DynamicFloorCellState.Blocked, floorY: 0f);
        }
        for (var gx = walkMinGx; gx <= walkMaxGx; gx++)
        {
            grid.SetCellState(gx, walkMinGz - 1, DynamicFloorCellState.Blocked, floorY: 0f);
            grid.SetCellState(gx, walkMaxGz + 1, DynamicFloorCellState.Blocked, floorY: 0f);
        }

        return grid;
    }

    [Fact]
    public void SafeMeleePlayerInEdgeInsetOutsideGiantCircle_NeverFallsThroughToUnavoidableOrEntersRedCircle()
    {
        // 复现 T1371 截图几何：玩家位于无界场地边缘安全带（距 15y 红圈外约 0.7y，高于 0.5y 安全余量），
        // 因紧贴动态地面西/南阻断格的 0.45y 边缘内缩，ContainsWalkable(player) 为 false，但 GetCellState == Walkable；
        // 整片内部可行走区均被 15y 红圈 + 安全余量覆盖，且近战目标位于红圈内导致 combatValueSatisfiedAtSelf 为 false。
        var center = new Vector2(100f, 100f);
        var grid = CreateUnboundedPlatformGrid(center, walkMinGx: 22, walkMaxGx: 28, walkMinGz: 20, walkMaxGz: 26);

        // 玩家位于西南可行走格 (22, 26) 靠边缘处：脚下格是 Walkable，但距 (21,26)/(22,27) Blocked 格 < 0.45y。
        var swCenter = grid.GetCellCenter(22, 26);
        var playerPos = new Vector2(swCenter.X - 0.40f, swCenter.Y + 0.40f);
        grid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(playerPos));
        Assert.False(grid.ContainsReachableWalkable(playerPos, isArenaUnbounded: true));

        // 15y 巨型红圈（49851 Rainy Day）覆盖整片内部可行走区（连最西南内缩可行走角也落入安全余量内），但玩家当前位置在安全余量之外。
        var bossPos = playerPos + new Vector2(10.90f, -10.90f); // 距玩家约 15.41y（+0.41y > 0.25y 安全余量），而夹紧可行走角仅距 15.10y（+0.10y < 0.25y）
        var redCircle = HazardPrimitive.CreateCircle(bossPos, radiusYalms: 15.0f, startSec: 0.65f, endSec: 1.0f, id: 49851u);
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        var cfg = SolverConfig.Default;
        Assert.True(redCircle.SignedDistance(playerPos) > cfg.SafetyMarginYalms);
        Assert.True(redCircle.SignedDistance(domain.ClampWalkable(playerPos, nowSec: 0f)) < cfg.SafetyMarginYalms);

        var combatValue = CombatValueField.CreateMelee(bossPos, targetHitboxRadiusYalms: 1.0f);
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(
            ws,
            in domain,
            [redCircle],
            HardConstraintBuffer.Empty,
            in combatValue,
            in player,
            nowSec: 0f,
            in cfg);

        Assert.Equal(SolveTier.L0Stay, res.Tier);
        Assert.False(res.PlanNeedsMove);
        Assert.False(res.NeedsMove);
        Assert.True(redCircle.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms);
    }

    [Fact]
    public void SafePlayerOnBlockedFloorCellBoxedInByImminentCircle_EmergencyFallbackNeverWalksIntoCircle()
    {
        // 即使玩家脚下因斜坡/岩石被动态地面记为 Blocked（stayWithinArena == false）且内部可行走格全被红圈覆盖，
        // ComputeEmergencyEscapePoint 也严禁通过 TryFindNearbyWalkable / ClampWalkable 将圈外安全玩家推进活跃红圈。
        var center = new Vector2(100f, 100f);
        var grid = CreateUnboundedPlatformGrid(center, walkMinGx: 23, walkMaxGx: 28, walkMinGz: 20, walkMaxGz: 25);

        // 玩家站在 (22, 26) Blocked 格，位于 15y 红圈外约 +0.84y 安全处，而内部所有可行走格均严格位于红圈内。
        var playerPos = grid.GetCellCenter(22, 26);
        grid.SetCellState(22, 26, DynamicFloorCellState.Blocked, floorY: 0f);
        grid.RecomputeConnectivity(grid.GetCellCenter(25, 22), isArenaUnbounded: true);
        Assert.Equal(DynamicFloorCellState.Blocked, grid.GetCellState(playerPos));

        var bossPos = playerPos + new Vector2(11.2f, -11.2f); // 距玩家约 15.84y，而最西南可行走格 (23,25) 仅距 14.07y (<15y)
        // startSec=1.20f（严格大于 SnapshotCushionSec 0.45s 且 <1.5s，匹配 #391 截图中的临近红圈），
        // 验证 earliestThreatSec=+∞ 时应急回退仍按完整活跃视界检测该红圈，严禁把安全玩家拉入红圈。
        var redCircle = HazardPrimitive.CreateCircle(bossPos, radiusYalms: 15.0f, startSec: 1.20f, endSec: 1.80f, id: 49851u);
        Assert.True(redCircle.SignedDistance(playerPos) > SolverConfig.Default.SafetyMarginYalms);
        Assert.True(redCircle.SignedDistance(grid.GetCellCenter(23, 25)) < 0f);

        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);
        var cfg = SolverConfig.Default;

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [redCircle], GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.True(
            redCircle.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Safe player outside red circle must never be guided inside hazard: target={res.TargetPoint}, sdf={redCircle.SignedDistance(res.TargetPoint):F2}, tier={res.Tier}");
        Assert.False(res.PlanNeedsMove && redCircle.SignedDistance(res.TargetPoint) < 0f);
    }

    [Fact]
    public void EmergencyHysteresis_NeverDragsNowSafePlayerBackIntoUnsafeCommittedTarget()
    {
        // 第 1 帧玩家处于极近判定圆内并承诺应急逃生目标；第 2 帧新刷出覆盖旧应急目标的危险，
        // 而玩家自身已处于安全区：应急迟滞绝不能把已安全玩家拉回旧的不安全应急点。
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), radiusYalms: 20f));
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        var p0 = new Vector2(100f, 100f);
        var initialHazard = HazardPrimitive.CreateCircle(new Vector2(99f, 100f), radiusYalms: 14f, startSec: 0.15f, endSec: 0.80f, id: 49863u);
        var player0 = SolverPlayerState.Standing(p0, moveSpeedYalmsPerSec: 6.0f);
        var res0 = solver.Solve(ws, in domain, [initialHazard], GoalSpec.None(), in player0, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, res0.Tier);
        Assert.True(res0.PlanNeedsMove);

        // 第 2 帧：旧威胁结束，玩家在安全位置，但新红圈刚好覆盖上一帧的应急目标 res0.TargetPoint。
        var newHazardOnOldTarget = HazardPrimitive.CreateCircle(res0.TargetPoint, radiusYalms: 12f, startSec: 0.25f, endSec: 1.0f, id: 49851u);
        var safePos = new Vector2(85f, 100f);
        Assert.True(newHazardOnOldTarget.SignedDistance(safePos) > 2.0f);
        var player1 = SolverPlayerState.Standing(safePos, moveSpeedYalmsPerSec: 6.0f);
        var res1 = solver.Solve(ws, in domain, [newHazardOnOldTarget], GoalSpec.None(), in player1, nowSec: 0.1f, in cfg);

        Assert.Equal(SolveTier.L0Stay, res1.Tier);
        Assert.False(res1.NeedsMove);
        Assert.True(newHazardOnOldTarget.SignedDistance(res1.TargetPoint) >= cfg.SafetyMarginYalms);
    }

    [Fact]
    public void EmergencyNearbyWalkable_OutsideHardDeathwall_PrefersHazardSafeReturnOverFirstUnsafeDirection()
    {
        // 玩家在有界圆台外（真实即死边界外），西侧进入安全区，东侧落入活跃红圈：
        // 应急返场必须避开红圈并选入安全区域，而不是盲取 angle=0 的首个可行走格。
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), radiusYalms: 12f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        var outsidePos = new Vector2(100f, 114.5f); // 场南外 2.5y
        // 东半场覆盖 startSec=1.00f（> SnapshotCushionSec）的活跃红圈，西半场安全。
        var eastHazard = HazardPrimitive.CreateCircle(new Vector2(108f, 106f), radiusYalms: 10f, startSec: 1.00f, endSec: 1.80f, id: 49863u);
        var player = SolverPlayerState.Standing(outsidePos, moveSpeedYalmsPerSec: 6.0f);

        var res = solver.Solve(ws, in domain, [eastHazard], GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.True(res.NeedsMove);
        Assert.True(arena.ContainsPlayer(res.TargetPoint));
        Assert.True(
            eastHazard.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Return-to-arena target entered east hazard: target={res.TargetPoint}, sdf={eastHazard.SignedDistance(res.TargetPoint):F2}");
    }

    [Fact]
    public void SafeMeleePlayerInEdgeInsetWithStaggeredMultiWaveHazards_StaysSafeInsteadOfWave0RelaxingIntoWave1()
    {
        // 复现错峰多波威胁（Wave 0 在 0.65s 覆盖东半区，Wave 1 在 2.0s 覆盖整个内部可行走区与 Boss）：
        // 玩家在西南边缘 0.45y 内缩带中对 Wave 0 与 Wave 1 均联合安全（仅缺近战输出价值）。
        // L0Stay 守卫必须在 TryBuildWave0RelaxedPass 之前生效，严禁降级 Wave 1 把联合安全玩家拉进 Wave 1 红圈。
        var center = new Vector2(100f, 100f);
        var grid = CreateUnboundedPlatformGrid(center, walkMinGx: 22, walkMaxGx: 28, walkMinGz: 20, walkMaxGz: 26);

        var swCenter = grid.GetCellCenter(22, 26);
        var playerPos = new Vector2(swCenter.X - 0.40f, swCenter.Y + 0.40f);
        grid.RecomputeConnectivity(playerPos, isArenaUnbounded: true);
        Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(playerPos));
        Assert.False(grid.ContainsReachableWalkable(playerPos, isArenaUnbounded: true));

        var bossPos = playerPos + new Vector2(10.90f, -10.90f);
        // Wave 0：仅覆盖东北半区（0.65s），西侧内部可行走格对其安全；
        var wave0 = HazardPrimitive.CreateCircle(bossPos + new Vector2(4.0f, -4.0f), radiusYalms: 12.0f, startSec: 0.65f, endSec: 1.00f, id: 49848u);
        // Wave 1：2.0s 巨型红圈覆盖整片内部可行走区与 Boss，仅玩家当前边缘位置安全。
        var wave1 = HazardPrimitive.CreateCircle(bossPos, radiusYalms: 15.0f, startSec: 2.00f, endSec: 2.50f, id: 49851u);

        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        var cfg = SolverConfig.Default;
        Assert.True(wave0.SignedDistance(playerPos) > cfg.SafetyMarginYalms);
        Assert.True(wave1.SignedDistance(playerPos) > cfg.SafetyMarginYalms);
        Assert.True(wave1.SignedDistance(domain.ClampWalkable(playerPos, nowSec: 0f)) < cfg.SafetyMarginYalms);

        var combatValue = CombatValueField.CreateMelee(bossPos, targetHitboxRadiusYalms: 1.0f);
        var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6.0f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(
            ws,
            in domain,
            [wave0, wave1],
            HardConstraintBuffer.Empty,
            in combatValue,
            in player,
            nowSec: 0f,
            in cfg);

        Assert.Equal(SolveTier.L0Stay, res.Tier);
        Assert.False(res.PlanNeedsMove);
        Assert.False(res.NeedsMove);
        Assert.True(wave0.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms);
        Assert.True(wave1.SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms);
    }
}

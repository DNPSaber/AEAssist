using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 实战日志排查回归测试：覆盖 <see cref="DynamicFloorGrid"/> 渐进扫描保守掩码保留、
/// <see cref="WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport"/> 单调逃生突进放行与安全门控。
/// </summary>
public sealed class LogTriageSolverAndDashRegressionTests
{
    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class DonutGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;

        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            if (id == 25237u)
            {
                info = new ActionGeometryInfo(CastType: 10, EffectRange: 40, XAxisModifier: 5);
                return true;
            }
            info = default;
            return false;
        }
    }

    private static DynamicFloorGrid CreateSquareGrid(
        Vector2 center,
        bool blockWest,
        bool blockEast,
        bool blockNorth,
        bool blockSouth)
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(center, elevationY: 0f);

        for (var gz = 8; gz <= 39; gz++)
        {
            for (var gx = 8; gx <= 39; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY: 0f);
        }

        for (var g = 8; g <= 39; g++)
        {
            if (blockWest)
                grid.SetCellState(7, g, DynamicFloorCellState.Blocked, floorY: 0f);
            if (blockEast)
                grid.SetCellState(40, g, DynamicFloorCellState.Blocked, floorY: 0f);
            if (blockNorth)
                grid.SetCellState(g, 7, DynamicFloorCellState.Blocked, floorY: 0f);
            if (blockSouth)
                grid.SetCellState(g, 40, DynamicFloorCellState.Blocked, floorY: 0f);
        }

        return grid;
    }

    [Fact]
    public void DynamicFloorGrid_SetCellStateAndSetBarrierBetween_KeepClosedCliffBackUnknownBlockedUntilRecompute()
    {
        var center = new Vector2(100f, 100f);
        var grid = CreateSquareGrid(center, blockWest: true, blockEast: true, blockNorth: true, blockSouth: true);
        grid.RecomputeConnectivity(center, isArenaUnbounded: true);
        Assert.True(grid.HasConnectivity);
        Assert.True(grid.IsUnboundedPerimeterClosed);

        // 位于东侧闭合悬崖外 2 格以上的 Unknown 虚空（不与 Blocked 相邻，仅靠封闭掩码拦截）。
        var farBehindEastCliff = grid.GetCellCenter(43, 24);
        Assert.Equal(DynamicFloorCellState.Unknown, grid.GetCellState(farBehindEastCliff));
        Assert.False(grid.ContainsPhysicalFloor(farBehindEastCliff, isArenaUnbounded: true));

        // 渐进扫描更新场内单格后，HasConnectivity 置 false，但封闭悬崖背面 Unknown 仍必须保持拒绝。
        Assert.True(grid.SetCellState(20, 20, DynamicFloorCellState.Blocked, floorY: 0f));
        Assert.False(grid.HasConnectivity);
        Assert.False(grid.ContainsPhysicalFloor(farBehindEastCliff, isArenaUnbounded: true));
        Assert.False(grid.ContainsReachableWalkable(farBehindEastCliff, isArenaUnbounded: true));
        Assert.False(grid.IsSegmentClearOfTerrain(center, farBehindEastCliff, isArenaUnbounded: true));

        // 更新场内空气墙后同样保持保守封闭掩码。
        grid.RecomputeConnectivity(center, isArenaUnbounded: true);
        Assert.True(grid.HasConnectivity);
        Assert.True(grid.SetBarrierBetween(24, 24, 25, 24, blocked: true));
        Assert.False(grid.HasConnectivity);
        Assert.False(grid.ContainsPhysicalFloor(farBehindEastCliff, isArenaUnbounded: true));
        Assert.False(grid.IsSegmentClearOfTerrain(center, farBehindEastCliff, isArenaUnbounded: true));

        // 重新计算后恢复最新状态。
        grid.RecomputeConnectivity(center, isArenaUnbounded: true);
        Assert.True(grid.HasConnectivity);
        Assert.True(grid.IsUnboundedPerimeterClosed);
        Assert.False(grid.ContainsPhysicalFloor(farBehindEastCliff, isArenaUnbounded: true));
    }

    [Fact]
    public void DynamicFloorGrid_PartialOpenFrontier_RetainsBlockedBackAndAllowsOpenFrontierAfterMutation()
    {
        var center = new Vector2(100f, 100f);
        var grid = CreateSquareGrid(center, blockWest: false, blockEast: true, blockNorth: true, blockSouth: true);
        // 将东侧阻断悬崖延伸至上下网格边界，真正将东侧背面 Unknown 与西侧开放前沿隔离开（避免 BFS 从四角绕到东侧）。
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            grid.SetCellState(40, gz, DynamicFloorCellState.Blocked, floorY: 0f);
        grid.RecomputeConnectivity(center, isArenaUnbounded: true);
        Assert.False(grid.IsUnboundedPerimeterClosed);

        // 东侧 Blocked 背面 >= 2 格的 Unknown 已被连通性掩码拒绝；西侧开放前沿仍放行。
        var farBehindEastCliff = grid.GetCellCenter(43, 24);
        var westOpenFrontier = grid.GetCellCenter(4, 24);
        Assert.False(grid.ContainsPhysicalFloor(farBehindEastCliff, isArenaUnbounded: true));
        Assert.True(grid.ContainsPhysicalFloor(westOpenFrontier, isArenaUnbounded: true));

        // 突变后仍保留上一轮保守掩码。
        Assert.True(grid.SetCellState(22, 22, DynamicFloorCellState.Blocked, floorY: 0f));
        Assert.False(grid.HasConnectivity);
        Assert.False(grid.ContainsPhysicalFloor(farBehindEastCliff, isArenaUnbounded: true));
        Assert.True(grid.ContainsPhysicalFloor(westOpenFrontier, isArenaUnbounded: true));
    }

    [Fact]
    public void IsSegmentSafeForTeleport_SurvivalProgressEscape_AllowsT952DonutProgressAndBlocksUnsafeCases()
    {
        var arenaCenter = new Vector2(68f, -124f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(arenaCenter, 19.5f));
        var donutCenter = new Vector2(58f, -117.021f);
        var donut = HazardPrimitive.CreateDonut(donutCenter, innerRadiusYalms: 5.0f, outerRadiusYalms: 60.0f, startSec: 86.0f, endSec: 89.9f, id: 25237u);
        ReadOnlySpan<HazardPrimitive> hazards = [donut];

        var playerPos = new Vector2(61.15f, -129.60f);
        var allyRunningIn = new Vector2(61.20f, -125.60f);

        // 严格模式仍拒绝落点尚在月环内的位移（保留给黑魔纹回归等严格场景）。
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: false));

        // 逃生单调改善模式放行向月环安全中心严格拉近 (>= 1.5y) 且不引入新危险的位移。
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: true));
        Assert.True(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: true, allowStrictSurvivalProgress: true));

        // 严禁从安全区冲入月环。
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            donutCenter, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: true));

        // 严禁向月环更深处位移。
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            allyRunningIn, playerPos, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: true));

        // 严禁无显著改善的横向/微幅位移（< 1.5y）。
        var tinyStep = new Vector2(61.50f, -128.80f);
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, tinyStep, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: true));

        // 严禁踏入原本不在其中的新圆形危险区。
        var extraCircle = HazardPrimitive.CreateCircle(allyRunningIn, radiusYalms: 2.0f, startSec: 88.0f, endSec: 90.0f, id: 99999u);
        ReadOnlySpan<HazardPrimitive> twoHazards = [donut, extraCircle];
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, twoHazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: true));

        // 滑步路径严禁穿越原本不在其中的中间危险区。
        var midPoint = (playerPos + allyRunningIn) * 0.5f;
        var midCircle = HazardPrimitive.CreateCircle(midPoint, radiusYalms: 1.0f, startSec: 88.0f, endSec: 90.0f, id: 99998u);
        ReadOnlySpan<HazardPrimitive> midHazards = [donut, midCircle];
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, midHazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: false, allowStrictSurvivalProgress: true));

        // 严禁冲向不可行走/已阻断地面。
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(arenaCenter, elevationY: 0f);
        grid.SetCellState(allyRunningIn, DynamicFloorCellState.Blocked, floorY: 0f);
        var blockedDomain = new WalkableDomain(ArenaBounds.CreateCircle(arenaCenter, 19.5f), corridorPatch: null, floorGrid: grid);
        Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in blockedDomain, hazards, ReadOnlySpan<HazardPrimitive>.Empty,
            playerPos, allyRunningIn, fromSec: 88.45f, landingToSec: 89.95f,
            margin: 0.25f, snapshotCushionSec: 0.45f, isBlink: true, allowStrictSurvivalProgress: true));
    }

    [Fact]
    public void TacticalActuationBridge_IsDashSafe_AllowsT952SurvivalEscapeAndRejectsEnteringHazard()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var clock = new ZeroClock();
        var hints = new MechanicsWorldHintsChannel();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var runtime = new TacticalPlannerRuntime(config, host, dispatcher, new MechanicsUnplannedHitTracker());
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new DonutGeometryData()), hints);
        var builder = new CombatObjectiveBuilder(config, host);
        var bridge = new TacticalActuationBridge(config, host, hints);

        var arenaCenter = new Vector2(68f, -124f);
        var donutCenter = new Vector2(58f, -117.021f);
        var player3D = new Vector3(61.15f, 0f, -129.60f);
        var ally3D = new Vector3(61.20f, 0f, -125.60f);
        var caster = new EntitySnapshot(
            ObjectId: 1073776379UL,
            DataId: 9020u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(donutCenter.X, 0f, donutCenter.Y),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: true,
            CastActionId: 25237u,
            // 1800ms 读条剩余：扣除 CastSettlementWindowSec(0.35s) + snapshotCushionSec(0.45s) + 滑步耗时(~0.14s) 后仍余 ~0.86s（可步行 5.1y > 4.4y）。
            CastRemainingMs: 1_800L,
            IsTargetable: false,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(88_450L, 952u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 952u, InCombat = true },
            Player = new PlayerSnapshot(
                ObjectId: 268543453UL,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: player3D,
                FacingRadians: 0f,
                CurrentHp: 32000u,
                MaxHp: 32000u,
                CurrentMp: 10000u,
                MaxMp: 10000u,
                InCombat: true),
            Entities = new[] { caster }
        };

        var arena = ArenaBounds.CreateCircle(arenaCenter, 19.5f);
        var perception = pipeline.EnsurePerceivedForFrame(in frame) with
        {
            Arena = arena,
            Domain = WalkableDomain.FromArena(arena)
        };
        Assert.True(pipeline.BaseHazards.Length >= 1);
        var objective = builder.Build(in frame, pipeline, in perception, false, false, true, default);
        var solve = runtime.Solve(in frame, pipeline, in perception, builder, in objective);
        bridge.Execute(in frame, pipeline, in perception, builder, in objective, runtime, in solve, true, false, false);

        Assert.True(hints.IsMechanicsSolverActive);
        // T952 F8 实况：玩家在月环内 (-8.1y)，向跑向安全区的队友位移 (-4.4y) 且快照死线前可步行逃出时必须放行。
        Assert.True(hints.IsDashSafe(in frame, player3D, ally3D, isBlink: false));
        // 从安全中心冲入月环必须继续拦截。
        Assert.False(hints.IsDashSafe(in frame, new Vector3(donutCenter.X, 0f, donutCenter.Y), ally3D, isBlink: false));

        // 若读条仅剩 1200ms，扣除结算窗/缓冲/滑步后仅余 ~0.26s（无法在死线前步行逃出 4.4y），必须拦截。
        var imminentCaster = caster with { CastRemainingMs = 1_200L };
        var imminentFrame = frame with
        {
            Header = new CombatFrameHeader(88_500L, 952u, 2UL),
            Entities = new[] { imminentCaster }
        };
        var imminentPerception = pipeline.EnsurePerceivedForFrame(in imminentFrame) with
        {
            Arena = arena,
            Domain = WalkableDomain.FromArena(arena)
        };
        var imminentObjective = builder.Build(in imminentFrame, pipeline, in imminentPerception, false, false, true, default);
        var imminentSolve = runtime.Solve(in imminentFrame, pipeline, in imminentPerception, builder, in imminentObjective);
        bridge.Execute(in imminentFrame, pipeline, in imminentPerception, builder, in imminentObjective, runtime, in imminentSolve, true, false, false);
        Assert.False(hints.IsDashSafe(in imminentFrame, player3D, ally3D, isBlink: false));
    }
}

using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>TileGridMapEffectComponent 规则/不规则地砖塌陷、预告、单格/全量修复、超 16 洞降级与重置单元测试。</summary>
public sealed class TileGridMapEffectComponentTests
{
    private static EncounterWorldView MakeWorld(EncounterModule module, float nowSec) =>
        new() { NowSec = nowSec, PlayerSlot = 0, RunState = module.RunState };

    [Fact]
    public void RegularGrid_BreakSingleRestoreAndCastFinishedResetAll()
    {
        var baseBounds = ArenaBoundsSpec.Rect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        var module = new TestEncounterModule(baseBounds);
        var cfg = TileGridMapEffectConfig.CreateRegularGrid(
            baseBounds,
            originCenterXZ: Vector2.Zero,
            cols: 4,
            rows: 4,
            cellWidth: 10f,
            cellHeight: 10f,
            startMapEffectIndex: 0x01,
            brokenStates: [0x00200010u],
            warnStates: [0x00020001u],
            restoreStates: [0x00080004u],
            resetAllOnCastFinishedActionId: 9001u,
            hazardActionId: 9002u);

        var comp = module.ActivateComponent(new TileGridMapEffectComponent(module, in cfg));
        var sink = new RecordingMechanicSink();
        comp.RegisterOwnedIds(sink);
        Assert.Contains(9002u, sink.OwnedActionIds);

        // 破坏两格 (index 0x01 与 0x02)。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00200010u, ObservedAtSec = 1f });
        comp.OnMapEffect(new MapEffectEvent { Index = 0x02, State = 0x00200010u, ObservedAtSec = 1f });
        comp.Update(MakeWorld(module, 1.5f));

        Assert.Equal(2, comp.BrokenCount);
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)2, module.CurrentBounds.CutoutCount);
        Assert.False(module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(-15f, -15f)));
        Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(15f, 15f)));

        // 单格修复 (index 0x01)。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00080004u, ObservedAtSec = 2f });
        comp.Update(MakeWorld(module, 2.5f));
        Assert.Equal(1, comp.BrokenCount);
        Assert.Equal((byte)1, module.CurrentBounds.CutoutCount);
        Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(-15f, -15f)));

        // CastFinished 全量修复并恢复 BaseBounds。
        comp.OnCastFinished(default, new ActorCastInfo { ActionId = 9001u }, nowSec: 3f);
        comp.Update(MakeWorld(module, 3.1f));
        Assert.Equal(0, comp.BrokenCount);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        Assert.Equal((byte)0, module.CurrentBounds.CutoutCount);
    }

    [Fact]
    public void CustomCells_WarnBreakRestoreEmitExpectedHazardsAndCutouts()
    {
        var baseBounds = ArenaBoundsSpec.Rect(Vector2.Zero, halfWidthYalms: 24f, halfLengthYalms: 24f);
        var module = new TestEncounterModule(baseBounds);
        var customCells = new TileGridCellDef[28];
        for (var i = 0; i < 28; i++)
        {
            var col = i % 7;
            var row = i / 7;
            customCells[i] = new TileGridCellDef(
                mapEffectIndex: (byte)(0x10 + i),
                centerXZ: new Vector2(-18f + (col * 6f), -9f + (row * 6f)),
                halfWidth: 2.8f,
                halfHeight: 2.8f,
                rotationRad: 0.1f);
        }

        var cfg = TileGridMapEffectConfig.CreateCustomCells(
            baseBounds,
            customCells,
            brokenStates: [0x00200010u],
            warnStates: [0x00020001u],
            restoreStates: [0x00080004u],
            warnLeadTimeSec: 2.5f);

        var comp = module.ActivateComponent(new TileGridMapEffectComponent(module, in cfg));
        var sink = new RecordingMechanicSink();

        // 预告第 3 格 (index 0x13)。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00020001u, ObservedAtSec = 5f });
        var w6 = MakeWorld(module, 6f);
        comp.Update(in w6);
        comp.Emit(in w6, sink);
        Assert.True(comp.IsCellWarning(3, 6f));
        var warnHz = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Rect, warnHz.Shape);
        Assert.Equal(customCells[3].CenterXZ, warnHz.OriginXZ);
        Assert.Equal(7.5f, warnHz.EndSec, precision: 3);

        // 预告转为破坏，洞数 = 1，停止发射预告危险并写入 cutout。
        sink.Clear();
        comp.OnMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00200010u, ObservedAtSec = 7f });
        var w7 = MakeWorld(module, 7.1f);
        comp.Update(in w7);
        comp.Emit(in w7, sink);
        Assert.Empty(sink.Hazards);
        Assert.True(comp.IsCellBroken(3));
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)1, module.CurrentBounds.CutoutCount);

        // 修复恢复。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00080004u, ObservedAtSec = 8f });
        comp.Update(MakeWorld(module, 8.1f));
        Assert.False(comp.IsCellBroken(3));
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
    }

    [Fact]
    public void OverflowBeyond16Cutouts_KeepsOuterBoundsAndEmitsVoidzones()
    {
        var baseBounds = ArenaBoundsSpec.Rect(Vector2.Zero, halfWidthYalms: 30f, halfLengthYalms: 30f);
        var module = new TestEncounterModule(baseBounds);
        var cells = new TileGridCellDef[20];
        for (var i = 0; i < 20; i++)
            cells[i] = new TileGridCellDef((byte)(i + 1), new Vector2(-20f + ((i % 5) * 8f), -12f + ((i / 5) * 8f)), 3f, 3f);

        var cfg = TileGridMapEffectConfig.CreateCustomCells(
            baseBounds,
            cells,
            brokenStates: [0x00200010u],
            applyBrokenAsCutouts: true,
            emitBrokenAsVoidzone: false);

        var comp = module.ActivateComponent(new TileGridMapEffectComponent(module, in cfg));
        var sink = new RecordingMechanicSink();

        // 破坏 16 格 -> 仍在 CustomMultiDiff 内，不降级 voidzone。
        for (var i = 1; i <= 16; i++)
            comp.OnMapEffect(new MapEffectEvent { Index = (byte)i, State = 0x00200010u, ObservedAtSec = 1f });
        var w1 = MakeWorld(module, 1.5f);
        comp.Update(in w1);
        comp.Emit(in w1, sink);
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)16, module.CurrentBounds.CutoutCount);
        Assert.Empty(sink.Hazards);

        // 第 17 格破坏 -> 超出 MaxCutouts(16)，保留 BaseBounds 外框并输出 17 个矩形 voidzone。
        sink.Clear();
        comp.OnMapEffect(new MapEffectEvent { Index = 17, State = 0x00200010u, ObservedAtSec = 2f });
        var w2 = MakeWorld(module, 2.5f);
        comp.Update(in w2);
        comp.Emit(in w2, sink);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        Assert.Equal(17, sink.Hazards.Count);
        Assert.All(sink.Hazards, h => Assert.Equal(HazardShape.Rect, h.Shape));

        // Reset 清空状态并恢复 BaseBounds。
        comp.Reset();
        Assert.Equal(0, comp.BrokenCount);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        Assert.False(comp.IsCellBroken(0));
    }

    [Fact]
    public void ZeroBroken_DoesNotOverwriteActiveBoundsAndCustomDiffPreservesBaseCutout()
    {
        // 基础场地已带一个圆形中心洞，破坏一块地砖时不得丢失既有洞。
        var baseBounds = ArenaBoundsSpec.CustomDiff(
            Vector2.Zero,
            outerRadiusOrHalfWidth: 20f,
            outerHalfLength: 20f,
            cutoutCenterXZ: new Vector2(0f, 0f),
            cutoutRadiusOrHalfWidth: 3.0f,
            cutoutHalfLength: 0f);
        var module = new TestEncounterModule(baseBounds);
        var cfg = TileGridMapEffectConfig.CreateRegularGrid(
            baseBounds,
            originCenterXZ: Vector2.Zero,
            cols: 2,
            rows: 2,
            cellWidth: 8f,
            cellHeight: 8f,
            startMapEffectIndex: 0x01,
            brokenStates: [0x00200010u],
            restoreStates: [0x00080004u]);

        var comp = module.ActivateComponent(new TileGridMapEffectComponent(module, in cfg));
        var sink = new RecordingMechanicSink();
        var otherBounds = ArenaBoundsSpec.Circle(new Vector2(2f, 2f), 12f);
        sink.SetArenaBounds(otherBounds);

        // 0 破洞且非恢复帧时，Emit 不得无条件覆盖其他组件提交的场地边界。
        var w0 = MakeWorld(module, 1.0f);
        comp.Update(in w0);
        comp.Emit(in w0, sink);
        Assert.Equal(ArenaShape.Circle, sink.LastArena.Shape);

        // 破坏 1 块地砖 -> 必须保留既有中心洞，CutoutCount = 2。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00200010u, ObservedAtSec = 2.0f });
        var w1 = MakeWorld(module, 2.1f);
        comp.Update(in w1);
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)2, module.CurrentBounds.CutoutCount);
        Assert.False(module.CurrentBounds.ToArenaBounds().ContainsPlayer(Vector2.Zero));
    }
}

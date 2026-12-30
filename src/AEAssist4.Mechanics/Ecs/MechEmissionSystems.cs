using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>S5 无状态逃生舱转换系统。</summary>
public static class DutyTransformerSystem
{
    /// <summary>若配置了无状态转换器则执行纯数据转换。</summary>
    public static void Run(MechWorld world, DutyEcsBlueprint blueprint, ReadOnlySpan<MechEvent> events, IDutyRuleTransformer? transformer)
    {
        transformer?.Transform(events, world, blueprint);
    }
}

/// <summary>S6 自动感知兜底系统：仅对未认领的 ActionId 生成兜底危险。</summary>
public static class AutoSenseFallbackSystem
{
    /// <summary>对未被蓝图与旧桥接认领的咏唱事件发射轻量兜底危险。</summary>
    public static void Run(MechWorld world, ReadOnlySpan<MechEvent> events)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != MechEventKind.CastStarted || ev.Id == 0u)
                continue;
            if (world.IsActionOwned(ev.Id))
                continue;
            var endSec = ev.EndSec > ev.TimeSec ? ev.EndSec : ev.TimeSec + 3.0f;
            var seq = world.GetLatestCastSeq(ev.SourceEntityId, ev.Id);
            var h = world.Spawn(LifecycleScope.BoundToCast, endSec, ev.SourceEntityId, ev.Id, castInstanceSeq: seq);
            if (h.IsNull)
                continue;
            var hIdx = world.Hazards.TryAddOrReplace(h.Index, 1.0f, world, out var evicted);
            if (evicted != ushort.MaxValue)
                world.EvictSlotMetadata(evicted);
            if (hIdx < 0)
                continue;
            world.SetMaskBit(h.Index, MechCompMask.Hazard);
            world.Hazards.Shape[hIdx] = HazardShape.Circle;
            world.Hazards.Source[hIdx] = MechRuleSource.AutoSense;
            world.Hazards.ActionId[hIdx] = ev.Id;
            world.Hazards.HazardId[hIdx] = ev.Id;
            world.Hazards.OriginXZ[hIdx] = ev.PosXZ;
            world.Hazards.Param1[hIdx] = 5.0f;
            world.Hazards.StartSec[hIdx] = ev.TimeSec;
            world.Hazards.EndSec[hIdx] = endSec;
            world.Hazards.DangerWeight[hIdx] = 1.0f;
            world.Hazards.OwnerEntityId[hIdx] = ev.SourceEntityId;
        }
    }
}

/// <summary>S7 声明式场地合成系统：按优先级折叠全部修改器与 32 格地砖破坏位，彻底废除 SetCurrentBounds 竞态。</summary>
public static class ArenaCompositionSystem
{
    /// <summary>折叠计算本帧唯一权威场地边界，并处理超 16 洞 Voidzone 自动降级。</summary>
    public static void Run(MechWorld world, DutyEcsBlueprint blueprint)
    {
        var effective = blueprint.BaseArena;
        var am = world.ArenaModifiers;
        var playerY = world.PlayerPos.Y;

        var bestReplacePriority = int.MinValue;
        for (var i = 0; i < am.Count; i++)
        {
            var op = am.Op[i];
            if (op is not (ArenaModifierOp.ReplaceOuter or ArenaModifierOp.ReplaceWithIsland))
                continue;
            var reqY = am.RequiredPlayerYBelow[i];
            if (!float.IsNaN(reqY) && playerY >= reqY)
                continue;
            var pIdx = am.BoundsPoolIndex[i];
            if (pIdx == ArenaModifierSoaTable.NoBoundsPool || pIdx >= am.BoundsPool.Length)
                continue;
            if (am.Priority[i] >= bestReplacePriority)
            {
                bestReplacePriority = am.Priority[i];
                effective = am.BoundsPool[pIdx];
            }
        }

        Span<ArenaCutout> cutouts = stackalloc ArenaCutout[ArenaBoundsSpec.MaxCutouts];
        var cutoutCount = 0;
        var degradedMask = 0u;
        var totalBrokenCells = 0;

        if (effective.Shape == ArenaShape.CustomDiff)
        {
            if (effective.CutoutCount > 0)
            {
                var baseBuf = effective.Cutouts;
                var baseCount = Math.Min(effective.CutoutCount, (byte)ArenaBoundsSpec.MaxCutouts);
                for (var b = 0; b < baseCount; b++)
                {
                    if (cutoutCount < ArenaBoundsSpec.MaxCutouts)
                        cutouts[cutoutCount++] = baseBuf[b];
                    else
                        totalBrokenCells++;
                }
            }
            else if (effective.CutoutRadiusOrHalfWidth > 0f)
            {
                cutouts[cutoutCount++] = effective.CutoutHalfLength > 0f
                    ? ArenaCutout.Rect(effective.CutoutCenterXZ, effective.CutoutRadiusOrHalfWidth, effective.CutoutHalfLength)
                    : ArenaCutout.Circle(effective.CutoutCenterXZ, effective.CutoutRadiusOrHalfWidth);
            }
        }

        for (var i = 0; i < am.Count; i++)
        {
            if (am.Op[i] != ArenaModifierOp.AddCutout)
                continue;
            var reqY = am.RequiredPlayerYBelow[i];
            if (!float.IsNaN(reqY) && playerY >= reqY)
                continue;
            if (cutoutCount < ArenaBoundsSpec.MaxCutouts)
                cutouts[cutoutCount++] = am.Cutout[i];
            else
                totalBrokenCells++;
        }

        var gridCount = Math.Min(world.TileGridCount, blueprint.TileGrids.Count);
        for (var g = 0; g < gridCount; g++)
        {
            var rt = world.TileGrids[g];
            if (rt.BrokenMask == 0u)
                continue;
            var def = blueprint.TileGrids[g];
            var cellCount = Math.Min(def.Cells.Length, 32);
            for (var c = 0; c < cellCount; c++)
            {
                if ((rt.BrokenMask & (1u << c)) == 0u)
                    continue;
                totalBrokenCells++;
            }
        }

        var overflowToVoidzone = (cutoutCount + totalBrokenCells) > ArenaBoundsSpec.MaxCutouts;
        if (!overflowToVoidzone)
        {
            for (var g = 0; g < gridCount; g++)
            {
                var rt = world.TileGrids[g];
                if (rt.BrokenMask == 0u)
                    continue;
                var def = blueprint.TileGrids[g];
                var cellCount = Math.Min(def.Cells.Length, 32);
                for (var c = 0; c < cellCount && cutoutCount < ArenaBoundsSpec.MaxCutouts; c++)
                {
                    if ((rt.BrokenMask & (1u << c)) == 0u)
                        continue;
                    var cell = def.Cells[c];
                    cutouts[cutoutCount++] = ArenaCutout.Rect(
                        new Vector2(cell.CenterX, cell.CenterZ), cell.HalfWidth, cell.HalfHeight, cell.RotationRad);
                }
            }
        }
        else
        {
            for (var g = 0; g < gridCount; g++)
            {
                var rt = world.TileGrids[g];
                if (rt.BrokenMask == 0u)
                    continue;
                var def = blueprint.TileGrids[g];
                var cellCount = Math.Min(def.Cells.Length, 32);
                for (var c = 0; c < cellCount; c++)
                {
                    if ((rt.BrokenMask & (1u << c)) == 0u)
                        continue;
                    degradedMask |= 1u << c;
                    var cell = def.Cells[c];
                    var h = world.Spawn(LifecycleScope.Frame);
                    if (h.IsNull)
                        continue;
                    var hIdx = world.Hazards.TryAddOrReplace(h.Index, 5.0f, world, out var evicted);
                    if (evicted != ushort.MaxValue)
                        world.EvictSlotMetadata(evicted);
                    if (hIdx < 0)
                        continue;
                    world.SetMaskBit(h.Index, MechCompMask.Hazard);
                    world.Hazards.Shape[hIdx] = HazardShape.Rect;
                    world.Hazards.Flags[hIdx] = 2;
                    world.Hazards.Source[hIdx] = MechRuleSource.FactRule;
                    world.Hazards.OriginXZ[hIdx] = new Vector2(cell.CenterX, cell.CenterZ);
                    world.Hazards.FacingRad[hIdx] = cell.RotationRad;
                    world.Hazards.Param1[hIdx] = cell.HalfHeight;
                    world.Hazards.Param2[hIdx] = cell.HalfWidth;
                    world.Hazards.Param3[hIdx] = cell.HalfHeight;
                    world.Hazards.StartSec[hIdx] = world.NowSec;
                    world.Hazards.EndSec[hIdx] = world.NowSec + 1.0f;
                    world.Hazards.DangerWeight[hIdx] = 5.0f;
                    world.Hazards.HazardId[hIdx] = 0x7100_0000u + (uint)c;
                }
            }
        }

        if (cutoutCount > 0)
            effective = effective.WithCutouts(cutouts[..cutoutCount]);

        world.EffectiveArenaBounds = effective;
        world.DegradedVoidzoneMask = degradedMask;
    }
}

/// <summary>S8 选敌指令折叠系统：按独占/禁打/聚焦优先级输出零分配快照。</summary>
public static class TargetDirectiveFoldSystem
{
    /// <summary>将本帧全部选敌指令折叠写入 <see cref="MechWorld.EffectiveTargets"/>。</summary>
    public static void Run(MechWorld world)
    {
        var td = world.TargetDirectives;
        var prevSuppressed = world.EffectiveTargets.SuppressedEmptyExclusive;
        var snap = new TargetDirectiveSnapshot
        {
            SuppressedEmptyExclusive = prevSuppressed
        };

        var bestExclusivePri = int.MinValue;
        for (var i = 0; i < td.Count; i++)
        {
            var kind = td.Kind[i];
            if (kind == TargetDirectiveKind.ForbidAll)
            {
                snap.ForbidAll = true;
                continue;
            }

            if (kind == TargetDirectiveKind.Exclusive && td.Priority[i] >= bestExclusivePri)
            {
                var eid = td.EntityId[i];
                var allowOneHp = (td.Flags[i] & TargetDirectiveFlags.AllowOneHpTarget) != 0;
                var aIdx = world.Actors.FindIndex(eid);
                var valid = aIdx < 0 || (world.Actors.IsAlive(aIdx) && (allowOneHp || world.Actors.CurrentHp[aIdx] > 1));
                if (!valid)
                {
                    snap.SuppressedEmptyExclusive = true;
                    continue;
                }

                bestExclusivePri = td.Priority[i];
                snap.HasExclusive = true;
                snap.ExclusiveEntityId = eid;
                snap.ExclusiveFlags = td.Flags[i];
                snap.SuppressedEmptyExclusive = false;
            }

            if (snap.Count < 16)
            {
                snap.Entries[snap.Count++] = new TargetDirectiveEntry
                {
                    Kind = kind,
                    Flags = td.Flags[i],
                    EntityId = td.EntityId[i],
                    DataId = td.DataId[i],
                    Priority = td.Priority[i],
                    ReasonTagId = td.ReasonTagId[i]
                };
            }
        }

        if (snap.HasExclusive && snap.ExclusiveEntityId != world.LastExclusiveTargetId)
        {
            world.LastExclusiveTargetId = snap.ExclusiveEntityId;
            world.LastExclusiveSwitchSec = world.NowSec;
        }

        world.EffectiveTargets = snap;
    }
}

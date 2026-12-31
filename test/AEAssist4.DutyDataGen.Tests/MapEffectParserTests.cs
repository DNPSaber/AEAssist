using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using AEAssist4.DutyDataGen.Lumina;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>离线 MapEffect SGB1 Timeline 二进制解析与碰撞状态差分单元测试（零 sqpack 依赖）。</summary>
public sealed class MapEffectParserTests
{
    [Fact]
    public void ParseTimelines_C018TransformYShift_DecodesStateHiBitAndPositions()
    {
        // 模拟 P7N：TL[0] 为 Y=-100 隐藏，TL[1] 为 Y=0 显示，TL[2] 为 Y=-100 撤桥。
        var sgb = BuildSyntheticSgb(
        [
            new SyntheticTimeline(
                TimelineId: 10,
                Bindings: [(100, 37)],
                DurationFrames: 30,
                Actors:
                [
                    new SyntheticActor(TimeSlot: 100, Commands:
                    [
                        SyntheticCmd.C018(time: 0, new Vector3(0f, -100f, 0f), Vector3.Zero, Vector3.One)
                    ])
                ]),
            new SyntheticTimeline(
                TimelineId: 11,
                Bindings: [(100, 37)],
                DurationFrames: 30,
                Actors:
                [
                    new SyntheticActor(TimeSlot: 100, Commands:
                    [
                        SyntheticCmd.C018(time: 0, Vector3.Zero, Vector3.Zero, Vector3.One)
                    ])
                ]),
            new SyntheticTimeline(
                TimelineId: 12,
                Bindings: [(100, 37)],
                DurationFrames: 30,
                Actors:
                [
                    new SyntheticActor(TimeSlot: 100, Commands:
                    [
                        SyntheticCmd.C018(time: 15, new Vector3(0f, -100f, 0f), Vector3.Zero, Vector3.One)
                    ])
                ])
        ]);

        var timelines = SgbTimelineParser.ParseTimelines(sgb);
        Assert.Equal(3, timelines.Count);
        Assert.Equal(0x0001u, timelines[0].StateHiBit);
        Assert.Equal(0x0002u, timelines[1].StateHiBit);
        Assert.Equal(0x0004u, timelines[2].StateHiBit);
        Assert.Equal(30, timelines[0].DurationFrames);
        Assert.Equal(12, timelines[2].TimelineId);

        var targets = new List<SgbCollisionTarget>
        {
            new(InstanceId: 37, Kind: "BG(ColReplace)", AssetName: "n5r7_a1_col40.pcb", DefaultEnabled: true, Vector3.Zero, Vector3.One)
        };
        var states = SgbTimelineParser.AnalyzeCollisionStates(targets, timelines);
        Assert.All(states, static s =>
        {
            Assert.True(s.AffectsCollision);
            Assert.Contains("TransformYShift", s.ChangeKinds);
        });
        Assert.Contains("-100.0", states[0].Changes[0].Detail);
        Assert.Contains("(0.0,0.0,0.0)", states[1].Changes[0].Detail);
        Assert.Contains("@t=15", states[2].Changes[0].Detail);
    }

    [Fact]
    public void AnalyzeCollisionStates_C055CollisionToggle_DetectsEnableDisable()
    {
        // 模拟 P12N 地砖：TL[0] enabled=0，TL[1] enabled=1。
        var sgb = BuildSyntheticSgb(
        [
            new SyntheticTimeline(
                TimelineId: 1,
                Bindings: [(103, 10)],
                DurationFrames: 1,
                Actors:
                [
                    new SyntheticActor(TimeSlot: 103, Commands:
                    [
                        SyntheticCmd.C055(time: 0, enabled: 0)
                    ])
                ]),
            new SyntheticTimeline(
                TimelineId: 2,
                Bindings: [(103, 10)],
                DurationFrames: 1,
                Actors:
                [
                    new SyntheticActor(TimeSlot: 103, Commands:
                    [
                        SyntheticCmd.C055(time: 0, enabled: 1)
                    ])
                ])
        ]);

        var timelines = SgbTimelineParser.ParseTimelines(sgb);
        var targets = new List<SgbCollisionTarget>
        {
            new(InstanceId: 10, Kind: "CollisionBox(PushOut)", AssetName: "tile_box", DefaultEnabled: true, Vector3.Zero, new Vector3(10f, 5f, 5f), IsPushPlayerOut: true)
        };

        var states = SgbTimelineParser.AnalyzeCollisionStates(targets, timelines);
        Assert.Equal(2, states.Count);
        Assert.True(states[0].AffectsCollision);
        Assert.Contains("CollisionToggle", states[0].ChangeKinds);
        Assert.Contains("enabled=0", states[0].Changes[0].Detail);
        Assert.True(states[1].AffectsCollision);
        Assert.Contains("enabled=1", states[1].Changes[0].Detail);
    }

    [Fact]
    public void AnalyzeCollisionStates_C082OnSubSgbWithCollision_ClassifiesAsSubSgbCollisionTrigger()
    {
        var sgb = BuildSyntheticSgb(
        [
            new SyntheticTimeline(
                TimelineId: 5,
                Bindings: [(100, 1), (101, 2)],
                DurationFrames: 10,
                Actors:
                [
                    new SyntheticActor(TimeSlot: 100, Commands: [SyntheticCmd.C082(time: 0, param: 5349623)]),
                    new SyntheticActor(TimeSlot: 101, Commands: [SyntheticCmd.C082(time: 0, param: 999)])
                ])
        ]);

        var timelines = SgbTimelineParser.ParseTimelines(sgb);
        var targets = new List<SgbCollisionTarget>
        {
            new(InstanceId: 1, Kind: "SharedGroup", AssetName: "sub_floor.sgb", DefaultEnabled: true, Vector3.Zero, Vector3.One, IsSubSgbWithCollision: true),
            new(InstanceId: 2, Kind: "SharedGroup", AssetName: "sub_deco.sgb", DefaultEnabled: true, Vector3.Zero, Vector3.One, IsSubSgbWithCollision: false)
        };

        var states = SgbTimelineParser.AnalyzeCollisionStates(targets, timelines);
        Assert.Single(states);
        Assert.True(states[0].AffectsCollision);
        Assert.Contains("SubSgbCollisionTrigger", states[0].ChangeKinds);
        Assert.Single(states[0].Changes);
        Assert.Equal(1u, states[0].Changes[0].InstanceId);
        Assert.Contains("5349623", states[0].Changes[0].Detail);
    }

    [Fact]
    public void ParseTimelines_MalformedOrTruncatedData_ReturnsEmptySafely()
    {
        Assert.Empty(SgbTimelineParser.ParseTimelines([]));
        Assert.Empty(SgbTimelineParser.ParseTimelines(new byte[16]));

        var badMagic = new byte[128];
        Encoding.ASCII.GetBytes("NOPE").CopyTo(badMagic, 0);
        Assert.Empty(SgbTimelineParser.ParseTimelines(badMagic));

        var validNoTl = new byte[0x60];
        Encoding.ASCII.GetBytes("SGB1").CopyTo(validNoTl, 0);
        Encoding.ASCII.GetBytes("SCN1").CopyTo(validNoTl, 0x0C);
        // tlRel = 0
        Assert.Empty(SgbTimelineParser.ParseTimelines(validNoTl));

        var badCount = new byte[0x70];
        Encoding.ASCII.GetBytes("SGB1").CopyTo(badCount, 0);
        Encoding.ASCII.GetBytes("SCN1").CopyTo(badCount, 0x0C);
        BinaryPrimitives.WriteInt32LittleEndian(badCount.AsSpan(0x24), 0x40); // tlBase = 0x54
        BinaryPrimitives.WriteInt32LittleEndian(badCount.AsSpan(0x54), 8);
        BinaryPrimitives.WriteInt32LittleEndian(badCount.AsSpan(0x58), 99999); // 超出上限
        Assert.Empty(SgbTimelineParser.ParseTimelines(badCount));
    }

    private sealed record SyntheticCmd(string Magic, ushort Time, byte[] Body)
    {
        public static SyntheticCmd C018(ushort time, Vector3 tr, Vector3 rot, Vector3 scale)
        {
            var buf = new byte[56];
            Encoding.ASCII.GetBytes("C018").CopyTo(buf, 0);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(4), 56);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(10), time);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(12), 1);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(20), tr.X);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(24), tr.Y);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(28), tr.Z);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(32), rot.X);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(36), rot.Y);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(40), rot.Z);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(44), scale.X);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(48), scale.Y);
            BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(52), scale.Z);
            return new SyntheticCmd("C018", time, buf);
        }

        public static SyntheticCmd C055(ushort time, int enabled)
        {
            var buf = new byte[28];
            Encoding.ASCII.GetBytes("C055").CopyTo(buf, 0);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(4), 28);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(10), time);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(12), 1);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(20), enabled);
            return new SyntheticCmd("C055", time, buf);
        }

        public static SyntheticCmd C082(ushort time, int param)
        {
            var buf = new byte[28];
            Encoding.ASCII.GetBytes("C082").CopyTo(buf, 0);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(4), 28);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(10), time);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(12), 1);
            BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(20), param);
            return new SyntheticCmd("C082", time, buf);
        }
    }

    private sealed record SyntheticActor(ushort TimeSlot, List<SyntheticCmd> Commands);

    private sealed record SyntheticTimeline(
        int TimelineId,
        List<(int TimeSlot, int InstanceId)> Bindings,
        ushort DurationFrames,
        List<SyntheticActor> Actors);

    private static byte[] BuildSyntheticSgb(List<SyntheticTimeline> timelines)
    {
        var ms = new MemoryStream();
        var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);

        // SGB1 header (0x00..0x0C) + SCN1 header (0x0C..0x14) + scnBody (0x14..0x60)
        bw.Write(new byte[0x60]);
        var tmlbOffsets = new int[timelines.Count];
        var tmlbSizes = new int[timelines.Count];

        for (var i = 0; i < timelines.Count; i++)
        {
            tmlbOffsets[i] = (int)ms.Position;
            var tmlb = BuildTmlb(timelines[i]);
            tmlbSizes[i] = tmlb.Length;
            bw.Write(tmlb);
        }

        var tlBase = (int)ms.Position;
        var entriesStart = tlBase + 8;
        var entryOffsets = new int[timelines.Count];
        bw.Write(8); // entriesRel
        bw.Write(timelines.Count);
        for (var i = 0; i < timelines.Count; i++)
        {
            entryOffsets[i] = (int)ms.Position;
            bw.Write(new byte[44]);
        }

        var animOffsets = new int[timelines.Count];
        for (var i = 0; i < timelines.Count; i++)
        {
            animOffsets[i] = (int)ms.Position;
            foreach (var (slot, inst) in timelines[i].Bindings)
            {
                bw.Write(slot);
                bw.Write(inst);
            }
        }

        var bytes = ms.ToArray();
        Encoding.ASCII.GetBytes("SGB1").CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 1);
        Encoding.ASCII.GetBytes("SCN1").CopyTo(bytes, 0x0C);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x10), 0x48);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x14 + 0x10), tlBase - 0x14);

        for (var i = 0; i < timelines.Count; i++)
        {
            var e = entryOffsets[i];
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(e), timelines[i].TimelineId);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(e + 8), animOffsets[i] - e);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(e + 12), timelines[i].Bindings.Count);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(e + 20), tmlbOffsets[i] - e);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(e + 24), tmlbSizes[i]);
        }

        return bytes;
    }

    private static byte[] BuildTmlb(SyntheticTimeline tl)
    {
        var nodes = new List<byte[]>();
        var actorTrackIds = new List<ushort[]>();
        var trackCmdIds = new Dictionary<ushort, ushort[]>();
        var tmacNodeIndices = new List<int>();
        var tmtrNodeIndices = new List<int>();

        ushort nextId = 1;
        // TMDH
        var tmdh = new byte[16];
        Encoding.ASCII.GetBytes("TMDH").CopyTo(tmdh, 0);
        BinaryPrimitives.WriteInt32LittleEndian(tmdh.AsSpan(4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(tmdh.AsSpan(8), nextId++);
        BinaryPrimitives.WriteUInt16LittleEndian(tmdh.AsSpan(12), tl.DurationFrames);
        BinaryPrimitives.WriteUInt16LittleEndian(tmdh.AsSpan(14), 3);
        nodes.Add(tmdh);

        // TMAL
        var tmal = new byte[16];
        Encoding.ASCII.GetBytes("TMAL").CopyTo(tmal, 0);
        BinaryPrimitives.WriteInt32LittleEndian(tmal.AsSpan(4), 16);
        nodes.Add(tmal);

        var actorIds = new List<ushort>();
        var trackNodes = new List<byte[]>();
        var cmdNodes = new List<byte[]>();
        var trackIdList = new List<ushort>();

        foreach (var actor in tl.Actors)
        {
            var actorId = nextId++;
            actorIds.Add(actorId);
            var tmac = new byte[28];
            Encoding.ASCII.GetBytes("TMAC").CopyTo(tmac, 0);
            BinaryPrimitives.WriteInt32LittleEndian(tmac.AsSpan(4), 28);
            BinaryPrimitives.WriteUInt16LittleEndian(tmac.AsSpan(8), actorId);
            BinaryPrimitives.WriteUInt16LittleEndian(tmac.AsSpan(10), actor.TimeSlot);
            tmacNodeIndices.Add(nodes.Count);
            nodes.Add(tmac);

            var trackId = nextId++;
            trackIdList.Add(trackId);
            actorTrackIds.Add([trackId]);
            var tmtr = new byte[24];
            Encoding.ASCII.GetBytes("TMTR").CopyTo(tmtr, 0);
            BinaryPrimitives.WriteInt32LittleEndian(tmtr.AsSpan(4), 24);
            BinaryPrimitives.WriteUInt16LittleEndian(tmtr.AsSpan(8), trackId);
            trackNodes.Add(tmtr);

            var cmdIds = new List<ushort>();
            foreach (var c in actor.Commands)
            {
                var cid = nextId++;
                cmdIds.Add(cid);
                var copy = (byte[])c.Body.Clone();
                BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(8), cid);
                cmdNodes.Add(copy);
            }
            trackCmdIds[trackId] = [.. cmdIds];
        }

        foreach (var tr in trackNodes)
        {
            tmtrNodeIndices.Add(nodes.Count);
            nodes.Add(tr);
        }
        nodes.AddRange(cmdNodes);

        var nodeOffsets = new int[nodes.Count];
        var cursor = 12;
        for (var i = 0; i < nodes.Count; i++)
        {
            nodeOffsets[i] = cursor;
            cursor += nodes[i].Length;
        }

        var tail = new MemoryStream();
        var tbw = new BinaryWriter(tail);
        var tmalArrPos = cursor + (int)tail.Position;
        foreach (var id in actorIds) tbw.Write(id);
        BinaryPrimitives.WriteInt32LittleEndian(nodes[1].AsSpan(8), tmalArrPos - (nodeOffsets[1] + 8));
        BinaryPrimitives.WriteInt32LittleEndian(nodes[1].AsSpan(12), actorIds.Count);

        for (var i = 0; i < tmacNodeIndices.Count; i++)
        {
            var ni = tmacNodeIndices[i];
            var arrPos = cursor + (int)tail.Position;
            foreach (var tid in actorTrackIds[i]) tbw.Write(tid);
            BinaryPrimitives.WriteInt32LittleEndian(nodes[ni].AsSpan(20), arrPos - (nodeOffsets[ni] + 8));
            BinaryPrimitives.WriteInt32LittleEndian(nodes[ni].AsSpan(24), actorTrackIds[i].Length);
        }

        for (var i = 0; i < tmtrNodeIndices.Count; i++)
        {
            var ni = tmtrNodeIndices[i];
            var tid = trackIdList[i];
            var cids = trackCmdIds[tid];
            var arrPos = cursor + (int)tail.Position;
            foreach (var cid in cids) tbw.Write(cid);
            BinaryPrimitives.WriteInt32LittleEndian(nodes[ni].AsSpan(12), arrPos - (nodeOffsets[ni] + 8));
            BinaryPrimitives.WriteInt32LittleEndian(nodes[ni].AsSpan(16), cids.Length);
        }

        var tailBytes = tail.ToArray();
        var total = new byte[cursor + tailBytes.Length];
        Encoding.ASCII.GetBytes("TMLB").CopyTo(total, 0);
        BinaryPrimitives.WriteInt32LittleEndian(total.AsSpan(4), total.Length);
        BinaryPrimitives.WriteInt32LittleEndian(total.AsSpan(8), nodes.Count);
        for (var i = 0; i < nodes.Count; i++)
            nodes[i].CopyTo(total, nodeOffsets[i]);
        tailBytes.CopyTo(total, cursor);
        return total;
    }

    [Fact]
    public void AuditArenaAgainstDump_SurfacesVfxOnlyWarningAndPartialCoverage()
    {
        var vfxEntry = new MapEffectIndexDto(
            Index: 1,
            LayoutId: 1001u,
            SourceLgb: "vfx.lgb",
            LayerName: "LVD_BOSS_A_GIMMICK",
            SgbPath: "bg/ex5/sgvf_x6ra_b4151.sgb",
            WorldPosition: [100f, 0f, 100f],
            WorldRotationRad: [0f, 0f, 0f],
            WorldMin: null,
            WorldMax: null,
            HasDirectCollision: false,
            HasSubSgbCollision: false,
            AffectsCollision: false,
            IsGateOrSealLike: false,
            ChangeKinds: [],
            CollisionTargets: [],
            States: [new MapEffectStateTransitionDto(0, "0x0001", 1u, 1, 10, false, [], [])],
            IsVfxArenaCandidate: true);

        var vfxDump = new MapEffectTerritoryDumpDto(
            TerritoryId: 1322u,
            ContentFinderConditionId: 1070u,
            InstanceContentId: 1u,
            ManagedSgRowId: 234u,
            DutyName: "M10N",
            BgPath: "bg/test",
            TotalIndices: 1,
            MatchedIndices: 1,
            CollisionAffectingIndices: 0,
            NonGateCollisionIndices: 0,
            Entries: [vfxEntry],
            Warnings: []);

        var m10nItem = new ArenaCatalogItem(
            DutyKey: "m10ndaringdevils",
            TerritoryId: 1322u,
            ContentType: "Raid",
            ModuleName: "M10nModule",
            StageIndex: 0,
            Shape: "Rect",
            CenterX: 100f,
            CenterZ: 100f,
            HalfWidthOrRadius: 20f,
            HalfLength: 20f,
            RotationRad: 0f,
            CutoutCount: 0,
            ReferenceFloorY: 0f,
            HasSetArenaModifier: false,
            UsesComplexPolygon: false,
            UsesPlatformIsland: false,
            UsesMapEffect: false,
            HasPointAnchorGoal: false,
            HasMandatoryPointAnchor: false);

        var vfxFinding = MapEffectExtractor.AuditArenaAgainstDump(m10nItem, vfxDump);
        Assert.Equal("VfxOnlyWarning", vfxFinding.Severity);
        Assert.NotNull(vfxFinding.VfxOnlyInArenaIndices);
        Assert.Equal(new ushort[] { 1 }, vfxFinding.VfxOnlyInArenaIndices!);

        static MapEffectIndexDto MakeColEntry(ushort idx) => new(
            Index: idx,
            LayoutId: 2000u + idx,
            SourceLgb: "bg.lgb",
            LayerName: "LVD_FLOOR",
            SgbPath: "bg/test/tile.sgb",
            WorldPosition: [100f, 0f, 100f],
            WorldRotationRad: [0f, 0f, 0f],
            WorldMin: [95f, -1f, 95f],
            WorldMax: [105f, 1f, 105f],
            HasDirectCollision: true,
            HasSubSgbCollision: false,
            AffectsCollision: true,
            IsGateOrSealLike: false,
            ChangeKinds: ["CollisionToggle"],
            CollisionTargets: [],
            States: [new MapEffectStateTransitionDto(0, "0x0001", 1u, 1, 10, true, ["CollisionToggle"], [])]);

        var colDump = vfxDump with
        {
            TotalIndices = 3,
            MatchedIndices = 3,
            CollisionAffectingIndices = 3,
            NonGateCollisionIndices = 3,
            Entries = [MakeColEntry(0), MakeColEntry(1), MakeColEntry(2)]
        };

        var partialItem = m10nItem with { UsesMapEffect = true, HandledMapEffectIndices = [0] };
        var partialFinding = MapEffectExtractor.AuditArenaAgainstDump(partialItem, colDump);
        Assert.Equal("PartialCoverage", partialFinding.Severity);
        Assert.NotNull(partialFinding.UncoveredCollisionIndices);
        Assert.Equal(new ushort[] { 1, 2 }, partialFinding.UncoveredCollisionIndices!);

        var fullItem = m10nItem with { UsesMapEffect = true, HandledMapEffectIndices = [0, 1, 2] };
        var fullFinding = MapEffectExtractor.AuditArenaAgainstDump(fullItem, colDump);
        Assert.Equal("CoveredByScript", fullFinding.Severity);
        Assert.Null(fullFinding.UncoveredCollisionIndices);

        var fixture = MapEffectCoverage.Capture([colDump], [partialFinding]);
        Assert.Empty(MapEffectCoverage.Regressions([partialItem], fixture, out var baseline));
        Assert.Equal(new ushort[] { 1, 2 }, Assert.Single(baseline).Indices);
        Assert.Empty(MapEffectCoverage.Regressions([fullItem], fixture, out var improved));
        Assert.Empty(improved);

        var changed = partialItem with { HandledMapEffectIndices = [1] };
        var regression = Assert.Single(MapEffectCoverage.Regressions([changed], fixture, out _));
        Assert.Equal(new ushort[] { 0 }, regression.Indices);
        var disabled = fullItem with { UsesMapEffect = false };
        var prior = MapEffectCoverage.Capture([colDump], [fullFinding]);
        Assert.Equal(new ushort[] { 0, 1, 2 }, Assert.Single(MapEffectCoverage.Regressions([disabled], prior, out _)).Indices);
        var dynamicItem = fullItem with { HandledMapEffectIndices = null };
        var dynamicFinding = MapEffectExtractor.AuditArenaAgainstDump(dynamicItem, colDump);
        Assert.Equal(new ushort[] { 0, 1, 2 }, Assert.Single(MapEffectCoverage.Regressions([dynamicItem], prior, out _)).Indices);
        Assert.Single(MapEffectCoverage.Regressions([fullItem with { HandledMapEffectIndices = [] }], prior, out _));
        var dynamicPrior = MapEffectCoverage.Capture([colDump], [dynamicFinding]);
        Assert.Empty(MapEffectCoverage.Regressions([dynamicItem], dynamicPrior, out _));
        Assert.Single(MapEffectCoverage.Regressions([disabled], dynamicPrior, out _));
        Assert.Throws<InvalidDataException>(() =>
            MapEffectCoverage.Regressions([fullItem with { TerritoryId = 9999 }], prior, out _));
        foreach (var invalid in new[]
        {
            fixture with { Territories = null! },
            fixture with { KnownGaps = null! },
            fixture with { Territories = [fixture.Territories[0], fixture.Territories[0]] },
            fixture with { KnownGaps = [fixture.KnownGaps[0], fixture.KnownGaps[0]] },
            fixture with { Territories = [fixture.Territories[0] with { Effects = null! }] }
        })
            Assert.Throws<InvalidDataException>(() => MapEffectCoverage.Regressions([fullItem], invalid, out _));
    }
}

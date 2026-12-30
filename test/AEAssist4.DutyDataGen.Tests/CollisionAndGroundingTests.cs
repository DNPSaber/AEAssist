using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Nodes;
using AEAssist4.DutyDataGen.Lumina;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

public sealed class CollisionAndGroundingTests
{
    [Fact]
    public void ParseListPcb_ReadsEntriesAndBounds()
    {
        var buf = new byte[PcbCollisionParser.ListHeaderSize + 2 * PcbCollisionParser.ListEntrySize];
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x00, 4), 2);
        // Entry 0: id=1616
        var e0 = PcbCollisionParser.ListHeaderSize;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(e0, 4), 1616);
        WriteVec3(buf, e0 + 0x04, new Vector3(-10f, -20f, -30f));
        WriteVec3(buf, e0 + 0x10, new Vector3(10f, 20f, 30f));
        // Entry 1: id=1617
        var e1 = e0 + PcbCollisionParser.ListEntrySize;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(e1, 4), 1617);
        WriteVec3(buf, e1 + 0x04, new Vector3(10f, 0f, -5f));
        WriteVec3(buf, e1 + 0x10, new Vector3(50f, 15f, 45f));

        var entries = PcbCollisionParser.ParseListPcb(buf);
        Assert.Equal(2, entries.Count);
        Assert.Equal(1616, entries[0].Id);
        Assert.Equal(new Vector3(-10f, -20f, -30f), entries[0].Min);
        Assert.Equal(1617, entries[1].Id);
        Assert.Equal(new Vector3(50f, 15f, 45f), entries[1].Max);
    }

    [Fact]
    public void ParseTerrainTera_ReadsHeaderAndPlateCoords()
    {
        var buf = new byte[PcbCollisionParser.TeraHeaderSize + 2 * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0x00, 4), 0x01000003u);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x04, 4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0x08, 4), 128u);
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(0x34, 2), -3);
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(0x36, 2), -6);
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(0x38, 2), 4);
        BinaryPrimitives.WriteInt16LittleEndian(buf.AsSpan(0x3A, 2), 5);

        var info = PcbCollisionParser.ParseTerrainTera(buf);
        Assert.NotNull(info);
        Assert.Equal(0x01000003u, info!.Version);
        Assert.Equal(2, info.PlateCount);
        Assert.Equal(128u, info.PlateSize);
        Assert.Equal((-3, -6), info.Plates[0]);
        Assert.Equal((4, 5), info.Plates[1]);
    }

    [Fact]
    public void ParseResourcePcb_DecodesBvhFloatAndQuantizedVerts_WithTrailingPad()
    {
        // Build a 2-leaf BVH: left leaf uses float32 verts, right leaf uses uint16 quantized verts + trailing pad.
        var leafLeft = BuildLeafBytes(
            min: new Vector3(0, 0, 0),
            max: new Vector3(10, 0, 10),
            f32Verts: [new Vector3(0, 2, 0), new Vector3(0, 2, 10), new Vector3(10, 2, 0)],
            i16Verts: [],
            polys: [(0, 1, 2, 0x7004u)],
            trailingPad: 8);

        var leafRight = BuildLeafBytes(
            min: new Vector3(20, 5, 0),
            max: new Vector3(30, 5, 10),
            f32Verts: [],
            i16Verts: [(0, 0, 0), (0, 0, 65535), (65535, 0, 0)],
            polys: [(0, 1, 2, 0x380Du)],
            trailingPad: 12);

        var internalSize = 0x30;
        var totalSize = PcbCollisionParser.ResourceHeaderSize + internalSize + leafLeft.Length + leafRight.Length;
        var buf = new byte[totalSize];
        // Header: magic=0, ver=1, totalNodes=1, totalPolys=2
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x00, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x04, 4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x08, 4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x0C, 4), 2);
        // Internal node at 0x18
        var nodeOff = PcbCollisionParser.ResourceHeaderSize;
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(nodeOff, 4), internalSize);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(nodeOff + 4, 4), internalSize + leafLeft.Length);
        Buffer.BlockCopy(leafLeft, 0, buf, nodeOff + internalSize, leafLeft.Length);
        Buffer.BlockCopy(leafRight, 0, buf, nodeOff + internalSize + leafLeft.Length, leafRight.Length);

        var tris = new List<CollisionTriangle>();
        var stats = new PcbParseStats();
        PcbCollisionParser.ParseResourcePcb(buf, Matrix4x4.Identity, sourceId: 0, isDynamicSgb: false, tris, stats);

        Assert.Equal(0, stats.BadOffsets);
        Assert.Equal(1, stats.InternalNodes);
        Assert.Equal(2, stats.LeafNodes);
        Assert.Equal(2, tris.Count);
        Assert.False(tris[0].IsWater);
        Assert.True(tris[0].Normal.Y > 0.99f);
        Assert.Equal(2f, tris[0].A.Y, precision: 3);
        Assert.True(tris[1].IsWater);
        Assert.Equal(0x380Du, tris[1].MaterialFlags);
        Assert.Equal(5f, tris[1].A.Y, precision: 3);
        Assert.True(tris[1].Normal.Y > 0.99f);
    }

    [Fact]
    public void ParseResourcePcb_NegativeScaleDeterminant_FlipsWindingToKeepUpwardFloorNormal()
    {
        var leaf = BuildLeafBytes(
            min: new Vector3(-5, 0, -5),
            max: new Vector3(5, 0, 5),
            f32Verts: [new Vector3(0, 0, 0), new Vector3(0, 0, 5), new Vector3(5, 0, 0)],
            i16Verts: [],
            polys: [(0, 1, 2, 0x7004u)],
            trailingPad: 0);

        var buf = new byte[PcbCollisionParser.ResourceHeaderSize + leaf.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x04, 4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0x0C, 4), 1);
        Buffer.BlockCopy(leaf, 0, buf, PcbCollisionParser.ResourceHeaderSize, leaf.Length);

        var mirrored = PcbCollisionParser.BuildTransformMatrix(
            translation: new Vector3(10, 3, -4),
            rotationRad: Vector3.Zero,
            scale: new Vector3(-1f, 1f, 1f));
        Assert.True(mirrored.GetDeterminant() < 0f);

        var tris = new List<CollisionTriangle>();
        PcbCollisionParser.ParseResourcePcb(buf, mirrored, 0, false, tris);

        Assert.Single(tris);
        Assert.True(tris[0].Normal.Y > 0.99f, $"Expected +Y normal after det<0 flip, got {tris[0].Normal}");
        Assert.Equal(3f, tris[0].A.Y, precision: 3);
        Assert.Equal(5f, tris[0].B.X, precision: 3); // det<0 swaps (B,C): original C=(5,0,0) mirrored to X=5 lands in B
        Assert.Equal(10f, tris[0].C.X, precision: 3); // original B=(0,0,5) mirrored to X=10 lands in C
    }

    [Fact]
    public void SpatialCollisionWorld_MultiFloorAndHeadroomFiltering_SelectsValidFloor()
    {
        var tris = new List<CollisionTriangle>();
        AddQuadFloor(tris, center: new Vector3(0, 0, 0), halfSize: 10f);
        // Crushed floor at Y=10 with solid ceiling at Y=11 (only 1.0y headroom < 1.65y)
        AddQuadFloor(tris, center: new Vector3(0, 10, 0), halfSize: 10f);
        AddQuadCeiling(tris, center: new Vector3(0, 11, 0), halfSize: 10f);
        // Valid upper floor at Y=20
        AddQuadFloor(tris, center: new Vector3(0, 20, 0), halfSize: 10f);

        var world = new SpatialCollisionWorld(tris, ["test"]);

        // Point near Y=9.5 must ignore crushed floor at Y=10 and pick ground floor at Y=0.
        var nearCrushed = world.AuditPoint(new Vector3(0, 9.5f, 0), neighborY: 0.2f);
        Assert.Equal(GroundingAnomalyKind.Airborne, nearCrushed.PrimaryAnomaly);
        Assert.Equal(0f, nearCrushed.FloorY!.Value, precision: 2);

        // Point near Y=20.2 selects upper floor cleanly.
        var onUpper = world.AuditPoint(new Vector3(0, 20.2f, 0), neighborY: 20f);
        Assert.Equal(GroundingAnomalyKind.Ok, onUpper.PrimaryAnomaly);
        Assert.Equal(20f, onUpper.FloorY!.Value, precision: 2);
    }

    [Fact]
    public void SpatialCollisionWorld_ClassifiesAirborneBuriedOffFloorWallClippedAndFixes()
    {
        var tris = new List<CollisionTriangle>();
        AddQuadFloor(tris, center: new Vector3(0, 0, 0), halfSize: 10f);
        // Vertical wall along X=5 spanning Y=[0, 4]
        AddVerticalWall(tris, new Vector3(5, 0, -10), new Vector3(5, 0, 10), height: 4f);

        var world = new SpatialCollisionWorld(tris, ["test"]);

        var airborne = world.AuditPoint(new Vector3(0, 3.5f, 0));
        Assert.Equal(GroundingAnomalyKind.Airborne, airborne.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.HighConfidenceVertical, airborne.ConfidenceTier);
        Assert.Equal(0f, airborne.CandidateFix!.Value.Y, precision: 3);

        var buried = world.AuditPoint(new Vector3(0, -1.2f, 0));
        Assert.Equal(GroundingAnomalyKind.Buried, buried.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.HighConfidenceVertical, buried.ConfidenceTier);

        var offFloor = world.AuditPoint(new Vector3(50, 0, 50));
        Assert.Equal(GroundingAnomalyKind.OffFloor, offFloor.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.NeedsManualReview, offFloor.ConfidenceTier);

        var wallClipped = world.AuditPoint(new Vector3(4.36f, 0f, 0f)); // 0.64y from wall at X=5 (matches #338 wp14a margin)
        Assert.Equal(GroundingAnomalyKind.WallClipped, wallClipped.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.HighConfidenceSmallHorizontal, wallClipped.ConfidenceTier);
        Assert.True(wallClipped.CandidateFix!.Value.X < 4.3f);

        var clearOfWall = world.AuditPoint(new Vector3(3.5f, 0f, 0f));
        Assert.Equal(GroundingAnomalyKind.Ok, clearOfWall.PrimaryAnomaly);
    }

    [Fact]
    public void SpatialCollisionWorld_DetectsInsidePushOutBoxAndSegmentDiscontinuity()
    {
        var tris = new List<CollisionTriangle>();
        AddQuadFloor(tris, center: new Vector3(0, 0, 0), halfSize: 4f);
        AddQuadFloor(tris, center: new Vector3(20, 0, 0), halfSize: 4f);

        var xform = PcbCollisionParser.BuildTransformMatrix(new Vector3(0, 1, 0), Vector3.Zero, new Vector3(1.5f, 2f, 1.5f));
        Assert.True(Matrix4x4.Invert(xform, out var inv));
        var box = new CollisionBoxVolume("bg.lgb", "Default", "Blocker", 1u, "Box", true, true, false, new Vector3(0, 1, 0), new Vector3(1.5f, 2f, 1.5f), inv);

        var world = new SpatialCollisionWorld(tris, ["test"], [box]);

        var blocked = world.AuditPoint(new Vector3(0, 0, 0));
        Assert.Equal(GroundingAnomalyKind.InsidePushOutBox, blocked.PrimaryAnomaly);
        Assert.True(blocked.Clearance.InsideStaticPushOutBox);

        Assert.True(world.CheckSegmentDiscontinuity(new Vector3(0, 0, 0), new Vector3(20, 0, 0), out var reason));
        Assert.Contains("gap", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SpatialCollisionWorld_WaterAndDynamicSgb_DowngradedAndDynamicCeilingIgnored()
    {
        var tris = new List<CollisionTriangle>();
        // Water surface at Y=0: airborne snap must be NeedsManualReview (not auto-fixed onto water).
        AddQuadFloor(tris, center: new Vector3(0, 0, 0), halfSize: 6f, mat: 0x380Du, isWater: true);
        // Static floor at Y=0 with low DYNAMIC SGB ceiling at Y=1.0: floor must remain valid.
        AddQuadFloor(tris, center: new Vector3(30, 0, 0), halfSize: 6f);
        AddQuadCeiling(tris, center: new Vector3(30, 1.0f, 0), halfSize: 6f, isDynamicSgb: true);
        // Dynamic SGB floor at Y=0 next to static wall at X=60.5: must NOT yield HighConfidenceSmallHorizontal.
        AddQuadFloor(tris, center: new Vector3(60, 0, 0), halfSize: 6f, isDynamicSgb: true);
        AddVerticalWall(tris, new Vector3(60.5f, 0, -5), new Vector3(60.5f, 0, 5), height: 4f);

        var world = new SpatialCollisionWorld(tris, ["test"]);

        var waterSnap = world.AuditPoint(new Vector3(0, 2.5f, 0));
        Assert.Equal(GroundingAnomalyKind.Airborne, waterSnap.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.NeedsManualReview, waterSnap.ConfidenceTier);
        Assert.Contains("water", waterSnap.Reason, StringComparison.OrdinalIgnoreCase);

        var underDynCeil = world.AuditPoint(new Vector3(30, 0, 0));
        Assert.Equal(GroundingAnomalyKind.Ok, underDynCeil.PrimaryAnomaly);

        var dynWall = world.AuditPoint(new Vector3(60, 0, 0));
        Assert.Equal(GroundingAnomalyKind.WallClipped, dynWall.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.NeedsManualReview, dynWall.ConfidenceTier);

        // Off-floor diagnostic distinguishes ±14y window rejection clearly.
        var tooHigh = world.AuditPoint(new Vector3(30, 25f, 0));
        Assert.Equal(GroundingAnomalyKind.OffFloor, tooHigh.PrimaryAnomaly);
        Assert.Contains("window", tooHigh.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Y=0.000", tooHigh.Reason, StringComparison.Ordinal);

        // Large vertical snap conflicting with neighbor Y or sitting on a ramp midpoint is downgraded.
        var bridgeConflict = world.AuditPoint(new Vector3(30, 10.5f, 0), neighborY: 10.2f);
        Assert.Equal(GroundingAnomalyKind.Airborne, bridgeConflict.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.NeedsManualReview, bridgeConflict.ConfidenceTier);

        var rampMidpoint = world.AuditPoint(new Vector3(30, 5.0f, 0), neighborY: 0.0f, nextNeighborY: 10.0f);
        Assert.Equal(GroundingAnomalyKind.Airborne, rampMidpoint.PrimaryAnomaly);
        Assert.Equal(FixConfidenceTier.NeedsManualReview, rampMidpoint.ConfidenceTier);
    }

    [Fact]
    public void FlowGroundingAuditor_BossArenaStagingInsets_FlagsEntrancePitAndPerimeterOverhangWithoutMutatingBounds()
    {
        var tris = new List<CollisionTriangle>();
        // Entrance corridor floor around Z=[20..36] and boss center island around Z=[-10..10], leaving a void pit at Z=(10..20)
        // right where the 4.0y staging point (Z=14) and 2.5y entry point (Z=15.5) of a Radius=18 Circle arena sit.
        AddQuadFloor(tris, center: new Vector3(0, 0, 28), halfSize: 8f);
        AddQuadFloor(tris, center: new Vector3(0, 0, 0), halfSize: 10f);
        var pitWorld = new SpatialCollisionWorld(tris, ["test_pit"]);

        var pitFlow = JsonNode.Parse(
            """
            {
              "schemaVersion": 1,
              "territoryId": 9001,
              "dutyKey": "synth_boss_pit",
              "allowZeroElevation": false,
              "roleProfiles": [
                { "role": "Caster", "engageDistanceYalms": 24 }
              ],
              "nodes": [
                {
                  "id": "pre_boss",
                  "kind": "PullAnchor",
                  "position": { "x": 0, "y": 0, "z": 28 },
                  "toleranceYalms": 2.5
                },
                {
                  "id": "boss_1",
                  "kind": "BossArena",
                  "position": { "x": 0, "y": 0, "z": 0 },
                  "toleranceYalms": 3.0,
                  "arenaBounds": {
                    "shape": "Circle",
                    "center": { "x": 0, "y": 0, "z": 0 },
                    "radius": 18.0
                  }
                }
              ]
            }
            """)!.AsObject();

        var (pitSummary, pitAnomalies, _, pitModified) = FlowGroundingAuditor.AuditSingleFlow(
            "synth_boss_pit",
            9001u,
            pitFlow,
            pitWorld,
            applyFixes: true,
            allowedApplyTiers: [FixConfidenceTier.HighConfidenceVertical, FixConfidenceTier.HighConfidenceSmallHorizontal]);

        Assert.False(pitModified);
        Assert.Equal(18.0f, pitFlow["nodes"]![1]!["arenaBounds"]!["radius"]!.GetValue<float>());
        Assert.True(pitSummary.BossArenaInsetAnomalyCount >= 2);
        Assert.Contains(pitAnomalies, a => a.FieldPath == "boss_1.stagingInset" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.BossArenaInsetUngrounded) && a.CandidateFix is null);
        Assert.Contains(pitAnomalies, a => a.FieldPath == "boss_1.entryInset" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.BossArenaInsetUngrounded) && a.CandidateFix is null);

        // Standalone single-arena trial (Rect) whose 4.0y perimeter overhangs a small island must also be flagged.
        var trialTris = new List<CollisionTriangle>();
        AddQuadFloor(trialTris, center: new Vector3(0, 5, 0), halfSize: 8f);
        var trialWorld = new SpatialCollisionWorld(trialTris, ["test_trial"]);
        var trialFlow = JsonNode.Parse(
            """
            {
              "schemaVersion": 1,
              "territoryId": 9002,
              "dutyKey": "synth_trial_overhang",
              "allowZeroElevation": false,
              "nodes": [
                {
                  "id": "trial_boss",
                  "kind": "BossArena",
                  "position": { "x": 0, "y": 5, "z": 0 },
                  "toleranceYalms": 3.0,
                  "arenaBounds": {
                    "shape": "Rect",
                    "center": { "x": 0, "y": 5, "z": 0 },
                    "halfWidth": 18.0,
                    "halfDepth": 18.0,
                    "rotationRad": 0.0
                  }
                }
              ]
            }
            """)!.AsObject();

        var (_, trialAnomalies, _, _) = FlowGroundingAuditor.AuditSingleFlow("synth_trial_overhang", 9002u, trialFlow, trialWorld);
        Assert.Contains(trialAnomalies, a => a.FieldPath == "trial_boss.perimeterInset" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.BossArenaInsetUngrounded));

        // Clean full-floor BossArena passes with zero anomalies.
        var cleanTris = new List<CollisionTriangle>();
        AddQuadFloor(cleanTris, center: new Vector3(0, 5, 10), halfSize: 35f);
        var cleanWorld = new SpatialCollisionWorld(cleanTris, ["test_clean"]);
        var cleanFlow = JsonNode.Parse(pitFlow.ToJsonString())!.AsObject();
        cleanFlow["nodes"]![0]!["position"]!["y"] = 5.0f;
        cleanFlow["nodes"]![1]!["position"]!["y"] = 5.0f;
        cleanFlow["nodes"]![1]!["arenaBounds"]!["center"]!["y"] = 5.0f;

        var (cleanSummary, cleanAnomalies, _, _) = FlowGroundingAuditor.AuditSingleFlow("synth_boss_clean", 9003u, cleanFlow, cleanWorld);
        Assert.Equal(0, cleanSummary.BossArenaInsetAnomalyCount);
        Assert.Empty(cleanAnomalies);
    }

    [Fact]
    public void FlowGroundingAuditor_WipeRespawnAndRecoveryReachability_FlagsUngroundedRespawnShortcutEnvelopeAndStrandedLandings()
    {
        var tris = new List<CollisionTriangle>();
        // Entrance platform at (0, 0, 0) halfSize=12; post-warp platform at (100, 20, 0) halfSize=8; isolated downstream platform at (122, 20, 0) halfSize=6 (void gap between X=108..116).
        AddQuadFloor(tris, center: new Vector3(0, 0, 0), halfSize: 12f);
        AddQuadFloor(tris, center: new Vector3(100, 20, 0), halfSize: 8f);
        AddQuadFloor(tris, center: new Vector3(122, 20, 0), halfSize: 6f);
        var world = new SpatialCollisionWorld(tris, ["test_recovery"]);

        // 1. Clean flow with grounded respawn, grounded entrance shortcut within 55y & dY<=15y, and contiguous landing -> next node.
        var cleanMarkers = new TerritoryRecoveryMarkers(
            StartRings: [new Vector3(0, 0, 8)],
            EntranceShortcuts: [new Vector3(4, 0, 4)],
            SpawnPopRanges: [new Vector3(0, 0, 8)],
            ExitPoints: []);

        var cleanFlow = JsonNode.Parse(
            """
            {
              "schemaVersion": 1,
              "territoryId": 9100,
              "dutyKey": "synth_recovery_clean",
              "nodes": [
                {
                  "id": "entrance_pull",
                  "kind": "PullAnchor",
                  "position": { "x": 0, "y": 0, "z": 0 },
                  "toleranceYalms": 2.5
                },
                {
                  "id": "warp_mid",
                  "kind": "Transition",
                  "position": { "x": 0, "y": 0, "z": -8 },
                  "toleranceYalms": 2.0,
                  "expectedDestination": { "x": 100, "y": 20, "z": 0 }
                },
                {
                  "id": "after_warp",
                  "kind": "PullAnchor",
                  "position": { "x": 104, "y": 20, "z": 0 },
                  "toleranceYalms": 2.5
                }
              ]
            }
            """)!.AsObject();

        var (cleanSummary, cleanAnomalies, _, _) = FlowGroundingAuditor.AuditSingleFlow(
            "synth_recovery_clean",
            9100u,
            cleanFlow,
            world,
            cleanMarkers);
        Assert.Equal(0, cleanSummary.RecoveryAnomalyCount);
        Assert.Empty(cleanAnomalies);

        // 2. Broken flow: ungrounded respawn anchor over void (50, 0, 50), entrance shortcut 2000700 out of 55y envelope (100, 20, 0 -> horiz=100y, dY=20y > 15y),
        //    Shortcut landing over void (200, 20, 0), and Transition landing separated from next node (122, 20, 0) by void chasm X=108..116.
        var badMarkers = new TerritoryRecoveryMarkers(
            StartRings: [new Vector3(0, 0, 8)],
            EntranceShortcuts: [new Vector3(100, 20, 0)],
            SpawnPopRanges: [],
            ExitPoints: []);

        var brokenFlow = JsonNode.Parse(
            """
            {
              "schemaVersion": 1,
              "territoryId": 9101,
              "dutyKey": "synth_recovery_broken",
              "nodes": [
                {
                  "id": "bad_spawn",
                  "kind": "PullAnchor",
                  "position": { "x": 50, "y": 0, "z": 50 },
                  "toleranceYalms": 2.5
                },
                {
                  "id": "bad_shortcut",
                  "kind": "Shortcut",
                  "dataId": 2012969,
                  "interactableKind": "Shortcut",
                  "position": { "x": 0, "y": 0, "z": 0 },
                  "toleranceYalms": 2.5,
                  "expectedDestination": { "x": 200, "y": 20, "z": 0 }
                },
                {
                  "id": "chasm_warp",
                  "kind": "Transition",
                  "position": { "x": 0, "y": 0, "z": -5 },
                  "toleranceYalms": 2.0,
                  "expectedDestination": { "x": 102, "y": 20, "z": 0 }
                },
                {
                  "id": "stranded_after_chasm",
                  "kind": "PullAnchor",
                  "position": { "x": 122, "y": 20, "z": 0 },
                  "toleranceYalms": 2.5
                }
              ]
            }
            """)!.AsObject();

        var (badSummary, badAnomalies, _, _) = FlowGroundingAuditor.AuditSingleFlow(
            "synth_recovery_broken",
            9101u,
            brokenFlow,
            world,
            badMarkers);

        Assert.True(badSummary.RecoveryAnomalyCount >= 4);
        Assert.Contains(badAnomalies, a => a.FieldPath == "bad_spawn.respawnAnchor" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.RespawnAnchorUngrounded));
        Assert.Contains(badAnomalies, a => a.FieldPath == "bad_spawn.entranceShortcut" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.RecoveryReachabilityBroken));
        Assert.Contains(badAnomalies, a => a.FieldPath == "bad_shortcut.recoveryLanding" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.RecoveryReachabilityBroken));
        Assert.Contains(badAnomalies, a => a.FieldPath == "chasm_warp.recoveryLanding" && a.PrimaryAnomaly == nameof(GroundingAnomalyKind.RecoveryReachabilityBroken));
    }

    private static byte[] BuildLeafBytes(
        Vector3 min,
        Vector3 max,
        Vector3[] f32Verts,
        (ushort X, ushort Y, ushort Z)[] i16Verts,
        (byte I0, byte I1, byte I2, uint Mat)[] polys,
        int trailingPad)
    {
        var size = PcbCollisionParser.LeafHeaderSize + f32Verts.Length * 12 + i16Verts.Length * 6 + polys.Length * 12 + trailingPad;
        var buf = new byte[size];
        WriteVec3(buf, 0x08, min);
        WriteVec3(buf, 0x14, max);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x20, 2), (ushort)i16Verts.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x22, 2), (ushort)polys.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0x24, 2), (ushort)f32Verts.Length);

        var off = PcbCollisionParser.LeafHeaderSize;
        foreach (var v in f32Verts)
        {
            WriteVec3(buf, off, v);
            off += 12;
        }
        foreach (var q in i16Verts)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(off, 2), q.X);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(off + 2, 2), q.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(off + 4, 2), q.Z);
            off += 6;
        }
        foreach (var p in polys)
        {
            buf[off] = p.I0;
            buf[off + 1] = p.I1;
            buf[off + 2] = p.I2;
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(off + 4, 4), p.Mat);
            off += 12;
        }
        return buf;
    }

    private static void WriteVec3(byte[] buf, int offset, Vector3 v)
    {
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(offset, 4), v.X);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(offset + 4, 4), v.Y);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(offset + 8, 4), v.Z);
    }

    private static void AddQuadFloor(List<CollisionTriangle> tris, Vector3 center, float halfSize, uint mat = 0x7004u, bool isWater = false, bool isDynamicSgb = false)
    {
        var a = new Vector3(center.X - halfSize, center.Y, center.Z - halfSize);
        var b = new Vector3(center.X - halfSize, center.Y, center.Z + halfSize);
        var c = new Vector3(center.X + halfSize, center.Y, center.Z + halfSize);
        var d = new Vector3(center.X + halfSize, center.Y, center.Z - halfSize);
        tris.Add(new CollisionTriangle(a, b, c, Vector3.UnitY, mat, isWater, isDynamicSgb, 0));
        tris.Add(new CollisionTriangle(a, c, d, Vector3.UnitY, mat, isWater, isDynamicSgb, 0));
    }

    private static void AddQuadCeiling(List<CollisionTriangle> tris, Vector3 center, float halfSize, bool isDynamicSgb = false)
    {
        var a = new Vector3(center.X - halfSize, center.Y, center.Z - halfSize);
        var b = new Vector3(center.X + halfSize, center.Y, center.Z + halfSize);
        var c = new Vector3(center.X - halfSize, center.Y, center.Z + halfSize);
        var d = new Vector3(center.X + halfSize, center.Y, center.Z - halfSize);
        tris.Add(new CollisionTriangle(a, b, c, -Vector3.UnitY, 0x7004u, false, isDynamicSgb, 0));
        tris.Add(new CollisionTriangle(a, d, b, -Vector3.UnitY, 0x7004u, false, isDynamicSgb, 0));
    }

    private static void AddVerticalWall(List<CollisionTriangle> tris, Vector3 p0, Vector3 p1, float height)
    {
        var p2 = p1 + new Vector3(0, height, 0);
        var p3 = p0 + new Vector3(0, height, 0);
        var n = Vector3.Normalize(Vector3.Cross(p1 - p0, p2 - p0));
        tris.Add(new CollisionTriangle(p0, p1, p2, n, 0x7004u, false, false, 0));
        tris.Add(new CollisionTriangle(p0, p2, p3, n, 0x7004u, false, false, 0));
    }
}

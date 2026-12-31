using System.Numerics;
using AEAssist4.DutyDataGen;
using AEAssist4.DutyDataGen.Lumina;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// 离线寻路与动态地形体检工具的零 sqpack 合成单元测试。
/// </summary>
public sealed class NavigationAndTopologyAuditTests
{
    private static void AddQuad(List<CollisionTriangle> tris, float x0, float x1, float z0, float z1, float y, bool isDynamicSgb = false, int sourceId = 0)
    {
        var a = new Vector3(x0, y, z0);
        var b = new Vector3(x0, y, z1);
        var c = new Vector3(x1, y, z1);
        var d = new Vector3(x1, y, z0);
        var n = Vector3.UnitY;
        tris.Add(new CollisionTriangle(a, b, c, n, 0u, false, isDynamicSgb, sourceId));
        tris.Add(new CollisionTriangle(a, c, d, n, 0u, false, isDynamicSgb, sourceId));
    }

    private static void AddWall(List<CollisionTriangle> tris, float x0, float x1, float z, float y0, float y1, int sourceId = 0)
    {
        var a = new Vector3(x0, y0, z);
        var b = new Vector3(x1, y0, z);
        var c = new Vector3(x1, y1, z);
        var d = new Vector3(x0, y1, z);
        var n = Vector3.UnitZ;
        tris.Add(new CollisionTriangle(a, b, c, n, 0u, false, false, sourceId));
        tris.Add(new CollisionTriangle(a, c, d, n, 0u, false, false, sourceId));
    }

    [Fact]
    public void AnalyzeSegmentProfile_DetectsWaterfallCliffAndFlatBufferBeforeDrop()
    {
        var tris = new List<CollisionTriangle>();
        // 上层平台 Z in [0, 6], Y = 0
        AddQuad(tris, -4f, 4f, 0f, 6f, 0f);
        // 中层平台 Z in [6, 10], Y = -18 (18y 垂直断崖)
        AddQuad(tris, -4f, 4f, 6f, 10f, -18f);
        // 底层平台 Z in [10, 16], Y = -48 (30y 垂直断崖)
        AddQuad(tris, -4f, 4f, 10f, 16f, -48f);

        var world = new SpatialCollisionWorld(tris, ["waterfall"]);
        var prof = world.AnalyzeSegmentProfile(new Vector3(0f, 0f, 1f), new Vector3(0f, -18f, 9f));

        Assert.True(prof.MaxStepDropY >= 17.5f, $"Expected >=17.5y step drop, got {prof.MaxStepDropY:F2}");
        Assert.NotNull(prof.DistanceToFirstDropEdgeYalms);
        Assert.InRange(prof.DistanceToFirstDropEdgeYalms!.Value, 3.0f, 6.0f);
    }

    [Fact]
    public void AnalyzeSegmentProfile_DetectsStaticWallOnDirectWalk()
    {
        var tris = new List<CollisionTriangle>();
        AddQuad(tris, -5f, 5f, 0f, 20f, 0f);
        // 放置横跨通道的 PushPlayerOut 静态盒
        var localToWorld = PcbCollisionParser.BuildTransformMatrix(new Vector3(0f, 1f, 10f), Vector3.Zero, new Vector3(4f, 4f, 3f));
        Assert.True(Matrix4x4.Invert(localToWorld, out var worldToLocal));
        var boxes = new List<CollisionBoxVolume>
        {
            new("lgb", "default", "static_blocker", 1u, "Box", PushPlayerOut: true, Enabled: true, IsControllableSgb: false,
                WorldCenter: new Vector3(0f, 1f, 10f), Scale: new Vector3(4f, 4f, 3f), WorldToLocal: worldToLocal)
        };

        var world = new SpatialCollisionWorld(tris, ["floor"], boxes);
        var prof = world.AnalyzeSegmentProfile(new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, 19f));

        Assert.True(prof.HasStaticWallBlock);
        Assert.Contains("static_blocker", prof.WallBlockSource, StringComparison.Ordinal);

        // 也验证纯三角面厚实陡墙阻挡（连续跨越多个采样点）
        var wallTris = new List<CollisionTriangle>();
        AddQuad(wallTris, -5f, 5f, 0f, 20f, 0f);
        AddWall(wallTris, -4f, 4f, 8.0f, 0f, 3f);
        AddWall(wallTris, -4f, 4f, 8.6f, 0f, 3f);
        AddWall(wallTris, -4f, 4f, 9.2f, 0f, 3f);
        AddWall(wallTris, -4f, 4f, 9.8f, 0f, 3f);
        var wallWorld = new SpatialCollisionWorld(wallTris, ["wall"]);
        var wallProf = wallWorld.AnalyzeSegmentProfile(new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, 19f));
        Assert.True(wallProf.HasStaticWallBlock);

        // 验证无墙平地直走段不会因 MinWallDistYalms == -1f 误报阻挡
        var openTris = new List<CollisionTriangle>();
        AddQuad(openTris, -10f, 10f, 0f, 20f, 0f);
        var openWorld = new SpatialCollisionWorld(openTris, ["open"]);
        var openProf = openWorld.AnalyzeSegmentProfile(new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, 19f));
        Assert.False(openProf.HasStaticWallBlock);
    }

    [Fact]
    public void AuditArenaInWorld_DetectsNarrowBridgeBetweenTwoPlatforms()
    {
        var tris = new List<CollisionTriangle>();
        // 南平台 Z in [-20, -6], X in [-12, 12]
        AddQuad(tris, -12f, 12f, -20f, -6f, 0f);
        // 北平台 Z in [6, 20], X in [-12, 12]
        AddQuad(tris, -12f, 12f, 6f, 20f, 0f);
        // 中间 1.0y 宽独木桥 X in [-0.5, 0.5], Z in [-6, 6]
        AddQuad(tris, -0.5f, 0.5f, -6f, 6f, 0f);

        var world = new SpatialCollisionWorld(tris, ["bridge"]);
        var baseItem = new ArenaCatalogItem(
            DutyKey: "synth_bridge",
            TerritoryId: 999u,
            ContentType: "Dungeon",
            ModuleName: "SynthBridgeBoss",
            StageIndex: 2,
            Shape: "Circle",
            CenterX: 0f,
            CenterZ: 0f,
            HalfWidthOrRadius: 20f,
            HalfLength: 0f,
            RotationRad: 0f,
            CutoutCount: 0,
            ReferenceFloorY: 0f,
            HasSetArenaModifier: false,
            UsesComplexPolygon: false,
            UsesPlatformIsland: false,
            UsesMapEffect: false,
            HasPointAnchorGoal: true,
            HasMandatoryPointAnchor: true);

        var unguarded = ArenaTopologyAuditor.AuditArenaInWorld(baseItem, world);
        Assert.Contains("ArenaNarrowBridgeOrSplit", unguarded.Flags);
        Assert.Equal("HighRisk", unguarded.Severity);

        var guarded = ArenaTopologyAuditor.AuditArenaInWorld(baseItem with { HasSetArenaModifier = true }, world);
        Assert.Contains("ArenaNarrowBridgeOrSplit", guarded.Flags);
        Assert.Equal("CoveredByScript", guarded.Severity);
    }

    [Fact]
    public void AuditArenaInWorld_DetectsCenterVoidHoleAndDynamicSgbFloor_AndFlatArenaIsOk()
    {
        // 1. 中心大坑（外环 18x18 去掉中心 8x8）
        var holeTris = new List<CollisionTriangle>();
        AddQuad(holeTris, -18f, 18f, -18f, -6f, 0f);
        AddQuad(holeTris, -18f, 18f, 6f, 18f, 0f);
        AddQuad(holeTris, -18f, -6f, -6f, 6f, 0f);
        AddQuad(holeTris, 6f, 18f, -6f, 6f, 0f);
        var holeWorld = new SpatialCollisionWorld(holeTris, ["hole"]);

        var item = new ArenaCatalogItem(
            "synth_arena", 1000u, "Trial", "SynthBoss", 0, "Rect",
            0f, 0f, 18f, 18f, 0f, 0, 0f,
            false, false, false, false, false, false);

        var holeRes = ArenaTopologyAuditor.AuditArenaInWorld(item, holeWorld);
        Assert.Contains("ArenaVoidHole", holeRes.Flags);
        Assert.Equal("HighRisk", holeRes.Severity);

        // 2. 动态 SGB 地板
        var dynTris = new List<CollisionTriangle>();
        AddQuad(dynTris, -18f, 18f, -18f, 18f, 0f, isDynamicSgb: true);
        var dynWorld = new SpatialCollisionWorld(dynTris, ["dyn"]);
        var dynRes = ArenaTopologyAuditor.AuditArenaInWorld(item, dynWorld);
        Assert.Contains("ArenaDynamicSgbFloor", dynRes.Flags);
        Assert.Equal("HighRisk", dynRes.Severity);

        // 3. 完整平地圆台
        var flatTris = new List<CollisionTriangle>();
        AddQuad(flatTris, -25f, 25f, -25f, 25f, 0f);
        var flatWorld = new SpatialCollisionWorld(flatTris, ["flat"]);
        var flatRes = ArenaTopologyAuditor.AuditArenaInWorld(item with { Shape = "Circle", HalfWidthOrRadius = 18f, HalfLength = 0f }, flatWorld);
        Assert.Empty(flatRes.Flags);
        Assert.Equal("Ok", flatRes.Severity);
    }

    [Fact]
    public void AuditArenaInWorld_CustomDiffAndDynamicCoverOverNarrowBridge_Detected()
    {
        var tris = new List<CollisionTriangle>();
        // 静态底层：南北平台 + 1.0y 独木桥
        AddQuad(tris, -12f, 12f, -20f, -6f, 0f, isDynamicSgb: false);
        AddQuad(tris, -12f, 12f, 6f, 20f, 0f, isDynamicSgb: false);
        AddQuad(tris, -0.5f, 0.5f, -6f, 6f, 0f, isDynamicSgb: false);
        // 动态 SGB 盖板：把中间深渊填平（Y=0.1）
        AddQuad(tris, -12f, 12f, -6f, 6f, 0.1f, isDynamicSgb: true);

        var world = new SpatialCollisionWorld(tris, ["bridge_with_cover"]);
        var customDiffItem = new ArenaCatalogItem(
            DutyKey: "synth_customdiff",
            TerritoryId: 1002u,
            ContentType: "Dungeon",
            ModuleName: "SynthCustomDiffBoss",
            StageIndex: 2,
            Shape: "CustomDiff",
            CenterX: 0f,
            CenterZ: 0f,
            HalfWidthOrRadius: 20f,
            HalfLength: 0f,
            RotationRad: 0f,
            CutoutCount: 1,
            ReferenceFloorY: 0f,
            HasSetArenaModifier: false,
            UsesComplexPolygon: false,
            UsesPlatformIsland: false,
            UsesMapEffect: false,
            HasPointAnchorGoal: true,
            HasMandatoryPointAnchor: true);

        var unguarded = ArenaTopologyAuditor.AuditArenaInWorld(customDiffItem, world);
        Assert.Contains("ArenaDynamicSgbFloor", unguarded.Flags);
        Assert.Contains("ArenaNarrowBridgeOrSplit", unguarded.Flags);
        Assert.Equal("HighRisk", unguarded.Severity);

        var guarded = ArenaTopologyAuditor.AuditArenaInWorld(
            customDiffItem with { HasSetArenaModifier = true, UsesComplexPolygon = true },
            world);
        Assert.Contains("ArenaDynamicSgbFloor", guarded.Flags);
        Assert.Contains("ArenaNarrowBridgeOrSplit", guarded.Flags);
        Assert.Equal("CoveredByScript", guarded.Severity);
    }

    [Fact]
    public void AuditArenaInWorld_TerrainNarrowBridgeCoveredByBgPart_Detected()
    {
        var tris = new List<CollisionTriangle>();
        // 地形底盘 tr1312.pcb（sourceId=0）：南北平台 + 1.0y 独木桥
        AddQuad(tris, -14f, 14f, -20f, -6f, 0f, isDynamicSgb: false, sourceId: 0);
        AddQuad(tris, -14f, 14f, 6f, 20f, 0f, isDynamicSgb: false, sourceId: 0);
        AddQuad(tris, -0.5f, 0.5f, -6f, 6f, 0f, isDynamicSgb: false, sourceId: 0);
        // 同高度 bgparts 盖板 n4d2_a3_stc59.pcb（sourceId=1）：填平中间深渊
        AddQuad(tris, -14f, 14f, -6f, 6f, 0.02f, isDynamicSgb: false, sourceId: 1);

        var world = new SpatialCollisionWorld(tris, ["tr1312.pcb", "n4d2_a3_stc59.pcb"]);
        var item = new ArenaCatalogItem(
            DutyKey: "synth_bgpart_cover",
            TerritoryId: 1003u,
            ContentType: "Dungeon",
            ModuleName: "SynthBgPartCoverBoss",
            StageIndex: 2,
            Shape: "CustomDiff",
            CenterX: 0f,
            CenterZ: 0f,
            HalfWidthOrRadius: 20f,
            HalfLength: 0f,
            RotationRad: 0f,
            CutoutCount: 1,
            ReferenceFloorY: 0f,
            HasSetArenaModifier: false,
            UsesComplexPolygon: false,
            UsesPlatformIsland: false,
            UsesMapEffect: false,
            HasPointAnchorGoal: true,
            HasMandatoryPointAnchor: true);

        var unguarded = ArenaTopologyAuditor.AuditArenaInWorld(item, world);
        Assert.Contains("ArenaNarrowBridgeOrSplit", unguarded.Flags);
        Assert.Contains("ArenaBgPartCoverOverVoid", unguarded.Flags);
        Assert.Equal("HighRisk", unguarded.Severity);

        var guarded = ArenaTopologyAuditor.AuditArenaInWorld(
            item with { HasSetArenaModifier = true, UsesComplexPolygon = true },
            world);
        Assert.Contains("ArenaNarrowBridgeOrSplit", guarded.Flags);
        Assert.Contains("ArenaBgPartCoverOverVoid", guarded.Flags);
        Assert.Equal("CoveredByScript", guarded.Severity);
    }

    [Fact]
    public void NavigationAuditCommand_RoslynRules_FlagSingleCastRecoveryAndTightPointAnchor()
    {
        const string buggySource = """
            public sealed class BuggyBossModule : EncounterModule
            {
                private sealed class RiskyComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void OnCastStarted(in CastEvent cast)
                    {
                        Module.SetArenaModifier(1, 10, ArenaModifierOp.ReplaceOuter, customArena);
                    }

                    public override void OnCastFinished(in CastEvent cast)
                    {
                        Module.SetArenaModifier(1, 10, ArenaModifierOp.ReplaceOuter, DefaultArena);
                    }

                    public override void AddAIHints(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = wp,
                            RadiusYalms = 0.10f,
                            DeadbandYalms = 0.10f,
                            IsMandatory = true
                        });
                    }
                }
            }
            """;

        var buggyFindings = NavigationAuditCommand.AnalyzeScriptSources("synth_duty", 1001u, [new ScriptSource("Buggy.cs", "Buggy.cs", buggySource)]);
        Assert.Contains(buggyFindings, static f => f.Code == "NAV_ARENA_MODIFIER_SINGLE_CAST_RECOVERY");
        Assert.Contains(buggyFindings, static f => f.Code == "NAV_TIGHT_POINT_ANCHOR_MISSING_EXACT");

        const string fixedSource = """
            public sealed class FixedBossModule : EncounterModule
            {
                private sealed class SafeComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void OnCastStarted(in CastEvent cast)
                    {
                        Module.SetArenaModifier(1, 10, ArenaModifierOp.ReplaceOuter, customArena);
                    }

                    public override void Update(in EncounterWorldView world)
                    {
                        Deactivate();
                    }

                    public override void OnCastFinished(in CastEvent cast)
                    {
                        Deactivate();
                    }

                    private void Deactivate()
                    {
                        Module.SetArenaModifier(1, 10, ArenaModifierOp.ReplaceOuter, DefaultArena);
                    }

                    public override void AddAIHints(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = wp,
                            RadiusYalms = 0.10f,
                            DeadbandYalms = 0.10f,
                            RequiresExactOccupancy = true,
                            IsMandatory = true
                        });
                    }
                }
            }
            """;

        var fixedFindings = NavigationAuditCommand.AnalyzeScriptSources("synth_duty", 1001u, [new ScriptSource("Fixed.cs", "Fixed.cs", fixedSource)]);
        Assert.Empty(fixedFindings);
    }

    [Fact]
    public void NavigationAuditCommand_RoslynRules_FlagNeverRestoredArenaModifierAndIslandWithoutAffordance()
    {
        const string riskySource = """
            public sealed class RiskySplitBossModule : EncounterModule
            {
                internal void SetArenaModifierSynced(ushort id, short prio, ArenaModifierOp op, in ArenaBoundsSpec bounds)
                {
                    SetArenaModifier(id, prio, op, in bounds);
                }

                private sealed class OneWaySplitComponent(RiskySplitBossModule module) : EncounterComponent(module)
                {
                    public override void OnMapEffect(in MapEffectEvent mapEffect) { }

                    public override void Reset()
                    {
                        module.ClearArenaModifierSynced(10);
                    }

                    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                    {
                        module.SetArenaModifierSynced(10, 20, ArenaModifierOp.ReplaceOuter, in splitBounds);
                    }

                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = islandA, ElevationY = 0f, IsWalkableNow = true });
                    }
                }
            }
            """;

        var riskyFindings = NavigationAuditCommand.AnalyzeScriptSources("p7n_synth", 1085u, [new ScriptSource("RiskySplit.cs", "RiskySplit.cs", riskySource)]);
        Assert.Contains(riskyFindings, static f => f.Code == "NAV_ARENA_MODIFIER_NEVER_RESTORED_IN_FIGHT" && f.ComponentName == "OneWaySplitComponent");
        Assert.Contains(riskyFindings, static f => f.Code == "NAV_ISLAND_WITHOUT_AFFORDANCE" && f.ComponentName == "OneWaySplitComponent");
        Assert.DoesNotContain(riskyFindings, static f => f.Code == "NAV_ARENA_MODIFIER_NEVER_RESTORED_IN_FIGHT" && f.ComponentName == "RiskySplitBossModule");

        const string safeSource = """
            public sealed class SafeSplitBossModule : EncounterModule
            {
                private sealed class MapEffectSplitComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Reset()
                    {
                        Module.ClearArenaModifier(10);
                    }

                    public override void OnMapEffect(in MapEffectEvent mapEffect)
                    {
                        if (mapEffect.State == 1u)
                            Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, in splitBounds);
                        else
                            Module.ClearArenaModifier(10);
                    }

                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = islandA, ElevationY = 0f, IsWalkableNow = true });
                        sink.SubmitAffordance(new AffordanceSpec { Id = 1u, FromIslandId = 0, ToIslandId = 1 });
                    }
                }
            }
            """;

        var safeFindings = NavigationAuditCommand.AnalyzeScriptSources("p7n_safe", 1085u, [new ScriptSource("SafeSplit.cs", "SafeSplit.cs", safeSource)]);
        Assert.Empty(safeFindings);
    }

    [Fact]
    public void NavigationAuditCommand_NormalSavageParity_FlagsMissingMapEffectOrModifier()
    {
        var catalog = new List<ArenaCatalogEntry>
        {
            new("p7nagdistis", 1085u, "Raid", "P7nagdistisEncounterScript", 0, "Circle", 100f, 100f, 20f, 0f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: true, UsesPlatformIsland: true, UsesMapEffect: false, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false),
            new("p7sagdistis", 1086u, "Raid", "P7sagdistisEncounterScript", 0, "Circle", 100f, 100f, 20f, 0f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: true, UsesPlatformIsland: true, UsesMapEffect: true, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false),
            new("m4nwickedthunder", 1230u, "Raid", "M4nBoss", 0, "Rect", 100f, 100f, 20f, 20f, 0f, 0, 0f,
                HasSetArenaModifier: false, UsesComplexPolygon: false, UsesPlatformIsland: false, UsesMapEffect: false, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false),
            new("m4swickedthunder", 1231u, "Raid", "M4sBoss", 0, "Rect", 100f, 100f, 20f, 20f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: false, UsesPlatformIsland: false, UsesMapEffect: false, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false),
            new("p8nhephaistos", 1087u, "Raid", "P8nBoss", 0, "Rect", 100f, 100f, 20f, 20f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: false, UsesPlatformIsland: false, UsesMapEffect: true, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false),
            new("p8shephaistos", 1088u, "Raid", "P8sBoss", 0, "Rect", 100f, 100f, 20f, 20f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: false, UsesPlatformIsland: false, UsesMapEffect: true, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false)
        };

        var findings = NavigationAuditCommand.CheckNormalSavageArenaParity(catalog);
        Assert.Equal(2, findings.Count);
        Assert.Contains(findings, static f => f.Code == "NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP" && f.DutyKey == "p7nagdistis");
        Assert.Contains(findings, static f => f.Code == "NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP" && f.DutyKey == "m4nwickedthunder");
    }

    [Fact]
    public void NavigationAuditCommand_ExtractClassFeatures_DistinguishesMapEffectInArenaModifier()
    {
        const string separatedSource = """
            public sealed class M11sLikeModule : EncounterModule
            {
                private sealed class ArenaChangesComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
                    {
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, in splitArena);
                    }
                }

                private sealed class MeteorainPortalsComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void OnMapEffect(in MapEffectEvent mapEffect)
                    {
                        _portalMask |= 1;
                    }
                }
            }
            """;

        var sepFeatures = NavigationAuditCommand.ExtractClassFeatures(
            "M11sLikeModule",
            [new ScriptSource("M11sLike.cs", "M11sLike.cs", separatedSource)]);
        Assert.True(sepFeatures.HasSetArenaModifier);
        Assert.True(sepFeatures.UsesMapEffect);
        Assert.False(sepFeatures.UsesMapEffectInArenaModifier);

        var catalog = new List<ArenaCatalogEntry>
        {
            new("m11n", 1324u, "Raid", "M11nModule", 0, "Rect", 100f, 100f, 20f, 20f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: false, UsesPlatformIsland: false, UsesMapEffect: false, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false),
            new("m11s", 1325u, "Raid", "M11sLikeModule", 0, "Rect", 100f, 100f, 20f, 20f, 0f, 0, 0f,
                HasSetArenaModifier: true, UsesComplexPolygon: false, UsesPlatformIsland: false, UsesMapEffect: true, HasPointAnchorGoal: false, HasMandatoryPointAnchor: false)
        };
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["m11n"] = false,
            ["m11s"] = sepFeatures.UsesMapEffectInArenaModifier
        };
        Assert.Empty(NavigationAuditCommand.CheckNormalSavageArenaParity(catalog, map));

        const string coupledSource = """
            public sealed class P10sLikeModule : EncounterModule
            {
                private sealed class BorderComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void OnMapEffect(in MapEffectEvent mapEffect)
                    {
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, in bounds);
                    }
                }
            }
            """;

        var coupledFeatures = NavigationAuditCommand.ExtractClassFeatures(
            "P10sLikeModule",
            [new ScriptSource("P10sLike.cs", "P10sLike.cs", coupledSource)]);
        Assert.True(coupledFeatures.UsesMapEffectInArenaModifier);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    [Fact]
    public void OfficialPack_NavigationAudit_EnforcesZeroHighRiskAndBaselineCaps()
    {
        var root = FindRepoRoot();
        var packRoot = Path.Combine(root, "data", "packs", "_official");
        var report = NavigationAuditCommand.AuditPack(packRoot);

        Assert.Empty(report.Errors);
        Assert.Equal(428, report.ScriptGroupsAudited);

        // Zero-tolerance invariants.
        Assert.Equal(0, report.FlowFindingsByCode.GetValueOrDefault("FLOW_TRANSITION_MISSING_DEST_NO_DIRECT"));
        Assert.Equal(0, report.FlowFindingsByCode.GetValueOrDefault("FLOW_TRANSITION_LARGE_DROP_NO_BYPASS"));
        Assert.Equal(0, report.FlowFindingsByCode.GetValueOrDefault("FLOW_DIRECT_MOVE_WITHOUT_BYPASS"));
        Assert.Equal(0, report.ScriptFindingsByCode.GetValueOrDefault("NAV_ARENA_MODIFIER_SINGLE_CAST_RECOVERY"));
        Assert.Equal(0, report.ScriptFindingsByCode.GetValueOrDefault("NAV_TIGHT_POINT_ANCHOR_MISSING_EXACT"));

        // A fixed finding in one duty cannot offset a new finding elsewhere.
        var known = File.ReadAllLines(Path.Combine(root, "test", "AEAssist4.DutyDataGen.Tests",
            "Fixtures", "navigation-findings.txt")).ToHashSet(StringComparer.Ordinal);
        var current = report.ScriptFindings.Select(f =>
                $"{f.Code}|{f.Severity}|{f.DutyKey}|{f.TerritoryId}|{f.ModuleName ?? "-"}|{f.ComponentName ?? "-"}")
            .Concat(report.FlowFindings.Select(f =>
                $"{f.Code}|{f.Severity}|{f.DutyKey}|{f.TerritoryId}|{f.NodeKind}|{f.NodeId}"));
        var regressions = current.Where(finding => !known.Remove(finding)).ToArray();
        if (regressions.Length > 0)
            Assert.Fail("New navigation findings\n" + string.Join('\n', regressions));
        if (known.Count != 0)
            Assert.Fail("Remove resolved navigation findings from the fixture\n" + string.Join('\n', known.Order(StringComparer.Ordinal)));

        // Non-regression baseline caps.
        Assert.True(report.ScriptFindingsByCode.GetValueOrDefault("NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP") <= 3);
        Assert.True(report.ScriptFindingsByCode.GetValueOrDefault("NAV_ISLAND_WITHOUT_AFFORDANCE") <= 7);
        Assert.True(report.ScriptFindingsByCode.GetValueOrDefault("NAV_UNBOUNDED_BOSS_ARENA") <= 6);
        Assert.True(report.ScriptFindingsByCode.GetValueOrDefault("NAV_ARENA_MODIFIER_NEVER_RESTORED_IN_FIGHT") <= 29);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("return;", false)]
    [InlineData("Apply(mapEffect);", true)]
    public void NavigationAuditCommand_RequiresMapEffectHandlerBody(string body, bool active)
    {
        var source = $$"""
            public sealed class SampleModule : EcsEncounterModule
            {
                public override void OnMapEffect(in MapEffectEvent mapEffect) { {{body}} }
                public void Clear() => ClearArenaModifier(10);
            }
            """;
        var features = NavigationAuditCommand.ExtractClassFeatures(
            "SampleModule", [new ScriptSource("Sample.cs", "Sample.cs", source)]);
        Assert.Equal(active, features.UsesMapEffect);
        Assert.Equal(active, features.UsesMapEffectInArenaModifier);
        Assert.Null(features.HandledMapEffectIndices);
    }

    [Fact]
    public void NavigationAuditCommand_ExtractClassFeatures_DetectsArenaObstacleTrackerSiblingComponentsAndHandledIndices()
    {
        const string obstacleTrackerSource = """
            public sealed class D121LikeModule : EcsEncounterModule
            {
                public D121LikeModule() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new ArenaObstacleTracker(this, BaseBounds, DataIds, Cutouts));
                }
            }
            """;

        var trackerFeatures = NavigationAuditCommand.ExtractClassFeatures(
            "D121LikeModule",
            [new ScriptSource("D121Like.cs", "D121Like.cs", obstacleTrackerSource)]);
        Assert.True(trackerFeatures.HasSetArenaModifier);
        Assert.True(trackerFeatures.UsesMapEffect);
        Assert.True(trackerFeatures.UsesMapEffectInArenaModifier);
        Assert.Null(trackerFeatures.HandledMapEffectIndices);

        const string siblingComponentSource = """
            public sealed class M4sLikeModule : EcsEncounterModule
            {
                public M4sLikeModule() : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
                {
                    ActivatePersistentComponent(new StampedingSiblingComponent(this));
                }
            }

            internal sealed class StampedingSiblingComponent(EncounterModule module) : EncounterComponent(module)
            {
                public override void OnMapEffect(in MapEffectEvent mapEffect)
                {
                    if (mapEffect.Index == 0x00 || mapEffect.Index is 0x02 or 0x03)
                        Module.ClearArenaModifier(10);
                }
            }
            """;

        var siblingFeatures = NavigationAuditCommand.ExtractClassFeatures(
            "M4sLikeModule",
            [new ScriptSource("M4sLike.cs", "M4sLike.cs", siblingComponentSource)]);
        Assert.True(siblingFeatures.HasSetArenaModifier);
        Assert.True(siblingFeatures.UsesMapEffect);
        Assert.True(siblingFeatures.UsesMapEffectInArenaModifier);
        Assert.NotNull(siblingFeatures.HandledMapEffectIndices);
        Assert.Equal(new ushort[] { 0, 2, 3 }, siblingFeatures.HandledMapEffectIndices!);

        Assert.True(NavigationAuditCommand.ShouldAuditUnboundedBossArena("masked_carnivale", "Special"));
        Assert.True(NavigationAuditCommand.ShouldAuditUnboundedBossArena("crucible_board1", "Special"));
        Assert.False(NavigationAuditCommand.ShouldAuditUnboundedBossArena("eureka_anemos", "Special"));
        Assert.False(NavigationAuditCommand.ShouldAuditUnboundedBossArena("criticalengagement_1346", "Special"));
        Assert.False(NavigationAuditCommand.ShouldAuditUnboundedBossArena("ba1art", "Special"));
    }
}

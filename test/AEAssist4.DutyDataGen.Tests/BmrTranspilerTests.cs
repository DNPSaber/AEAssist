using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.DutyDataGen.Bmr;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>BMR 转译器 Phase 0 修复、Phase 2 高保真组件与新导出子命令单元测试。</summary>
public sealed class BmrTranspilerTests
{
    private static List<BmrParsedModule> ParseInMemory(params (string FileName, string Source)[] files)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae4_bmr_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            foreach (var (name, src) in files)
            {
                var full = Path.Combine(tempDir, name);
                var parent = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);
                File.WriteAllText(full, src);
            }
            var parser = new BmrAstParser();
            return parser.ParseAllModules(tempDir);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void ForcedMarchMultipliesDurationBySixYalmsPerSecond()
    {
        const string src = """
            namespace BossMod.Test.March;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { ActionMarch = 9001 }
            public enum SID : uint { Fwd = 101, Bwd = 102, Left = 103, Right = 104 }
            sealed class StatusMarch(BossModule m) : Components.StatusDrivenForcedMarch(m, 3f, (uint)SID.Fwd, (uint)SID.Bwd, (uint)SID.Left, (uint)SID.Right);
            sealed class ActMarch(BossModule m) : Components.ActionDrivenForcedMarch(m, (uint)AID.ActionMarch, 2.5f, 90f.Degrees(), 0.5f);
            sealed class TestMarchStates : StateMachineBuilder
            {
                public TestMarchStates(BossModule m) : base(m)
                {
                    TrivialPhase().ActivateOnEnter<StatusMarch>().ActivateOnEnter<ActMarch>();
                }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 200u)]
            public sealed class TestMarch(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        var mods = ParseInMemory(("TestMarch.cs", src));
        Assert.Single(mods);
        var statusEm = mods[0].Components.Single(c => c.ClassName == "StatusMarch").Emissions.Single();
        Assert.Equal("ForcedMarch", statusEm.Kind);
        Assert.Equal(18f, statusEm.Param1, 0.01f);

        var actEm = mods[0].Components.Single(c => c.ClassName == "ActMarch").Emissions.Single();
        Assert.Equal("ForcedMarch", actEm.Kind);
        Assert.Equal(15f, actEm.Param1, 0.01f);

        var (_, code, _, _) = BmrEcsScriptEmitter.EmitDutyScript("test_march", 100u, 200u, mods);
        Assert.Contains("marchDistanceYalms: 18f", code);
        Assert.Contains("marchDistanceYalms: 15f", code);
    }

    [Fact]
    public void StayMoveEmitsExactPerSidPolarityWithoutNameGuessing()
    {
        const string src = """
            namespace BossMod.Test.Stay;
            public enum OID : uint { Boss = 0x1001 }
            public enum SID : uint { StatusA = 3001, StatusB = 3002, StatusC = 3003 }
            sealed class AmbiguousThing(BossModule m) : Components.StayMove(m)
            {
                public override void OnStatusGain(Actor actor, ref ActorStatus status)
                {
                    switch ((SID)status.ID)
                    {
                        case SID.StatusA:
                            PlayerStates[0] = new(Requirement.Stay, status.ExpireAt);
                            break;
                        case SID.StatusB:
                            PlayerStates[0] = new(Requirement.Stay2, status.ExpireAt);
                            break;
                        case SID.StatusC:
                            PlayerStates[0] = new(Requirement.Move, status.ExpireAt);
                            break;
                    }
                }
            }
            sealed class TestStayStates : StateMachineBuilder
            {
                public TestStayStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<AmbiguousThing>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 201u)]
            public sealed class TestStay(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        var mods = ParseInMemory(("TestStay.cs", src));
        var (_, code, _, _) = BmrEcsScriptEmitter.EmitDutyScript("test_stay", 101u, 201u, mods);
        Assert.Contains("b.StayMoveStatus(3001u, StatusFactPolarity.Pyretic);", code);
        Assert.Contains("b.StayMoveStatus(3002u, StatusFactPolarity.NoMovement);", code);
        Assert.Contains("b.StayMoveStatus(3003u, StatusFactPolarity.Freezing);", code);
    }

    [Fact]
    public void DirectionalParryAndThinIceUseCanonicalDefaults()
    {
        const string src = """
            namespace BossMod.Test.Defaults;
            public enum OID : uint { Boss = 0x1001 }
            sealed class ParryComp(BossModule m) : Components.DirectionalParry(m, [(uint)OID.Boss]);
            sealed class IceComp(BossModule m) : Components.ThinIce(m, 14f, stopAtWall: true);
            sealed class TestDefStates : StateMachineBuilder
            {
                public TestDefStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<ParryComp>().ActivateOnEnter<IceComp>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 202u)]
            public sealed class TestDef(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        var mods = ParseInMemory(("TestDef.cs", src));
        var (_, code, _, _) = BmrEcsScriptEmitter.EmitDutyScript("test_def", 102u, 202u, mods);
        Assert.Contains("new DirectionalParryComponent(this, 680u)", code);
        Assert.Contains("new ThinIceComponent(this, 911u, slideDistanceYalms: 14f, stopAtWall: true)", code);
    }

    [Fact]
    public void ResolvesInheritanceAndCrossNamespaceUsings()
    {
        const string p1 = """
            namespace BossMod.Test.P1;
            public enum OID : uint { BossP1 = 0x2DDD, BossP2 = 0x2DDE }
            public enum AID : uint { Slash = 11111 }
            abstract class BaseCone(BossModule m, uint aid) : Components.SimpleAOEs(m, aid, new AOEShapeCone(40f, 30f.Degrees()));
            sealed class ConcreteCone(BossModule m) : BaseCone(m, (uint)AID.Slash);
            public abstract class BaseBoss(WorldState ws, Actor primary) : BossModule(ws, primary, new(-335f, -155f), new ArenaBoundsSquare(29.5f, 45f.Degrees()));
            abstract class BaseStates : StateMachineBuilder
            {
                public BaseStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<ConcreteCone>(); }
            }
            """;

        const string p2 = """
            using BossMod.Test.P1;
            namespace BossMod.Test.P2;
            sealed class ChildBossStates(BossModule m) : BaseStates(m);
            [ModuleInfo(BossModuleInfo.Maturity.Verified, PrimaryActorOID = (uint)OID.BossP2, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 738u)]
            public sealed class ChildBoss(WorldState ws, Actor primary) : BaseBoss(ws, primary);
            """;

        var mods = ParseInMemory(("P1.cs", p1), ("P2.cs", p2));
        Assert.Single(mods);
        var m = mods[0];
        Assert.Equal(0x2DDEu, m.PrimaryActorOid);
        Assert.Equal(BmrArenaKind.Square, m.Arena.Kind);
        Assert.Equal(new Vector2(-335f, -155f), m.Arena.CenterXZ);
        Assert.Equal(29.5f, m.Arena.HalfWidthOrRadius, 0.01f);
        Assert.Equal(MathF.PI * 0.25f, m.Arena.RotationRad, 0.01f);
        Assert.Single(m.Components);
        var em = m.Components[0].Emissions.Single();
        Assert.Equal([11111u], em.ActionIds);
        Assert.Equal("Cone", em.Shape);
    }

    [Fact]
    public void CustomRotatedAndHoledArenasEmitExactWave1Apis()
    {
        var convex = new BmrArenaSpec { Kind = BmrArenaKind.Custom, ArenaResolved = true, CenterResolved = true };
        convex.OuterVertices.AddRange([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]);
        convex.OuterParts.Add([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]);
        Assert.StartsWith("ArenaBoundsSpec.ConvexPolygon(", BmrEcsScriptEmitter.FormatArenaBounds(convex));

        var multiHole = new BmrArenaSpec { Kind = BmrArenaKind.Custom, ArenaResolved = true, CenterResolved = true, HalfWidthOrRadius = 20f, HalfLength = 20f };
        multiHole.Cutouts.Add(new BmrCutoutSpec(false, new Vector2(5, 5), 3f, 0f, 0f));
        multiHole.Cutouts.Add(new BmrCutoutSpec(true, new Vector2(-5, -5), 2f, 4f, 0.5f));
        Assert.StartsWith("ArenaBoundsSpec.CustomMultiDiff(", BmrEcsScriptEmitter.FormatArenaBounds(multiHole));

        var complex = new BmrArenaSpec { Kind = BmrArenaKind.Custom, ArenaResolved = true, CenterResolved = true };
        complex.OuterParts.Add([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]);
        complex.HolePolygons.Add([new(2, 2), new(4, 2), new(4, 4), new(2, 4)]);
        Assert.StartsWith("ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(", BmrEcsScriptEmitter.FormatArenaBounds(complex));

        var fallbackCustom = new BmrArenaSpec { Kind = BmrArenaKind.Custom, ArenaResolved = true, CenterResolved = true, HalfWidthOrRadius = 15f, HalfLength = 25f };
        Assert.StartsWith("ArenaBoundsSpec.Rect(", BmrEcsScriptEmitter.FormatArenaBounds(fallbackCustom));
    }

    [Fact]
    public void OnMapEffectDynamicArenaAndPhase2ComponentsEmitCleanly()
    {
        const string src = """
            namespace BossMod.Test.Phase2;
            public enum OID : uint { Boss = 0x1001, BadAdd = 0x1002 }
            public enum AID : uint { Cleave1 = 10, Exa1 = 11, Exa2 = 12, Chase1 = 13, Chase2 = 14, Weak1 = 15, Kb1 = 16, Wc1 = 17, StackA = 18, SpreadA = 19, VoidA = 20, VoidB = 21 }
            public enum IconID : uint { StackI = 100, SpreadI = 101, Bait1 = 102, Bait2 = 103, Together = 104 }
            public enum TetherID : uint { ChainT = 200 }
            sealed class MyCleave(BossModule m) : Components.Cleave(m, (uint)AID.Cleave1, new AOEShapeCone(15f, 45f.Degrees()));
            sealed class MyPausedCleave(BossModule m) : Components.Cleave(m, (uint)AID.Cleave1, new AOEShapeCone(12f, 45f.Degrees()), activeWhileCasting: false);
            sealed class MyExa(BossModule m) : Components.SimpleExaflare(m, new AOEShapeCircle(6f), (uint)AID.Exa1, (uint)AID.Exa2, 8f, 1.5f, 5, 2, true);
            sealed class MyChase(BossModule m) : Components.StandardChasingAOEs(m, new AOEShapeCircle(5f), (uint)AID.Chase1, (uint)AID.Chase2, 4f, 1.2f, 4);
            sealed class MyWeak(BossModule m) : Components.CastWeakpoint(m, (uint)AID.Weak1, new AOEShapeCircle(30f), 0u, 999u, 0u, 0u);
            sealed class MyKb(BossModule m) : Components.SimpleKnockbacks(m, (uint)AID.Kb1, 12f, false, 4, null, Kind.AwayFromOrigin, 2f, false, true, false);
            sealed class MyWc(BossModule m) : Components.GenericWildCharge(m, 3f, (uint)AID.Wc1, 40f);
            sealed class MyPointless(BossModule m) : Components.AddsPointless(m, (uint)OID.BadAdd);
            sealed class MyBaitMulti(BossModule m) : Components.BaitAwayIconMulti(m, new AOEShapeCircle(5f), [(uint)IconID.Bait1, (uint)IconID.Bait2], [(uint)AID.VoidA]);
            sealed class MyTogether(BossModule m) : Components.StackTogether(m, (uint)IconID.Together, 5f, 4f);
            sealed class MyChain(BossModule m) : Components.Chains(m, (uint)TetherID.ChainT, 0u, 15f, spreadChains: false);
            sealed class MyArenaChange(BossModule m) : BossComponent(m)
            {
                public override void OnMapEffect(byte index, uint state)
                {
                    switch (index)
                    {
                        case 3:
                            if (state == 0x00020001)
                                Arena.Bounds = new ArenaBoundsCircle(15f);
                            break;
                    }
                }
            }
            sealed class TestP2States : StateMachineBuilder
            {
                public TestP2States(BossModule m) : base(m)
                {
                    TrivialPhase()
                        .ActivateOnEnter<MyCleave>()
                        .ActivateOnEnter<MyPausedCleave>()
                        .ActivateOnEnter<MyExa>()
                        .ActivateOnEnter<MyChase>()
                        .ActivateOnEnter<MyWeak>()
                        .ActivateOnEnter<MyKb>()
                        .ActivateOnEnter<MyWc>()
                        .ActivateOnEnter<MyPointless>()
                        .ActivateOnEnter<MyBaitMulti>()
                        .ActivateOnEnter<MyTogether>()
                        .ActivateOnEnter<MyChain>()
                        .ActivateOnEnter<MyArenaChange>();
                }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 203u)]
            public sealed class TestP2(WorldState ws, Actor primary) : BossModule(ws, primary, new(100f, 100f), new ArenaBoundsCircle(20f));
            """;

        var mods = ParseInMemory(("TestP2.cs", src));
        var (_, code, _, _) = BmrEcsScriptEmitter.EmitDutyScript("test_p2", 103u, 203u, mods);

        Assert.Contains("b.MapEffect(3, 0x20001u,", code);
        Assert.Contains(".SetArenaModifier(1, 10, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 15f));", code);
        Assert.Contains("new CleaveComponent(this, 10u, HazardShape.Cone, 15f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false)", code);
        Assert.Contains("new CleaveComponent(this, 10u, HazardShape.Cone, 12f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false, activeWhileCasting: false)", code);
        Assert.DoesNotContain("b.SimpleAoe(10u,", code);
        Assert.Contains("new ExaflareComponent(this, 11u, 12u,", code);
        Assert.Contains("new ChasingAoeComponent(this, 13u, 14u,", code);
        Assert.Contains("forwardOffsetRad: 3.142f", code);
        Assert.Contains("stopAtWall: true", code);
        Assert.Contains("minDistanceYalms: 2f", code);
        Assert.Contains("new WildChargeComponent(this, 17u, 3f, lengthYalms: 40f", code);
        Assert.Contains("kind: PriorityTargetKind.Forbidden", code);
        Assert.Contains("iconIds: [0x66u, 0x67u]", code);
        Assert.Contains("new StackTogetherComponent(this, 104u,", code);
        Assert.Contains("spreadChains: false", code);
    }

    [Fact]
    public void PreserveHandAuthoredDetectsCustomMarkers()
    {
        Assert.True(BmrTranspilerCommand.IsHandAuthoredScriptContent("sealed class Custom : EncounterComponent {}"));
        Assert.True(BmrTranspilerCommand.IsHandAuthoredScriptContent("new PlatformIslandSpec()"));
        Assert.True(BmrTranspilerCommand.IsHandAuthoredScriptContent("new AffordanceSpec()"));
        Assert.True(BmrTranspilerCommand.IsHandAuthoredScriptContent("b.On(MechEventKind.MapEffect, 1).SetArenaModifier("));
        Assert.False(BmrTranspilerCommand.IsHandAuthoredScriptContent("b.SimpleAoe(123u, HazardShape.Circle, 5f);"));
    }

    [Fact]
    public void AuditFlagsInertDeclarationsAndEmptyStages()
    {
        const string bmr = """
            namespace BossMod.Test.Inert;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { Boom = 55555 }
            sealed class BoomAoe(BossModule m) : Components.SimpleAOEs(m, (uint)AID.Boom, 8f);
            sealed class TestInertStates : StateMachineBuilder
            {
                public TestInertStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<BoomAoe>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 204u)]
            public sealed class TestInert(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4Inert = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EcsEncounterModule
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f)) { }
                public override string DutyKey => "synth_inert";
                public override uint TerritoryId => 999u;
                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.Action(55555u, 42, HazardShape.Circle, 8f);
                    b.Status(999u, 43, polarity: StatusFactPolarity.None);
                }
            }
            """;

        var bmrFacts = BmrFactExtractor.ExtractFromSources([("TestInert.cs", bmr)], "synth_inert", 999u, 204u);
        var ae4Stages = Ae4FactExtractor.ExtractFromSources([("SynthEncounterScript.cs", ae4Inert)], "synth_inert", 999u);
        var report = new AuditReport();
        BmrFactAuditor.AuditDuty("synth_inert", 999u, 204u, bmrFacts, ae4Stages, report);
        Assert.Contains(report.Findings, f => f.RuleCode == "P1_INERT_BLUEPRINT_DECLARATION");
    }

    [Fact]
    public void AllGroupTypesAndExportersWorkEndToEndOnTempFixture()
    {
        var root = Path.Combine(Path.GetTempPath(), $"ae4_bmr_e2e_{Guid.NewGuid():N}");
        var bmrDir = Path.Combine(root, "bmr");
        var dataDir = Path.Combine(root, "data");
        var tlDir = Path.Combine(root, "timelines");
        try
        {
            var modDir = Path.Combine(bmrDir, "BossMod", "Modules", "Dawntrail", "Hunt");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "SampleHunt.cs"), """
                namespace BossMod.Dawntrail.Hunt.Sample;
                public enum OID : uint { Boss = 0x4444 }
                public enum AID : uint { Slam = 40001 }
                sealed class SlamAoe(BossModule m) : Components.SimpleAOEs(m, (uint)AID.Slam, 10f);
                sealed class SampleHuntStates : StateMachineBuilder
                {
                    public SampleHuntStates(BossModule m) : base(m)
                    {
                        DeathPhase(0, p => { Cast(p, AID.Slam, 5f, 3f, "Raidwide").SetHint(StateMachine.StateHint.Raidwide); })
                            .ActivateOnEnter<SlamAoe>();
                    }
                }
                [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.Hunt, GroupID = (uint)BossModuleInfo.HuntRank.B)]
                public sealed class SampleHunt(WorldState ws, Actor primary) : SimpleBossModule(ws, primary);
                """);

            var ddDir = Path.Combine(bmrDir, "BossMod", "Modules", "Global", "DeepDungeon");
            Directory.CreateDirectory(ddDir);
            File.WriteAllText(Path.Combine(ddDir, "TrapData.cs"), """
                namespace BossMod.Global.DeepDungeon;
                public static class GeneratedTrapData {
                    public static readonly Dictionary<uint, WPos[]> Traps = new() { { 1099, [new(1.5f, -2.5f)] } };
                }
                """);
            File.WriteAllText(Path.Combine(ddDir, "LoadedFloors.cs"), """
                namespace BossMod.Global.DeepDungeon;
                public static class LoadedFloors {
                    public static readonly Dictionary<string, Floor<Wall>> Walls = new() {
                        ["1.1"] = new(1, 0, new Tileset<Wall>([new(new(new(10f, 20f), 0.25f))]))
                    };
                }
                """);
            File.WriteAllText(Path.Combine(ddDir, "EOFloorModule.cs"), """
                namespace BossMod.Global.DeepDungeon;
                public enum AID : uint { TerrorTouch = 32389, DragonVoice = 32444, StoneGaze = 32667 }
                public sealed class EOFloorModule {
                    void OnCastStarted(uint id) {
                        switch (id) {
                            case (uint)AID.TerrorTouch: Interrupts.Add(null); break;
                            case (uint)AID.DragonVoice: AddDonut(null, 6f, 24f); break;
                            case (uint)AID.StoneGaze: AddGaze(null); break;
                        }
                    }
                }
                """);

            var rpDir = Path.Combine(bmrDir, "BossMod", "Automation", "Actions", "Definitions");
            Directory.CreateDirectory(rpDir);
            File.WriteAllText(Path.Combine(rpDir, "Roleplay.cs"), """
                namespace BossMod.Roleplay;
                public enum AID : uint { Pummel = 6273 }
                public enum SID : uint { Trans = 100 }
                """);

            Directory.CreateDirectory(Path.Combine(dataDir, "global", "duties"));
            File.WriteAllText(Path.Combine(dataDir, "global", "duties", "metadata.json"),
                JsonSerializer.Serialize(new DutiesMetadataDocument(), MechanicsJsonContext.Default.DutiesMetadataDocument));

            var owSummary = BmrOverworldImporter.ExportOverworld(bmrDir, dataDir);
            Assert.Equal(1, owSummary.HuntCount);
            Assert.Equal(1, owSummary.RegistryEntries);
            var owJson = File.ReadAllText(Path.Combine(dataDir, "global", "overworld", "overworld.json"));
            var owDoc = JsonSerializer.Deserialize(owJson, MechanicsJsonContext.Default.OverworldRegistryDocument);
            Assert.NotNull(owDoc);
            Assert.Single(owDoc!.Entries);
            Assert.Equal(0x4444u, owDoc.Entries[0].DataId);

            var tlSummary = BmrTimelineExporter.ExportTimelines(bmrDir, tlDir);
            Assert.Equal(1, tlSummary.TimelineCount);
            Assert.Equal(1, tlSummary.ValidatedCount);
            Assert.Equal(0, tlSummary.InvalidCount);
            Assert.True(File.Exists(Path.Combine(tlDir, "README.md")));

            var exSummary = BmrExtrasExporter.ExportExtras(bmrDir, dataDir);
            Assert.Equal(3, exSummary.TrashCasts);
            Assert.Equal(1, exSummary.TrapCoords);
            Assert.Equal(1, exSummary.FloorSets);
            Assert.Equal(1, exSummary.RoleplayAids);
            Assert.Equal(1, exSummary.RoleplaySids);

            using var trashDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dataDir, "global", "deepdungeon", "trash-casts.json")));
            var castsArr = trashDoc.RootElement.GetProperty("casts").EnumerateArray().ToList();
            var terror = castsArr.Single(e => e.GetProperty("actionId").GetUInt32() == 32389u);
            Assert.True(terror.GetProperty("requiresInterrupt").GetBoolean());
            var donut = castsArr.Single(e => e.GetProperty("actionId").GetUInt32() == 32444u);
            Assert.True(donut.GetProperty("isDonut").GetBoolean());
            Assert.Equal(6f, donut.GetProperty("innerRadiusYalms").GetSingle());
            Assert.Equal(24f, donut.GetProperty("outerRadiusYalms").GetSingle());
            var gaze = castsArr.Single(e => e.GetProperty("actionId").GetUInt32() == 32667u);
            Assert.True(gaze.GetProperty("isGaze").GetBoolean());
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void ParentNamespaceLayoutsResolveCircleAndRotatedCutouts()
    {
        const string layoutsSrc = """
            namespace BossMod.Global.MaskedCarnivale;
            public static class Layouts
            {
                public static readonly ArenaBoundsCircle CircleSmall = new(16.01379f);
                public static readonly ArenaBoundsCircle CircleBig = new(24.5f);
                public static readonly ArenaBoundsCustom LayoutBigQuad = new([new Polygon(new(100f, 100f), 25f, 40)], [new Square(new(100f, 100f), 4.9f, 45f.Degrees())]);
                public static readonly ArenaBoundsCustom Layout4Quads = new([new Polygon(new(100f, 100f), 25f, 40)], [new Square(new(90f, 90f), 1.9f, 45f.Degrees()), new Square(new(110f, 90f), 1.9f, 45f.Degrees()), new Square(new(90f, 110f), 1.9f, 45f.Degrees()), new Square(new(110f, 110f), 1.9f, 45f.Degrees())]);
                public static readonly ArenaBoundsCustom LayoutUnrotatedHole = new([new Polygon(new(100f, 100f), 25f, 40)], [new Circle(new(100f, 100f), 5f)]);
            }
            """;

        const string stage15Src = """
            namespace BossMod.Global.MaskedCarnivale.Stage15;
            public enum OID : uint { Boss = 0x26F9 }
            sealed class Stage15States : StateMachineBuilder { public Stage15States(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.MaskedCarnivale, GroupID = 610u)]
            public sealed class Stage15(WorldState ws, Actor primary) : BossModule(ws, primary, new(100f, 100f), Layouts.CircleSmall);
            """;

        const string stageBigQuadSrc = """
            namespace BossMod.Global.MaskedCarnivale.Stage06Act1;
            public enum OID : uint { Boss = 0x2701 }
            sealed class Stage06Act1States : StateMachineBuilder { public Stage06Act1States(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.MaskedCarnivale, GroupID = 610u)]
            public sealed class Stage06Act1(WorldState ws, Actor primary) : BossModule(ws, primary, new(100f, 100f), Layouts.LayoutBigQuad);
            """;

        const string stage4QuadsSrc = """
            namespace BossMod.Global.MaskedCarnivale.Stage07Act2;
            public enum OID : uint { Boss = 0x2702 }
            sealed class Stage07Act2States : StateMachineBuilder { public Stage07Act2States(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.MaskedCarnivale, GroupID = 610u)]
            public sealed class Stage07Act2(WorldState ws, Actor primary) : BossModule(ws, primary, new(100f, 100f), Layouts.Layout4Quads);
            """;

        const string stageUnrotatedSrc = """
            namespace BossMod.Global.MaskedCarnivale.StageUnrotated;
            public enum OID : uint { Boss = 0x2703 }
            sealed class StageUnrotatedStates : StateMachineBuilder { public StageUnrotatedStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.MaskedCarnivale, GroupID = 610u)]
            public sealed class StageUnrotated(WorldState ws, Actor primary) : BossModule(ws, primary, new(100f, 100f), Layouts.LayoutUnrotatedHole);
            """;

        var mods = ParseInMemory(
            ("Global/MaskedCarnivale/Layouts.cs", layoutsSrc),
            ("Global/MaskedCarnivale/Stage15/Stage15.cs", stage15Src),
            ("Global/MaskedCarnivale/Stage06Act1/Stage06Act1.cs", stageBigQuadSrc),
            ("Global/MaskedCarnivale/Stage07Act2/Stage07Act2.cs", stage4QuadsSrc),
            ("Global/MaskedCarnivale/StageUnrotated/StageUnrotated.cs", stageUnrotatedSrc));

        Assert.Equal(4, mods.Count);

        var s15 = mods.Single(m => m.ClassName == "Stage15");
        Assert.True(s15.Arena.ArenaResolved);
        Assert.Equal(BmrArenaKind.Circle, s15.Arena.Kind);
        Assert.Equal("ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 16.014f)", BmrEcsScriptEmitter.FormatArenaBounds(s15.Arena));

        var bigQuad = mods.Single(m => m.ClassName == "Stage06Act1");
        Assert.True(bigQuad.Arena.ArenaResolved);
        Assert.Equal(BmrArenaKind.Circle, bigQuad.Arena.Kind);
        Assert.Single(bigQuad.Arena.Cutouts);
        var bigQuadCode = BmrEcsScriptEmitter.FormatArenaBounds(bigQuad.Arena);
        Assert.Equal(
            "ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [ArenaCutout.Rect(new Vector2(100f, 100f), 4.9f, 4.9f, 0.785f)], 0f)",
            bigQuadCode);

        var fourQuads = mods.Single(m => m.ClassName == "Stage07Act2");
        Assert.True(fourQuads.Arena.ArenaResolved);
        Assert.Equal(4, fourQuads.Arena.Cutouts.Count);
        var fourQuadsCode = BmrEcsScriptEmitter.FormatArenaBounds(fourQuads.Arena);
        Assert.StartsWith("ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 25f, 0f, [", fourQuadsCode);
        Assert.Contains("ArenaCutout.Rect(new Vector2(90f, 90f), 1.9f, 1.9f, 0.785f)", fourQuadsCode);
        Assert.Contains("ArenaCutout.Rect(new Vector2(110f, 110f), 1.9f, 1.9f, 0.785f)", fourQuadsCode);

        var unrotated = mods.Single(m => m.ClassName == "StageUnrotated");
        Assert.True(unrotated.Arena.ArenaResolved);
        Assert.Single(unrotated.Arena.Cutouts);
        Assert.Equal(
            "ArenaBoundsSpec.CustomDiff(new Vector2(100f, 100f), 25f, 0f, new Vector2(100f, 100f), 5f, 0f)",
            BmrEcsScriptEmitter.FormatArenaBounds(unrotated.Arena));

        // BmrFactExtractor must also resolve parent-namespace layouts via BuildEffectiveScope.
        var facts = BmrFactExtractor.ExtractFromSources(
            [("Layouts.cs", layoutsSrc), ("Stage15.cs", stage15Src), ("Stage06Act1.cs", stageBigQuadSrc)],
            "masked_carnivale",
            796u,
            610u);
        var s15Fact = facts.Single(f => f.BossClassName == "Stage15");
        Assert.True(s15Fact.Arena.ArenaResolved);
        Assert.Equal(16.01379f, s15Fact.Arena.HalfWidthOrRadius, 3);
        var bigQuadFact = facts.Single(f => f.BossClassName == "Stage06Act1");
        Assert.True(bigQuadFact.Arena.ArenaResolved);
        Assert.Equal(BmrArenaKind.Circle, bigQuadFact.Arena.Kind);
    }
}

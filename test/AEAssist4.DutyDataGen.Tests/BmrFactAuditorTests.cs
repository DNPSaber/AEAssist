using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using AEAssist4.DutyDataGen.Bmr;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>Layer 1 BMR 规范化事实对比器（audit-bmr）单元测试，全部使用内存合成源码片段。</summary>
public sealed class BmrFactAuditorTests
{
    private static AuditReport RunSyntheticAudit(string bmrSource, string ae4Source, string dutyKey = "synth_duty")
    {
        var bmrFacts = BmrFactExtractor.ExtractFromSources([("Synth.cs", bmrSource)], dutyKey, 999u, 100u);
        var ae4Stages = Ae4FactExtractor.ExtractFromSources([("SynthEncounterScript.cs", ae4Source)], dutyKey, 999u);
        var report = new AuditReport();
        BmrFactAuditor.AuditDuty(dutyKey, 999u, 100u, bmrFacts, ae4Stages, report);
        return report;
    }

    [Fact]
    public void ArenaFallbackZeroFlagsSimpleBossModuleAndRealOffsetCenter()
    {
        const string bmrSimple = """
            namespace BossMod.Test.Simple;
            public enum OID : uint { Boss = 0x1001 }
            sealed class SimpleStates : StateMachineBuilder { public SimpleStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestSimple(WorldState ws, Actor primary) : SimpleBossModule(ws, primary);
            """;

        const string ae4Default20 = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f)) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        const string ae4Unbounded = """
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Unbounded()) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var badSimple = RunSyntheticAudit(bmrSimple, ae4Default20);
        Assert.Contains(badSimple.Findings, f => f.RuleCode == "P0_ARENA_FALLBACK_ZERO");

        var goodSimple = RunSyntheticAudit(bmrSimple, ae4Unbounded);
        Assert.DoesNotContain(goodSimple.Findings, f => f.RuleCode is "P0_ARENA_FALLBACK_ZERO" or "P0_ARENA_CENTER_MISMATCH");

        const string bmrReal = """
            namespace BossMod.Test.Real;
            public enum OID : uint { Boss = 0x1002 }
            sealed class RealStates : StateMachineBuilder { public RealStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestReal(WorldState ws, Actor primary) : BossModule(ws, primary, new WPos(100f, -200f).Quantized(), new ArenaBoundsCircle(25f));
            """;

        var badReal = RunSyntheticAudit(bmrReal, ae4Default20);
        Assert.Contains(badReal.Findings, f => f.RuleCode == "P0_ARENA_FALLBACK_ZERO");
    }

    [Fact]
    public void DonutSectorParamSwapFlagsSwappedAndPassesCanonicalOrder()
    {
        const string bmr = """
            namespace BossMod.Test.Donut;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { ArcSlash = 12345 }
            sealed class ArcSlash(BossModule m) : Components.SimpleAOEs(m, (uint)AID.ArcSlash, new AOEShapeDonutSector(8f, 20f, 135f.Degrees()));
            sealed class TestDonutStates : StateMachineBuilder
            {
                public TestDonutStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<ArcSlash>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestDonut(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4Swapped = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 12345u, HazardShape.DonutSector, 20f, 2.356f, 8f, AoeOriginSource.CastLocation));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        const string ae4Canonical = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 12345u, HazardShape.DonutSector, 20f, 8f, 2.356f, AoeOriginSource.CastLocation));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var swapped = RunSyntheticAudit(bmr, ae4Swapped);
        Assert.Contains(swapped.Findings, f => f.RuleCode == "P0_DONUT_SECTOR_PARAM_SWAP");

        var canonical = RunSyntheticAudit(bmr, ae4Canonical);
        Assert.DoesNotContain(canonical.Findings, f => f.RuleCode is "P0_DONUT_SECTOR_PARAM_SWAP" or "P0_AOE_PARAM_MISMATCH" or "P0_AOE_SHAPE_MISMATCH");
    }

    [Fact]
    public void AoeShapeMismatchFlagsCircleVsCone()
    {
        const string bmr = """
            namespace BossMod.Test.Shape;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { Breath = 20001 }
            sealed class Breath(BossModule m) : Components.SimpleAOEs(m, (uint)AID.Breath, new AOEShapeCone(40f, 30f.Degrees()));
            sealed class TestShapeStates : StateMachineBuilder
            {
                public TestShapeStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<Breath>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestShape(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4WrongShape = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 20001u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var report = RunSyntheticAudit(bmr, ae4WrongShape);
        Assert.Contains(report.Findings, f => f.RuleCode == "P0_AOE_SHAPE_MISMATCH");
    }

    [Fact]
    public void KinematicsStatusMismatchFlagsShiftedForcedMarchAndWrongStayMoveSlot()
    {
        const string bmr = """
            namespace BossMod.Test.Kin;
            public enum OID : uint { Boss = 0x1001 }
            public enum SID : uint
            {
                Fwd = 1001,
                Bwd = 1002,
                Left = 1003,
                Right = 1004,
                Accel = 2001
            }
            sealed class March(BossModule m) : Components.StatusDrivenForcedMarch(m, 3f, (uint)SID.Fwd, (uint)SID.Bwd, (uint)SID.Left, (uint)SID.Right);
            sealed class Freeze(BossModule m) : Components.StayMove(m)
            {
                public override void OnStatusGain(Actor actor, ref ActorStatus status)
                {
                    if (status.ID == (uint)SID.Accel)
                        PlayerStates[0] = new(Requirement.Stay2, status.ExpireAt);
                }
            }
            sealed class TestKinStates : StateMachineBuilder
            {
                public TestKinStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<March>().ActivateOnEnter<Freeze>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestKin(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4Wrong = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new ForcedMarchComponent(this, 1002u, backwardStatusId: 1003u, leftStatusId: 1004u, rightStatusId: 0u));
                    ActivatePersistentComponent(new StayMoveComponent(this, pyreticStatusId: 2001u));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var report = RunSyntheticAudit(bmr, ae4Wrong);
        var kinFindings = report.Findings.Where(f => f.RuleCode == "P0_KINEMATICS_STATUS_MISMATCH").ToList();
        Assert.Equal(2, kinFindings.Count);
        Assert.Contains(kinFindings, f => f.Message.Contains("ForcedMarch", StringComparison.Ordinal));
        Assert.Contains(kinFindings, f => f.Message.Contains("StayMove", StringComparison.Ordinal));
    }

    [Fact]
    public void AoeOriginSourceMismatchFlagsSourceActorAndPassesCastLocation()
    {
        const string bmr = """
            namespace BossMod.Test.Origin;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { Puddle = 30001 }
            sealed class Puddle(BossModule m) : Components.SimpleAOEs(m, (uint)AID.Puddle, 8f);
            sealed class TestOriginStates : StateMachineBuilder
            {
                public TestOriginStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<Puddle>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestOrigin(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4SourceActor = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 30001u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        const string ae4CastLocation = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 30001u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var bad = RunSyntheticAudit(bmr, ae4SourceActor);
        Assert.Contains(bad.Findings, f => f.RuleCode == "P1_AOE_ORIGIN_SOURCE_MISMATCH");

        var good = RunSyntheticAudit(bmr, ae4CastLocation);
        Assert.DoesNotContain(good.Findings, f => f.RuleCode == "P1_AOE_ORIGIN_SOURCE_MISMATCH");
    }

    [Fact]
    public void MissingActionIdFlagsAbsentAidButAllowsCustomComponentConstReference()
    {
        const string bmr = """
            namespace BossMod.Test.Aid;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { Beam = 40001, AutoAttack = 9999 }
            sealed class Beam(BossModule m) : Components.SimpleAOEs(m, (uint)AID.Beam, 6f);
            sealed class TestAidStates : StateMachineBuilder
            {
                public TestAidStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<Beam>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestAid(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4Missing = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f)) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        const string ae4CustomConst = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                private const uint BeamAid = 40001u;
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
                {
                    ActivatePersistentComponent(new CustomBeamComponent(this));
                }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
                private sealed class CustomBeamComponent : EncounterComponent
                {
                    public CustomBeamComponent(EncounterModule m) : base(m) { _ = BeamAid; }
                }
            }
            """;

        var missing = RunSyntheticAudit(bmr, ae4Missing);
        Assert.Contains(missing.Findings, f => f.RuleCode == "P1_MISSING_ACTION_ID" && f.BmrValue == "40001");
        Assert.DoesNotContain(missing.Findings, f => f.RuleCode == "P1_MISSING_ACTION_ID" && f.BmrValue == "9999");

        var covered = RunSyntheticAudit(bmr, ae4CustomConst);
        Assert.DoesNotContain(covered.Findings, f => f.RuleCode == "P1_MISSING_ACTION_ID");
    }

    [Fact]
    public void MissingSecondaryBossOidFlagsUnregisteredBoss()
    {
        const string bmr = """
            namespace BossMod.Test.Duo;
            public enum OID : uint { Boss = 0x1001, Partner = 0x1002, Helper = 0x233C }
            sealed class TestDuoStates : StateMachineBuilder
            {
                public TestDuoStates(BossModule m) : base(m)
                {
                    TrivialPhase().Raw.Update = () => m.PrimaryActor.IsDeadOrDestroyed && m.Enemies((uint)OID.Partner).All(e => e.IsDeadOrDestroyed);
                }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestDuo(WorldState ws, Actor primary) : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        const string ae4MissingSecondary = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : MultiBossEncounterScript
            {
                public override string DutyKey => "synth_duty";
                public override uint TerritoryId => 999u;
                public SynthEncounterScript()
                {
                    RegisterBoss(new TestDuoModule(), [0x1001u]);
                }
                private sealed class TestDuoModule : EncounterModule
                {
                    public TestDuoModule() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f)) { }
                }
            }
            """;

        var report = RunSyntheticAudit(bmr, ae4MissingSecondary);
        Assert.Contains(report.Findings, f => f.RuleCode == "P1_MISSING_SECONDARY_BOSS_OID" && f.BmrValue == "0x1002");
    }

    [Fact]
    public void BmrScriptEmitterFixesSimpleAoeOriginSource()
    {
        var mod = new BmrParsedModule
        {
            ClassName = "TestBoss",
            RelativePath = "Test/TestBoss.cs",
            PrimaryActorOid = 0x1001u,
            Arena = new BmrArenaSpec { Kind = BmrArenaKind.Circle, CenterXZ = System.Numerics.Vector2.Zero, HalfWidthOrRadius = 20f, ArenaResolved = true, CenterResolved = true },
            Components =
            {
                new BmrComponentSpec
                {
                    ClassName = "Puddle",
                    Emissions =
                    {
                        new BmrEmission { Kind = "SimpleAoe", ActionIds = [100u], Shape = "Circle", Param1 = 6f, Flag1 = false },
                        new BmrEmission { Kind = "SimpleAoe", ActionIds = [101u], Shape = "Rect", Param1 = 20f, Param2 = 3f, Flag1 = true }
                    }
                }
            }
        };

        var (_, code, _, _) = BmrScriptEmitter.EmitDutyScript("test_duty", 999u, 100u, [mod]);
        Assert.Contains("100u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false", code);
        Assert.Contains("101u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: true", code);
    }

    [Fact]
    public void BmrAstParserResolvesStaticPropertyAndDonutSectorCanonicalOrder()
    {
        const string bmr = """
            namespace BossMod.Test.Props;
            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint { Sector = 50001 }
            sealed class Sector(BossModule m) : Components.SimpleAOEs(m, (uint)AID.Sector, new AOEShapeDonutSector(8f, 20f, Angle.FromDegrees(135f)));
            sealed class TestPropsStates : StateMachineBuilder
            {
                public TestPropsStates(BossModule m) : base(m) { TrivialPhase().ActivateOnEnter<Sector>(); }
            }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestProps(WorldState ws, Actor primary) : BossModule(ws, primary, DefaultCenter + new WDir(10f, -5f), DefaultBounds)
            {
                public static WPos DefaultCenter => new(100f, 200f);
                public static ArenaBounds DefaultBounds { get; } = new ArenaBoundsCircle(25f);
            }
            """;

        var facts = BmrFactExtractor.ExtractFromSources([("TestProps.cs", bmr)], "test_props", 999u, 100u);
        var f = Assert.Single(facts);
        Assert.True(f.Arena.ArenaResolved);
        Assert.True(f.Arena.CenterResolved);
        Assert.Equal(110f, f.Arena.CenterXZ.X, 2);
        Assert.Equal(195f, f.Arena.CenterXZ.Y, 2);
        Assert.Equal(25f, f.Arena.HalfWidthOrRadius, 2);

        var aoe = Assert.Single(f.AoeFacts);
        Assert.Equal("DonutSector", aoe.Shape);
        Assert.Equal(20f, aoe.Param1, 2);
        Assert.Equal(8f, aoe.Param2, 2);
        Assert.Equal(135f * MathF.PI / 180f, aoe.Param3, 2);
    }

    [Fact]
    public void TargetTypedArenaBoundsCustomResolvesOuterPolygon()
    {
        const string bmr = """
            namespace BossMod.Test.TargetTyped;
            public enum OID : uint { Boss = 0x1001 }
            sealed class TargetTypedStates : StateMachineBuilder { public TargetTypedStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestTargetTyped(WorldState ws, Actor primary) : BossModule(ws, primary, arena.Center, arena)
            {
                private static readonly ArenaBoundsCustom arena = new([new Polygon(new(-300f, -220f), 24.65f, 48)], [new Rectangle(new(-300f, -245f), 20f, 1.25f)]);
            }
            """;

        var facts = BmrFactExtractor.ExtractFromSources([("TestTargetTyped.cs", bmr)], "test_target_typed", 999u, 100u);
        var f = Assert.Single(facts);
        Assert.True(f.Arena.ArenaResolved);
        Assert.True(f.Arena.CenterResolved);
        Assert.Equal(BmrArenaKind.Circle, f.Arena.Kind);
        Assert.Equal(-300f, f.Arena.CenterXZ.X, 2);
        Assert.Equal(-220f, f.Arena.CenterXZ.Y, 2);
        Assert.Equal(24.65f, f.Arena.HalfWidthOrRadius, 2);

        const string ae4Default20 = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f)) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var report = RunSyntheticAudit(bmr, ae4Default20);
        Assert.Contains(report.Findings, x => x.RuleCode == "P0_ARENA_FALLBACK_ZERO");
    }

    [Fact]
    public void PolygonCustomAndWPosArrayExtractBoundingBoxWithoutShapeSizeFalseAlarm()
    {
        const string bmrVertices = """
            namespace BossMod.Test.Poly;
            public enum OID : uint { Boss = 0x1001 }
            sealed class PolyStates : StateMachineBuilder { public PolyStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestPoly(WorldState ws, Actor primary) : BossModule(ws, primary, arena.Center, arena)
            {
                private static readonly WPos[] vertices = [new(100f, 200f), new(140f, 200f), new(140f, 260f), new(100f, 260f)];
                private static readonly ArenaBoundsCustom arena = new([new PolygonCustom(vertices)]);
            }
            """;

        var f1 = Assert.Single(BmrFactExtractor.ExtractFromSources([("TestPoly.cs", bmrVertices)], "test_poly", 999u, 100u));
        Assert.True(f1.Arena.ArenaResolved);
        Assert.True(f1.Arena.CenterResolved);
        Assert.Equal(BmrArenaKind.Custom, f1.Arena.Kind);
        Assert.Equal(120f, f1.Arena.CenterXZ.X, 2);
        Assert.Equal(230f, f1.Arena.CenterXZ.Y, 2);
        Assert.Equal(20f, f1.Arena.HalfWidthOrRadius, 2);
        Assert.Equal(30f, f1.Arena.HalfLength, 2);

        const string bmrShapeArray = """
            namespace BossMod.Test.PolyArr;
            public enum OID : uint { Boss = 0x1001 }
            sealed class PolyArrStates : StateMachineBuilder { public PolyArrStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestPolyArr(WorldState ws, Actor primary) : BossModule(ws, primary, arena.Center, arena)
            {
                private static readonly PolygonCustom[] shape = [new([new(60f, -80f), new(100f, -80f), new(100f, -20f), new(60f, -20f)])];
                public static readonly ArenaBoundsCustom arena = new(shape);
            }
            """;

        var f2 = Assert.Single(BmrFactExtractor.ExtractFromSources([("TestPolyArr.cs", bmrShapeArray)], "test_poly_arr", 999u, 100u));
        Assert.True(f2.Arena.ArenaResolved);
        Assert.True(f2.Arena.CenterResolved);
        Assert.Equal(BmrArenaKind.Custom, f2.Arena.Kind);
        Assert.Equal(80f, f2.Arena.CenterXZ.X, 2);
        Assert.Equal(-50f, f2.Arena.CenterXZ.Y, 2);
        Assert.Equal(20f, f2.Arena.HalfWidthOrRadius, 2);
        Assert.Equal(30f, f2.Arena.HalfLength, 2);

        const string ae4SameCenterDiffSize = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(120f, 230f), 12f)) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var okReport = RunSyntheticAudit(bmrVertices, ae4SameCenterDiffSize);
        Assert.DoesNotContain(okReport.Findings, x => x.RuleCode is "P0_ARENA_SHAPE_SIZE_MISMATCH" or "P0_ARENA_CENTER_MISMATCH" or "P0_ARENA_FALLBACK_ZERO");

        const string ae4WrongCenter = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(130f, 230f), 20f)) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var mismatchReport = RunSyntheticAudit(bmrVertices, ae4WrongCenter);
        Assert.Contains(mismatchReport.Findings, x => x.RuleCode == "P0_ARENA_CENTER_MISMATCH");
    }

    [Fact]
    public void FieldCenterAndQualifiedFieldCenterResolveFromArenaSpec()
    {
        const string bmr = """
            namespace BossMod.Test.FieldCenter;
            public enum OID : uint { Boss = 0x1001 }
            public static class SharedArena
            {
                public static readonly ArenaBoundsCustom MainBounds = new([new Square(new(150f, -75f), 18f)]);
            }
            sealed class TestFieldCenterStates : StateMachineBuilder { public TestFieldCenterStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestFieldCenter(WorldState ws, Actor primary) : BossModule(ws, primary, SharedArena.MainBounds.Center, SharedArena.MainBounds)
            {
                public static readonly WPos Center = new(999f, 999f);
            }
            """;

        var f = Assert.Single(BmrFactExtractor.ExtractFromSources([("TestFieldCenter.cs", bmr)], "test_fc", 999u, 100u));
        Assert.True(f.Arena.ArenaResolved);
        Assert.True(f.Arena.CenterResolved);
        Assert.Equal(BmrArenaKind.Square, f.Arena.Kind);
        Assert.Equal(150f, f.Arena.CenterXZ.X, 2);
        Assert.Equal(-75f, f.Arena.CenterXZ.Y, 2);
        Assert.Equal(18f, f.Arena.HalfWidthOrRadius, 2);
    }

    [Fact]
    public void OpenWorldBaseClassesResolveUnboundedAndFlagFallbackZero()
    {
        const string bmrFate = """
            namespace BossMod.Test.OpenWorld;
            public enum OID : uint { Boss = 0x1001 }
            sealed class FateStates : StateMachineBuilder { public FateStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestFate(WorldState ws, Actor primary) : OpenWorldFate(ws, primary);
            """;

        const string bmrPrefix = """
            namespace BossMod.Test.OpenWorld2;
            public enum OID : uint { Boss = 0x1002 }
            sealed class OwStates : StateMachineBuilder { public OwStates(BossModule m) : base(m) { TrivialPhase(); } }
            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 100u)]
            public sealed class TestOw(WorldState ws, Actor primary) : OpenWorldBozja(ws, primary);
            """;

        const string ae4Default20 = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f)) { }
                public string DutyKey => "synth_duty";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        var f1 = Assert.Single(BmrFactExtractor.ExtractFromSources([("TestFate.cs", bmrFate)], "test_ow", 999u, 100u));
        Assert.True(f1.Arena.IsSimpleBossModule);
        Assert.True(f1.Arena.ArenaResolved);
        Assert.Equal(BmrArenaKind.Unbounded, f1.Arena.Kind);

        var f2 = Assert.Single(BmrFactExtractor.ExtractFromSources([("TestOw.cs", bmrPrefix)], "test_ow2", 999u, 100u));
        Assert.True(f2.Arena.IsSimpleBossModule);
        Assert.True(f2.Arena.ArenaResolved);
        Assert.Equal(BmrArenaKind.Unbounded, f2.Arena.Kind);

        var report = RunSyntheticAudit(bmrFate, ae4Default20);
        Assert.Contains(report.Findings, x => x.RuleCode == "P0_ARENA_FALLBACK_ZERO");
    }

    [Fact]
    public void BmrEcsScriptEmitterEmitsSingleAndMultiBossCompilingUnderTrustEcsPolicy()
    {
        var boss1 = new BmrParsedModule
        {
            ClassName = "FirstBoss",
            RelativePath = "Test/FirstBoss.cs",
            PrimaryActorOid = 0x1001u,
            Arena = new BmrArenaSpec { Kind = BmrArenaKind.Circle, CenterXZ = Vector2.Zero, HalfWidthOrRadius = 20f, ArenaResolved = true, CenterResolved = true },
            Components =
            {
                new BmrComponentSpec
                {
                    ClassName = "Puddle",
                    BaseTypeName = "SimpleAOEs",
                    Emissions =
                    {
                        new BmrEmission { Kind = "SimpleAoe", ActionIds = [100u], Shape = "Circle", Param1 = 6f, Flag1 = false },
                        new BmrEmission { Kind = "SimpleAoe", ActionIds = [101u], Shape = "Rect", Param1 = 20f, Param2 = 3f, Flag1 = true }
                    }
                },
                new BmrComponentSpec
                {
                    ClassName = "DeepFreeze",
                    BaseTypeName = "StayMove",
                    Emissions = { new BmrEmission { Kind = "StayMove", SourceComponent = "DeepFreeze", StatusIds = [2001u], StayMovePairs = [(2001u, StayMoveRole.Freezing)] } }
                },
                new BmrComponentSpec
                {
                    ClassName = "ChainsOfCondemnation",
                    BaseTypeName = "StayMove",
                    Emissions = { new BmrEmission { Kind = "StayMove", SourceComponent = "ChainsOfCondemnation", StatusIds = [2002u], StayMovePairs = [(2002u, StayMoveRole.NoMovement)] } }
                },
                new BmrComponentSpec
                {
                    ClassName = "PyreticHeat",
                    BaseTypeName = "StayMove",
                    Emissions = { new BmrEmission { Kind = "StayMove", SourceComponent = "PyreticHeat", StatusIds = [2003u], StayMovePairs = [(2003u, StayMoveRole.Pyretic)] } }
                },
                new BmrComponentSpec
                {
                    ClassName = "Raidwide",
                    BaseTypeName = "Raidwide",
                    Emissions = { new BmrEmission { Kind = "Hints", Hints = [new BmrHintEntry("Raidwide", 300u, 0u, 4, "rw")] } }
                }
            }
        };

        var boss2 = new BmrParsedModule
        {
            ClassName = "SecondBoss",
            RelativePath = "Test/SecondBoss.cs",
            PrimaryActorOid = 0x1002u,
            Arena = new BmrArenaSpec { Kind = BmrArenaKind.Rect, CenterXZ = new Vector2(10f, -20f), HalfWidthOrRadius = 15f, HalfLength = 12f, ArenaResolved = true, CenterResolved = true },
            Components =
            {
                new BmrComponentSpec
                {
                    ClassName = "BossCleave",
                    BaseTypeName = "Cleave",
                    Emissions = { new BmrEmission { Kind = "Cleave", ActionIds = [400u], Shape = "Cone", Param1 = 18f, Param2 = 1.047f } }
                }
            }
        };

        var (singleFile, singleCode, _, _) = BmrEcsScriptEmitter.EmitDutyScript("single_ecs", 991u, 101u, [boss1]);
        Assert.DoesNotContain("TODO", singleCode, StringComparison.OrdinalIgnoreCase);
        Assert.All(singleCode, ch => Assert.True(ch <= 127));
        Assert.Contains(": EcsEncounterModule", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.BaseArena(", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.Oid(0x1001u,", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.SimpleAoe(100u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.SimpleAoe(101u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.StayMoveStatus(2001u, StatusFactPolarity.Freezing);", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.StayMoveStatus(2002u, StatusFactPolarity.NoMovement);", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.StayMoveStatus(2003u, StatusFactPolarity.Pyretic);", singleCode, StringComparison.Ordinal);
        Assert.Contains("b.CombatHint(CombatHintKind.Raidwide, actionId: 300u", singleCode, StringComparison.Ordinal);

        var (multiFile, multiCode, _, _) = BmrEcsScriptEmitter.EmitDutyScript("multi_ecs", 992u, 102u, [boss1, boss2]);
        Assert.DoesNotContain("TODO", multiCode, StringComparison.OrdinalIgnoreCase);
        Assert.All(multiCode, ch => Assert.True(ch <= 127));
        Assert.Contains(": MultiBossEncounterScript", multiCode, StringComparison.Ordinal);
        Assert.Contains("private sealed class FirstBossModule : EcsEncounterModule", multiCode, StringComparison.Ordinal);
        Assert.Contains("private sealed class SecondBossModule : EcsEncounterModule", multiCode, StringComparison.Ordinal);

        // Compile both generated scripts under ScriptSafetyPolicy.CreateTrustEcsPolicy().
        var tempCache = Path.Combine(Path.GetTempPath(), $"ae4-ecs-emit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCache);
        try
        {
            var mechAsm = typeof(EncounterModule).Assembly;
            var options = new RoslynScriptCompileOptions
            {
                CacheVersionSalt = "ecs-emitter-test",
                AssemblyNamePrefix = "EcsEmitTest_",
                LoadContextPrefix = "EcsEmitTest",
                SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
                AllowUnsafe = false,
                ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
                ExtraSharedAssemblies = new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
                {
                    [mechAsm.GetName().Name ?? "AEAssist4.Mechanics"] = mechAsm
                }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
                BypassCache = true
            };

            var compiler = new RoslynScriptCompiler();
            var ct = TestContext.Current.CancellationToken;
            var r1 = compiler.CompileOrLoadFromCache([new ScriptSource(singleFile, singleFile, singleCode)], tempCache, options, ct);
            try { Assert.True(r1.Success, r1.ErrorSummary); } finally { r1.LoadContext?.Unload(); }

            var r2 = compiler.CompileOrLoadFromCache([new ScriptSource(multiFile, multiFile, multiCode)], tempCache, options, ct);
            try { Assert.True(r2.Success, r2.ErrorSummary); } finally { r2.LoadContext?.Unload(); }
        }
        finally
        {
            try { Directory.Delete(tempCache, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void BmrScriptEmitterInfersStayMovePolarity()
    {
        var mod = new BmrParsedModule
        {
            ClassName = "PolarityBoss",
            RelativePath = "Test/PolarityBoss.cs",
            PrimaryActorOid = 0x1003u,
            Arena = new BmrArenaSpec { Kind = BmrArenaKind.Circle, CenterXZ = Vector2.Zero, HalfWidthOrRadius = 20f, ArenaResolved = true, CenterResolved = true },
            Components =
            {
                new BmrComponentSpec { ClassName = "DeepFreeze", BaseTypeName = "StayMove", Emissions = { new BmrEmission { Kind = "StayMove", SourceComponent = "DeepFreeze", StatusIds = [10u], StayMovePairs = [(10u, StayMoveRole.Freezing)] } } },
                new BmrComponentSpec { ClassName = "AccelBomb", BaseTypeName = "StayMove", Emissions = { new BmrEmission { Kind = "StayMove", SourceComponent = "AccelBomb", StatusIds = [11u], StayMovePairs = [(11u, StayMoveRole.NoMovement)] } } },
                new BmrComponentSpec { ClassName = "HeatWave", BaseTypeName = "StayMove", Emissions = { new BmrEmission { Kind = "StayMove", SourceComponent = "HeatWave", StatusIds = [12u], StayMovePairs = [(12u, StayMoveRole.Pyretic)] } } }
            }
        };

        var (_, code, _, _) = BmrScriptEmitter.EmitDutyScript("pol_duty", 993u, 103u, [mod]);
        Assert.Contains("freezingStatusId: 10u", code, StringComparison.Ordinal);
        Assert.Contains("noMovementStatusId: 11u", code, StringComparison.Ordinal);
        Assert.Contains("pyreticStatusId: 12u", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Ae4FactExtractorParsesEcsEncounterModuleAndDutyEcsBuilderCalls()
    {
        const string source = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.SynthEcs;
            public sealed class SynthEcsEncounterScript : EcsEncounterModule
            {
                public SynthEcsEncounterScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }
                public override string DutyKey => "synth_ecs";
                public override uint TerritoryId => 888u;
                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, -50f), 15f, 18f))
                     .Oid(0x1234u, 10, isBoss: true)
                     .SimpleAoe(40001u, HazardShape.DonutSector, 20f, 8f, 1.57f)
                     .Action(40002u, 11)
                     .StayMoveStatus(5001u, StatusFactPolarity.Freezing)
                     .Status(5002u, 12, rangeLen: 3u, polarity: StatusFactPolarity.NoMovement)
                     .Icon(0x0001u, 13, radiusYalms: 6f, clearActionId: 40003u, isStack: true)
                     .CombatHint(CombatHintKind.Raidwide, actionId: 40004u, statusId: 5005u)
                     .MapEffect(0x18, 0x00020001u, 14)
                     .DirectorUpdate(0x8000000Du, 2u, 15)
                     .On(MechEventKind.DirectorUpdate, 15).SetArenaModifier(20, 30, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(Vector2.Zero, 25f));
                }
            }
            """;

        var stage = Assert.Single(Ae4FactExtractor.ExtractFromSources([("SynthEcsEncounterScript.cs", source)], "synth_ecs", 888u));
        Assert.True(stage.IsSingleBoss);
        Assert.True(stage.Arena.ArenaResolved);
        Assert.True(stage.Arena.HasSetArenaBounds);
        Assert.Equal(BmrArenaKind.Rect, stage.Arena.Kind);
        Assert.Equal(100f, stage.Arena.CenterXZ.X, 2);
        Assert.Equal(-50f, stage.Arena.CenterXZ.Y, 2);
        Assert.Equal(15f, stage.Arena.HalfWidthOrRadius, 2);
        Assert.Contains(0x1234u, stage.RegisteredOids);
        Assert.Contains(stage.AoeFacts, a => a.ActionId == 40001u && a.Shape == "DonutSector" && a.OriginSource == "CastLocation" && MathF.Abs(a.Param1 - 20f) < 0.01f);
        Assert.DoesNotContain(stage.AoeFacts, a => a.ActionId == 40002u);
        Assert.Contains(40002u, stage.AllReferencedUIntIds);
        Assert.Contains(40003u, stage.AllReferencedUIntIds);
        Assert.Contains(40004u, stage.AllReferencedUIntIds);
        Assert.Contains(5003u, stage.AllReferencedUIntIds);
        Assert.Contains(5004u, stage.AllReferencedUIntIds);
        Assert.Contains(5005u, stage.AllReferencedUIntIds);
        Assert.Contains(0x00020001u, stage.AllReferencedUIntIds);
        Assert.Contains(0x8000000Du, stage.AllReferencedUIntIds);
        Assert.Contains(stage.KinematicsStatusFacts, k => k.Kind == "StayMove" && k.StatusIds.Contains(5001u) && k.Roles.Contains(StayMoveRole.Freezing));
        Assert.Contains(stage.KinematicsStatusFacts, k => k.Kind == "StayMove" && k.StatusIds.Contains(5002u) && k.Roles.Contains(StayMoveRole.NoMovement));
        Assert.Contains(stage.SpreadStackFacts, s => s.Kind == "StackWithIcon" && s.IconId == 1u && s.ActionId == 40003u);
    }
}

using AEAssist4.DutyDataGen.Bmr;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>验证 BmrAstParser 跨类静态几何字段解析（含目标类型推断 new(...) 与跨类常量引用），防止静默降级为 Circle(5f)。</summary>
public sealed class BmrCrossClassShapeTests
{
    [Fact]
    public void CrossClassTargetTypedStaticShapeFieldResolvesToExactRectInsteadOfFallbackCircle()
    {
        const string duplicateFile = """
            namespace BossMod.Dawntrail.Alliance.A24Ealdnarche;

            public enum OID : uint { Boss = 0x460F }
            public enum AID : uint { DestroyTile = 44379 }

            sealed class Duplicate(BossModule module) : Components.GenericAOEs(module)
            {
                private const float TileLength = 16f;
                private const float TileHalfWidth = 8f;
                public static readonly AOEShapeRect Rect = new(TileLength, TileHalfWidth);
            }
            """;

        const string arenaChangesFile = """
            namespace BossMod.Dawntrail.Alliance.A24Ealdnarche;

            sealed class DestroyTile(BossModule module) : Components.SimpleAOEs(module, (uint)AID.DestroyTile, Duplicate.Rect);

            sealed class A24EaldnarcheStates : StateMachineBuilder
            {
                public A24EaldnarcheStates(BossModule module) : base(module)
                {
                    TrivialPhase().ActivateOnEnter<DestroyTile>();
                }
            }

            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 1044u)]
            public sealed class A24Ealdnarche(WorldState ws, Actor primary)
                : BossModule(ws, primary, new(800f, -800f), new ArenaBoundsSquare(24f));
            """;

        var facts = BmrFactExtractor.ExtractFromSources(
            [("Duplicate.cs", duplicateFile), ("ArenaChanges.cs", arenaChangesFile)],
            dutyKey: "a20detector",
            territoryId: 1304u,
            cfcId: 1044u);

        var boss = Assert.Single(facts);
        var aoe = Assert.Single(boss.AoeFacts, a => a.ActionId == 44379u);
        Assert.Equal("Rect", aoe.Shape);
        Assert.Equal(16f, aoe.Param1, precision: 2);
        Assert.Equal(8f, aoe.Param2, precision: 2);
        Assert.Equal(0f, aoe.Param3, precision: 2);
    }

    [Fact]
    public void CrossClassStaticPropertyAndSameClassTargetTypedShapeBothResolveAccurately()
    {
        const string source = """
            namespace BossMod.Test.CrossShape;

            public enum OID : uint { Boss = 0x1001 }
            public enum AID : uint
            {
                SharedCone = 30001,
                LocalDonut = 30002
            }

            static class SharedShapes
            {
                private const float ConeRange = 40f;
                public static AOEShapeCone WideCone => new(ConeRange, 45f.Degrees());
            }

            sealed class ConeAttack(BossModule module) : Components.SimpleAOEs(module, (uint)AID.SharedCone, SharedShapes.WideCone);

            sealed class LocalDonutAttack(BossModule module) : Components.SimpleAOEs(module, (uint)AID.LocalDonut, DonutShape)
            {
                private static readonly AOEShapeDonut DonutShape = new(6f, 18f);
            }

            sealed class TestCrossShapeStates : StateMachineBuilder
            {
                public TestCrossShapeStates(BossModule module) : base(module)
                {
                    TrivialPhase()
                        .ActivateOnEnter<ConeAttack>()
                        .ActivateOnEnter<LocalDonutAttack>();
                }
            }

            [ModuleInfo(BossModuleInfo.Maturity.Verified, GroupType = BossModuleInfo.GroupType.CFC, GroupID = 200u)]
            public sealed class TestCrossShape(WorldState ws, Actor primary)
                : BossModule(ws, primary, new(0f, 0f), new ArenaBoundsCircle(20f));
            """;

        var facts = BmrFactExtractor.ExtractFromSources(
            [("TestCrossShape.cs", source)],
            dutyKey: "test_cross_shape",
            territoryId: 999u,
            cfcId: 200u);

        var boss = Assert.Single(facts);
        var cone = Assert.Single(boss.AoeFacts, a => a.ActionId == 30001u);
        Assert.Equal("Cone", cone.Shape);
        Assert.Equal(40f, cone.Param1, precision: 2);
        Assert.InRange(cone.Param2, 0.78f, 0.79f);

        var donut = Assert.Single(boss.AoeFacts, a => a.ActionId == 30002u);
        Assert.Equal("Donut", donut.Shape);
        Assert.Equal(18f, donut.Param1, precision: 2);
        Assert.Equal(6f, donut.Param2, precision: 2);
    }
}

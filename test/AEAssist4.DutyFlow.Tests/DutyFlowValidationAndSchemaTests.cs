using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

// Schema parsing and strict validation tests for DutyFlowDocument and real data/duties/flows/1040.flow.json.
public sealed class DutyFlowValidationAndSchemaTests
{
    private static string FindFlowPath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "duties", "flows", fileName);
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Unable to locate data/duties/flows/{fileName}.");
    }

    private static DutyFlowDocument CreateMinimalValidDocument() => new()
    {
        TerritoryId = 1040u,
        ContentFinderConditionId = 6u,
        DutyKey = "test_duty",
        DisplayName = "Test Duty",
        MinLevel = 28,
        PartySize = 4,
        Nodes =
        [
            new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1.5f, 0f) },
            new DutyFlowNode { Id = "n2", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 2.0f, 5f) },
            new DutyFlowNode { Id = "n3", Kind = DutyFlowNodeKind.BossArena, Position = new DutyFlowVector3(20f, 2.5f, 10f) }
        ]
    };

    [Fact]
    public void ValidatorRejectsEmptyNodes()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes.Clear();

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_EMPTY_NODES");
    }

    [Fact]
    public void ValidatorRejectsZeroElevationCollapse()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "flat_bad",
            AllowZeroElevation = false,
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 0f, 0f) },
                new DutyFlowNode { Id = "n2", Position = new DutyFlowVector3(10f, 0f, 0f) },
                new DutyFlowNode { Id = "n3", Position = new DutyFlowVector3(20f, 0f, 0f) }
            ]
        };

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_ZERO_ELEVATION_COLLAPSE");
    }

    [Fact]
    public void ValidatorRejectsNonFiniteCoordinates()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(float.NaN, 1f, 0f);

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_NON_FINITE_POS");
    }

    [Fact]
    public void ValidatorRejectsOversizedJumpWithoutTransitionOrShortcut()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(250f, 2f, 0f);

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_DISCONTINUOUS_NODES");
    }

    [Fact]
    public void RealHaukkeFlow1040ParsesAndPassesStrictValidation()
    {
        var path = FindFlowPath("1040.flow.json");
        var json = File.ReadAllText(path);
        var doc = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument);

        Assert.NotNull(doc);
        Assert.Equal(1040u, doc!.TerritoryId);
        Assert.Equal("d06haukke", doc.DutyKey);
        Assert.True(doc.Nodes.Count >= 10);

        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Issues.Select(i => $"{i.Code}: {i.Message}")));
        // 三个首领房上下重叠：高度写错会把角色带到别的楼层。
        Assert.Empty(validation.Issues);
    }

    [Fact]
    public void ValidatorWarnsWhenABossRoomLosesItsFloorHeight()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(10f, -18.8f, 5f);
        doc.Nodes[2].Position = new DutyFlowVector3(20f, 0f, 10f);

        var result = DutyFlowValidator.Validate(doc);
        Assert.True(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_SUSPECT_BOSS_FLOOR");
    }

    [Fact]
    public void NullCollectionsInJsonAreReadAsEmpty()
    {
        const string json = """
            {"schemaVersion":1,"territoryId":1040,"dutyKey":"nulls","roleProfiles":null,
             "nodes":[{"id":"a","kind":"PullAnchor","position":{"x":1,"y":1,"z":1},"waypoints":null},
                      {"id":"b","kind":"BossArena","position":{"x":2,"y":1,"z":1},"arenaBounds":{"shape":"Unbounded","vertices":null}}]}
            """;

        Assert.True(DutyFlowCatalog.TryParseAndValidate(
            "nulls", System.Text.Encoding.UTF8.GetBytes(json), DutyFlowValidationOptions.Default, out var doc, out _));
        Assert.Empty(doc!.Nodes[0].Waypoints);
        Assert.Empty(doc.RoleProfiles);
    }
}

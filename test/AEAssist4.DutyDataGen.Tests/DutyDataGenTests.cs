using System.Text.Json;
using AEAssist4.DutyDataGen;
using AEAssist4.DutyDataGen.Lumina;
using AEAssist4.Scripting;
using Xunit;
using LuminaProgram = AEAssist4.DutyDataGen.Lumina.Program;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>DutyDataGen 与 DutyDataGen.Lumina 纯逻辑与路径/几何回归测试。</summary>
public sealed class DutyDataGenTests : IDisposable
{
    private readonly string _tempDir;

    public DutyDataGenTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ae4-ddg-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void TryResolveContainedPathRejectsTraversalAndAbsoluteEscapes()
    {
        var root = Path.Combine(_tempDir, "root");
        Directory.CreateDirectory(root);

        Assert.NotNull(DutyDataValidator.TryResolveContainedPath(root, "mechanics/demo.json"));
        Assert.Null(DutyDataValidator.TryResolveContainedPath(root, "../escape.json"));
        Assert.Null(DutyDataValidator.TryResolveContainedPath(root, @"mechanics\..\..\escape.json"));
        Assert.Null(DutyDataValidator.TryResolveContainedPath(root, Path.Combine(_tempDir, "outside.json")));

        Assert.NotNull(LuminaProgram.ResolveContainedPath(root, "mechanics/demo.json"));
        Assert.Null(LuminaProgram.ResolveContainedPath(root, "../escape.json"));
        Assert.Null(LuminaProgram.ResolveContainedPath(root, @"mechanics\..\..\escape.json"));
        Assert.Null(LuminaProgram.ResolveContainedPath(root, Path.Combine(_tempDir, "outside.json")));
    }

    [Fact]
    public void DutyDataValidatorReportsMissingManifestAndRejectsEscapingEntries()
    {
        var emptyDir = Path.Combine(_tempDir, "empty");
        Directory.CreateDirectory(emptyDir);
        var missingReport = DutyDataValidator.ValidateDirectory(emptyDir);
        Assert.False(missingReport.IsSuccess);
        Assert.Contains(missingReport.Errors, e => e.Contains("manifest.json", StringComparison.OrdinalIgnoreCase));

        var badDir = Path.Combine(_tempDir, "bad");
        Directory.CreateDirectory(Path.Combine(badDir, "global", "duties"));
        File.WriteAllText(
            Path.Combine(badDir, "global", "duties", "manifest.json"),
            """{"schemaVersion":1,"dutiesFile":"../escape.json","entries":[]}""");
        var badReport = DutyDataValidator.ValidateDirectory(badDir);
        Assert.False(badReport.IsSuccess);
        Assert.Contains(badReport.Errors, e => e.Contains("dutiesFile", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FlowSelfValidatorCatchesInvalidFieldsAndAcceptsValidFlowDocument()
    {
        var valid = new FlowDocumentDto
        {
            SchemaVersion = 1,
            TerritoryId = 1036,
            ContentFinderConditionId = 1,
            DutyKey = "demo_dungeon",
            DisplayName = "Demo",
            MinLevel = 15,
            PartySize = 4,
            Nodes =
            [
                new FlowNodeDto
                {
                    Id = "start",
                    Kind = "PullAnchor",
                    Position = new Vec3Dto(0f, 1.5f, 0f),
                    ToleranceYalms = 2.5f,
                    NextNodeId = "boss"
                },
                new FlowNodeDto
                {
                    Id = "boss",
                    Kind = "BossArena",
                    Position = new Vec3Dto(0f, 1.5f, -15f),
                    ToleranceYalms = 2.5f,
                    BossKey = "demo_boss",
                    PrimaryBossDataId = 12345u,
                    ArenaBounds = new FlowArenaBoundsDto
                    {
                        Shape = "Circle",
                        Center = new Vec3Dto(0f, 1.5f, -15f),
                        Radius = 20f
                    }
                }
            ]
        };

        var validIssues = FlowSelfValidator.Validate(valid);
        Assert.DoesNotContain(validIssues, i => i.IsError);

        var invalid = new FlowDocumentDto
        {
            SchemaVersion = 2,
            TerritoryId = 0,
            DutyKey = "",
            MinLevel = 0,
            PartySize = 99,
            Nodes =
            [
                new FlowNodeDto
                {
                    Id = "dup",
                    Kind = "PullAnchor",
                    Position = new Vec3Dto(float.NaN, 0f, 0f),
                    ToleranceYalms = -1f,
                    NextNodeId = "dup"
                },
                new FlowNodeDto
                {
                    Id = "dup",
                    Kind = "PullAnchor",
                    Position = new Vec3Dto(0f, 0f, 0f),
                    ToleranceYalms = 2.5f,
                    NextNodeId = "missing"
                }
            ]
        };

        var issues = FlowSelfValidator.Validate(invalid);
        Assert.Contains(issues, i => i.Code == "DF_SCHEMA_VERSION");
        Assert.Contains(issues, i => i.Code == "DF_TERRITORY_ID");
        Assert.Contains(issues, i => i.Code == "DF_DUTY_KEY");
        Assert.Contains(issues, i => i.Code == "DF_NODE_ID_DUPLICATE");
        Assert.Contains(issues, i => i.Code == "DF_NON_FINITE_POS");
        Assert.Contains(issues, i => i.Code == "DF_INVALID_TOLERANCE");
        Assert.Contains(issues, i => i.Code == "DF_SELF_LOOP");
        Assert.Contains(issues, i => i.Code == "DF_NEXT_NODE_MISSING");
    }

    [Fact]
    public void ParseBossAreasUsesNegativeZAtan2ConventionForRotatedRectangles()
    {
        // Width axis along (cos(theta), -sin(theta)) with theta = +0.5 rad.
        const float theta = 0.5f;
        var cos = MathF.Cos(theta);
        var sin = MathF.Sin(theta);
        var hw = 12f;
        var hd = 8f;
        var ux = cos * hw;
        var uz = -sin * hw;
        var vx = sin * hd;
        var vz = cos * hd;

        var p1 = (x: -ux - vx, z: -uz - vz);
        var p2 = (x: ux - vx, z: uz - vz);
        var p3 = (x: ux + vx, z: uz + vz);
        var p4 = (x: -ux + vx, z: -uz + vz);

        using var doc = JsonDocument.Parse(
            $$"""
            {
              "BossAreas": [
                {
                  "AreaShapeType": 1,
                  "AreaShape": {
                    "First":  {"X": {{p1.x}}, "Y": 1.0, "Z": {{p1.z}}},
                    "Second": {"X": {{p2.x}}, "Y": 1.0, "Z": {{p2.z}}},
                    "Third":  {"X": {{p3.x}}, "Y": 1.0, "Z": {{p3.z}}},
                    "Fourth": {"X": {{p4.x}}, "Y": 1.0, "Z": {{p4.z}}}
                  }
                }
              ]
            }
            """);

        var areas = TrustImporter.ParseBossAreas(doc.RootElement);
        var rect = Assert.Single(areas);
        Assert.Equal("Rect", rect.Shape);
        Assert.InRange(rect.HalfWidth!.Value, hw - 0.05f, hw + 0.05f);
        Assert.InRange(rect.HalfDepth!.Value, hd - 0.05f, hd + 0.05f);
        Assert.InRange(rect.RotationRad!.Value, theta - 0.01f, theta + 0.01f);
    }

    [Fact]
    public void DutyDataValidatorRejectsLegacyFactsDirectoryAndFiles()
    {
        var dataDir = Path.Combine(_tempDir, "duties-with-facts");
        Directory.CreateDirectory(Path.Combine(dataDir, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(dataDir, "facts"));
        File.WriteAllText(
            Path.Combine(dataDir, "global", "duties", "metadata.json"),
            """{"schemaVersion":1,"duties":[]}""");
        File.WriteAllText(
            Path.Combine(dataDir, "global", "duties", "manifest.json"),
            """{"schemaVersion":1,"dutiesFile":"global/duties/metadata.json","entries":[]}""");
        File.WriteAllText(
            Path.Combine(dataDir, "facts", "demo.facts.json"),
            """{}""");
        File.WriteAllText(
            Path.Combine(dataDir, "stray.facts.json"),
            """{}""");

        var report = DutyDataValidator.ValidateDirectory(dataDir, Path.Combine(_tempDir, "cache"), bypassScriptCache: true);
        Assert.False(report.IsSuccess);
        Assert.Contains(report.Errors, e => e.Contains("facts/", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.Errors, e => e.Contains("facts/demo.facts.json", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(report.Errors, e => e.Contains("stray.facts.json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ArenaScriptInvariantCheckerWarnsOnSetArenaModifierWithoutReset()
    {
        const string source = """
            using AEAssist4.Mechanics;
            public sealed class BadDynComp : EncounterComponent
            {
                private bool _active;
                public BadDynComp(EncounterModule m) : base(m) { }
                public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
                public void Flip()
                {
                    _active = true;
                    Module.SetArenaModifier(1, 10, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(default, 10f));
                }
            }
            """;

        var errors = new List<string>();
        var warnings = new List<string>();
        ArenaScriptInvariantChecker.CheckSyntaxTrees(
            "synth_mod",
            [new ScriptSource("BadDynComp.cs", "BadDynComp.cs", source)],
            errors.Add,
            warnings.Add);

        Assert.Empty(errors);
        Assert.Contains(warnings, w => w.Contains("BadDynComp", StringComparison.Ordinal) && w.Contains("SetArenaModifier", StringComparison.Ordinal));
    }
}

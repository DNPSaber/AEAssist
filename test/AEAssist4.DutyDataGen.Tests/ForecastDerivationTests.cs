using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

// Exercise the CLI stages against a real pack directory.
public sealed class ForecastDerivationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ae4-forecast-").FullName;

    private string Source => Path.Combine(_root, "duties/test/scripts/Example.cs");
    private string Companion => Path.Combine(_root, "duties/test/timeline/forecast.json");

    public ForecastDerivationTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Source)!);
        File.WriteAllText(Source, """
            public sealed class Example : EcsEncounterModule
            {
                private const uint Circle = 125u;
                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.SimpleAoe(Circle, HazardShape.Circle, 8f);
                    b.CombatHint(CombatHintKind.Raidwide, actionId: 512u, statusId: 0u, severity: 4, hintCode: "raidwide");
                }
            }
            """);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void DeriveProfileAndRejectStaleScriptWithoutInventingPhaseTimings()
    {
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["derive-forecasts", "--pack", _root]));
        var json = File.ReadAllText(Companion);
        Assert.True(EncounterForecastDocument.TryParse(json, out var doc, out _));
        Assert.NotNull(doc);
        Assert.Equal("ecs-test", doc.EncounterId);
        Assert.Empty(doc.Windows);
        Assert.Empty(doc.Coverage);
        Assert.Equal(ForecastWindowKind.Hazard, doc.LiveCasts!.Classify(125));
        Assert.Equal(ForecastWindowKind.Damage, doc.LiveCasts.Classify(512));
        Assert.Equal(ForecastWindowKind.ObservedCast, doc.LiveCasts.Classify(8));
        Assert.Equal(2, doc.LiveCasts.Count);
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["derive-forecasts", "--pack", _root, "--check"]));
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["index", "--pack", _root, "--pack-id", "demo"]));
        var result = ContentPackValidator.Validate(_root, new ContentPackRoots(_root));
        Assert.True(result.IsValid, string.Join(", ", result.Issues));
        Assert.Single(result.DutyBuckets);
        Assert.Empty(result.DutyIndexes);
        Assert.Equal(2, result.Entries.Count);

        // 注释/空白等非语义变更不再触发预报重写或索引失效。
        File.AppendAllText(Source, "\n// Non-semantic comment.\n");
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["derive-forecasts", "--pack", _root, "--check"]));
        Assert.Equal(json, File.ReadAllText(Companion));
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["index", "--pack", _root, "--pack-id", "demo"]));

        // 真正变更技能分类 ID 时必须检测到语义漂移并更新 contentHash。
        File.WriteAllText(Source, File.ReadAllText(Source).Replace("125u", "126u", StringComparison.Ordinal));
        Assert.Equal(1, AEAssist4.DutyDataGen.Program.Main(["derive-forecasts", "--pack", _root, "--check"]));
        Assert.Equal(json, File.ReadAllText(Companion));
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["derive-forecasts", "--pack", _root]));
        var updatedJson = File.ReadAllText(Companion);
        Assert.NotEqual(json, updatedJson);
        Assert.Equal(0, AEAssist4.DutyDataGen.Program.Main(["index", "--pack", _root, "--pack-id", "demo"]));
        Assert.True(EncounterForecastDocument.TryParse(updatedJson, out var updatedDoc, out _));
        Assert.Equal(ForecastWindowKind.Hazard, updatedDoc!.LiveCasts!.Classify(126));
        Assert.Equal(ForecastWindowKind.ObservedCast, updatedDoc.LiveCasts.Classify(125));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckReportsAnOrphanWithoutRewritingOtherForecasts(bool removeDirectory)
    {
        var other = Path.Combine(_root, "duties/other/scripts/Other.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.Copy(Source, other);
        Assert.Equal(0, Derive());
        var original = File.ReadAllText(Companion);
        File.Delete(Source);
        if (removeDirectory)
            Directory.Delete(Path.GetDirectoryName(Source)!);
        File.WriteAllText(other, File.ReadAllText(other).Replace("125u", "126u", StringComparison.Ordinal));
        var otherOutput = Path.Combine(_root, "duties/other/timeline/forecast.json");
        var previous = File.ReadAllText(otherOutput);
        Assert.NotEqual(0, Derive(check: true));
        Assert.Equal(previous, File.ReadAllText(otherOutput));
        File.WriteAllText(other, File.ReadAllText(other).Replace("126u", "125u", StringComparison.Ordinal));
        Assert.NotEqual(0, Derive(check: true));
        Assert.Equal(original, File.ReadAllText(Companion));
        Assert.Equal(previous, File.ReadAllText(otherOutput));
    }

    [Fact]
    public void ForecastIndexUsesTheActualAxisRevisionAndPhase()
    {
        var path = Path.Combine(_root, "duties/test/timeline/encounter.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const string axis = """
            {"schemaVersion":4,"kind":"encounter","id":"fixture","territoryId":1001,"contentId":2001,
             "schedule":{"lengthMs":120000,"phaseGraph":{"initialPhaseId":"p1","phases":[{"id":"p1","events":[
             {"id":"raidwide","offsetMs":3000,"actionId":512,"name":"Raidwide","castMs":1000,"impactOffsetMs":1000,
              "kind":"Raidwide","damageType":"Physical","severity":"High"}]}]}}}
            """;
        File.WriteAllText(path, axis);
        Assert.Equal(0, Derive());
        Assert.Equal(0, Index());
        var current = ContentPackValidator.ValidateForDistribution(_root, new ContentPackRoots(_root));
        Assert.True(current.IsValid, string.Join(", ", current.Issues));
        Assert.Equal(1001u, Assert.Single(current.Entries, e => e.Role == ContentPackRoles.EncounterScript).TerritoryId);
        var original = File.ReadAllText(Companion);
        File.WriteAllText(path, axis.Replace("3000", "3100"));
        Assert.NotEqual(0, Index());
        Assert.Equal(original, File.ReadAllText(Companion));
        Assert.Equal(0, Derive());
        Assert.Equal(0, Index());
        var updated = File.ReadAllText(Companion);
        Assert.NotEqual(original, updated);
        File.WriteAllText(Companion, updated.Replace("\"p1\"", "\"missing\""));
        Assert.NotEqual(0, Index());
        File.WriteAllText(Companion, updated);
        File.Delete(path);
        Assert.NotEqual(0, Index());
        Assert.Equal(0, Derive());
        Assert.Equal(0, Index());
    }

    private int Derive(bool check = false) => AEAssist4.DutyDataGen.Program.Main(check
        ? ["derive-forecasts", "--pack", _root, "--check"]
        : ["derive-forecasts", "--pack", _root]);

    private int Index() => AEAssist4.DutyDataGen.Program.Main(["index", "--pack", _root, "--pack-id", "demo"]);

    [Fact]
    public void HandWrittenCompanionIsNotOverwritten()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Companion)!);
        const string authored = """{"schemaVersion":1,"coverage":[],"windows":[]}""";
        File.WriteAllText(Companion, authored);
        Assert.NotEqual(0, AEAssist4.DutyDataGen.Program.Main(["derive-forecasts", "--pack", _root]));
        Assert.Equal(authored, File.ReadAllText(Companion));
    }
}

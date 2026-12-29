using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Integration tests against the real repository data/packs/_official/ catalog (eager index + lazy asset load),
// localized names, dual-directory overrides, and 150ms position packet quantization model tests.
public sealed class DutyDataAndDeclarativeEngineTests
{
    private static string FindRepoPackRootDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official");
            if (File.Exists(Path.Combine(candidate, "global", "duties", "manifest.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository data/packs/_official/global/duties/manifest.json.");
    }

    [Fact]
    public void RealDataDutiesCatalogLoadsIndexLazilyWithZeroConflictsAndAlignedUltimates()
    {
        var root = FindRepoPackRootDirectory();
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(root);

        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.Count >= 130);

        // Verify zero TerritoryId collisions and that assets were NOT eagerly deserialized during index load.
        var seenTerritories = new Dictionary<uint, string>();
        foreach (var entry in catalog.Manifest!.Entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.DutyKey));
            Assert.NotEqual(0u, entry.TerritoryId);
            Assert.True(
                seenTerritories.TryAdd(entry.TerritoryId, entry.DutyKey),
                $"Duplicate TerritoryId {entry.TerritoryId}: {seenTerritories.GetValueOrDefault(entry.TerritoryId)} vs {entry.DutyKey}");

            Assert.True(catalog.TryGetByDutyKey(entry.DutyKey, out var indexedBundle));
            Assert.False(indexedBundle.IsStrategiesLoaded);
            Assert.False(indexedBundle.IsWaymarksLoaded);
        }

        // Verify all 6 ultimates lazily load strategies, waymarks matching real CFC MapID, and scripts/*.cs on disk.
        var ultimates = new (string Key, uint CfcMapId)[]
        {
            ("ucob", 280u),
            ("uwu", 539u),
            ("tea", 694u),
            ("dsw2", 788u),
            ("top", 908u),
            ("fru", 1006u)
        };

        foreach (var (key, expectedMapId) in ultimates)
        {
            Assert.True(catalog.TryGetByDutyKey(key, out var bundle), $"Missing ultimate bundle '{key}'.");
            Assert.True(bundle.Strategies.HasStrategies, $"Ultimate '{key}' missing strategies.");
            Assert.True(bundle.IsStrategiesLoaded);
            Assert.NotNull(bundle.Waymarks);
            Assert.True(bundle.IsWaymarksLoaded);
            Assert.Equal(expectedMapId, bundle.Waymarks!.MapId);
            foreach (var preset in bundle.Waymarks.Presets)
                Assert.Equal(expectedMapId, preset.MapId);

            var scriptDir = Path.Combine(root, "duties", key, "scripts");
            Assert.True(Directory.Exists(scriptDir), $"Missing script dir for '{key}'.");
            Assert.NotEmpty(Directory.GetFiles(scriptDir, "*.cs"));
        }

        // Offline full-validation helper loads and checks remaining bundles cleanly.
        var fullReport = catalog.ValidateAllAssets();
        Assert.True(fullReport.IsSuccess, string.Join(Environment.NewLine, fullReport.Errors));
    }

    [Fact]
    public void ClientPositionPacketQuantizerModels150MsRttAndStopFlush()
    {
        var quantizer = new ClientPositionPacketQuantizer(NetworkSimulationProfile.Standard150Ms);
        Assert.Equal(150L, quantizer.Profile.TotalRttMs);

        Assert.True(quantizer.RecordClientSample(0L, Vector2.Zero, 0f, isMoving: false));
        Assert.False(quantizer.RecordClientSample(16L, new Vector2(0.1f, 0f), 0f, isMoving: true));
        Assert.True(quantizer.RecordClientSample(100L, new Vector2(0.6f, 0f), 0f, isMoving: true));
        Assert.Equal(Vector2.Zero, quantizer.GetServerStateAt(150L).PositionXZ);
        Assert.Equal(new Vector2(0.6f, 0f), quantizer.GetServerStateAt(175L).PositionXZ);

        Assert.True(quantizer.RecordClientSample(120L, new Vector2(0.72f, 0f), 0f, isMoving: false));
        Assert.Equal(1, quantizer.StopFlushPacketCount);
        Assert.True(quantizer.WasServerStationaryAt(350L));
    }

    [Fact]
    public void RealDataDutiesCatalogPopulatesAuthoritativeLocalizedNamesForAllDuties()
    {
        var root = FindRepoPackRootDirectory();
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(root);

        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.Count >= 155);

        string[] requiredLangs = ["zh", "en", "ja", "de", "fr"];
        foreach (var entry in catalog.Manifest!.Entries)
        {
            Assert.True(catalog.TryGetByDutyKey(entry.DutyKey, out var bundle));
            var meta = bundle.Metadata;
            Assert.NotNull(meta.LocalizedNames);

            foreach (var lang in requiredLangs)
            {
                Assert.True(
                    meta.TryGetLocalizedName(lang, out var localized) && !string.IsNullOrWhiteSpace(localized),
                    $"Duty '{entry.DutyKey}' (T:{entry.TerritoryId}, CFC:{entry.ContentFinderConditionId}) missing localizedNames['{lang}'].");
            }
        }

        Assert.True(catalog.TryGetByTerritoryId(1040u, out var haukke));
        Assert.True(haukke.Metadata.TryGetLocalizedName("en-US", out var haukkeEn));
        Assert.Equal("Haukke Manor", haukkeEn);
        Assert.True(haukke.Metadata.TryGetLocalizedName("zh-CN", out var haukkeZh));
        Assert.True(haukkeZh.Length >= 4 && haukkeZh.Any(c => c >= 0x4E00 && c <= 0x9FFF));
        Assert.True(haukke.Metadata.TryGetLocalizedName("ja-JP", out var haukkeJa));
        Assert.True(haukkeJa.Length >= 4);

        Assert.True(catalog.TryGetByTerritoryId(837u, out var holminster));
        Assert.True(holminster.Metadata.TryGetLocalizedName("en", out var holminsterEn));
        Assert.Equal("Holminster Switch", holminsterEn);

        Assert.True(catalog.TryGetByTerritoryId(733u, out var ucob));
        Assert.True(ucob.Metadata.TryGetLocalizedName("EN", out var ucobEn));
        Assert.Equal("The Unending Coil of Bahamut (Ultimate)", ucobEn);
    }

    [Fact]
    public void DutyMetadataEntryLocalizedNamesSupportsBackwardCompatibilityAndFallback()
    {
        const string legacyJson = """
            {
              "schemaVersion": 1,
              "duties": [
                {
                  "dutyKey": "legacy_duty",
                  "territoryId": 9991,
                  "contentFinderConditionId": 9992,
                  "name": "Legacy Duty",
                  "contentType": "Dungeon",
                  "partySize": 4,
                  "isHighEnd": false
                }
              ]
            }
            """;

        var legacyDoc = JsonSerializer.Deserialize(legacyJson, MechanicsJsonContext.Default.DutiesMetadataDocument);
        Assert.NotNull(legacyDoc);
        var legacy = Assert.Single(legacyDoc!.Duties);
        Assert.Null(legacy.LocalizedNames);
        Assert.False(legacy.TryGetLocalizedName("en", out _));

        var reserialized = JsonSerializer.Serialize(legacyDoc, MechanicsJsonContext.Default.DutiesMetadataDocument);
        Assert.DoesNotContain("localizedNames", reserialized, StringComparison.Ordinal);

        const string localizedJson = """
            {
              "schemaVersion": 1,
              "duties": [
                {
                  "dutyKey": "d06haukke",
                  "territoryId": 1040,
                  "contentFinderConditionId": 6,
                  "name": "Haukke Manor",
                  "localizedNames": {
                    "en": "Haukke Manor",
                    "de": "Haukke-Herrenhaus",
                    "fr": "Le Manoir des Haukke"
                  },
                  "contentType": "Dungeon",
                  "partySize": 4,
                  "isHighEnd": false
                }
              ]
            }
            """;

        var locDoc = JsonSerializer.Deserialize(localizedJson, MechanicsJsonContext.Default.DutiesMetadataDocument);
        Assert.NotNull(locDoc);
        var entry = Assert.Single(locDoc!.Duties);
        Assert.True(entry.TryGetLocalizedName("en-US", out var en));
        Assert.Equal("Haukke Manor", en);
        Assert.True(entry.TryGetLocalizedName("DE_de", out var de));
        Assert.Equal("Haukke-Herrenhaus", de);
        Assert.False(entry.TryGetLocalizedName("ko", out _));
        Assert.False(entry.TryGetLocalizedName(null, out _));
    }

    [Fact]
    public void LoadFromDirectoriesAppliesUserFileOverrideLazilyWithoutDuplicatingManifest()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4-mech-dual-" + Guid.NewGuid().ToString("N"));
        var bundledDir = Path.Combine(tempRoot, "bundled");
        var userDir = Path.Combine(tempRoot, "user");
        Directory.CreateDirectory(Path.Combine(bundledDir, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(bundledDir, "duties", "demo"));
        Directory.CreateDirectory(Path.Combine(userDir, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(userDir, "duties", "demo"));
        try
        {
            File.WriteAllText(Path.Combine(bundledDir, "global", "duties", "manifest.json"), """
                {
                  "schemaVersion": 1,
                  "dutiesFile": "global/duties/metadata.json",
                  "entries": [
                    { "dutyKey": "demo", "territoryId": 999, "strategiesFile": "duties/demo/strategies.json" }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(bundledDir, "global", "duties", "metadata.json"), """
                {
                  "schemaVersion": 1,
                  "duties": [
                    { "dutyKey": "demo", "territoryId": 999, "name": "Demo" }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(bundledDir, "duties", "demo", "strategies.json"), """
                {
                  "schemaVersion": 1,
                  "strategies": [
                    { "strategyId": "bundled_strat", "dutyKey": "demo", "name": "Bundled" }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(userDir, "duties", "demo", "strategies.json"), """
                {
                  "schemaVersion": 1,
                  "strategies": [
                    { "strategyId": "user_strat", "dutyKey": "demo", "name": "User" }
                  ]
                }
                """);

            var catalog = new DutyDataCatalog();
            var report = catalog.LoadFromDirectories(bundledDir, userDir);
            Assert.True(report.IsSuccess, string.Join("; ", report.Errors));
            Assert.True(catalog.TryGetByTerritoryId(999u, out var bundle));
            Assert.False(bundle.IsStrategiesLoaded);
            Assert.Equal("user_strat", bundle.Strategies.Profiles[0].StrategyId);
            Assert.True(bundle.IsStrategiesLoaded);

            foreach (var entries in new[] { "null", "[null]" })
            {
                File.WriteAllText(Path.Combine(userDir, "global", "duties", "manifest.json"), $$"""{"schemaVersion":1,"entries":{{entries}}}""");
                var invalid = catalog.LoadFromDirectories(bundledDir, userDir);

                Assert.False(invalid.IsSuccess);
                Assert.Contains(invalid.Errors, error => error.Contains("entries", StringComparison.OrdinalIgnoreCase));
                Assert.True(catalog.TryGetByTerritoryId(999u, out var retained));
                Assert.Equal("demo", retained.DutyKey);
                Assert.Single(catalog.Manifest!.Entries);
            }
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

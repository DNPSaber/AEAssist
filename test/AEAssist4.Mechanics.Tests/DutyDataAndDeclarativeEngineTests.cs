using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Integration tests against the real repository data/duties/ catalog plus DeclarativeEncounterEngine,
// zero-GC steady state check, and 150ms position packet quantization model tests.
public sealed class DutyDataAndDeclarativeEngineTests
{
    private static string FindRepoDataDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "duties");
            if (File.Exists(Path.Combine(candidate, "manifest.json")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository data/duties/manifest.json.");
    }

    [Fact]
    public void RealDataDutiesCatalogLoadsCleanlyWithZeroConflictsZeroFakeFallbacksAndAlignedUltimates()
    {
        var root = FindRepoDataDutiesDirectory();
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(root);

        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.Count >= 130);

        // Verify zero TerritoryId collisions across all duties.
        var seenTerritories = new Dictionary<uint, string>();
        foreach (var entry in catalog.Manifest!.Entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.DutyKey));
            Assert.NotEqual(0u, entry.TerritoryId);
            Assert.True(
                seenTerritories.TryAdd(entry.TerritoryId, entry.DutyKey),
                $"Duplicate TerritoryId {entry.TerritoryId}: {seenTerritories.GetValueOrDefault(entry.TerritoryId)} vs {entry.DutyKey}");

            if (catalog.TryGetByDutyKey(entry.DutyKey, out var bundle) && bundle.Mechanics is not null)
            {
                foreach (var rule in bundle.Mechanics.GlobalRules.Concat(bundle.Mechanics.Stages.SelectMany(s => s.Rules)))
                {
                    if (rule.Trigger.Kind != MechanicTriggerKind.Timeout)
                        Assert.NotEqual(0u, rule.Trigger.Id);
                }
            }
        }

        // Verify all 6 ultimates have strategies, waymarks matching real CFC MapID, and scripts/*.cs on disk.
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
            Assert.NotNull(bundle.Waymarks);
            Assert.Equal(expectedMapId, bundle.Waymarks!.MapId);
            foreach (var preset in bundle.Waymarks.Presets)
                Assert.Equal(expectedMapId, preset.MapId);

            var scriptDir = Path.Combine(root, "scripts", key);
            Assert.True(Directory.Exists(scriptDir), $"Missing script dir for '{key}'.");
            Assert.NotEmpty(Directory.GetFiles(scriptDir, "*.cs"));
        }
    }

    [Fact]
    public void DeclarativeEngineEmitsHazardsHintsAndPriorityTargetsWithZeroSteadyStateAllocation()
    {
        var doc = new DutyMechanicsDocument
        {
            DutyKey = "test_decl",
            TerritoryId = 9999u,
            DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Circle, CenterX = 0f, CenterZ = 0f, HalfWidthOrRadius = 25f },
            Stages =
            [
                new MechanicStageDef
                {
                    StageId = "P1",
                    Rules =
                    [
                        new MechanicRuleDef
                        {
                            RuleId = "raidwide_1",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 1001u },
                            Action = MechanicActionKind.RaidwideHint,
                            DurationSec = 4f
                        },
                        new MechanicRuleDef
                        {
                            RuleId = "buster_1",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 1002u },
                            Action = MechanicActionKind.TankBusterHint,
                            DurationSec = 4f
                        },
                        new MechanicRuleDef
                        {
                            RuleId = "poly_aoe",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 1003u },
                            Action = MechanicActionKind.Hazard,
                            Shape = MechanicShapeKind.Polygon,
                            DurationSec = 5f,
                            TargetPartyMask = 0b0000_1111UL,
                            Polygon =
                            [
                                new Vec2Dto { X = 0f, Z = 0f },
                                new Vec2Dto { X = 6f, Z = 0f },
                                new Vec2Dto { X = 6f, Z = 6f },
                                new Vec2Dto { X = 0f, Z = 6f }
                            ]
                        },
                        new MechanicRuleDef
                        {
                            RuleId = "prio_add",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 1004u },
                            Action = MechanicActionKind.PriorityTarget,
                            DurationSec = 6f
                        }
                    ]
                }
            ]
        };

        var engine = new DeclarativeEncounterEngine(doc);
        var sink = new RecordingMechanicSink();
        CombatEvent[] events =
        [
            new(CombatEventKind.CastStarted, 10UL, 1001u, 1000L, 0, 1, TargetObjectId: 1UL),
            new(CombatEventKind.CastStarted, 10UL, 1002u, 1000L, 0, 2, TargetObjectId: 1UL),
            new(CombatEventKind.CastStarted, 10UL, 1003u, 1000L, 0, 3, TargetObjectId: 0UL),
            new(CombatEventKind.CastStarted, 20UL, 1004u, 1000L, 0, 4, TargetObjectId: 0UL)
        ];
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1000L },
            Events = new CombatEventBatch { Events = events }
        };
        var world = new EncounterWorldView { NowSec = 1f, RunState = new EncounterRunState() };

        engine.ProcessFrame(in frame, in world);
        engine.Emit(in world, sink);

        Assert.Equal(2, sink.CombatHints.Count);
        Assert.Contains(sink.CombatHints, h => h.Kind == CombatHintKind.Raidwide);
        Assert.Contains(sink.CombatHints, h => h.Kind == CombatHintKind.TankBuster);
        var poly = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Polygon, poly.Shape);
        Assert.Equal(0b0000_1111UL, poly.TargetPartyMask.Bits);
        Assert.Single(sink.PriorityTargets);

        // Steady-state 0 B GC allocation check with empty event batch.
        var emptyFrame = new CombatFrame { Header = new CombatFrameHeader { SampledAtMs = 1016L } };
        var noOp = NoOpMechanicSink.Instance;
        engine.ProcessFrame(in emptyFrame, in world);
        engine.Emit(in world, noOp);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            engine.ProcessFrame(in emptyFrame, in world);
            engine.Emit(in world, noOp);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void ClientPositionPacketQuantizerModels150MsRttAndStopFlush()
    {
        var quantizer = new ClientPositionPacketQuantizer(NetworkSimulationProfile.Standard150Ms);
        Assert.Equal(150L, quantizer.Profile.TotalRttMs);

        // t=0 initial standing at origin.
        Assert.True(quantizer.RecordClientSample(0L, Vector2.Zero, 0f, isMoving: false));
        // t=16 start moving +X (before 100ms periodic interval -> buffered locally).
        Assert.False(quantizer.RecordClientSample(16L, new Vector2(0.1f, 0f), 0f, isMoving: true));
        // t=100 periodic 10Hz packet sent with 75ms uplink latency (arrives at t=175).
        Assert.True(quantizer.RecordClientSample(100L, new Vector2(0.6f, 0f), 0f, isMoving: true));
        Assert.Equal(Vector2.Zero, quantizer.GetServerStateAt(150L).PositionXZ);
        Assert.Equal(new Vector2(0.6f, 0f), quantizer.GetServerStateAt(175L).PositionXZ);

        // Immediate stop flush.
        Assert.True(quantizer.RecordClientSample(120L, new Vector2(0.72f, 0f), 0f, isMoving: false));
        Assert.Equal(1, quantizer.StopFlushPacketCount);
        Assert.True(quantizer.WasServerStationaryAt(350L));
    }

    [Fact]
    public void RealDataDutiesCatalogPopulatesAuthoritativeLocalizedNamesForAllDuties()
    {
        var root = FindRepoDataDutiesDirectory();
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

        // Spot-check known duties and BCP-47 region fallback (zh-CN -> zh, en-US -> en, ja-JP -> ja).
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

        // Omitting null localizedNames keeps serialized JSON backward-compatible.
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
    public void LoadFromDirectoriesAppliesUserFileOverrideWithoutDuplicatingManifest()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4-mech-dual-" + Guid.NewGuid().ToString("N"));
        var bundledDir = Path.Combine(tempRoot, "bundled");
        var userDir = Path.Combine(tempRoot, "user");
        Directory.CreateDirectory(Path.Combine(bundledDir, "metadata"));
        Directory.CreateDirectory(Path.Combine(bundledDir, "strategies"));
        Directory.CreateDirectory(Path.Combine(userDir, "strategies"));
        try
        {
            File.WriteAllText(Path.Combine(bundledDir, "manifest.json"), """
                {
                  "schemaVersion": 1,
                  "dutiesFile": "metadata/duties.json",
                  "entries": [
                    { "dutyKey": "demo", "territoryId": 999, "strategiesFile": "strategies/demo.json" }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(bundledDir, "metadata", "duties.json"), """
                {
                  "schemaVersion": 1,
                  "duties": [
                    { "dutyKey": "demo", "territoryId": 999, "name": "Demo" }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(bundledDir, "strategies", "demo.json"), """
                {
                  "schemaVersion": 1,
                  "strategies": [
                    { "strategyId": "bundled_strat", "dutyKey": "demo", "name": "Bundled" }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(userDir, "strategies", "demo.json"), """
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
            Assert.Equal("user_strat", bundle.Strategies.Profiles[0].StrategyId);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

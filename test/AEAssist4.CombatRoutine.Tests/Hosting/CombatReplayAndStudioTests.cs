using System.Net;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Studio;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

// Regression tests for AEAssist4.Studio security hardening and AEAssist4.CombatReplay TriEngineReplayRunner coupling.
// TriEngineReplayRunner invokes CoreEntry.Initialize, which mutates process-global App/CoreLogger state.
[Collection(CoreLoggerSinkCollection.Name)]
public sealed partial class CombatReplayAndStudioTests
{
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

    private static StudioServer StartIsolatedStudioServer(string tempRoot)
    {
        var repoRoot = FindRepoRoot();
        var options = new StudioOptions
        {
            Port = 0,
            PacksDirectory = Path.Combine(repoRoot, "data", "packs"),
            OverridesDirectory = Path.Combine(tempRoot, "overrides"),
            CacheDirectory = Path.Combine(tempRoot, "cache"),
            CombatLogsDirectory = Path.Combine(tempRoot, "logs"),
            OpenBrowser = false
        };
        Directory.CreateDirectory(options.OverridesDirectory);
        Directory.CreateDirectory(options.CacheDirectory);
        Directory.CreateDirectory(options.CombatLogsDirectory);

        var server = new StudioServer(options);
        server.Start();
        return server;
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(
        HttpClient client,
        StudioServer server,
        string path,
        string json)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(server.BaseUri, path));
        req.Headers.Add("X-Studio-Token", server.AuthToken);
        req.Headers.Add("Origin", server.BaseUri.GetLeftPart(UriPartial.Authority));
        req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.SendAsync(req);
    }

    [Fact]
    public async Task StudioTriReplayRejectsArbitraryAcrDirectoryAndFilePathWaymarks()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_sec_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            await using var server = StartIsolatedStudioServer(tempRoot);
            using var client = new HttpClient();

            // 1) Arbitrary acrDirectory must be rejected with 403 Forbidden.
            var acrPayload = JsonSerializer.Serialize(new
            {
                inputKind = "combatlog",
                inputContent = "{\"schema\":\"combat-log-v1\",\"ev\":\"meta\",\"t\":0,\"territoryId\":733}",
                acrDirectory = @"C:\Temp\evil-acr"
            });
            using var acrResp = await PostJsonAsync(client, server, "/api/tri-replay", acrPayload);
            var acrBody = await acrResp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, acrResp.StatusCode);
            Assert.Contains("STUDIO-ACR-DIR-FORBIDDEN", acrBody);

            // 2) File-path-like explicitWaymarksJson must be rejected with 400 BadRequest.
            var wmPayload = JsonSerializer.Serialize(new
            {
                inputKind = "combatlog",
                inputContent = "{\"schema\":\"combat-log-v1\",\"ev\":\"meta\",\"t\":0,\"territoryId\":733}",
                explicitWaymarksJson = @"C:\Windows\System32\drivers\etc\hosts"
            });
            using var wmResp = await PostJsonAsync(client, server, "/api/tri-replay", wmPayload);
            var wmBody = await wmResp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, wmResp.StatusCode);
            Assert.Contains("STUDIO-WAYMARK-PATH-FORBIDDEN", wmBody);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StudioAutoFormatDetectsCombatLogJsonlStartingWithBrace()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_auto_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            await using var server = StartIsolatedStudioServer(tempRoot);
            using var client = new HttpClient();

            const string jsonl = """
                {"seq":1,"t":0,"cat":"meta","ev":"meta","territoryId":733,"fightId":1}
                {"seq":2,"t":1000,"cat":"cast","ev":"cast","actorId":100,"actionId":9900,"dur":2500,"x":0,"z":0}
                """;
            var payload = JsonSerializer.Serialize(new
            {
                inputKind = "auto",
                inputContent = jsonl,
                encounterKey = "ucob"
            });
            using var resp = await PostJsonAsync(client, server, "/api/tape/inspect", payload);
            var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Unexpected {resp.StatusCode}: {body}");
            Assert.Contains("\"ok\": true", body, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"encounterKey\": \"ucob\"", body, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void TriEngineReplayRunnerExecutesCoupledSmokeWithEnableAcr()
    {
        var repoRoot = FindRepoRoot();
        var dutiesDir = Path.Combine(repoRoot, "data", "packs", "_official");
        var config = new DirectoryInfo(AppContext.BaseDirectory).Name;
        var acrDir = Path.Combine(repoRoot, "Output", config, "ACR");
        var hasBuiltAcr = File.Exists(Path.Combine(acrDir, "WarriorAI", "WarriorAI.dll"));

        static ReplayFightTimeline CreateTimeline(ulong selfId) => new()
        {
            SourceKind = ReplayInputSourceKind.CombatLogV1,
            FightKey = "smoke_tri_1",
            TerritoryId = 733u,
            ModuleKeyHint = "ucob",
            DurationMs = 1500L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = selfId,
                    Name = "Self",
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Warrior,
                    PartyPosition = PartyPosition.MT,
                    Waypoints = [new ReplayActorWaypoint(0L, 0f, -10f, 0f, true)]
                },
                new ReplayActorTrack
                {
                    ActorId = 100L,
                    ObjectId = 0x4000_0064UL,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    DataId = 0x1FDFu,
                    Waypoints = [new ReplayActorWaypoint(0L, 0f, 0f, MathF.PI, true)]
                }
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 200L,
                    Kind = ReplayTimelineEventKind.CastStarted,
                    SourceActorId = 100L,
                    SourceDataId = 0x1FDFu,
                    ActionId = 9900u,
                    CastDurationMs = 2000L,
                    X = 0f,
                    Z = 0f
                }
            ]
        };

        var timeline = CreateTimeline(0x1000_0001UL);
        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: "ucob", strategyId: "default", disableWaymarks: true);
        var runner = new TriEngineReplayRunner();
        var options = new TriEngineReplayOptions
        {
            EnableAcr = true,
            AcrDirectory = hasBuiltAcr ? acrDir : null,
            EnableTrust = true,
            EnableTimeline = false,
            DutiesDirectory = dutiesDir,
            ModuleKey = "ucob",
            StepMs = 50L,
            MaxSimDurationMs = 1000L,
            CaptureFrameTrace = true,
            TraceSampleEveryTicks = 1,
            DisableWaymarks = true
        };

        var report = runner.Run(tape, options);
        Assert.NotNull(report);
        Assert.Equal(21, report.PublishedFrames);
        Assert.Equal(0, report.SkippedFrames);
        Assert.Equal(21, report.Frames.Count);
        Assert.Equal(0, report.Frames[0].AtMs);
        Assert.Equal(1000, report.Frames[^1].AtMs);
        Assert.Contains(report.Frames, frame => frame.Actors.Count > 0);
        if (hasBuiltAcr)
            Assert.True(report.AcrLoaded);

        var sampled = runner.Run(tape, options with { EnableAcr = false, TraceSampleEveryTicks = 2 });
        Assert.Equal(21, sampled.PublishedFrames);
        Assert.Equal(0, sampled.SkippedFrames);
        Assert.Equal(Enumerable.Range(0, 10).Select(i => 50L + i * 100L), sampled.Frames.Select(f => f.AtMs));

        var invalidPlayer = EncounterTapeBuilder.Build(
            CreateTimeline(0UL), encounterKey: "ucob", strategyId: "default", disableWaymarks: true);
        var skipped = runner.Run(invalidPlayer, options with { EnableAcr = false, CaptureFrameTrace = false });
        Assert.Equal(0, skipped.PublishedFrames);
        Assert.Equal(21, skipped.SkippedFrames);
        Assert.Empty(skipped.Frames);
    }

    [Fact]
    public async Task StudioGetFlowReturnsFullDocumentMetadataAndSourceText()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_flowget_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            await using var server = StartIsolatedStudioServer(tempRoot);
            using var client = new HttpClient();
            var ct = TestContext.Current.CancellationToken;

            using var idxResp = await client.GetAsync(new Uri(server.BaseUri, "/api/index"), ct);
            var idxBody = await idxResp.Content.ReadAsStringAsync(ct);
            Assert.Equal(HttpStatusCode.OK, idxResp.StatusCode);
            using (var idxDoc = JsonDocument.Parse(idxBody))
            {
                Assert.True(idxDoc.RootElement.TryGetProperty("duties", out var dutiesArr));
                Assert.True(dutiesArr.GetArrayLength() > 0);
                var foundHaukke = false;
                foreach (var d in dutiesArr.EnumerateArray())
                {
                    if (d.GetProperty("territoryId").GetUInt32() == 1040u)
                    {
                        foundHaukke = d.GetProperty("hasFlow").GetBoolean();
                        break;
                    }
                }
                Assert.True(foundHaukke);
            }

            using var resp = await client.GetAsync(new Uri(server.BaseUri, "/api/flow?territoryId=1040"), ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Unexpected {resp.StatusCode}: {body}");

            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal(1040u, root.GetProperty("territoryId").GetUInt32());
            Assert.Equal("flow.json", root.GetProperty("fileName").GetString());
            Assert.Equal("duties/d06haukke/flow.json", root.GetProperty("flowSourcePath").GetString());
            Assert.Equal(28, root.GetProperty("minLevel").GetInt32());
            Assert.True(root.GetProperty("supportsDutySupport").GetBoolean());
            Assert.True(root.GetProperty("validationIsValid").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("sourceText").GetString()));
            Assert.True(root.GetProperty("nodes").GetArrayLength() > 0);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StudioValidateFlowDetectsDiscontinuousJumpAndZeroElevationCollapse()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_flowval_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            await using var server = StartIsolatedStudioServer(tempRoot);
            using var client = new HttpClient();
            var ct = TestContext.Current.CancellationToken;

            const string badFlowJson = """
                {
                  "schemaVersion": 1,
                  "territoryId": 9991,
                  "contentFinderConditionId": 1,
                  "dutyKey": "bad_jump_flat",
                  "displayName": "Bad Jump Flat",
                  "minLevel": 50,
                  "partySize": 4,
                  "supportsTrust": false,
                  "supportsDutySupport": true,
                  "supportsDutyFinder": true,
                  "allowZeroElevation": false,
                  "nodes": [
                    { "id": "n1", "kind": "PullAnchor", "position": { "x": 0, "y": 0, "z": 0 }, "toleranceYalms": 2.5, "clearRadiusYalms": 18 },
                    { "id": "n2", "kind": "PullAnchor", "position": { "x": 0, "y": 0, "z": 150 }, "toleranceYalms": 2.5, "clearRadiusYalms": 18 },
                    { "id": "n3", "kind": "BossArena", "position": { "x": 0, "y": 0, "z": 160 }, "toleranceYalms": 2.5 }
                  ]
                }
                """;
            var reqBody = JsonSerializer.Serialize(new { sourceText = badFlowJson });
            using var resp = await PostJsonAsync(client, server, "/api/flow/validate", reqBody);
            var body = await resp.Content.ReadAsStringAsync(ct);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            using var doc = JsonDocument.Parse(body);
            Assert.False(doc.RootElement.GetProperty("isValid").GetBoolean());
            Assert.Contains("DF_DISCONTINUOUS_NODES", body);
            Assert.Contains("DF_ZERO_ELEVATION_COLLAPSE", body);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StudioSaveFlowRequiresTokenRejectsInvalidAndSavesAtomically()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_flowsave_{Guid.NewGuid():N}");
        var packsDir = Path.Combine(tempRoot, "Packs");
        var tempDuties = Path.Combine(packsDir, "_official", "duties");
        Directory.CreateDirectory(tempDuties);
        try
        {
            var options = new StudioOptions
            {
                Port = 0,
                PacksDirectory = packsDir,
                OverridesDirectory = Path.Combine(tempRoot, "overrides"),
                CacheDirectory = Path.Combine(tempRoot, "cache"),
                CombatLogsDirectory = Path.Combine(tempRoot, "logs"),
                OpenBrowser = false
            };
            Directory.CreateDirectory(options.OverridesDirectory);
            Directory.CreateDirectory(options.CacheDirectory);
            Directory.CreateDirectory(options.CombatLogsDirectory);

            await using var server = new StudioServer(options);
            server.Start();
            using var client = new HttpClient();
            var ct = TestContext.Current.CancellationToken;

            const string validFlow = """
                {
                  "schemaVersion": 1,
                  "territoryId": 9992,
                  "contentFinderConditionId": 123,
                  "dutyKey": "unit_test_flow",
                  "displayName": "Unit Test Flow",
                  "minLevel": 30,
                  "partySize": 4,
                  "supportsTrust": false,
                  "supportsDutySupport": true,
                  "supportsDutyFinder": true,
                  "allowZeroElevation": false,
                  "nodes": [
                    { "id": "start", "kind": "PullAnchor", "position": { "x": 0, "y": 1.5, "z": 0 }, "toleranceYalms": 2.5, "clearRadiusYalms": 18 },
                    { "id": "boss", "kind": "BossArena", "isCheckpoint": true, "position": { "x": 0, "y": 2.0, "z": -30 }, "toleranceYalms": 2.5 }
                  ]
                }
                """;

            // 1) Missing X-Studio-Token must return 401 Unauthorized.
            using (var unauthReq = new HttpRequestMessage(HttpMethod.Post, new Uri(server.BaseUri, "/api/flow/save")))
            {
                unauthReq.Headers.Add("Origin", server.BaseUri.GetLeftPart(UriPartial.Authority));
                unauthReq.Content = new StringContent(JsonSerializer.Serialize(new { sourceText = validFlow }), Encoding.UTF8, "application/json");
                using var unauthResp = await client.SendAsync(unauthReq, ct);
                Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);
            }

            // 2) Invalid territoryId (0) must return 422 and NOT create any file.
            var badTidJson = validFlow.Replace("9992", "0", StringComparison.Ordinal);
            using (var badResp = await PostJsonAsync(client, server, "/api/flow/save", JsonSerializer.Serialize(new { sourceText = badTidJson })))
            {
                var badBody = await badResp.Content.ReadAsStringAsync(ct);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, badResp.StatusCode);
                Assert.Contains("DF_TERRITORY_ID", badBody);
            }
            Assert.False(File.Exists(Path.Combine(tempRoot, "StudioWorkspace", "default", "duties", "unit_test_flow", "flow.json")));

            // 3) Valid flow saves atomically and reloads into FlowCatalog.
            using (var okResp = await PostJsonAsync(client, server, "/api/flow/save", JsonSerializer.Serialize(new { territoryId = 9992, sourceText = validFlow })))
            {
                var okBody = await okResp.Content.ReadAsStringAsync(ct);
                Assert.True(okResp.StatusCode == HttpStatusCode.OK, $"Unexpected {okResp.StatusCode}: {okBody}");
                Assert.Contains("flow.json", okBody);
            }
            var savedPath = Path.Combine(tempRoot, "StudioWorkspace", "default", "duties", "unit_test_flow", "flow.json");
            Assert.True(File.Exists(savedPath));
            Assert.False(Directory.Exists(Path.Combine(packsDir, "local")));
            Assert.True(server.Workspace.FlowCatalog.TryGetByTerritory(9992u, out var loadedDoc));
            Assert.Equal("unit_test_flow", loadedDoc.DutyKey);
            Assert.True(loadedDoc.Nodes.Single(node => node.Id == "boss").IsCheckpoint);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StudioIndexAndFlowExposeLocalizedNamesFromMetadata()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_loc_{Guid.NewGuid():N}");
        var packsDir = Path.Combine(tempRoot, "Packs");
        var officialPack = Path.Combine(packsDir, "_official");
        Directory.CreateDirectory(Path.Combine(officialPack, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(officialPack, "duties", "d06haukke"));
        try
        {
            var zhName = new string([(char)0x9759, (char)0x8BED, (char)0x5E84, (char)0x56ED]);
            var jaName = new string([(char)0x30CF, (char)0x30A6, (char)0x30B1, (char)0x30BF, (char)0x5FA1, (char)0x7528, (char)0x90B8]);
            const string enName = "Haukke Manor";

            File.WriteAllText(
                Path.Combine(officialPack, "global", "duties", "manifest.json"),
                """
                {
                  "schemaVersion": 1,
                  "dataVersion": "1.0.0",
                  "dutiesFile": "global/duties/metadata.json",
                  "entries": [
                    {
                      "dutyKey": "d06haukke",
                      "territoryId": 1040,
                      "contentFinderConditionId": 6
                    }
                  ]
                }
                """);

            var metadataJson = JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                duties = new[]
                {
                    new
                    {
                        dutyKey = "d06haukke",
                        territoryId = 1040u,
                        contentFinderConditionId = 6u,
                        name = enName,
                        localizedNames = new Dictionary<string, string>
                        {
                            ["zh"] = zhName,
                            ["en"] = enName,
                            ["ja"] = jaName,
                        },
                        contentType = "Dungeon",
                        partySize = 4,
                        isHighEnd = false,
                    }
                }
            });
            File.WriteAllText(Path.Combine(officialPack, "global", "duties", "metadata.json"), metadataJson);

            File.WriteAllText(
                Path.Combine(officialPack, "duties", "d06haukke", "flow.json"),
                """
                {
                  "schemaVersion": 1,
                  "territoryId": 1040,
                  "contentFinderConditionId": 6,
                  "dutyKey": "d06haukke",
                  "displayName": "d06haukke",
                  "minLevel": 28,
                  "partySize": 4,
                  "supportsTrust": false,
                  "supportsDutySupport": true,
                  "supportsDutyFinder": true,
                  "allowZeroElevation": false,
                  "nodes": [
                    { "id": "start", "kind": "PullAnchor", "position": { "x": 0, "y": 1.0, "z": 0 }, "toleranceYalms": 2.5, "clearRadiusYalms": 18 },
                    { "id": "boss_1", "kind": "BossArena", "position": { "x": 0, "y": 1.0, "z": -20 }, "toleranceYalms": 2.5 }
                  ]
                }
                """);

            var options = new StudioOptions
            {
                Port = 0,
                PacksDirectory = packsDir,
                OverridesDirectory = Path.Combine(tempRoot, "overrides"),
                CacheDirectory = Path.Combine(tempRoot, "cache"),
                CombatLogsDirectory = Path.Combine(tempRoot, "logs"),
                OpenBrowser = false
            };
            Directory.CreateDirectory(options.OverridesDirectory);
            Directory.CreateDirectory(options.CacheDirectory);
            Directory.CreateDirectory(options.CombatLogsDirectory);

            await using var server = new StudioServer(options);
            server.Start();
            using var client = new HttpClient();
            var ct = TestContext.Current.CancellationToken;

            using var idxResp = await client.GetAsync(new Uri(server.BaseUri, "/api/index"), ct);
            var idxBody = await idxResp.Content.ReadAsStringAsync(ct);
            Assert.Equal(HttpStatusCode.OK, idxResp.StatusCode);

            using (var idxDoc = JsonDocument.Parse(idxBody))
            {
                var dutyEl = idxDoc.RootElement.GetProperty("duties")[0];
                Assert.Equal(28, dutyEl.GetProperty("minLevel").GetInt32());
                var dutyLoc = dutyEl.GetProperty("localizedNames");
                Assert.Equal(zhName, dutyLoc.GetProperty("zh").GetString());
                Assert.Equal(enName, dutyLoc.GetProperty("en").GetString());
                Assert.Equal(jaName, dutyLoc.GetProperty("ja").GetString());

                var flowEl = idxDoc.RootElement.GetProperty("flows")[0];
                var flowLoc = flowEl.GetProperty("localizedNames");
                Assert.Equal(zhName, flowLoc.GetProperty("zh").GetString());
                Assert.Equal(enName, flowLoc.GetProperty("en").GetString());
                Assert.Equal(jaName, flowLoc.GetProperty("ja").GetString());
            }

            using var flowResp = await client.GetAsync(new Uri(server.BaseUri, "/api/flow?territoryId=1040"), ct);
            var flowBody = await flowResp.Content.ReadAsStringAsync(ct);
            Assert.Equal(HttpStatusCode.OK, flowResp.StatusCode);

            using var flowDoc = JsonDocument.Parse(flowBody);
            var projLoc = flowDoc.RootElement.GetProperty("localizedNames");
            Assert.Equal(zhName, projLoc.GetProperty("zh").GetString());
            Assert.Equal(enName, projLoc.GetProperty("en").GetString());
            Assert.Equal(jaName, projLoc.GetProperty("ja").GetString());
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("actorId")]
    [InlineData("sourceActorId")]
    public void LogPreviewRetainsOverlappingActorsAndClosesOnlyTheMatchingCast(string field)
    {
        var source = """
            {"t":0,"ev":"combat.start","d":{"partyPosition":"MT"}}
            {"t":0,"ev":"frame.actors","d":{"actors":[{"id":2,"kind":"Player","pos":"H1","x":5,"z":4,"f":2},{"id":1,"kind":"Player","pos":"MT","x":5,"z":4,"f":1},{"id":3,"kind":"Boss","x":5,"z":4,"f":3}]}}
            {"t":100,"ev":"enc.event","d":{"kind":"CastStarted","actorId":3,"actionId":707,"castType":2,"effectRange":8,"actorX":5,"actorZ":4,"castTotalMs":4000}}
            {"t":200,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":4,"actionId":707}}
            {"t":500,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":3,"actionId":707}}
            {"t":700,"ev":"combat.end","d":{"durationMs":700}}
            """;
        source = source.Replace("actorId", field, StringComparison.Ordinal);
        var frames = StudioCombatLogParser.ParseJsonl(source).Frames;
        Assert.Single(frames.Last(f => f.AtMs < 500).Hazards);
        Assert.Empty(frames.Last(f => f.AtMs <= 700).Hazards);
        Assert.Equal(3, frames[0].Actors.Count);
        Assert.Equal(1L, frames[0].ClientActorId);
        Assert.Equal(1f, frames[0].ClientFacingRad);
        var trace = StudioReplayTape.Build(ReplayInputLoader.LoadFromCombatLogJsonl(source), "MT");
        Assert.Equal(500, Assert.Single(trace.CastTrack).EndMs);
    }

    [Theory]
    [InlineData("Boss")]
    [InlineData("BattleNpc")]
    [InlineData("mechanic")]
    public void RepeatedCastsReplaceGeometryAndPlayerCastsAreIgnored(string casterKind)
    {
        const string source = """
            {"t":0,"ev":"combat.start","d":{"partyPosition":"MT"}}
            {"t":0,"ev":"frame.actors","d":{"actors":[{"id":1,"kind":"Player","pos":"MT","x":5,"z":4},{"id":3,"kind":"Boss","x":5,"z":4}]}}
            {"t":100,"ev":"enc.event","d":{"kind":"CastStarted","actorId":3,"actionId":707,"castType":2,"effectRange":8,"actorX":5,"actorZ":4,"castTotalMs":4000}}
            {"t":150,"ev":"enc.event","d":{"kind":"CastStarted","actorId":3,"actionId":707,"castType":2,"effectRange":8,"actorX":9,"actorZ":4,"castTotalMs":4000}}
            {"t":200,"ev":"enc.event","d":{"kind":"CastStarted","actorId":1,"actionId":708,"castType":2,"effectRange":8,"actorX":2,"actorZ":4,"castTotalMs":4000}}
            {"t":500,"ev":"enc.event","d":{"kind":"CastCancelled","actorId":3,"actionId":707}}
            {"t":700,"ev":"combat.end","d":{"durationMs":700}}
            """;
        var frames = StudioCombatLogParser.ParseJsonl(source.Replace("Boss", casterKind, StringComparison.Ordinal)).Frames;
        var active = Assert.Single(frames.Last(f => f.AtMs < 500).Hazards);
        Assert.Equal(707u, active.Id);
        Assert.Equal(9f, active.X);
        Assert.Empty(frames[^1].Hazards);
    }

    [Fact]
    public async Task StudioServesSingleDutyUxAndZoneLayeringAssets()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_assets_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            await using var server = StartIsolatedStudioServer(tempRoot);
            using var client = new HttpClient();
            var ct = TestContext.Current.CancellationToken;

            var html = await client.GetStringAsync(new Uri(server.BaseUri, "/"), ct);
            Assert.Contains("duty-picker-modal", html);
            Assert.Contains("flow-duty-bar", html);
            Assert.Contains("flow-step-sidebar", html);
            Assert.Contains("btn-flow-autoname", html);

            var appJs = await client.GetStringAsync(new Uri(server.BaseUri, "/assets/studio-app.js"), ct);
            Assert.Contains("type=\"module\"", html);
            Assert.Contains("./studio-flow-model.js", appJs);
            Assert.Contains("./studio-replay.js", appJs);
            var flowModel = await client.GetStringAsync(new Uri(server.BaseUri, "/assets/studio-flow-model.js"), ct);
            Assert.Contains("segmentFlowZones", flowModel);
            Assert.Contains("computeAutoLabels", flowModel);
            Assert.Contains("matchesDutySearch", flowModel);
            Assert.DoesNotContain("clusterFloors", appJs);
            Assert.DoesNotContain("clusterFloors", flowModel);

            var canvasJs = await client.GetStringAsync(new Uri(server.BaseUri, "/assets/studio-canvas.js"), ct);
            Assert.Contains("zoneJumpHitBoxes", canvasJs);
            Assert.Contains("drawCurvedArrow", canvasJs);

            var css = await client.GetStringAsync(new Uri(server.BaseUri, "/assets/studio.css"), ct);
            Assert.Contains(".duty-bar", css);
            Assert.Contains(".modal-backdrop", css);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StudioDualDirectoryReadsBaselineAndSavesFlowToUserDirectoryOnly()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_dual_{Guid.NewGuid():N}");
        var packsDir = Path.Combine(tempRoot, "Packs");
        var baselinePack = Path.Combine(packsDir, "_official");
        var userDir = Path.Combine(tempRoot, "StudioWorkspace", "default", "duties");
        var logsDir = Path.Combine(tempRoot, "logs");
        var cacheDir = Path.Combine(tempRoot, "cache");
        Directory.CreateDirectory(Path.Combine(baselinePack, "duties", "d06haukke"));
        Directory.CreateDirectory(Path.Combine(baselinePack, "global", "duties"));
        Directory.CreateDirectory(userDir);
        Directory.CreateDirectory(logsDir);
        Directory.CreateDirectory(cacheDir);

        try
        {
            File.WriteAllText(Path.Combine(baselinePack, "global", "duties", "manifest.json"), """
                {
                  "schemaVersion": 1,
                  "dutiesFile": "global/duties/metadata.json",
                  "entries": []
                }
                """);
            File.WriteAllText(Path.Combine(baselinePack, "global", "duties", "metadata.json"), """
                {
                  "schemaVersion": 1,
                  "duties": []
                }
                """);

            const string baselineFlowJson = """
                {
                  "schemaVersion": 1,
                  "territoryId": 1040,
                  "contentFinderConditionId": 6,
                  "dutyKey": "d06haukke",
                  "displayName": "BaselineFlow",
                  "minLevel": 28,
                  "partySize": 4,
                  "nodes": [
                    { "id": "n1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 } },
                    { "id": "n2", "kind": "BossArena", "position": { "x": 10, "y": 2, "z": 0 } }
                  ]
                }
                """;
            var baselineFlowPath = Path.Combine(baselinePack, "duties", "d06haukke", "flow.json");
            File.WriteAllText(baselineFlowPath, baselineFlowJson);

            var options = new StudioOptions
            {
                Port = 0,
                PacksDirectory = packsDir,
                CombatLogsDirectory = logsDir,
                CacheDirectory = cacheDir,
                OpenBrowser = false
            };

            await using var server = new StudioServer(options);
            server.Start();
            using var client = new HttpClient();
            var ct = TestContext.Current.CancellationToken;

            // 1) Reads baseline flow when user dir has none.
            var initialBody = await client.GetStringAsync(new Uri(server.BaseUri, "/api/flow?territoryId=1040"), ct);
            Assert.Contains("BaselineFlow", initialBody);

            // 2) Saving writes ONLY into userDir/d06haukke/flow.json, leaving baseline untouched.
            var updatedFlowJson = baselineFlowJson.Replace("BaselineFlow", "UserSavedFlow");
            var saveReq = JsonSerializer.Serialize(new { territoryId = 1040u, sourceText = updatedFlowJson });
            using var saveResp = await PostJsonAsync(client, server, "/api/flow/save", saveReq);
            var saveBody = await saveResp.Content.ReadAsStringAsync(ct);
            Assert.Equal(HttpStatusCode.OK, saveResp.StatusCode);

            var userFlowPath = Path.Combine(userDir, "d06haukke", "flow.json");
            Assert.True(File.Exists(userFlowPath));
            Assert.Contains("UserSavedFlow", File.ReadAllText(userFlowPath));
            Assert.Contains("BaselineFlow", File.ReadAllText(baselineFlowPath));
            Assert.DoesNotContain("UserSavedFlow", File.ReadAllText(baselineFlowPath));
            Assert.Contains(userFlowPath.Replace("\\", "\\\\"), saveBody, StringComparison.OrdinalIgnoreCase);

            // 3) Reloaded catalog serves user override without duplicates.
            var afterBody = await client.GetStringAsync(new Uri(server.BaseUri, "/api/flow?territoryId=1040"), ct);
            Assert.Contains("UserSavedFlow", afterBody);
            Assert.Single(server.Workspace.FlowCatalog.Documents);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void StudioProgramReadsRuntimePathsPointerFromToolsRoot()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_studio_ptr_{Guid.NewGuid():N}");
        var toolsDir = Path.Combine(tempRoot, "Tools");
        var studioBinDir = Path.Combine(toolsDir, "Studio");
        Directory.CreateDirectory(studioBinDir);
        try
        {
            var pointerPath = Path.Combine(toolsDir, "runtime-paths.json");
            File.WriteAllText(pointerPath, """
                {
                  "schemaVersion": 2,
                  "installDir": "C:\\Install\\AEAssist4",
                  "packsDir": "C:\\Data\\Packs",
                  "bundledPacksDir": "C:\\Install\\AEAssist4\\Packs",
                  "bundledAcrDir": "C:\\Install\\AEAssist4\\ACR",
                  "acrDir": "C:\\Data\\ACR",
                  "logDir": "C:\\Data\\Log"
                }
                """);

            var parsed = AEAssist4.Studio.Program.TryLoadRuntimePathsPointer(studioBinDir);
            Assert.NotNull(parsed);
            Assert.Equal(2, parsed!.SchemaVersion);
            Assert.Equal(@"C:\Install\AEAssist4\Packs", parsed.BundledPacksDir);
            Assert.Equal(@"C:\Install\AEAssist4\ACR", parsed.BundledAcrDir);
            Assert.Equal(@"C:\Data\Packs", parsed.PacksDir);
            Assert.Equal(@"C:\Data\ACR", parsed.AcrDir);
            Assert.Equal(@"C:\Data\Log", parsed.LogDir);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}

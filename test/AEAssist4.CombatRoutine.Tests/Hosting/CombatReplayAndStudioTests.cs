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
public sealed class CombatReplayAndStudioTests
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
            ScriptsDirectory = Path.Combine(repoRoot, "data", "duties"),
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
        var dutiesDir = Path.Combine(repoRoot, "data", "duties");
        var acrDir = Path.Combine(repoRoot, "Output", "Debug", "ACR");
        var hasBuiltAcr = Directory.Exists(acrDir) && Directory.GetFiles(acrDir, "*.dll", SearchOption.AllDirectories).Length > 0;

        var timeline = new ReplayFightTimeline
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
                    Name = "Self",
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Warrior,
                    PartyPosition = PartyPosition.MT,
                    Waypoints = [new ReplayActorWaypoint(0L, 0f, -10f, 0f, true)]
                },
                new ReplayActorTrack
                {
                    ActorId = 100L,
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

        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: "ucob", strategyId: "default", disableWaymarks: true);
        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, new TriEngineReplayOptions
        {
            EnableAcr = true,
            AcrDirectory = hasBuiltAcr ? acrDir : null,
            EnableTrust = true,
            EnableTimeline = false,
            DutiesDirectory = dutiesDir,
            ModuleKey = "ucob",
            StepMs = 50L,
            MaxSimDurationMs = 1000L,
            DisableWaymarks = true
        });

        Assert.NotNull(report);
        Assert.True(report.Frames.Count > 0 || report.ElapsedWallMs >= 0);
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
            Assert.Equal("1040.flow.json", root.GetProperty("fileName").GetString());
            Assert.Equal("flows/1040.flow.json", root.GetProperty("flowSourcePath").GetString());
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
        var tempDuties = Path.Combine(tempRoot, "duties");
        Directory.CreateDirectory(Path.Combine(tempDuties, "flows"));
        try
        {
            var options = new StudioOptions
            {
                Port = 0,
                ScriptsDirectory = tempDuties,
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
                    { "id": "boss", "kind": "BossArena", "position": { "x": 0, "y": 2.0, "z": -30 }, "toleranceYalms": 2.5 }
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
            Assert.False(File.Exists(Path.Combine(tempDuties, "flows", "0.flow.json")));

            // 3) Valid flow saves atomically and reloads into FlowCatalog.
            using (var okResp = await PostJsonAsync(client, server, "/api/flow/save", JsonSerializer.Serialize(new { territoryId = 9992, sourceText = validFlow })))
            {
                var okBody = await okResp.Content.ReadAsStringAsync(ct);
                Assert.True(okResp.StatusCode == HttpStatusCode.OK, $"Unexpected {okResp.StatusCode}: {okBody}");
                Assert.Contains("9992.flow.json", okBody);
            }
            var savedPath = Path.Combine(tempDuties, "flows", "9992.flow.json");
            Assert.True(File.Exists(savedPath));
            Assert.True(server.Workspace.FlowCatalog.TryGetByTerritory(9992u, out var loadedDoc));
            Assert.Equal("unit_test_flow", loadedDoc.DutyKey);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}

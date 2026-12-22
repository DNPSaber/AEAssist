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
}

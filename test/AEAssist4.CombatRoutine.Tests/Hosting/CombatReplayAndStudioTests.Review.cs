using System.IO.Compression;
using System.Net;
using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.DutyFlow;
using AEAssist4.Studio;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>Checks the journey from a completed fight to an anonymous replay fixture.</summary>
public sealed partial class CombatReplayAndStudioTests
{
    private const string ReviewSource = """
        {"seq":1,"t":0,"ev":"combat.start","d":{"schemaVersion":1,"territoryId":733,"fightId":"private-name","contentId":99887766554,"partyPosition":"D1","jobId":"Dragoon"}}
        {"seq":2,"t":0,"ev":"enc.target_seen","d":{"actorId":83920475,"objectId":83920475,"name":"private-name","entityKind":"Player","partyPos":"D1","jobId":"Dragoon","x":11,"z":2}}
        {"seq":3,"t":0,"ev":"enc.target_seen","d":{"actorId":83920999,"entityKind":"Boss","dataId":8159,"x":0,"z":-8}}
        {"seq":4,"t":1000,"ev":"sched.submit.ok","d":{"kind":"Gcd","actionId":1}}
        {"seq":5,"t":1200,"ev":"trust.move.plan","d":{"kind":"L0Analytic","x":2,"z":7,"reason":"private-name"}}
        {"seq":6,"t":1500,"ev":"enc.event","d":{"kind":"CastStarted","actorId":83920999,"actionId":707,"castType":2,"effectRange":8,"actorX":0,"actorZ":-8,"castTotalMs":4000}}
        {"seq":7,"t":1800,"ev":"frame.actors","d":{"actors":[{"id":83920475,"kind":"player","x":15,"z":6,"name":"private-name"}]}}
        {"seq":8,"t":2300,"phase":"private-phase","pt":100,"ev":"sched.submit.ok","d":{"kind":"Ogcd","actionId":3}}
        {"seq":9,"t":4100,"ev":"trust.move.plan","d":{"kind":"Takeover","x":8,"z":6}}
        {"seq":10,"t":5000,"ev":"sched.cast.cancel","msg":"private-name","d":{"actionId":5,"targetId":83920999}}
        {"seq":11,"t":5001,"ev":"cast_interrupted","d":{"actionId":5,"cause":"private-name"}}
        {"seq":12,"t":5500,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":83920999,"targetId":83920475,"actionId":707,"amount":60000,"label":"private-name"}}
        {"seq":13,"t":5510,"ev":"trust.hit.unplanned","d":{"actionId":707,"sourceEntityId":83920999,"playerX":15,"playerZ":6}}
        {"seq":14,"t":6000,"ev":"sched.submit.ok","d":{"kind":"Gcd","actionId":2}}
        {"seq":15,"t":8000,"ev":"combat.end","d":{"hadCombat":true,"durationMs":8000}}
        """;

    [Fact]
    public void ReviewCorrelatesPriorPlansAndDeduplicatesCancellationEvidence()
    {
        var parsed = StudioCombatLogParser.ParseJsonl(ReviewSource);
        Assert.Collection(parsed.Review,
            gap =>
            {
                Assert.Equal("gcd-gap", gap.Kind);
                Assert.Equal(5000, gap.GapMs);
                Assert.Equal(6000, gap.EndMs);
                Assert.Equal(1200, gap.Decision?.AtMs);
            },
            interruption =>
            {
                Assert.Equal("interruption", interruption.Kind);
                Assert.Equal(5u, interruption.ActionId);
                Assert.Equal(4100, interruption.Decision?.AtMs);
            },
            hit =>
            {
                Assert.Equal("unplanned-hit", hit.Kind);
                Assert.Equal(707u, hit.ActionId);
                Assert.Equal(8f, hit.Decision?.X);
            });
        Assert.Contains(parsed.Frames, frame => frame.Hazards.Any(h => h.Id == 707u));
    }

    [Fact]
    public void ReviewExcludesDisabledAndMeasuredLongRecasts()
    {
        var result = StudioCombatLogParser.ParseJsonl("""
            {"t":0,"ev":"sched.submit.ok","d":{"kind":"Gcd"}}
            {"t":1000,"ev":"sched.no_decision","d":{"gcdDurMs":5000}}
            {"t":6000,"ev":"sched.submit.ok","d":{"kind":"Gcd"}}
            {"t":6200,"ev":"combat.toggle","d":{"toggle":"paused","value":true}}
            {"t":14500,"ev":"combat.toggle","d":{"toggle":"paused","value":false}}
            {"t":15000,"ev":"sched.submit.ok","d":{"kind":"Gcd"}}
            """);
        Assert.Empty(result.Review);
    }

    [Fact]
    public void FixturePreservesLostRecordsWithoutExposingTheirDetailsOrReportingFalseGaps()
    {
        const string drop = """
            {"t":3000,"ev":"log.dropped","d":{"dropped":3,"reason":"private-reason"}}
            """;
        var log = ReviewSource.Replace("{\"seq\":9,", drop + "\n{\"seq\":9,", StringComparison.Ordinal);
        Assert.DoesNotContain(StudioCombatLogParser.ParseJsonl(log).Review, row => row.Kind == "gcd-gap");
        var slice = ExportReviewSlice(log, 500, 7000);
        Assert.DoesNotContain(StudioCombatLogParser.ParseJsonl(slice).Review, row => row.Kind == "gcd-gap");
        var row = Assert.Single(slice.Split('\n'), line => line.Contains("log.dropped", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(row);
        Assert.Equal(2500L, record.RootElement.GetProperty("t").GetInt64());
        Assert.Equal("combat", record.RootElement.GetProperty("cat").GetString());
        Assert.Equal(3, record.RootElement.GetProperty("d").GetProperty("dropped").GetInt32());
        Assert.DoesNotContain("private-", slice);
    }

    private static string ExportReviewSlice(string log, long from, long to)
    {
        using var zip = new ZipArchive(new MemoryStream(CombatLogFixture.CreateArchive(log, from, to)));
        using var input = new StreamReader(zip.GetEntry("slice.jsonl")!.Open());
        return input.ReadToEnd();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FixtureRestoresOnlyActiveLinksStatusesAndCastsAndReportsOnlyLocalInterruptions(bool withLocation)
    {
        var log = """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"partyPosition":"D1","jobId":"Dragoon"}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":11,"entityKind":"Player","partyPos":"D1","x":1,"z":1}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":12,"entityKind":"Player","partyPos":"D2","x":1,"z":1}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":13,"entityKind":"Boss","x":1,"z":1}}
            {"t":100,"ev":"enc.phase.enter","d":{"phaseName":"private-first"}}
            {"t":200,"ev":"enc.event","d":{"kind":"Tether","actorId":13,"targetId":11,"actionId":7}}
            {"t":250,"ev":"enc.event","d":{"kind":"Tether","actorId":13,"targetId":12,"actionId":7}}
            {"t":300,"ev":"enc.event","d":{"kind":"Tether","actorId":13,"targetId":11,"actionId":8}}
            {"t":350,"ev":"enc.event","d":{"kind":"TetherBroken","actorId":13,"targetId":12,"actionId":7}}
            {"t":400,"ev":"enc.event","d":{"kind":"TetherBroken","actorId":13,"actionId":8}}
            {"t":450,"ev":"enc.event","d":{"kind":"StatusApplied","actorId":13,"targetId":11,"actionId":9}}
            {"t":500,"ev":"enc.event","d":{"kind":"StatusApplied","actorId":13,"targetId":11,"actionId":10,"durationMs":100}}
            {"t":600,"ev":"enc.event","d":{"kind":"CastStarted","actorId":13,"actionId":707,"castTotalMs":4000}}
            {"t":700,"ev":"enc.event","d":{"kind":"CastStarted","actorId":12,"actionId":707,"castTotalMs":4000}}
            {"t":800,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":13,"actionId":707}}
            {"t":2100,"ev":"enc.event","d":{"kind":"CastCancelled","actorId":12,"actionId":707}}
            {"t":2200,"ev":"enc.event","d":{"kind":"CastCancelled","actorId":13,"actionId":6}}
            {"t":2300,"ev":"enc.event","d":{"kind":"CastCancelled","actorId":11,"actionId":5}}
            {"t":3000,"ev":"enc.phase.transition","d":{"toPhase":"private-second"}}
            {"t":3100,"ev":"enc.event","d":{"kind":"TetherBroken","actorId":13,"targetId":11,"actionId":7}}
            {"t":3500,"ev":"trust.phase","d":{"phase":"private-third"}}
            {"t":4600,"phase":"private-fourth","pt":600,"ev":"log.dropped","d":{}}
            {"t":5000,"ev":"combat.end","d":{"durationMs":5000}}
            """;
        if (!withLocation)
            log = log.Replace(",\"x\":1,\"z\":1", string.Empty, StringComparison.Ordinal);
        var review = Assert.Single(StudioCombatLogParser.ParseJsonl(log).Review);
        Assert.Equal(5u, review.ActionId);
        using var zip = new ZipArchive(new MemoryStream(CombatLogFixture.CreateArchive(log, 2000, 4800)));
        using var input = new StreamReader(zip.GetEntry("slice.jsonl")!.Open());
        using var expected = new StreamReader(zip.GetEntry("case.json")!.Open());
        var slice = input.ReadToEnd();
        var manifest = expected.ReadToEnd();
        Assert.DoesNotContain("private-", slice);
        Assert.DoesNotContain("private-", manifest);
        using var doc = JsonDocument.Parse(manifest);
        var incident = Assert.Single(doc.RootElement.GetProperty("incidents").EnumerateArray());
        Assert.Equal(300, incident.GetProperty("atMs").GetInt64());
        Assert.Equal(5, incident.GetProperty("actionId").GetInt32());
        var tape = ReplayInputLoader.LoadFromCombatLogJsonl(slice);
        Assert.Equal([1000L, 1500L, 2000L], tape.RecordedPhaseStartMs);
        var link = Assert.Single(tape.Events, e => e.Kind == ReplayTimelineEventKind.Tether);
        var broken = Assert.Single(tape.Events, e => e.Kind == ReplayTimelineEventKind.TetherBroken);
        Assert.Equal(0, link.AtMs);
        Assert.Equal(1100, broken.AtMs);
        Assert.Equal((link.SourceActorId, link.TargetActorId, link.ActionId), (broken.SourceActorId, broken.TargetActorId, broken.ActionId));
        Assert.Equal(9u, Assert.Single(tape.Events, e => e.Kind == ReplayTimelineEventKind.StatusApplied).ActionId);
        var cast = Assert.Single(tape.Events, e => e.Kind == ReplayTimelineEventKind.CastStarted);
        Assert.NotEqual(link.SourceActorId, cast.SourceActorId);
        Assert.Equal(2700L, cast.CastDurationMs);
    }

    [Fact]
    public void ReplayLauncherNavigatesWithoutPuttingLogPathsInTheUrl()
    {
        var args = new List<string>();
        DutyFlowStudioLauncher.AppendStudioArguments(args, null, null, @"C:\Logs", null, "en", "ignored", openLatestReplay: true);
        Assert.Contains("--open-latest-replay", args);
        Assert.DoesNotContain("--open-duty", args);
        Assert.Contains(@"C:\Logs", args);
        var url = DutyFlowStudioLauncher.BuildStudioUrl(40001, null, openLatestReplay: true);
        Assert.Equal("http://127.0.0.1:40001/#tab=replay&latest=1", url);
        Assert.Equal(url, AEAssist4.Studio.Program.BuildLaunchUrl(new Uri("http://127.0.0.1:40001/"), null, true));
    }

    [Fact]
    public async Task LatestCompletedLogExportsAReplayablePrivateSlice()
    {
        var root = Directory.CreateTempSubdirectory("ae4-review-");
        var ct = TestContext.Current.CancellationToken;
        try
        {
            await using var server = StartIsolatedStudioServer(root.FullName);
            using var client = new HttpClient();
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "logs", "combats"));
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "01.jsonl"), ReviewSource, ct);
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "02.jsonl"), """{"ev":"combat.end","d":{"hadCombat":false}}""", ct);
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "03.jsonl"), """{"ev":"combat.start"}""", ct);
            using var unauth = await client.PostAsync(new Uri(server.BaseUri, "/api/replay/latest"), null, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
            using var latest = await PostJsonAsync(client, server, "/api/replay/latest", "{}");
            Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
            using var payload = JsonDocument.Parse(await latest.Content.ReadAsStringAsync(ct));
            var path = payload.RootElement.GetProperty("inputPath").GetString();
            Assert.Equal(Path.Combine("combats", "01.jsonl"), path);
            Assert.Equal(3, payload.RootElement.GetProperty("log").GetProperty("review").GetArrayLength());

            var body = JsonSerializer.Serialize(new { inputPath = path, fromMs = 2000L, toMs = 5800L });
            using var download = await PostJsonAsync(client, server, "/api/replay/fixture", body);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("application/zip", download.Content.Headers.ContentType?.MediaType);
            var bytes = await download.Content.ReadAsByteArrayAsync(ct);
            var zipPath = Path.Combine(root.FullName, "fixture.zip");
            Assert.Equal(0, await AEAssist4.CombatReplay.Program.Main(["export-fixture",
                "--combat-log", Path.Combine(folder.FullName, "01.jsonl"), "--from-ms", "2000", "--to-ms", "5800", "--out-file", zipPath]));
            Assert.Equal(bytes, await File.ReadAllBytesAsync(zipPath, ct));
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                Assert.Equal(["slice.jsonl", "case.json"], archive.Entries.Select(entry => entry.FullName));
                foreach (var entry in archive.Entries)
                {
                    using var reader = new StreamReader(entry.Open());
                    var content = await reader.ReadToEndAsync(ct);
                    foreach (var privateValue in new[] { "83920475", "83920999", "99887766554", "private-name", "private-phase", "contentId" })
                        Assert.DoesNotContain(privateValue, content);
                    if (entry.FullName == "case.json")
                    {
                        using var doc = JsonDocument.Parse(content);
                        Assert.Collection(doc.RootElement.GetProperty("incidents").EnumerateArray(),
                            item =>
                            {
                                Assert.Equal("interruption", item.GetProperty("kind").GetString());
                                Assert.Equal(3000, item.GetProperty("atMs").GetInt64());
                                Assert.Equal(5, item.GetProperty("actionId").GetInt32());
                            },
                            item => Assert.Equal(3510, item.GetProperty("atMs").GetInt64()));
                    }
                    else
                    {
                        Assert.Contains("sched.cast.cancel", content);
                        Assert.Contains("cast_interrupted", content);
                    }
                }
            }

            var timeline = ReplayInputLoader.LoadFromCombatLogFile(zipPath);
            Assert.Equal(3800L, timeline.DurationMs);
            Assert.Equal([200L], timeline.RecordedPhaseStartMs);
            var actor = Assert.Single(timeline.Actors, item => item.Kind == ReplayEntityKind.Player);
            Assert.Contains(actor.Waypoints, waypoint => waypoint.X == 15f && waypoint.Z == 6f);
            var cast = Assert.Single(timeline.Events, item => item.Kind == ReplayTimelineEventKind.CastStarted);
            Assert.Equal(3500L, cast.CastDurationMs);
            var effect = Assert.Single(timeline.Events, item => item.Kind == ReplayTimelineEventKind.ActionEffect);
            Assert.Equal(3500L, effect.AtMs);
            Assert.Equal(actor.ActorId, effect.TargetActorId);
            Assert.Equal(cast.SourceActorId, effect.SourceActorId);

            using var invalid = await PostJsonAsync(client, server, "/api/replay/fixture",
                JsonSerializer.Serialize(new { inputPath = path, fromMs = 6000L, toMs = 5000L }));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}

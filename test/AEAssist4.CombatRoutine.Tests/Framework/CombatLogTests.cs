using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Framework;

// 战斗日志全局静态门面测试集合：禁止与其他修改 CombatLog.Current 的测试并行执行。
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CombatLogCollection
{
    public const string Name = "CombatLog";
}

// `CombatLog` / `CombatLogSession` / `CombatLogWriter` / `CombatLogToolsLauncher` 的行为测试。
[Collection(CombatLogCollection.Name)]
public sealed class CombatLogTests : IDisposable
{
    private readonly string _tempDir;

    public CombatLogTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-combatlog-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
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
    public void JsonlEnvelopeAndStartEndMetadataMatchSchemaV1()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.2.3-default", clock);
        CombatLog.SetCurrent(session);

        var startInfo = new CombatLogStartInfo(
            TerritoryId: 1234,
            ContentId: 999,
            DutyName: "M1S",
            JobId: "Bard",
            JobCode: "brd",
            RotationKey: "bard-ai",
            RotationName: "BardAI",
            RuntimeSessionId: 42,
            Trigger: CombatStartTrigger.InCombat,
            EncounterTimeline: "enc.json",
            JobTimeline: "job.json",
            VerboseLog: true,
            CoreVersion: "1.2.3-test",
            StartedAtMonoMs: 1_000,
            CombatElapsedMs: 0,
            CountdownRemainingMs: null,
            FrameSeq: 1,
            PhaseId: "p1",
            PhaseElapsedMs: 0);

        session.BeginFight(in startInfo);
        var activePath = session.ActiveFilePath;
        Assert.NotNull(activePath);
        Assert.True(session.IsFightActive);
        Assert.True(CombatLog.IsActive);

        clock.Advance(250);
        session.UpdateContext(
            sampledAtMs: 1_250,
            combatElapsedMs: 250,
            countdownRemainingMs: null,
            frameSeq: 15,
            phaseId: "p1",
            phaseElapsedMs: 250,
            inCombat: true);

        CombatLog.Debug(CombatLogCategory.Frame, "frame.tick");
        CombatLog.Info(
            CombatLogCategory.Enc,
            "enc.phase.sync",
            "EncounterPhaseTracker",
            "phase synced",
            CombatLog.Field("deltaMs", 12),
            CombatLog.Field("entityId", 0x8000_0000_0000_0001UL),
            CombatLog.Field("ratio", 0.75),
            CombatLog.Field("active", true),
            CombatLog.FieldNull("note"),
            CombatLog.FieldObj("meta", CombatLogField.Str("kind", "sync")),
            CombatLog.FieldArr("tags", CombatLogField.Item("a"), CombatLogField.Item(2)));
        CombatLog.Warning(CombatLogCategory.Target, "target.switch", "TargetSelector", null);
        CombatLog.Error(CombatLogCategory.Acr, "acr.fault", "BardAI", "err");

        clock.Advance(750);
        session.EndFight(CombatEndReason.CombatEnded);

        Assert.False(session.IsFightActive);
        Assert.False(CombatLog.IsActive);
        Assert.Null(session.ActiveFilePath);

        var bytes = File.ReadAllBytes(activePath);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

        var lines = File.ReadAllLines(activePath, Encoding.UTF8);
        Assert.Equal(6, lines.Length);

        using var startDoc = JsonDocument.Parse(lines[0]);
        var startRoot = startDoc.RootElement;
        var startKeys = startRoot.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(["seq", "t", "m", "f", "lvl", "cat", "ev", "phase", "pt", "src", "d"], startKeys);
        Assert.Equal(1, startRoot.GetProperty("seq").GetInt32());
        Assert.Equal("inf", startRoot.GetProperty("lvl").GetString());
        Assert.Equal("combat", startRoot.GetProperty("cat").GetString());
        Assert.Equal("combat.start", startRoot.GetProperty("ev").GetString());

        var startData = startRoot.GetProperty("d");
        Assert.Equal(1, startData.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("1.2.3-test", startData.GetProperty("coreVersion").GetString());
        Assert.Equal(1234u, startData.GetProperty("territoryId").GetUInt32());
        Assert.Equal(999u, startData.GetProperty("contentId").GetUInt32());
        Assert.Equal("M1S", startData.GetProperty("dutyName").GetString());
        Assert.Equal("Bard", startData.GetProperty("jobId").GetString());
        Assert.Equal("BRD", startData.GetProperty("jobCode").GetString());
        Assert.Equal("bard-ai", startData.GetProperty("rotationKey").GetString());
        Assert.Equal("BardAI", startData.GetProperty("rotationName").GetString());
        Assert.Equal(42, startData.GetProperty("runtimeSessionId").GetInt64());
        Assert.Equal("in_combat", startData.GetProperty("trigger").GetString());
        Assert.Equal("enc.json", startData.GetProperty("encounterTimeline").GetString());
        Assert.Equal("job.json", startData.GetProperty("jobTimeline").GetString());
        Assert.True(startData.GetProperty("verboseLog").GetBoolean());
        Assert.True(DateTimeOffset.TryParse(startData.GetProperty("startedAtUtc").GetString(), out _));

        using var zeroFieldDoc = JsonDocument.Parse(lines[1]);
        var zeroRoot = zeroFieldDoc.RootElement;
        Assert.Equal(2, zeroRoot.GetProperty("seq").GetInt32());
        Assert.Equal("dbg", zeroRoot.GetProperty("lvl").GetString());
        Assert.Equal("frame", zeroRoot.GetProperty("cat").GetString());
        Assert.False(zeroRoot.TryGetProperty("src", out _));
        Assert.False(zeroRoot.TryGetProperty("msg", out _));
        Assert.False(zeroRoot.TryGetProperty("d", out _));

        using var richDoc = JsonDocument.Parse(lines[2]);
        var richRoot = richDoc.RootElement;
        var richKeys = richRoot.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(["seq", "t", "m", "f", "lvl", "cat", "ev", "phase", "pt", "src", "msg", "d"], richKeys);
        var richData = richRoot.GetProperty("d");
        Assert.Equal(12, richData.GetProperty("deltaMs").GetInt64());
        Assert.Equal(0x8000_0000_0000_0001UL, richData.GetProperty("entityId").GetUInt64());
        Assert.Equal(0.75, richData.GetProperty("ratio").GetDouble());
        Assert.True(richData.GetProperty("active").GetBoolean());
        Assert.Equal(JsonValueKind.Null, richData.GetProperty("note").ValueKind);
        Assert.Equal("sync", richData.GetProperty("meta").GetProperty("kind").GetString());
        Assert.Equal("a", richData.GetProperty("tags")[0].GetString());
        Assert.Equal(2, richData.GetProperty("tags")[1].GetInt64());

        using var endDoc = JsonDocument.Parse(lines[5]);
        var endRoot = endDoc.RootElement;
        Assert.Equal(6, endRoot.GetProperty("seq").GetInt32());
        Assert.Equal("combat.end", endRoot.GetProperty("ev").GetString());
        var endData = endRoot.GetProperty("d");
        Assert.Equal("combat_ended", endData.GetProperty("endReason").GetString());
        Assert.True(endData.GetProperty("hadCombat").GetBoolean());
        Assert.Equal(1_000, endData.GetProperty("durationMs").GetInt64());
        Assert.Equal(4, endData.GetProperty("totalEvents").GetInt64());
        Assert.Equal(0, endData.GetProperty("droppedEvents").GetInt64());
        Assert.Equal(1, endData.GetProperty("countsByLevel").GetProperty("dbg").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByLevel").GetProperty("inf").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByLevel").GetProperty("wrn").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByLevel").GetProperty("err").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByCategory").GetProperty("frame").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByCategory").GetProperty("enc").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByCategory").GetProperty("target").GetInt32());
        Assert.Equal(1, endData.GetProperty("countsByCategory").GetProperty("acr").GetInt32());
        Assert.Equal("p1", endData.GetProperty("finalPhaseId").GetString());
        Assert.Equal(250, endData.GetProperty("finalPhaseElapsedMs").GetInt64());
    }

    [Fact]
    public void CountdownNegativeRelativeTimeTransitionsToPositiveCombatTimeAndTracksPhase()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);

        var startInfo = new CombatLogStartInfo(
            TerritoryId: 500,
            ContentId: null,
            DutyName: null,
            JobId: "Warrior",
            JobCode: "WAR",
            RotationKey: null,
            RotationName: null,
            RuntimeSessionId: 7,
            Trigger: CombatStartTrigger.Countdown,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: false,
            CoreVersion: null,
            StartedAtMonoMs: 1_000,
            CombatElapsedMs: null,
            CountdownRemainingMs: 15_000,
            FrameSeq: 0,
            PhaseId: null,
            PhaseElapsedMs: 0);

        session.BeginFight(in startInfo);
        var path = session.ActiveFilePath!;

        clock.Advance(5_000);
        session.UpdateContext(
            sampledAtMs: 6_000,
            combatElapsedMs: null,
            countdownRemainingMs: 10_000,
            frameSeq: 12,
            phaseId: null,
            phaseElapsedMs: 0,
            inCombat: false);
        session.Write(CombatLogLevel.Info, CombatLogCategory.Sched, "sched.countdown");

        clock.Advance(10_500);
        session.UpdateContext(
            sampledAtMs: 16_500,
            combatElapsedMs: 500,
            countdownRemainingMs: null,
            frameSeq: 45,
            phaseId: "opener",
            phaseElapsedMs: 500,
            inCombat: true);
        session.UpdateTimelines("enc-v2.json", "job-v2.json");
        session.Write(CombatLogLevel.Info, CombatLogCategory.Plan, "plan.step");

        session.EndFight(CombatEndReason.Wipe);

        var lines = File.ReadAllLines(path, Encoding.UTF8);
        Assert.Equal(4, lines.Length);

        using var startDoc = JsonDocument.Parse(lines[0]);
        Assert.Equal(-15_000, startDoc.RootElement.GetProperty("t").GetInt64());
        Assert.False(startDoc.RootElement.TryGetProperty("f", out _));
        Assert.False(startDoc.RootElement.TryGetProperty("phase", out _));
        Assert.False(startDoc.RootElement.TryGetProperty("pt", out _));

        using var cdDoc = JsonDocument.Parse(lines[1]);
        Assert.Equal(-10_000, cdDoc.RootElement.GetProperty("t").GetInt64());
        Assert.Equal(6_000, cdDoc.RootElement.GetProperty("m").GetInt64());
        Assert.Equal(12, cdDoc.RootElement.GetProperty("f").GetInt64());
        Assert.False(cdDoc.RootElement.TryGetProperty("phase", out _));
        Assert.False(cdDoc.RootElement.TryGetProperty("pt", out _));

        using var combatDoc = JsonDocument.Parse(lines[2]);
        Assert.Equal(500, combatDoc.RootElement.GetProperty("t").GetInt64());
        Assert.Equal(16_500, combatDoc.RootElement.GetProperty("m").GetInt64());
        Assert.Equal(45, combatDoc.RootElement.GetProperty("f").GetInt64());
        Assert.Equal("opener", combatDoc.RootElement.GetProperty("phase").GetString());
        Assert.Equal(500, combatDoc.RootElement.GetProperty("pt").GetInt64());

        using var endDoc = JsonDocument.Parse(lines[3]);
        var endData = endDoc.RootElement.GetProperty("d");
        Assert.Equal("wipe", endData.GetProperty("endReason").GetString());
        Assert.True(endData.GetProperty("hadCombat").GetBoolean());
        Assert.Equal(15_500, endData.GetProperty("durationMs").GetInt64());
        Assert.Equal("enc-v2.json", endData.GetProperty("encounterTimeline").GetString());
        Assert.Equal("job-v2.json", endData.GetProperty("jobTimeline").GetString());
    }

    [Fact]
    public void MultipleFightsCreateSequentialFilesAndScopeChangedClosesPrevious()
    {
        var clock = new FakeClock(100);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);

        var firstStart = CreateStartInfo(101, "SCH", 100);
        session.BeginFight(in firstStart);
        var firstPath = session.ActiveFilePath!;
        session.Write(CombatLogLevel.Info, CombatLogCategory.Combat, "combat.hit");

        clock.Advance(200);
        var secondStart = CreateStartInfo(102, "PCT", 300);
        session.BeginFight(in secondStart);
        var secondPath = session.ActiveFilePath!;

        Assert.NotEqual(firstPath, secondPath);
        Assert.EndsWith("_T101_SCH_0001.jsonl", firstPath, StringComparison.Ordinal);
        Assert.EndsWith("_T102_PCT_0002.jsonl", secondPath, StringComparison.Ordinal);

        var firstLines = File.ReadAllLines(firstPath, Encoding.UTF8);
        Assert.Equal(3, firstLines.Length);
        using var firstEndDoc = JsonDocument.Parse(firstLines[2]);
        Assert.Equal("scope_changed", firstEndDoc.RootElement.GetProperty("d").GetProperty("endReason").GetString());

        session.EndFight(CombatEndReason.CombatEnded);
    }

    [Fact]
    public void SessionsSharingALogDirectoryPreserveEachFightWhenFileNamesCollide()
    {
        var clock = new FakeClock(100);
        var fixedUtc = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        var expectedStamp = fixedUtc.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string[] paths = new string[3];
        var attemptDir = Path.Combine(_tempDir, "collision");
        for (var i = 0; i < paths.Length; i++)
        {
            using var session = new CombatLogSession(attemptDir, "1.0.0", clock, utcNowProvider: () => fixedUtc);
            var start = CreateStartInfo(101, "SCH", 100) with { RuntimeSessionId = i + 1 };
            session.BeginFight(start);
            Assert.NotNull(session.ActiveFilePath);
            paths[i] = session.ActiveFilePath;
            session.EndFight(CombatEndReason.CombatEnded);
        }

        Assert.All(paths, p => Assert.StartsWith(expectedStamp, Path.GetFileName(p), StringComparison.Ordinal));
        Assert.Distinct(paths);
        for (var i = 0; i < paths.Length; i++)
        {
            var lines = File.ReadAllLines(paths[i]);
            Assert.Equal(2, lines.Length);
            using var record = JsonDocument.Parse(lines[0]);
            var fields = record.RootElement.GetProperty("d");
            Assert.Equal(i + 1, fields.GetProperty("runtimeSessionId").GetInt32());
            Assert.Equal(Path.GetFileNameWithoutExtension(paths[i]), fields.GetProperty("fightId").GetString());
        }
    }

    [Fact]
    public async Task RetentionPolicyPrunesOldestFilesAndPreservesActiveFile()
    {
        var clock = new FakeClock(0);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock, maxRetainedFiles: 5);

        var paths = new List<string>();
        for (var i = 1; i <= 8; i++)
        {
            clock.Advance(100);
            var start = CreateStartInfo((uint)(200 + i), "MCH", clock.ElapsedMs);
            session.BeginFight(in start);
            paths.Add(session.ActiveFilePath!);
            if (i < 8)
                session.EndFight(CombatEndReason.CombatEnded);
        }

        Assert.True(session.IsFightActive);
        await session.WaitForFlushAsync(TestContext.Current.CancellationToken);
        var retained = Directory.GetFiles(session.CombatsDirectory, "*.jsonl")
            .Select(Path.GetFileName)
            .OrderBy(static n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(5, retained.Length);
        Assert.DoesNotContain(Path.GetFileName(paths[0]), retained);
        Assert.DoesNotContain(Path.GetFileName(paths[1]), retained);
        Assert.DoesNotContain(Path.GetFileName(paths[2]), retained);
        Assert.Contains(Path.GetFileName(paths[7]), retained);
        Assert.True(File.Exists(session.ActiveFilePath));
    }

    [Fact]
    public void UnwritableCombatDirectoryAllowsFightToContinueAndRetriesAfterBackoff()
    {
        using var session = new CombatLogSession(_tempDir, "1.0.0");
        File.WriteAllText(session.CombatsDirectory, "occupied");
        session.BeginFight(CreateStartInfo(300, "MCH", 1_000));
        session.Write(CombatLogLevel.Info, CombatLogCategory.Job, "job.tick");
        Assert.False(session.IsFightActive);
        Assert.Null(session.ActiveFilePath);

        File.Delete(session.CombatsDirectory);
        session.BeginFight(CreateStartInfo(300, "MCH", 1_016));
        Assert.False(session.IsFightActive);
        session.BeginFight(CreateStartInfo(300, "MCH", 11_000));
        Assert.True(session.IsFightActive);
        var path = session.ActiveFilePath!;
        session.EndFight(CombatEndReason.CombatEnded);
        Assert.Equal(2, File.ReadAllLines(path).Length);
    }

    [Fact]
    public async Task FullQueueCountsDropsPreservesStartAndEndAndCompletesFlush()
    {
        var path = Path.Combine(_tempDir, "full.jsonl");
        using var gate = new ManualResetEventSlim();
        using var writer = new CombatLogWriter(path, new GatedClock(gate));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            Assert.True(writer.WriteStartRecord(1, 0, 0, 0, null, 0, null, null, null));
            for (var seq = 2; seq <= 16_384; seq++)
                Assert.True(WriteTick(seq));
            Assert.False(WriteTick(16_385));
            Assert.False(WriteTick(16_386));
            Assert.Equal(2, writer.DroppedCount);
            writer.WriteEndRecord(16_387, 0, 0, 0, null, 0, null, null, null);
            var flush = writer.WaitForFlushAsync(timeout.Token);
            gate.Set();
            await flush;
        }
        finally
        {
            gate.Set();
        }

        Assert.True(writer.CloseAndFlush(TimeSpan.FromSeconds(5)));
        var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(16_386, lines.Length);
        using var start = JsonDocument.Parse(lines[0]);
        using var dropped = JsonDocument.Parse(lines[^2]);
        using var end = JsonDocument.Parse(lines[^1]);
        Assert.Equal("combat.start", start.RootElement.GetProperty("ev").GetString());
        Assert.Equal("log.dropped", dropped.RootElement.GetProperty("ev").GetString());
        Assert.Equal(2, dropped.RootElement.GetProperty("d").GetProperty("dropped").GetInt32());
        Assert.InRange(dropped.RootElement.GetProperty("seq").GetInt32(), 16_385, 16_386);
        Assert.Equal("combat.end", end.RootElement.GetProperty("ev").GetString());
        Assert.Equal(16_387, end.RootElement.GetProperty("seq").GetInt32());

        bool WriteTick(int seq) => writer.WriteEventRecord(
            seq, 0, 0, 0, CombatLogLevel.Debug, CombatLogCategory.Frame, "frame.tick", null, 0, null, null, null);
    }

    [Fact]
    public async Task FailedConsumerReleasesPendingFlushAndStopsAcceptingEvents()
    {
        using var gate = new ManualResetEventSlim();
        using var writer = new CombatLogWriter(Path.Combine(_tempDir, "failure.jsonl"), new GatedClock(gate, fail: true));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var flush = writer.WaitForFlushAsync(timeout.Token);
        gate.Set();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await flush);
        Assert.False(timeout.IsCancellationRequested);
        Assert.False(writer.WriteEventRecord(
            2, 0, 0, 0, CombatLogLevel.Debug, CombatLogCategory.Frame, "frame.tick", null, 0, null, null, null));
    }

    [Fact]
    public async Task ActiveFightFileAllowsConcurrentSharedReadWhileWriting()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);

        var start = CreateStartInfo(300, "WHM", 1_000);
        session.BeginFight(in start);
        session.Write(CombatLogLevel.Info, CombatLogCategory.Job, "job.live", "WhmAI", "still active");

        await session.WaitForFlushAsync(TestContext.Current.CancellationToken);

        Assert.True(session.IsFightActive);
        using var readStream = new FileStream(
            session.ActiveFilePath!,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(readStream, Encoding.UTF8);
        var content = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);

        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        using var eventDoc = JsonDocument.Parse(lines[1]);
        Assert.Equal("job.live", eventDoc.RootElement.GetProperty("ev").GetString());
        Assert.Equal("still active", eventDoc.RootElement.GetProperty("msg").GetString());
    }

    [Fact]
    public void DisposeFlushesAllQueuedEventsAndEndsFightWithShutdown()
    {
        var clock = new FakeClock(500);
        var session = new CombatLogSession(_tempDir, "1.0.0", clock);

        var start = CreateStartInfo(400, "BRD", 500);
        session.BeginFight(in start);
        var filePath = session.ActiveFilePath!;

        for (var i = 0; i < 500; i++)
        {
            session.Write(
                CombatLogLevel.Debug,
                CombatLogCategory.Sched,
                "sched.tick",
                "CombatScheduler",
                null,
                CombatLogField.Int("idx", i));
        }

        clock.Advance(1_200);
        session.Dispose();

        Assert.False(session.IsFightActive);
        var lines = File.ReadAllLines(filePath, Encoding.UTF8);
        Assert.Equal(502, lines.Length);

        using var endDoc = JsonDocument.Parse(lines[^1]);
        var endData = endDoc.RootElement.GetProperty("d");
        Assert.Equal("shutdown", endData.GetProperty("endReason").GetString());
        Assert.Equal(500, endData.GetProperty("totalEvents").GetInt64());
        Assert.Equal(500, endData.GetProperty("countsByLevel").GetProperty("dbg").GetInt32());
    }

    [Fact]
    public void StaticFacadeNoOpsSafelyWhenInactiveOrNull()
    {
        CombatLog.ClearCurrent();
        Assert.False(CombatLog.IsActive);

        CombatLog.Debug(CombatLogCategory.Combat, "noop.dbg");
        CombatLog.Info(CombatLogCategory.Sched, "noop.inf", "src", "msg", CombatLog.Field("k", 1));
        CombatLog.Warning(CombatLogCategory.Plan, "noop.wrn");
        CombatLog.Error(CombatLogCategory.Req, "noop.err");
        CombatLog.Write(CombatLogLevel.Info, CombatLogCategory.Frame, "noop.write");

        using var session = new CombatLogSession(_tempDir, "1.0.0", new FakeClock(0));
        CombatLog.SetCurrent(session);
        Assert.False(CombatLog.IsActive);
        CombatLog.Info(CombatLogCategory.Combat, "inactive.fight");
        Assert.False(Directory.Exists(session.CombatsDirectory));
    }

    [Fact]
    public void ToolsLauncherResolvesPackScriptAndFormatsArguments()
    {
        var runtimeRoot = Path.Combine(_tempDir, "runtime");
        var coreDir = Path.Combine(runtimeRoot, "Core");
        var logDir = Path.Combine(_tempDir, "logs");
        Directory.CreateDirectory(coreDir);

        Assert.Null(CombatLogToolsLauncher.ResolvePackScriptPath(runtimeRoot, coreDir));

        var repoRoot = Path.Combine(_tempDir, "repo");
        var devCoreDir = Path.Combine(repoRoot, "Output", "Debug", "AEAssist4", "Core");
        var devRuntimeRoot = Path.Combine(repoRoot, "Output", "Debug", "AEAssist4");
        var toolsDir = Path.Combine(repoRoot, "tools");
        Directory.CreateDirectory(devCoreDir);
        Directory.CreateDirectory(toolsDir);
        var devScript = Path.Combine(toolsDir, "pack-combat-logs.bat");
        File.WriteAllText(devScript, "@echo off\n");

        Assert.Equal(
            Path.GetFullPath(devScript),
            CombatLogToolsLauncher.ResolvePackScriptPath(devRuntimeRoot, devCoreDir));

        var coreScript = Path.Combine(coreDir, "pack-combat-logs.bat");
        File.WriteAllText(coreScript, "@echo off\n");
        Assert.Equal(
            Path.GetFullPath(coreScript),
            CombatLogToolsLauncher.ResolvePackScriptPath(runtimeRoot, coreDir));

        var runtimeScript = Path.Combine(runtimeRoot, "pack-combat-logs.bat");
        File.WriteAllText(runtimeScript, "@echo off\n");
        Assert.Equal(
            Path.GetFullPath(runtimeScript),
            CombatLogToolsLauncher.ResolvePackScriptPath(runtimeRoot, coreDir));

        var captured = new List<ProcessStartInfo>();
        var launcher = new CombatLogToolsLauncher(psi =>
        {
            captured.Add(psi);
            return new Process();
        });

        var openRes = launcher.OpenLogDirectory(logDir);
        Assert.True(openRes.Ok);
        Assert.Null(openRes.Error);
        Assert.True(Directory.Exists(logDir));
        var openPsi = Assert.Single(captured);
        Assert.Equal(logDir, openPsi.FileName);
        Assert.True(openPsi.UseShellExecute);

        captured.Clear();
        var combatsDir = Path.Combine(logDir, "combats");
        Directory.CreateDirectory(combatsDir);
        File.WriteAllText(Path.Combine(combatsDir, "fight-01.jsonl"), "{\"ok\":true}\n");

        var packRes = launcher.LaunchPackRecentLogs(logDir, runtimeRoot, coreDir, count: 15);
        Assert.True(packRes.Ok, packRes.Error);
        Assert.Null(packRes.Error);
        var packPsi = Assert.Single(captured);
        Assert.Equal("explorer.exe", packPsi.FileName);
        Assert.False(packPsi.UseShellExecute);
        Assert.Equal(string.Empty, packPsi.Arguments);
        Assert.Equal(2, packPsi.ArgumentList.Count);
        Assert.Equal("/select,", packPsi.ArgumentList[0]);
        Assert.True(File.Exists(packPsi.ArgumentList[1]));

        var missingRes = launcher.LaunchPackRecentLogs(Path.Combine(_tempDir, "empty-logs"), Path.Combine(_tempDir, "empty"), null);
        Assert.False(missingRes.Ok);
        Assert.NotNull(missingRes.Error);
    }

    [Fact]
    public void CountdownToPullWindowMaintainsContinuousRelativeTimeWithoutTenSecondJump()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);

        var startInfo = new CombatLogStartInfo(
            TerritoryId: 500,
            ContentId: null,
            DutyName: null,
            JobId: "Bard",
            JobCode: "BRD",
            RotationKey: null,
            RotationName: null,
            RuntimeSessionId: 1,
            Trigger: CombatStartTrigger.Countdown,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: false,
            CoreVersion: "1.0.0",
            StartedAtMonoMs: 1_000,
            CombatElapsedMs: null,
            CountdownRemainingMs: 10_000,
            FrameSeq: 1,
            PhaseId: null,
            PhaseElapsedMs: 0);

        session.BeginFight(in startInfo);
        var path = session.ActiveFilePath!;

        // 倒计时进行中（m=5_000, cd=6_000 -> 归零点=11_000, t=-6_000）
        clock.Advance(4_000);
        session.UpdateContext(5_000, combatElapsedMs: null, countdownRemainingMs: 6_000, frameSeq: 2, phaseId: null, phaseElapsedMs: 0, inCombat: false);
        session.Write(CombatLogLevel.Info, CombatLogCategory.Sched, "sched.cd");

        // 倒计时归零后、尚未进战前的开怪窗口帧（m=11_100, cd=null, combat=null）-> t 应为 100 而非 10_100
        clock.Advance(6_100);
        session.UpdateContext(11_100, combatElapsedMs: null, countdownRemainingMs: null, frameSeq: 3, phaseId: null, phaseElapsedMs: 0, inCombat: false);
        session.Write(CombatLogLevel.Info, CombatLogCategory.Sched, "sched.pull");

        // 进战后改用 combatElapsedMs
        clock.Advance(150);
        session.UpdateContext(11_250, combatElapsedMs: 150, countdownRemainingMs: null, frameSeq: 4, phaseId: null, phaseElapsedMs: 150, inCombat: true);
        session.Write(CombatLogLevel.Info, CombatLogCategory.Combat, "combat.hit");

        session.EndFight(CombatEndReason.CombatEnded);

        var lines = File.ReadAllLines(path, Encoding.UTF8);
        Assert.Equal(5, lines.Length);
        using var cdDoc = JsonDocument.Parse(lines[1]);
        using var pullDoc = JsonDocument.Parse(lines[2]);
        using var combatDoc = JsonDocument.Parse(lines[3]);
        Assert.Equal(-6_000, cdDoc.RootElement.GetProperty("t").GetInt64());
        Assert.Equal(100, pullDoc.RootElement.GetProperty("t").GetInt64());
        Assert.Equal(150, combatDoc.RootElement.GetProperty("t").GetInt64());
    }

    [Fact]
    public void StartMetadataIncludesToggleAndDutyModeFieldsOnlyWhenProvided()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);

        var omittedInfo = CreateStartInfo(339, "PLD", 1_000);
        session.BeginFight(in omittedInfo);
        var omittedPath = session.ActiveFilePath!;
        session.EndFight(CombatEndReason.CombatEnded);

        clock.Advance(1_000);
        var richInfo = CreateStartInfo(339, "PLD", 2_000) with
        {
            AoeEnabled = false,
            BurstEnabled = true,
            AutoMitigationEnabled = false,
            AutoInterruptEnabled = true,
            ProactiveAttackEnabled = false,
            DutyMode = "HighEnd"
        };
        session.BeginFight(in richInfo);
        var richPath = session.ActiveFilePath!;
        session.EndFight(CombatEndReason.CombatEnded);

        using var omittedDoc = JsonDocument.Parse(File.ReadAllLines(omittedPath, Encoding.UTF8)[0]);
        var omittedData = omittedDoc.RootElement.GetProperty("d");
        Assert.False(omittedData.TryGetProperty("aoeEnabled", out _));
        Assert.False(omittedData.TryGetProperty("burstEnabled", out _));
        Assert.False(omittedData.TryGetProperty("autoMitigation", out _));
        Assert.False(omittedData.TryGetProperty("autoInterrupt", out _));
        Assert.False(omittedData.TryGetProperty("proactiveAttack", out _));
        Assert.False(omittedData.TryGetProperty("dutyMode", out _));

        using var richDoc = JsonDocument.Parse(File.ReadAllLines(richPath, Encoding.UTF8)[0]);
        var richData = richDoc.RootElement.GetProperty("d");
        Assert.False(richData.GetProperty("aoeEnabled").GetBoolean());
        Assert.True(richData.GetProperty("burstEnabled").GetBoolean());
        Assert.False(richData.GetProperty("autoMitigation").GetBoolean());
        Assert.True(richData.GetProperty("autoInterrupt").GetBoolean());
        Assert.False(richData.GetProperty("proactiveAttack").GetBoolean());
        Assert.Equal("HighEnd", richData.GetProperty("dutyMode").GetString());
    }

    [Fact]
    public void BoundaryWindowPrioritizesRecentFailuresBeforeProjectionTrimsTheList()
    {
        var clock = new FakeClock(0);
        var meter = new BoundaryDiagnostics(clock);
        var error = new IOException();
        var size = DebugProjectionLimits.Default.MaxCollectionItems;
        for (var i = 0; i <= size; ++i)
        {
            clock.Advance(1);
            meter.Observe(error, "Source.cs", "Read", i);
        }
        clock.Advance(1);
        meter.Observe(error, "Source.cs", "Read", 1);

        var snapshot = meter.Project();
        var rows = snapshot["sites"]!.AsArray();
        Assert.Equal(size, rows.Count);
        Assert.Equal(size + 1, snapshot["totalSites"]!.GetValue<int>());
        Assert.True(snapshot["sitesTruncated"]!.GetValue<bool>());
        Assert.Equal(1, rows[0]!["line"]!.GetValue<int>());
        Assert.Equal(2L, rows[0]!["count"]!.GetValue<long>());
        Assert.Equal(size, rows[1]!["line"]!.GetValue<int>());
        Assert.DoesNotContain(rows, row => row!["line"]!.GetValue<int>() == 0);
        Assert.Equal(0L, snapshot["overflow"]!.GetValue<long>());
    }

    [Fact]
    public void BoundaryCountersKeepTrackingKnownSitesAfterReachingCapacity()
    {
        var meter = new BoundaryDiagnostics(new FakeClock(0));
        var error = new IOException();
        for (var line = 1; line <= 512; line++)
            Assert.True(meter.Observe(error, "Host.cs", "Request", line));
        Assert.False(meter.Observe(error, "Host.cs", "Request", 513));
        Assert.False(meter.Observe(error, "Host.cs", "Request", 1));

        var empty = meter.Project(0);
        Assert.Empty(empty["sites"]!.AsArray());
        Assert.Equal(512, empty["totalSites"]!.GetValue<int>());
        Assert.True(empty["sitesTruncated"]!.GetValue<bool>());

        var snapshot = meter.Project(512);
        Assert.False(snapshot.ContainsKey("sitesTruncated"));
        Assert.Equal(1L, snapshot["overflow"]!.GetValue<long>());
        var sites = snapshot["sites"]!.AsArray();
        Assert.Equal(512, sites.Count);
        Assert.Equal(2L, sites.Single(row => row!["line"]!.GetValue<int>() == 1)!["count"]!.GetValue<long>());
    }

    [Fact]
    public void BoundaryFailuresCountEveryFallbackButSampleOnlyOncePerMinutePerSite()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);
        CombatLog.SetCurrent(session);
        session.BeginFight(CreateStartInfo(300, "WHM", clock.ElapsedMs));
        var path = session.ActiveFilePath;
        Assert.NotNull(path);
        var meter = new BoundaryDiagnostics(clock);
        var error = new IOException("sensitive message");
        Assert.True(meter.Observe(error, "private/Native.cs", "Status", 34));
        clock.Advance(59_999);
        Assert.False(meter.Observe(error, "private/Native.cs", "Status", 34));
        Assert.True(meter.Observe(error, "private/Native.cs", "Charge", 65));
        clock.Advance(1);
        Assert.True(meter.Observe(error, "private/Native.cs", "Status", 34));
        session.EndFight(CombatEndReason.CombatEnded);

        var samples = File.ReadAllLines(path).Where(row => row.Contains("combat.boundary_fallback")).ToArray();
        Assert.Equal(3, samples.Length);
        Assert.Contains("Native.Status:34", samples[0]);
        Assert.Contains("Native.Charge:65", samples[1]);
        using var last = JsonDocument.Parse(samples[2]);
        Assert.Equal(3L, last.RootElement.GetProperty("d").GetProperty("count").GetInt64());
        Assert.DoesNotContain(samples, row => row.Contains("private") || row.Contains("sensitive"));
        var counters = meter.Project()["sites"]!.AsArray();
        Assert.Equal(2, counters.Count);
        Assert.Equal(3L, counters[0]!["count"]!.GetValue<long>());
    }

    private static CombatLogStartInfo CreateStartInfo(uint territoryId, string jobCode, long monoMs) => new(
        TerritoryId: territoryId,
        ContentId: null,
        DutyName: null,
        JobId: jobCode,
        JobCode: jobCode,
        RotationKey: null,
        RotationName: null,
        RuntimeSessionId: 1,
        Trigger: CombatStartTrigger.InCombat,
        EncounterTimeline: null,
        JobTimeline: null,
        VerboseLog: false,
        CoreVersion: "1.0.0",
        StartedAtMonoMs: monoMs);

    // 暂停消费者首次读时钟，稳定构造写入积压和后台故障。
    private sealed class GatedClock(ManualResetEventSlim gate, bool fail = false) : IClock
    {
        public long ElapsedMs
        {
            get
            {
                gate.Wait(TestContext.Current.CancellationToken);
                return fail ? throw new IOException("reader failed") : 0;
            }
        }

        public long ElapsedMicroseconds => ElapsedMs * 1_000;
    }

    private sealed class FakeClock(long initialMs) : IClock
    {
        private long _elapsedMs = initialMs;

        public long ElapsedMs => _elapsedMs;

        public long ElapsedMicroseconds => _elapsedMs * 1_000L;

        public void Advance(long deltaMs) => _elapsedMs += deltaMs;
    }
}

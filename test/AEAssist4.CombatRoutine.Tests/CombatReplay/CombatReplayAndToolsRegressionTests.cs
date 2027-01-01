using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Waymarks;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using System.Numerics;
using System.Text.Json;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.CombatReplay;

/// <summary>
/// TLS-027 回归测试：覆盖 <see cref="FflogsV2Client.ValidateReportCode"/> 报告码校验、
/// <see cref="RaidBuffCatalog.ExtractPartyRaidBuffs"/> 多目标键隔离，
/// 以及 <see cref="WaymarkSlotJson.ToFieldMarkerState"/> 非有限坐标防护。
/// （注：<c>DutyDataValidator</c> 所在的 <c>AEAssist4.DutyDataGen</c> 暂未由本测试工程引用，后续独立测试工程覆盖。）
/// </summary>
public sealed class CombatReplayAndToolsRegressionTests
{
    [Theory]
    [InlineData("abcXYZ012-34_56")]
    [InlineData("R")]
    public void ValidateReportCodeAcceptsSafeAsciiCodes(string code)
    {
        FflogsV2Client.ValidateReportCode(code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../escape")]
    [InlineData("bad/code")]
    [InlineData("bad\\code")]
    [InlineData("bad..code")]
    [InlineData("bad code")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void ValidateReportCodeRejectsUnsafeOrOversizedCodes(string? code)
    {
        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode(code));
    }

    [Fact]
    public void RaidBuffCatalogTracksOpenWindowsPerTargetSeparately()
    {
        var timeline = new ReplayFightTimeline
        {
            FightKey = "raid-buff-multi-target",
            DurationMs = 30_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Scholar,
                    Role = JobRole.Healer,
                    PartyPosition = PartyPosition.H2,
                },
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 10UL,
                    Kind = ReplayEntityKind.Boss,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 11UL,
                    Kind = ReplayEntityKind.Boss,
                },
            ],
            Events =
            [
                // 同一学者对两个目标施加连环计（1221），仅移除目标 10 时不得提前关闭目标 11。
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 1,
                    TargetActorId = 10,
                    ActionId = 1221u,
                },
                new ReplayTimelineEvent
                {
                    Sequence = 2,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 1,
                    TargetActorId = 11,
                    ActionId = 1221u,
                },
                new ReplayTimelineEvent
                {
                    Sequence = 3,
                    AtMs = 5_000,
                    Kind = ReplayTimelineEventKind.StatusRemoved,
                    SourceActorId = 1,
                    TargetActorId = 10,
                    ActionId = 1221u,
                },
            ],
        };

        var windows = RaidBuffCatalog.ExtractPartyRaidBuffs(timeline);
        Assert.NotEmpty(windows);
        // 目标 11 未被提前关闭，其默认 20s 窗口持续至 21_000ms。
        Assert.Contains(windows, static w => w.StatusId == 1221u && w.StartMs == 1_000L && w.EndMs == 21_000L);
    }

    [Theory]
    [InlineData(float.NaN, 0f, 0f)]
    [InlineData(0f, float.PositiveInfinity, 0f)]
    [InlineData(0f, 0f, float.NegativeInfinity)]
    public void WaymarkSlotJsonRejectsNonFiniteCoordinates(float x, float y, float z)
    {
        var slot = new WaymarkSlotJson { Id = 0, Active = true, X = x, Y = y, Z = z };
        var marker = slot.ToFieldMarkerState();
        Assert.False(marker.Active);
        Assert.Equal(0, marker.XMm);
        Assert.Equal(0, marker.YMm);
        Assert.Equal(0, marker.ZMm);
    }

    [Fact]
    public void WaymarkSlotJsonConvertsFiniteCoordinatesToMillimeters()
    {
        var slot = new WaymarkSlotJson { Id = 0, Active = true, X = 12.345f, Y = -1.5f, Z = 0.25f };
        var marker = slot.ToFieldMarkerState();
        Assert.True(marker.Active);
        Assert.Equal(12_345, marker.XMm);
        Assert.Equal(-1_500, marker.YMm);
        Assert.Equal(250, marker.ZMm);
    }

    [Theory]
    [InlineData("gl_fan060_1bf", 30f)]
    [InlineData("gl_fan_o60h30m6p", 30f)]
    [InlineData("gl_fan090_1bf", 45f)]
    [InlineData("gl_fan120_1bf", 60f)]
    [InlineData("gl_fan270_0100af", 135f)]
    [InlineData("m0070_fan180_0h", 90f)]
    [InlineData("c0501_fan240af", 120f)]
    [InlineData("gl_fan030_0f", 15f)]
    [InlineData("gl_fan045_1bf", 22.5f)]
    [InlineData("m0611_fan_60x", 30f)]
    [InlineData("gl_fan020_0f", 10f)]
    public void TryParseConeHalfAngleFromOmenPathParsesRealPaths(string path, float expectedHalfDeg)
    {
        Assert.True(ReplayActionGeometryFactory.TryParseConeHalfAngleFromOmenPath(path, out var halfAngleRad));
        Assert.Equal(expectedHalfDeg * (MathF.PI / 180f), halfAngleRad, 4);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("gl_circle_1bf")]
    [InlineData("m0532om_fan01x")]
    [InlineData("gl_fan_oh30m6p")]
    public void TryParseConeHalfAngleFromOmenPathRejectsInvalidPaths(string? path)
    {
        Assert.False(ReplayActionGeometryFactory.TryParseConeHalfAngleFromOmenPath(path, out _));
    }

    [Fact]
    public void ArenaCoordinateCalibratorKeepsUnknownScaled100xCoordinatesUnshifted()
    {
        var timeline = new ReplayFightTimeline
        {
            FightKey = "unknown-100x-native",
            TerritoryId = 99999u,
            DurationMs = 10_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0, 25_000f, -15_000f, 0f),
                        new ReplayActorWaypoint(1_000, 25_500f, -14_500f, 0f),
                        new ReplayActorWaypoint(2_000, 24_500f, -15_500f, 0f),
                    ],
                },
            ],
        };

        var (calibrated, report) = ArenaCoordinateCalibrator.Calibrate(timeline, encounterKey: "unknown_custom");
        Assert.Equal(0.01f, report.CoordScale, 4);
        Assert.Equal(0f, report.OffsetX, 3);
        Assert.Equal(0f, report.OffsetZ, 3);
        Assert.Equal("scaled-100x-native", report.Source);
        Assert.Equal(250f, calibrated.Actors[0].Waypoints[0].X, 2);
        Assert.Equal(-150f, calibrated.Actors[0].Waypoints[0].Z, 2);
    }

    [Fact]
    public void ArenaCoordinateCalibratorResolvesKnownNonDefaultCenters()
    {
        Assert.True(ArenaCoordinateCalibrator.TryResolveKnownCenter("q1", 0u, out var q1ByKey));
        Assert.Equal(-600f, q1ByKey.X, 2);
        Assert.Equal(-300f, q1ByKey.Y, 2);

        Assert.True(ArenaCoordinateCalibrator.TryResolveKnownCenter(null, 1311u, out var q1ByTid));
        Assert.Equal(-600f, q1ByTid.X, 2);
        Assert.Equal(-300f, q1ByTid.Y, 2);

        Assert.True(ArenaCoordinateCalibrator.TryResolveKnownCenter(null, 733u, out var ucob));
        Assert.Equal(0f, ucob.X, 2);
        Assert.Equal(0f, ucob.Y, 2);

        Assert.False(ArenaCoordinateCalibrator.TryResolveKnownCenter("unknown_custom", 99999u, out _));
    }

    [Fact]
    public void SimulatedCombatWorldApplyNpcStatusPropagatesExtraParam()
    {
        var world = new SimulatedCombatWorld();
        const ulong bossObjId = 0x4000_0001UL;
        const uint statusId = 4160u;

        world.ApplyNpcStatus(bossObjId, statusId, bossObjId, durationMs: 10_000L, stacks: 1, extraParam: 42);
        Span<StatusSnapshot> buf = stackalloc StatusSnapshot[8];
        Assert.True(world.TryCopyStatuses(buf, out var count));
        Assert.Equal(1, count);
        Assert.Equal((ushort)42, buf[0].ExtraParam);

        world.ApplyNpcStatus(bossObjId, statusId, bossObjId, durationMs: 12_000L, stacks: 2, extraParam: 99);
        Assert.True(world.TryCopyStatuses(buf, out count));
        Assert.Equal(1, count);
        Assert.Equal((ushort)99, buf[0].ExtraParam);
        Assert.Equal((byte)2, buf[0].Stacks);
    }

    [Fact]
    public void ResolveLuminaSqpackPathFallsBackToLauncherConfig()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4_sqpack_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var fakeAppData = Path.Combine(tempRoot, "AppData");
            var fakeGameDir = Path.Combine(tempRoot, "Game");
            var fakeSqpack = Path.Combine(fakeGameDir, "game", "sqpack");
            var cnConfigDir = Path.Combine(fakeAppData, "XIVLauncherCN");
            Directory.CreateDirectory(fakeSqpack);
            Directory.CreateDirectory(cnConfigDir);

            var escapedGameDir = fakeGameDir.Replace("\\", "\\\\");
            File.WriteAllText(
                Path.Combine(cnConfigDir, "launcherConfigV3.json"),
                $"{{\"GamePath\":\"{escapedGameDir}\"}}");

            var resolved = ReplayActionGeometryFactory.ResolveLuminaSqpackPath(
                explicitSqpackPath: null,
                appDataDirectory: fakeAppData,
                ignoreEnvironmentVariables: true);
            Assert.Equal(Path.GetFullPath(fakeSqpack), resolved);

            var missing = ReplayActionGeometryFactory.ResolveLuminaSqpackPath(
                explicitSqpackPath: null,
                appDataDirectory: Path.Combine(tempRoot, "EmptyAppData"),
                ignoreEnvironmentVariables: true);
            Assert.Null(missing);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData(100L, 2L)]
    [InlineData(2L, null)]
    public void TriEngineReplayRunnerStacksOnMarkedAllyOnlyAfterDownlink(long sourceId, long? targetId)
    {
        const long markerMs = 9_000;
        const long downlinkMs = 500;
        // Exercise a scripted marker after several frames of ordinary events.
        var events = Enumerable.Range(1, 80).Select(i => new ReplayTimelineEvent
        {
            Sequence = i, AtMs = i * 100L, Kind = ReplayTimelineEventKind.ActionEffect,
            SourceActorId = 100, TargetActorId = 1, ActionId = 7,
        }).ToList();
        events.Add(new ReplayTimelineEvent
        {
            Sequence = events.Count + 1, AtMs = markerMs, Kind = ReplayTimelineEventKind.Headmarker,
            SourceActorId = sourceId, TargetActorId = targetId, ActionId = 543,
        });

        var report = RunHeadmarkerReplay(events, markerMs + 4_500, downlinkMs);

        Assert.DoesNotContain(report.Frames, f => f.AtMs < markerMs + downlinkMs && f.MoveTargetX.HasValue);
        var last = report.Frames[^1];
        Assert.InRange(Vector2.Distance(new Vector2(last.ServerX, last.ServerZ), new Vector2(-120, -554)), 0f, 4f);
    }

    [Fact]
    public void TriEngineReplayRunnerDoesNotRefreshSpreadForUnknownTarget()
    {
        var report = RunHeadmarkerReplay(
        [
            new ReplayTimelineEvent
            {
                Sequence = 1, AtMs = 500, Kind = ReplayTimelineEventKind.Headmarker,
                SourceActorId = 2, TargetActorId = 0, ActionId = 139,
            },
            new ReplayTimelineEvent
            {
                Sequence = 2, AtMs = 4_000, Kind = ReplayTimelineEventKind.Headmarker,
                SourceActorId = 2, TargetActorId = 999, ActionId = 139,
            },
        ], durationMs: 8_000, downlinkMs: 500);

        static bool HasAllySpread(TriReplayFrameSnapshot frame) =>
            frame.Hazards.Any(h => h.Kind == "Circle" && h.X == -120f && h.Z == -554f && h.Param1 == 6f);

        Assert.DoesNotContain(report.Frames, f => f.AtMs < 1_000 && HasAllySpread(f));
        Assert.Contains(report.Frames, f => f.AtMs >= 1_000 && f.AtMs < 4_000 && HasAllySpread(f));
        // The 5.1 s spread expires at 5.6 s even though the marker arrives 500 ms late.
        Assert.Contains(report.Frames, f => f.AtMs is >= 5_250 and <= 5_500 && HasAllySpread(f));
        Assert.DoesNotContain(report.Frames, f => f.AtMs >= 5_850 && HasAllySpread(f));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(350L)]
    public void TriEngineReplayRunnerKeepsGenericSpreadAfterMultipleEffectsInOneTick(long jitterMs)
    {
        // With 350 ms of jitter, the fourth event reaches the client before the marker.
        var report = RunHeadmarkerReplay(
        [
            new ReplayTimelineEvent
            {
                Sequence = 1, AtMs = 100, Kind = ReplayTimelineEventKind.ActionEffect,
                SourceActorId = 100, TargetActorId = 1, ActionId = 7,
            },
            new ReplayTimelineEvent
            {
                Sequence = 2, AtMs = 100, Kind = ReplayTimelineEventKind.ActionEffect,
                SourceActorId = 100, TargetActorId = 2, ActionId = 7,
            },
            new ReplayTimelineEvent
            {
                Sequence = 3, AtMs = 500, Kind = ReplayTimelineEventKind.Headmarker,
                SourceActorId = 100, TargetActorId = 2, ActionId = 139,
            },
            new ReplayTimelineEvent
            {
                Sequence = 4, AtMs = 550, Kind = ReplayTimelineEventKind.ActionEffect,
                SourceActorId = 100, TargetActorId = 1, ActionId = 7,
            },
        ], durationMs: 2_000, downlinkMs: 500, useTenderValley: false, jitterMs: jitterMs);

        static bool HasGenericSpread(TriReplayFrameSnapshot frame) =>
            frame.Hazards.Any(h => h.Kind == "Circle" && h.X == -120f && h.Z == -554f && h.Param1 == 5f);

        var arrivalMs = 1_000 + ClientPositionPacketQuantizer.ComputeDeterministicJitterMs(139, 3, jitterMs);
        Assert.DoesNotContain(report.Frames, f => f.AtMs < arrivalMs && HasGenericSpread(f));
        Assert.Contains(report.Frames, f => f.AtMs >= arrivalMs && HasGenericSpread(f));
    }

    private static TriEngineReplayReport RunHeadmarkerReplay(
        IReadOnlyList<ReplayTimelineEvent> events, long durationMs, long downlinkMs,
        bool useTenderValley = true, long jitterMs = 0)
    {
        var duty = useTenderValley ? "d07tendervalley" : "unknown";
        var timeline = new ReplayFightTimeline
        {
            FightKey = "headmarker",
            TerritoryId = useTenderValley ? 1203u : 99999u,
            DurationMs = durationMs,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1, ObjectId = 0x1000_0001, Kind = ReplayEntityKind.Player,
                    JobId = JobId.BlackMage, Role = JobRole.MagicDps, PartyPosition = PartyPosition.D4,
                    Waypoints = [new ReplayActorWaypoint(0, -140, -554, 0)],
                },
                new ReplayActorTrack
                {
                    ActorId = 2, ObjectId = 0x1000_0002, Kind = ReplayEntityKind.Player,
                    JobId = JobId.Scholar, Role = JobRole.Healer, PartyPosition = PartyPosition.H2,
                    Waypoints = [new ReplayActorWaypoint(0, -120, -554, 0)],
                },
                new ReplayActorTrack
                {
                    ActorId = 100, ObjectId = 0x4000_0001, Kind = ReplayEntityKind.Boss, DataId = useTenderValley ? 0x4164u : 0u,
                    Waypoints = [new ReplayActorWaypoint(0, -130, -554, 0)],
                },
            ],
            Events = events,
        };

        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: duty, disableWaymarks: true);
        return new TriEngineReplayRunner().Run(tape, new TriEngineReplayOptions
        {
            ExplicitTargetActorId = 1,
            EnableAcr = false,
            EnableTimeline = false,
            EnableTrust = true,
            AutoApproachTargetInCombat = false,
            DutiesDirectory = ReplayActionGeometryFactory.ResolveDutiesDirectory(),
            ModuleKey = duty,
            NetworkProfile = NetworkSimulationProfile.ZeroLatency with { DownlinkLatencyMs = downlinkMs, ServerTickJitterMaxMs = jitterMs },
        });
    }

    [Theory]
    [InlineData("duties/ucob/waymarks.json", true)]
    [InlineData("duties/ucob/missing.json", false)]
    [InlineData(@"duties\ucob\waymarks.json", false)]
    [InlineData("../outside.json", false)]
    public void ScriptOverlayReferencesOnlyCopiedPackFiles(string waymarks, bool copied)
    {
        var temp = Directory.CreateTempSubdirectory("ae4-replay-overlay-");
        try
        {
            const string metadata = "global/duties/metadata.json";
            const string strategy = "duties/ucob/strategy.json";
            const string marks = "duties/ucob/waymarks.json";
            const string manifest = "global/duties/manifest.json";
            var source = temp.CreateSubdirectory("source").FullName;
            var overlay = Path.Combine(temp.FullName, "staging", "overlay");
            var script = Path.Combine(temp.FullName, "Boss.cs");
            Directory.CreateDirectory(Path.Combine(source, "global", "duties"));
            Directory.CreateDirectory(Path.Combine(source, "duties", "ucob"));
            File.WriteAllText(script, "class Boss {}");
            File.WriteAllText(Path.Combine(temp.FullName, "outside.json"), "outside");
            foreach (var file in new[] { metadata, strategy, marks })
                File.WriteAllText(Path.Combine(source, file), file);
            File.WriteAllText(Path.Combine(source, manifest), JsonSerializer.Serialize(new DutyManifest
            {
                DutiesFile = metadata,
                Entries = [new DutyManifestEntry { DutyKey = "ucob", TerritoryId = 733u, StrategiesFile = strategy, WaymarksFile = waymarks }],
            }));

            Assert.True(ReplayOverrideStaging.TryStageCustomScriptOverlay(
                source, "ucob", 733u, script, overlay, out var staged));
            Assert.Equal(overlay, staged);
            var pack = JsonSerializer.Deserialize<DutyManifest>(File.ReadAllText(Path.Combine(overlay, manifest)))!;
            var duty = Assert.Single(pack.Entries);
            Assert.Equal(metadata, File.ReadAllText(Path.Combine(overlay, pack.DutiesFile)));
            Assert.Equal(strategy, File.ReadAllText(Path.Combine(overlay, duty.StrategiesFile!)));
            Assert.Equal("class Boss {}", File.ReadAllText(Path.Combine(overlay, duty.ScriptDirectory!, "Boss.cs")));
            Assert.Equal(copied ? marks : null, duty.WaymarksFile);
            Assert.Equal(copied, File.Exists(Path.Combine(overlay, marks)));
            Assert.False(File.Exists(Path.Combine(temp.FullName, "staging", "outside.json")));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    [Fact]
    public void TriEngineReplayRunnerEmitsHazardsDespiteManyOutOfCombatHostileHelpers()
    {
        var dutiesDir = ReplayActionGeometryFactory.ResolveDutiesDirectory();
        Assert.False(string.IsNullOrWhiteSpace(dutiesDir));

        const uint fruTerritoryId = 1238u;
        const uint fruBossP1DataId = 0x459Bu;
        const uint aidBlackHalo = 40290u;

        var actors = new List<ReplayActorTrack>(80)
        {
            new()
            {
                ActorId = 1L,
                ObjectId = 0x1000_0001UL,
                Name = "Self",
                Kind = ReplayEntityKind.Player,
                JobId = JobId.Samurai,
                Role = JobRole.MeleeDps,
                PartyPosition = PartyPosition.D1,
                Waypoints = [new ReplayActorWaypoint(0L, 100f, 105f, MathF.PI, true)],
            },
            new()
            {
                ActorId = 100L,
                ObjectId = 0x4000_0001UL,
                DataId = fruBossP1DataId,
                Name = "Fatebreaker",
                Kind = ReplayEntityKind.Boss,
                InitialTargetable = true,
                HitboxRadiusYalms = 5.0f,
                Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, true)],
            },
        };

        // 注入 75 个非战斗敌方辅助克隆体，验证未溢出 CombatFramePublisher 默认 64 容量敌对列表。
        for (var i = 0; i < 75; i++)
        {
            actors.Add(new ReplayActorTrack
            {
                ActorId = 1000L + i,
                ObjectId = 0x4000_1000UL + (ulong)i,
                DataId = 0x459Cu,
                Name = $"Helper#{i}",
                Kind = ReplayEntityKind.Helper,
                InitialTargetable = false,
                Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)],
            });
        }

        var timeline = new ReplayFightTimeline
        {
            FightKey = "enemy-list-overflow-regression",
            TerritoryId = fruTerritoryId,
            ModuleKeyHint = "fru",
            DurationMs = 4_000L,
            Actors = actors,
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 200L,
                    Kind = ReplayTimelineEventKind.CastStarted,
                    SourceActorId = 100L,
                    TargetActorId = 1L,
                    SourceDataId = fruBossP1DataId,
                    ActionId = aidBlackHalo,
                    CastDurationMs = 3_000L,
                    X = 100f,
                    Z = 100f,
                    FacingRad = 0f,
                },
            ],
        };

        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: "fru", strategyId: "game8", disableWaymarks: true);
        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, new TriEngineReplayOptions
        {
            RequestedJobId = JobId.Samurai,
            EnableAcr = false,
            EnableTrust = true,
            EnableTimeline = false,
            DutiesDirectory = dutiesDir,
            ModuleKey = "fru",
            StepMs = 50L,
            MaxSimDurationMs = 3_500L,
            DisableWaymarks = true,
            CaptureFrameTrace = false,
        });

        Assert.Equal("fru", report.ModuleKey);
        Assert.Equal(71, report.PublishedFrames);
        Assert.Equal(0, report.SkippedFrames);
        Assert.Empty(report.Frames);
        Assert.True(report.Scorecard.HazardActiveFrameRatio > 0.0,
            $"Expected HazardActiveFrameRatio > 0 when 75 out-of-combat hostile helpers are present, got {report.Scorecard.HazardActiveFrameRatio}.");
    }

    [Fact]
    public void FflogsAnonymousReportCodesParseValidateAndSanitizeCachePath()
    {
        var fightRef = FflogsV2Client.ParseFightRef("a:4BXyfFwaPKkcAHQ2:5", FflogsRealm.Global);
        Assert.Equal("a:4BXyfFwaPKkcAHQ2", fightRef.ReportCode);
        Assert.Equal(5, fightRef.FightId);
        Assert.Equal(FflogsRealm.Global, fightRef.Realm);

        FflogsV2Client.ValidateReportCode("a:4BXyfFwaPKkcAHQ2");
        FflogsV2Client.ValidateReportCode("a:" + new string('x', 62));

        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode("a:"));
        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode("a:" + new string('x', 63)));
        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode("a:bad:code"));
        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode("a:../escape"));
        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode("A:4BXyfFwaPKkcAHQ2"));

        var tempDir = Path.Combine(Path.GetTempPath(), "ae4_fflogs_cache_test");
        var cachePath = FflogsV2Client.BuildCachePath(tempDir, new FflogsFightRef("a:4BXyfFwaPKkcAHQ2", 5, FflogsRealm.Cn));
        var fileName = Path.GetFileName(cachePath);
        Assert.Equal("cn_a_4BXyfFwaPKkcAHQ2_5.fflogs.json", fileName);
        Assert.DoesNotContain(':', fileName);
    }

    [Fact]
    public void ArenaCoordinateCalibratorKeepsQ1Un5AndShiftedNativeFightsNativeWhileRecenteringTrueMismatch()
    {
        Assert.True(ArenaCoordinateCalibrator.TryResolveKnownCenter("un5", 0u, out var un5ByKey));
        Assert.Equal(Vector2.Zero, un5ByKey);
        Assert.True(ArenaCoordinateCalibrator.TryResolveKnownCenter(null, 1372u, out var un5ByTid));
        Assert.Equal(Vector2.Zero, un5ByTid);

        // q1 原生 (-600, -300) 且跨度 44.6y，不得误缩 100x 或平移。
        var q1 = new ReplayFightTimeline
        {
            FightKey = "q1-native",
            TerritoryId = 1311u,
            ModuleKeyHint = "q1",
            DurationMs = 60_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0, -622.3f, -310f, 0f),
                        new ReplayActorWaypoint(10_000, -577.7f, -290f, 0f),
                        new ReplayActorWaypoint(20_000, -600f, -300f, 0f),
                    ],
                },
            ],
        };
        var (_, q1Report) = ArenaCoordinateCalibrator.Calibrate(q1, encounterKey: "q1");
        Assert.Equal(1.0f, q1Report.CoordScale, 4);
        Assert.Equal(0f, q1Report.OffsetX, 3);
        Assert.Equal(0f, q1Report.OffsetZ, 3);
        Assert.Equal("native", q1Report.Source);

        // un5 原生 (0, 0) 质心略偏（15y <= 25y）应保持原生。
        var un5 = new ReplayFightTimeline
        {
            FightKey = "un5-native",
            TerritoryId = 1372u,
            ModuleKeyHint = "un5",
            DurationMs = 60_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0, 14f, 5f, 0f),
                        new ReplayActorWaypoint(10_000, 15f, 4f, 0f),
                    ],
                },
            ],
        };
        var (_, un5Report) = ArenaCoordinateCalibrator.Calibrate(un5, encounterKey: "un5");
        Assert.Equal(1.0f, un5Report.CoordScale, 4);
        Assert.Equal(0f, un5Report.OffsetX, 3);
        Assert.Equal(0f, un5Report.OffsetZ, 3);
        Assert.Equal("native", un5Report.Source);

        // m4s/m7s/ex74/ex71 场景：开场 60s 在 (100,100) 附近，后期转场拉偏全量质心 >40y，仍应保持原生不平移。
        foreach (var (key, tid) in new[] { ("m4s", 1232u), ("m7s", 1261u), ("ex74", 1308u), ("ex71", 1243u) })
        {
            var wps = new List<ReplayActorWaypoint>
            {
                new(0, 100f, 100f, 0f),
                new(15_000, 104f, 96f, 0f),
                new(30_000, 98f, 103f, 0f),
            };
            for (var i = 0; i < 12; i++)
                wps.Add(new ReplayActorWaypoint(90_000 + i * 5_000L, 100f, 165f, 0f));

            var multiArena = new ReplayFightTimeline
            {
                FightKey = $"{key}-native",
                TerritoryId = tid,
                ModuleKeyHint = key,
                DurationMs = 150_000L,
                Actors =
                [
                    new ReplayActorTrack { ActorId = 1, ObjectId = 1UL, Kind = ReplayEntityKind.Player, Waypoints = wps },
                ],
            };
            var (_, report) = ArenaCoordinateCalibrator.Calibrate(multiArena, encounterKey: key);
            Assert.Equal(1.0f, report.CoordScale, 4);
            Assert.Equal(0f, report.OffsetX, 3);
            Assert.Equal(0f, report.OffsetZ, 3);
            Assert.Equal("native", report.Source);
        }

        // 真实 (0,0) vs (100,100) 141y 偏差仍须执行平移。
        var mismatched = new ReplayFightTimeline
        {
            FightKey = "true-mismatch",
            TerritoryId = 1238u,
            ModuleKeyHint = "fru",
            DurationMs = 30_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0, 1f, -1f, 0f),
                        new ReplayActorWaypoint(10_000, -1f, 1f, 0f),
                        new ReplayActorWaypoint(20_000, 0f, 0f, 0f),
                    ],
                },
            ],
        };
        var (_, mismatchReport) = ArenaCoordinateCalibrator.Calibrate(mismatched, encounterKey: "fru");
        Assert.Equal(1.0f, mismatchReport.CoordScale, 4);
        Assert.InRange(mismatchReport.OffsetX, 98f, 102f);
        Assert.InRange(mismatchReport.OffsetZ, 98f, 102f);
        Assert.Equal("recentered-centroid", mismatchReport.Source);
    }

    [Fact]
    public void TriEngineReplayRunnerSkipsSelfOwnedDynamicAndMatchesGroundTruthRuleIdFallback()
    {
        var selfCircle = HazardPrimitive.CreateCircle(
            new Vector2(100f, 100f),
            radiusYalms: 6f,
            startSec: 1f,
            endSec: 5f,
            certainty: HazardCertainty.SelfOwnedDynamic,
            id: 45675u);
        Assert.True(TriEngineReplayRunner.IsHazardSkippedInEvaluation(in selfCircle, ruleId: 45675u));

        var hostileCircle = HazardPrimitive.CreateCircle(
            new Vector2(100f, 100f),
            radiusYalms: 6f,
            startSec: 1f,
            endSec: 5f,
            certainty: HazardCertainty.DeterministicStatic,
            id: 45675u);
        Assert.False(TriEngineReplayRunner.IsHazardSkippedInEvaluation(in hostileCircle, ruleId: 45675u));

        Assert.True(TriEngineReplayRunner.IsGroundTruthModeledByHazard(hazardActionId: 40290u, hazardRuleId: 1u, actionId: 40290u));
        Assert.True(TriEngineReplayRunner.IsGroundTruthModeledByHazard(hazardActionId: 0u, hazardRuleId: 40290u, actionId: 40290u));
        Assert.False(TriEngineReplayRunner.IsGroundTruthModeledByHazard(hazardActionId: 0u, hazardRuleId: 12345u, actionId: 40290u));
        Assert.False(TriEngineReplayRunner.IsGroundTruthModeledByHazard(hazardActionId: 99999u, hazardRuleId: 40290u, actionId: 40290u));
    }

    [Fact]
    public void TriEngineReplayRunnerHidesDormantHelpersOutsideActivityWindow()
    {
        long[] activity = [20_000L, 120_000L];
        Assert.Equal(0x800, TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, false, false, activity, 10_000L));
        Assert.Null(TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, false, false, activity, 18_000L));
        Assert.Null(TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, false, false, activity, 32_000L));
        Assert.Equal(0x800, TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, false, false, activity, 60_000L));
        Assert.Null(TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, false, false, activity, 125_000L));
        Assert.Null(TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, true, false, activity, 60_000L));
        Assert.Null(TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Helper, false, true, activity, 60_000L));
        Assert.Null(TriEngineReplayRunner.ResolveHelperRenderFlags(ReplayEntityKind.Boss, false, false, activity, 60_000L));
    }

    [Fact]
    public void TriEngineReplayRunnerDeduplicatesSimultaneousMultiTargetActionEffects()
    {
        const uint fruTerritoryId = 1238u;
        const uint fruBossP1DataId = 0x459Bu;
        const uint aidBlackHalo = 40290u;

        var timeline = new ReplayFightTimeline
        {
            FightKey = "multi-target-dedup-regression",
            TerritoryId = fruTerritoryId,
            ModuleKeyHint = "fru",
            DurationMs = 5_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 0x1000_0001UL,
                    Name = "Self",
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Samurai,
                    Role = JobRole.MeleeDps,
                    PartyPosition = PartyPosition.D1,
                    Waypoints = [new ReplayActorWaypoint(0L, 100f, 105f, MathF.PI, true)],
                },
                new ReplayActorTrack
                {
                    ActorId = 100L,
                    ObjectId = 0x4000_0001UL,
                    DataId = fruBossP1DataId,
                    Name = "Fatebreaker",
                    Kind = ReplayEntityKind.Boss,
                    InitialTargetable = true,
                    HitboxRadiusYalms = 5.0f,
                    Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, true)],
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 200L,
                    Kind = ReplayTimelineEventKind.CastStarted,
                    SourceActorId = 100L,
                    TargetActorId = 1L,
                    SourceDataId = fruBossP1DataId,
                    ActionId = aidBlackHalo,
                    CastDurationMs = 2_000L,
                    X = 100f,
                    Z = 100f,
                    FacingRad = 0f,
                },
                // 同一 200ms 窗口内 4 个目标的同时结算只应评估 1 次。
                new ReplayTimelineEvent { Sequence = 2, AtMs = 2_200L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 100L, TargetActorId = 1L, SourceDataId = fruBossP1DataId, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 3, AtMs = 2_200L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 100L, TargetActorId = 2L, SourceDataId = fruBossP1DataId, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 4, AtMs = 2_250L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 100L, TargetActorId = 3L, SourceDataId = fruBossP1DataId, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 5, AtMs = 2_250L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 100L, TargetActorId = 4L, SourceDataId = fruBossP1DataId, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
            ],
        };

        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: "fru", strategyId: "game8", disableWaymarks: true);
        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, new TriEngineReplayOptions
        {
            RequestedJobId = JobId.Samurai,
            EnableAcr = false,
            EnableTrust = true,
            EnableTimeline = false,
            DutiesDirectory = ReplayActionGeometryFactory.ResolveDutiesDirectory(),
            ModuleKey = "fru",
            StepMs = 50L,
            MaxSimDurationMs = 3_000L,
            DisableWaymarks = true,
            CaptureFrameTrace = false,
        });

        var blackHaloHits = report.HitEvents.Count(h => h.ActionId == aidBlackHalo);
        Assert.True(blackHaloHits <= 1, $"Expected simultaneous multi-target ActionEffects to be deduplicated to <= 1 evaluation, got {blackHaloHits}.");
    }

    [Fact]
    public void ArenaCoordinateCalibratorKeepsUnknownNativeScaleCoordinatesUnshifted()
    {
        var timeline = new ReplayFightTimeline
        {
            FightKey = "unknown-native-dungeon",
            TerritoryId = 99999u,
            DurationMs = 15_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0L, -759f, -648f, 0f),
                        new ReplayActorWaypoint(5_000L, -755f, -644f, 0f),
                        new ReplayActorWaypoint(10_000L, -763f, -652f, 0f),
                    ],
                },
            ],
        };

        var (calibrated, report) = ArenaCoordinateCalibrator.Calibrate(timeline, encounterKey: "unknown_dungeon");
        Assert.Equal(1.0f, report.CoordScale, 4);
        Assert.Equal(0f, report.OffsetX, 3);
        Assert.Equal(0f, report.OffsetZ, 3);
        Assert.Equal("native", report.Source);
        Assert.InRange(report.TargetCenterX, -761f, -757f);
        Assert.InRange(report.TargetCenterZ, -650f, -646f);
        Assert.InRange(report.Confidence, 0.5f, 0.9f);
        Assert.Equal(-759f, calibrated.Actors[0].Waypoints[0].X, 2);
        Assert.Equal(-648f, calibrated.Actors[0].Waypoints[0].Z, 2);
    }

    [Fact]
    public void TriEngineReplayRunnerDeduplicatesCrossSourceActionEffectsInSameBucket()
    {
        const uint fruTerritoryId = 1238u;
        const uint fruBossP1DataId = 0x459Bu;
        const uint aidBlackHalo = 40290u;

        var timeline = new ReplayFightTimeline
        {
            FightKey = "cross-source-dedup-regression",
            TerritoryId = fruTerritoryId,
            ModuleKeyHint = "fru",
            DurationMs = 5_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 0x1000_0001UL,
                    Name = "Self",
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Samurai,
                    Role = JobRole.MeleeDps,
                    PartyPosition = PartyPosition.D1,
                    Waypoints = [new ReplayActorWaypoint(0L, 100f, 105f, MathF.PI, true)],
                },
                new ReplayActorTrack
                {
                    ActorId = 100L,
                    ObjectId = 0x4000_0001UL,
                    DataId = fruBossP1DataId,
                    Name = "Fatebreaker",
                    Kind = ReplayEntityKind.Boss,
                    InitialTargetable = true,
                    HitboxRadiusYalms = 5.0f,
                    Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, true)],
                },
                new ReplayActorTrack { ActorId = 101L, ObjectId = 0x4000_0101UL, DataId = 0x459Cu, Name = "Helper1", Kind = ReplayEntityKind.Helper, InitialTargetable = false, Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)] },
                new ReplayActorTrack { ActorId = 102L, ObjectId = 0x4000_0102UL, DataId = 0x459Cu, Name = "Helper2", Kind = ReplayEntityKind.Helper, InitialTargetable = false, Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)] },
                new ReplayActorTrack { ActorId = 103L, ObjectId = 0x4000_0103UL, DataId = 0x459Cu, Name = "Helper3", Kind = ReplayEntityKind.Helper, InitialTargetable = false, Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)] },
                new ReplayActorTrack { ActorId = 104L, ObjectId = 0x4000_0104UL, DataId = 0x459Cu, Name = "Helper4", Kind = ReplayEntityKind.Helper, InitialTargetable = false, Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)] },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 200L,
                    Kind = ReplayTimelineEventKind.CastStarted,
                    SourceActorId = 100L,
                    TargetActorId = 1L,
                    SourceDataId = fruBossP1DataId,
                    ActionId = aidBlackHalo,
                    CastDurationMs = 2_000L,
                    X = 100f,
                    Z = 100f,
                    FacingRad = 0f,
                },
                // 同一 200ms 窗口内 4 个不同来源 helper 实例同时结算同一技能，应仅评估 1 次。
                new ReplayTimelineEvent { Sequence = 2, AtMs = 2_200L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 101L, TargetActorId = 1L, SourceDataId = 0x459Cu, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 3, AtMs = 2_210L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 102L, TargetActorId = 1L, SourceDataId = 0x459Cu, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 4, AtMs = 2_220L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 103L, TargetActorId = 1L, SourceDataId = 0x459Cu, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 5, AtMs = 2_230L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 104L, TargetActorId = 1L, SourceDataId = 0x459Cu, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
            ],
        };

        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: "fru", strategyId: "game8", disableWaymarks: true);
        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, new TriEngineReplayOptions
        {
            RequestedJobId = JobId.Samurai,
            EnableAcr = false,
            EnableTrust = false,
            EnableTimeline = false,
            DutiesDirectory = ReplayActionGeometryFactory.ResolveDutiesDirectory(),
            ModuleKey = "fru",
            StepMs = 50L,
            MaxSimDurationMs = 3_000L,
            DisableWaymarks = true,
            CaptureFrameTrace = false,
        });

        var blackHaloHits = report.HitEvents.Count(h => h.ActionId == aidBlackHalo);
        Assert.True(blackHaloHits <= 1, $"Expected cross-source ActionEffects in same 200ms bucket to be deduplicated to <= 1 evaluation, got {blackHaloHits}.");
    }

    [Fact]
    public async Task FetchFightBundleAsyncClampsWindowAndWritesExplicitOutFile()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4_fflogs_window_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var explicitOut = Path.Combine(tempRoot, "pull1", "boss1.fflogs.json");
            var eventRequests = new List<string>();
            using var handler = new StubFflogsHandler(reqBody =>
            {
                if (reqBody.Contains("phaseTransitions", StringComparison.Ordinal))
                {
                    return """
                        {
                          "data": {
                            "rateLimitData": { "limitPerHour": 3600, "pointsSpentThisHour": 10, "pointsResetIn": 3000 },
                            "reportData": {
                              "report": {
                                "masterData": { "actors": [ { "id": 1, "gameID": 10, "name": "Boss", "type": "NPC", "subType": "Boss" } ] },
                                "fights": [
                                  {
                                    "id": 1,
                                    "encounterID": 123,
                                    "name": "Dungeon",
                                    "startTime": 1000,
                                    "endTime": 600000,
                                    "kill": true,
                                    "gameZone": { "id": 1198, "name": "TestDungeon" },
                                    "phaseTransitions": []
                                  }
                                ]
                              }
                            }
                          }
                        }
                        """;
                }

                eventRequests.Add(reqBody);
                return """
                    {
                      "data": {
                        "rateLimitData": { "limitPerHour": 3600, "pointsSpentThisHour": 12, "pointsResetIn": 3000 },
                        "reportData": {
                          "report": {
                            "events": {
                              "data": [ { "timestamp": 50000, "type": "cast", "sourceID": 1, "abilityGameID": 40001 } ],
                              "nextPageTimestamp": null
                            }
                          }
                        }
                      }
                    }
                    """;
            });

            using var client = new FflogsV2Client(handler);
            var creds = new FflogsCredentials("cid", "csec");
            var fightRef = new FflogsFightRef("TESTCODE1", 1, FflogsRealm.Cn);

            var bundle = await client.FetchFightBundleAsync(
                fightRef,
                creds,
                windowStartMs: 500,
                windowEndMs: 65_000,
                explicitOutFile: explicitOut,
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(File.Exists(explicitOut));
            Assert.Equal(1_000L, bundle.StartTime);
            Assert.Equal(65_000L, bundle.EndTime);
            Assert.Equal(64_000L, bundle.DurationMs);
            Assert.Equal(1198u, bundle.TerritoryId);
            Assert.Single(bundle.Actors);
            Assert.Equal(2, eventRequests.Count);
            Assert.All(eventRequests, static r => Assert.Contains("\"start\":1000", r, StringComparison.Ordinal));
            Assert.All(eventRequests, static r => Assert.Contains("\"end\":65000", r, StringComparison.Ordinal));

            var cachedCountBefore = eventRequests.Count;
            var cached = await client.FetchFightBundleAsync(
                fightRef,
                creds,
                explicitOutFile: explicitOut,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(cachedCountBefore, eventRequests.Count);
            Assert.Equal(64_000L, cached.DurationMs);

            await Assert.ThrowsAsync<ArgumentException>(() => client.FetchFightBundleAsync(
                fightRef,
                creds,
                forceRefresh: true,
                windowStartMs: 700_000,
                windowEndMs: 800_000,
                cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void ArenaCoordinateCalibratorKeepsTwoArenaNative1048AndScales100xCm()
    {
        // 1. 1048 Porta Decumana 风格：两个原生场地 (-772,-600) 和 (-704,+480)，总跨度 ~1080 > 400，但开场 60s 跨度 ~30y。
        var porta = new ReplayFightTimeline
        {
            FightKey = "porta-two-arena-native",
            TerritoryId = 1048u,
            DurationMs = 240_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0L, -772f, -600f, 0f),
                        new ReplayActorWaypoint(20_000L, -760f, -588f, 0f),
                        new ReplayActorWaypoint(45_000L, -784f, -612f, 0f),
                        new ReplayActorWaypoint(140_000L, -704f, 480f, 0f),
                        new ReplayActorWaypoint(180_000L, -692f, 492f, 0f),
                        new ReplayActorWaypoint(220_000L, -716f, 468f, 0f),
                    ],
                },
            ],
        };

        var (_, portaReport) = ArenaCoordinateCalibrator.Calibrate(porta, encounterKey: "t_w1d5_1048");
        Assert.Equal(1.0f, portaReport.CoordScale, 4);
        Assert.Equal(0f, portaReport.OffsetX, 3);
        Assert.Equal(0f, portaReport.OffsetZ, 3);
        Assert.Equal("native", portaReport.Source);

        // 2. UCOB 100x 厘米级坐标（中心在 (0,0) 附近，开场 60s 跨度 ~2000..4000）。
        var ucob100x = new ReplayFightTimeline
        {
            FightKey = "ucob-100x-cm",
            TerritoryId = 733u,
            DurationMs = 120_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0L, -1400f, -1200f, 0f),
                        new ReplayActorWaypoint(15_000L, 1500f, 1100f, 0f),
                        new ReplayActorWaypoint(30_000L, -900f, 1600f, 0f),
                        new ReplayActorWaypoint(45_000L, 1300f, -1500f, 0f),
                    ],
                },
            ],
        };

        var (_, ucobReport) = ArenaCoordinateCalibrator.Calibrate(ucob100x, encounterKey: "ucob");
        Assert.Equal(0.01f, ucobReport.CoordScale, 4);

        // 3. 标准 100x 厘米级坐标（中心在 (10000,10000)）。
        var standard100x = new ReplayFightTimeline
        {
            FightKey = "standard-100x-cm",
            TerritoryId = 1238u,
            DurationMs = 120_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0L, 9500f, 9600f, 0f),
                        new ReplayActorWaypoint(20_000L, 10500f, 10400f, 0f),
                        new ReplayActorWaypoint(40_000L, 10200f, 9800f, 0f),
                    ],
                },
            ],
        };

        var (_, standardReport) = ArenaCoordinateCalibrator.Calibrate(standard100x, encounterKey: "fru");
        Assert.Equal(0.01f, standardReport.CoordScale, 4);

        // 4. 两个原生紧凑场地相距 > 1500y 时仍保持 1.0f 原生比例。
        var wideTwoArena = new ReplayFightTimeline
        {
            FightKey = "wide-two-arena-native",
            TerritoryId = 99998u,
            DurationMs = 200_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0L, -100f, -800f, 0f),
                        new ReplayActorWaypoint(25_000L, -85f, -785f, 0f),
                        new ReplayActorWaypoint(50_000L, -115f, -815f, 0f),
                        new ReplayActorWaypoint(150_000L, -100f, 1000f, 0f),
                        new ReplayActorWaypoint(175_000L, -85f, 1015f, 0f),
                        new ReplayActorWaypoint(195_000L, -115f, 985f, 0f),
                    ],
                },
            ],
        };

        var (_, wideReport) = ArenaCoordinateCalibrator.Calibrate(wideTwoArena, encounterKey: "unknown_two_arena");
        Assert.Equal(1.0f, wideReport.CoordScale, 4);
        Assert.Equal("native", wideReport.Source);
    }

    [Fact]
    public void CastSnapshotGroundTruthWindowAndHistoryBufferWorkCorrectly()
    {
        Assert.True(TriEngineReplayRunner.ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap: true, elapsedMs: 3_300L, castEndAtMs: 3_000L));
        Assert.True(TriEngineReplayRunner.ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap: true, elapsedMs: 3_650L, castEndAtMs: 3_000L));
        Assert.False(TriEngineReplayRunner.ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap: true, elapsedMs: 3_000L, castEndAtMs: 3_000L));
        Assert.False(TriEngineReplayRunner.ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap: true, elapsedMs: 3_651L, castEndAtMs: 3_000L));
        Assert.False(TriEngineReplayRunner.ShouldEvaluateGroundTruthAtCastSnapshot(hasCastSnap: false, elapsedMs: 3_300L, castEndAtMs: 3_000L));

        const uint aidSample = 28760u;
        var history = new List<(long AtMs, AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>
        {
            (2_950L, AEAssist4.Mechanics.HazardPrimitive.CreateCircle(new Vector2(-100f, 0f), 8f, 0.5f, 3.0f, id: aidSample), aidSample, 0u),
            (2_950L, AEAssist4.Mechanics.HazardPrimitive.CreateKnockbackPreImage(
                AEAssist4.Mechanics.KnockbackPreImageMode.RadialInCircle,
                new Vector2(-100f, 0f),
                new Vector2(-100f, 0f),
                10f,
                20f,
                0f,
                0f,
                0.5f,
                3.0f,
                99999u), 99999u, 0x4B42_0001u),
        };

        // 即使危险在 3000ms 清空而 ActionEffect 在 3300ms 抵达，只要回溯至 evalSec=3.0f，历史缓冲仍可识别 modeled=True。
        Assert.True(TriEngineReplayRunner.IsGroundTruthModeledInHistory(history, aidSample, evalSec: 3.0f));
        Assert.False(TriEngineReplayRunner.IsGroundTruthModeledInHistory(history, aidSample, evalSec: 4.0f));
        Assert.False(TriEngineReplayRunner.IsGroundTruthModeledInHistory(history, 99999u, evalSec: 3.0f));
    }

    [Fact]
    public void ActiveHazardEvaluation_SafeAtCastSnapshotWalksInLater_ReportsNoHit()
    {
        const uint aidLariat = 37866u;
        var origin = new Vector2(100f, 100f);
        var haz = AEAssist4.Mechanics.HazardPrimitive.CreateCircle(origin, 10f, 0.0f, 3.0f, id: aidLariat, dangerWeight: 3f);
        var history = new List<(long AtMs, AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>
        {
            (2_950L, haz, aidLariat, 0u),
            (3_000L, haz, aidLariat, 0u),
        };
        var fallback = new List<(AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>();
        var selected = new List<(AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>();

        TriEngineReplayRunner.ResolveHazardsAtCastSnapshot(history, castEndAtMs: 3_000L, aidLariat, fallback, selected);
        Assert.Single(selected);

        // 读条快照时刻（3000ms）玩家安全站在圆外 (111, 100)；+260ms 走回 (108, 100) 不得误报受击。
        var snapPos = new Vector2(111f, 100f);
        Assert.True(TriEngineReplayRunner.TryComputeWorstActiveHazardHit(selected, aidLariat, facingRad: null, isNonSpatialOrRaidwide: false, evalSec: 3.0f, snapPos, out _, out var sdf));
        Assert.True(sdf >= 0f);
    }

    [Fact]
    public void ActiveHazardEvaluation_InsideAtCastSnapshotClearedOnFinish_ReportsHit()
    {
        const uint aidAoE = 37864u;
        var origin = new Vector2(100f, 100f);
        var haz = AEAssist4.Mechanics.HazardPrimitive.CreateCircle(origin, 10f, 0.0f, 3.0f, id: aidAoE, dangerWeight: 3f);
        // 模拟脚本在 OnCastFinished（3000ms）立即清空危险：2950ms 仍在历史中，3000ms 及 fallback 均为空。
        var history = new List<(long AtMs, AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>
        {
            (2_950L, haz, aidAoE, 0u),
            (3_000L, AEAssist4.Mechanics.HazardPrimitive.CreateCircle(new Vector2(150f, 150f), 2f, 0.0f, 5.0f, id: 999u), 999u, 0u),
        };
        var fallback = new List<(AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>();
        var selected = new List<(AEAssist4.Mechanics.HazardPrimitive Primitive, uint ActionId, uint RuleId)>();

        TriEngineReplayRunner.ResolveHazardsAtCastSnapshot(history, castEndAtMs: 3_000L, aidAoE, fallback, selected);
        Assert.Contains(selected, static s => s.ActionId == aidAoE);

        // 读条快照时刻站在圈内 (108, 100)，即使 3260ms 已跑出也不得漏判受击。
        var snapPos = new Vector2(108f, 100f);
        Assert.True(TriEngineReplayRunner.TryComputeWorstActiveHazardHit(selected, aidAoE, facingRad: null, isNonSpatialOrRaidwide: false, evalSec: 3.0f, snapPos, out _, out var sdf));
        Assert.True(sdf < 0f);
    }

    [Fact]
    public void SelectBestCompletedCastEndAtMs_OverlappingRapidCasts_SelectsMatchingSnapshot()
    {
        long[] rapidEnds = [27_356L, 28_562L, 29_765L];
        Assert.Equal(28_562L, TriEngineReplayRunner.SelectBestCompletedCastEndAtMs(rapidEnds, elapsedMs: 28_831L));
        Assert.Equal(27_356L, TriEngineReplayRunner.SelectBestCompletedCastEndAtMs(rapidEnds, elapsedMs: 27_630L));
        Assert.Equal(29_765L, TriEngineReplayRunner.SelectBestCompletedCastEndAtMs(rapidEnds, elapsedMs: 30_034L));
    }

    [Fact]
    public void TriEngineReplayRunnerDeduplicatesBurstStraddling200msBoundary()
    {
        const uint fruTerritoryId = 1238u;
        const uint fruBossP1DataId = 0x459Bu;
        const uint aidBlackHalo = 40290u;

        var timeline = new ReplayFightTimeline
        {
            FightKey = "boundary-dedup-regression",
            TerritoryId = fruTerritoryId,
            ModuleKeyHint = "fru",
            DurationMs = 5_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1L,
                    ObjectId = 0x1000_0001UL,
                    Name = "Self",
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Samurai,
                    Role = JobRole.MeleeDps,
                    PartyPosition = PartyPosition.D1,
                    Waypoints = [new ReplayActorWaypoint(0L, 100f, 105f, MathF.PI, true)],
                },
                new ReplayActorTrack
                {
                    ActorId = 100L,
                    ObjectId = 0x4000_0001UL,
                    DataId = fruBossP1DataId,
                    Name = "Fatebreaker",
                    Kind = ReplayEntityKind.Boss,
                    InitialTargetable = true,
                    HitboxRadiusYalms = 5.0f,
                    Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, true)],
                },
                new ReplayActorTrack { ActorId = 101L, ObjectId = 0x4000_0101UL, DataId = 0x459Cu, Name = "Helper1", Kind = ReplayEntityKind.Helper, InitialTargetable = false, Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)] },
                new ReplayActorTrack { ActorId = 102L, ObjectId = 0x4000_0102UL, DataId = 0x459Cu, Name = "Helper2", Kind = ReplayEntityKind.Helper, InitialTargetable = false, Waypoints = [new ReplayActorWaypoint(0L, 100f, 100f, 0f, false)] },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 190L,
                    Kind = ReplayTimelineEventKind.CastStarted,
                    SourceActorId = 100L,
                    TargetActorId = 1L,
                    SourceDataId = fruBossP1DataId,
                    ActionId = aidBlackHalo,
                    CastDurationMs = 2_000L,
                    X = 100f,
                    Z = 100f,
                    FacingRad = 0f,
                },
                // 故意跨越 2200ms 取模边界（2190ms 与 2210ms，间隔 20ms < 250ms），旧桶划分会双计。
                new ReplayTimelineEvent { Sequence = 2, AtMs = 2_190L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 101L, TargetActorId = 1L, SourceDataId = 0x459Cu, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
                new ReplayTimelineEvent { Sequence = 3, AtMs = 2_210L, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 102L, TargetActorId = 1L, SourceDataId = 0x459Cu, ActionId = aidBlackHalo, X = 100f, Z = 100f, FacingRad = 0f },
            ],
        };

        var tape = EncounterTapeBuilder.Build(timeline, encounterKey: "fru", strategyId: "game8", disableWaymarks: true);
        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, new TriEngineReplayOptions
        {
            RequestedJobId = JobId.Samurai,
            EnableAcr = false,
            EnableTrust = false,
            EnableTimeline = false,
            DutiesDirectory = ReplayActionGeometryFactory.ResolveDutiesDirectory(),
            ModuleKey = "fru",
            StepMs = 50L,
            MaxSimDurationMs = 3_000L,
            DisableWaymarks = true,
            CaptureFrameTrace = false,
        });

        var blackHaloHits = report.HitEvents.Count(h => h.ActionId == aidBlackHalo);
        Assert.True(blackHaloHits <= 1, $"Expected burst straddling 2200ms boundary to be deduplicated to <= 1 evaluation, got {blackHaloHits}.");
    }

    [Fact]
    public void EncounterSignalSynthesizerAddsVoidzoneDespawnsOnlyForFflogsL2()
    {
        var fflogsTimeline = new ReplayFightTimeline
        {
            SourceKind = ReplayInputSourceKind.FflogsBundle,
            FightKey = "ucob-voidzone-l2",
            TerritoryId = 733u,
            ModuleKeyHint = "ucob",
            DurationMs = 120_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 500L,
                    ObjectId = 0x5000_0001UL,
                    DataId = 0x1E88FEu, // LiquidHell (TTL 40s)
                    Name = "LiquidHellVoidzone",
                    Kind = ReplayEntityKind.EventObj,
                    SpawnAtMs = 15_000L,
                    Waypoints = [new ReplayActorWaypoint(15_000L, 0f, 0f, 0f, false)],
                },
                new ReplayActorTrack
                {
                    ActorId = 501L,
                    ObjectId = 0x5000_0002UL,
                    DataId = 0x1E91C1u, // Hypernova (already has explicit despawn)
                    Name = "HypernovaExplicit",
                    Kind = ReplayEntityKind.EventObj,
                    SpawnAtMs = 20_000L,
                    Waypoints = [new ReplayActorWaypoint(20_000L, 5f, 0f, 0f, false)],
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 35_000L,
                    Kind = ReplayTimelineEventKind.EventObjDespawn,
                    SourceActorId = 501L,
                    SourceDataId = 0x1E91C1u,
                },
            ],
        };

        var (enhanced, fidelity) = EncounterSignalSynthesizer.Synthesize(fflogsTimeline, "ucob");
        Assert.Equal(ReplayFidelityTier.L2FflogsSynthesized, fidelity.Tier);
        var despawns = enhanced.Events.Where(e => e.Kind == ReplayTimelineEventKind.EventObjDespawn).ToList();
        Assert.Equal(2, despawns.Count);
        var liquidDespawn = Assert.Single(despawns, e => e.SourceActorId == 500L);
        Assert.Equal(55_000L, liquidDespawn.AtMs);

        // L1 CombatLogV1 必须保持零改写。
        var combatLogTimeline = new ReplayFightTimeline
        {
            SourceKind = ReplayInputSourceKind.CombatLogV1,
            FightKey = "ucob-voidzone-l1",
            TerritoryId = 733u,
            ModuleKeyHint = "ucob",
            DurationMs = 120_000L,
            Actors = fflogsTimeline.Actors,
            Events = [],
        };

        var (l1Result, l1Fidelity) = EncounterSignalSynthesizer.Synthesize(combatLogTimeline, "ucob");
        Assert.Equal(ReplayFidelityTier.L1CombatLogFull, l1Fidelity.Tier);
        Assert.Empty(l1Result.Events);
        Assert.Equal(0, l1Fidelity.SynthesizedEventCount);

        // dsw2 Fire voidzone (TTL 35s) 同样仅在 L2 合成销毁。
        var dsw2Timeline = new ReplayFightTimeline
        {
            SourceKind = ReplayInputSourceKind.FflogsBundle,
            FightKey = "dsw2-voidzone-l2",
            TerritoryId = 968u,
            ModuleKeyHint = "dsw2",
            DurationMs = 120_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 600L,
                    ObjectId = 0x5000_0010UL,
                    DataId = 0x1EB686u, // Fire (TTL 35s)
                    Name = "FireVoidzone",
                    Kind = ReplayEntityKind.EventObj,
                    SpawnAtMs = 10_000L,
                    Waypoints = [new ReplayActorWaypoint(10_000L, 100f, 100f, 0f, false)],
                },
            ],
        };

        var (dsw2Enhanced, _) = EncounterSignalSynthesizer.Synthesize(dsw2Timeline, "dsw2");
        var dsw2Despawn = Assert.Single(dsw2Enhanced.Events, e => e.Kind == ReplayTimelineEventKind.EventObjDespawn);
        Assert.Equal(45_000L, dsw2Despawn.AtMs);
    }

    private sealed class StubFflogsHandler(Func<string, string> graphqlResponse) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath.Contains("oauth/token", StringComparison.OrdinalIgnoreCase) == true)
            {
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"access_token\":\"tok\",\"expires_in\":3600}",
                        System.Text.Encoding.UTF8,
                        "application/json"),
                };
            }

            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            var json = graphqlResponse(body);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}

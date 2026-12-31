using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.DutyDataGen.Deathwall;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

public sealed class DeathwallBoundaryMinerTests
{
    private static readonly Vector2 DefaultCenter = new(100f, 100f);

    [Fact]
    public void CircleDeathwall_BracketsInnerAndOuterBounds_WithHighConfidence()
    {
        var players = new[]
        {
            BuildCircularPlayer(1, "P1", DefaultCenter, maxRadius: 19.2f, startAngle: 0f, durationMs: 20_000, stepMs: 250),
            BuildCircularPlayer(2, "P2", DefaultCenter, maxRadius: 19.0f, startAngle: MathF.PI * 0.5f, durationMs: 20_000, stepMs: 250),
        };
        var wallHitPlayer1 = BuildWallHitPlayer(3, "P3", DefaultCenter + new Vector2(10f, 0f), DefaultCenter + new Vector2(20.1f, 0f), hitAtMs: 5_000, endMs: 20_000, stepMs: 250);
        var wallHitPlayer2 = BuildWallHitPlayer(4, "P4", DefaultCenter + new Vector2(0f, 10f), DefaultCenter + new Vector2(0f, 20.2f), hitAtMs: 8_000, endMs: 20_000, stepMs: 250);
        var wallHitPlayer3 = BuildWallHitPlayer(5, "P5", DefaultCenter + new Vector2(-10f, 0f), DefaultCenter + new Vector2(-20.3f, 0f), hitAtMs: 12_000, endMs: 20_000, stepMs: 250);

        var boss = BuildBoss(99, "Boss", DefaultCenter, 20_000);
        var events = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 5_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
            new ReplayTimelineEvent { Sequence = 2, AtMs = 8_000, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 0, TargetActorId = 4, ActionId = 273, Label = "Bleeding" },
            new ReplayTimelineEvent { Sequence = 3, AtMs = 12_000, Kind = ReplayTimelineEventKind.Damage, SourceActorId = 0, TargetActorId = 5, Amount = 120_000 },
        };

        var timeline = BuildTimeline("circle_fight", 1238u, 20_000, [boss, .. players, wallHitPlayer1, wallHitPlayer2, wallHitPlayer3], events);
        var report = DeathwallBoundaryMiner.Mine(timeline);

        Assert.True(report.InvariantChecks.IsValid);
        Assert.Equal(DeathwallGeometryKind.Circle, report.BaseArena.Shape);
        Assert.InRange(report.EstimatedCenterX, 99.5f, 100.5f);
        Assert.InRange(report.EstimatedCenterZ, 99.5f, 100.5f);
        Assert.Equal(DeathwallConfidenceLevel.High, report.BaseArena.Confidence);
        Assert.NotNull(report.BaseArena.OuterBoundYalms);
        Assert.InRange(report.BaseArena.InnerBoundYalms, 18.8f, 19.3f);
        Assert.InRange(report.BaseArena.OuterBoundYalms!.Value, 20.0f, 20.35f);
        Assert.InRange(report.BaseArena.RecommendedRadiusYalms, 19.2f, 20.0f);
        Assert.Equal(3, report.Clusters[0].NegativeSampleCount);
    }

    [Fact]
    public void NegativeFilter_RejectsBossCastKillsAndCenterDeaths()
    {
        var safePlayers = new[]
        {
            BuildCircularPlayer(1, "P1", DefaultCenter, maxRadius: 19.3f, startAngle: 0f, durationMs: 15_000, stepMs: 250),
            BuildCircularPlayer(2, "P2", DefaultCenter, maxRadius: 19.1f, startAngle: MathF.PI, durationMs: 15_000, stepMs: 250),
        };
        var centerVictim = BuildStationaryPlayer(3, "CenterDead", DefaultCenter + new Vector2(4f, 0f), 0, 15_000, 500);
        var castVictim = BuildStationaryPlayer(4, "BossKilled", DefaultCenter + new Vector2(15f, 0f), 0, 15_000, 500);
        var wallVictim = BuildStationaryPlayer(5, "WallDead", DefaultCenter + new Vector2(20.2f, 0f), 0, 15_000, 500);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 15_000);

        var events = new[]
        {
            // 场中无归因死亡（应被外缘门槛拒绝）。
            new ReplayTimelineEvent { Sequence = 1, AtMs = 4_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
            // Boss 技能命中秒杀（应被近期敌方攻击窗口拒绝）。
            new ReplayTimelineEvent { Sequence = 2, AtMs = 6_800, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 99, TargetActorId = 4, ActionId = 12345 },
            new ReplayTimelineEvent { Sequence = 3, AtMs = 7_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 4 },
            // 外缘环境即死（唯一应保留）。
            new ReplayTimelineEvent { Sequence = 4, AtMs = 10_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 5 },
        };

        var timeline = BuildTimeline("filter_fight", 1122u, 15_000, [boss, .. safePlayers, centerVictim, castVictim, wallVictim], events);
        var report = DeathwallBoundaryMiner.Mine(timeline);

        var negs = report.Clusters[0].NegativeEvidence;
        Assert.Single(negs);
        Assert.Equal("WallDead", negs[0].ActorName);
        Assert.InRange(negs[0].RadialDistanceYalms, 20.1f, 20.3f);
    }

    [Fact]
    public void RectArena_AxisAlignedAndRotated45_AutoDetectedAndBracketed()
    {
        // 1. 轴对齐 40x40 方形（半宽 20, 半长 20，正样本到 19.2，负样本在 20.1）
        var axisPlayer = BuildSquarePerimeterPlayer(1, "AxisP", DefaultCenter, halfExtent: 19.2f, rotationRad: 0f, durationMs: 20_000, stepMs: 250);
        var axisNegX = BuildWallHitPlayer(2, "NegX", DefaultCenter + new Vector2(10f, 2f), DefaultCenter + new Vector2(20.1f, 2f), hitAtMs: 6_000, endMs: 20_000, stepMs: 250);
        var axisNegZ = BuildWallHitPlayer(3, "NegZ", DefaultCenter + new Vector2(-3f, 10f), DefaultCenter + new Vector2(-3f, 20.2f), hitAtMs: 9_000, endMs: 20_000, stepMs: 250);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 20_000);
        var axisEvents = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 6_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 2 },
            new ReplayTimelineEvent { Sequence = 2, AtMs = 9_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
        };
        var axisReport = DeathwallBoundaryMiner.Mine(BuildTimeline("axis_rect", 1257u, 20_000, [boss, axisPlayer, axisNegX, axisNegZ], axisEvents));

        Assert.Equal(DeathwallGeometryKind.Rect, axisReport.BaseArena.Shape);
        Assert.Equal(0f, axisReport.BaseArena.RotationRad, 2);
        Assert.InRange(axisReport.BaseArena.RecommendedHalfWidthYalms!.Value, 19.1f, 20.0f);
        Assert.InRange(axisReport.BaseArena.RecommendedHalfLengthYalms!.Value, 19.1f, 20.0f);
        Assert.Equal(DeathwallConfidenceLevel.High, axisReport.BaseArena.Confidence);

        // 2. 45° 旋转菱形场地（半宽 18, 半长 18）
        var rot = MathF.PI * 0.25f;
        var diagPlayer = BuildSquarePerimeterPlayer(1, "DiagP", DefaultCenter, halfExtent: 17.3f, rotationRad: rot, durationMs: 20_000, stepMs: 250);
        var uDir = new Vector2(MathF.Cos(rot), MathF.Sin(rot));
        var vDir = new Vector2(-MathF.Sin(rot), MathF.Cos(rot));
        var diagNegU = BuildWallHitPlayer(2, "NegU", DefaultCenter + uDir * 10f, DefaultCenter + uDir * 18.1f, hitAtMs: 5_000, endMs: 20_000, stepMs: 250);
        var diagNegV = BuildWallHitPlayer(3, "NegV", DefaultCenter + vDir * 10f, DefaultCenter + vDir * 18.2f, hitAtMs: 8_000, endMs: 20_000, stepMs: 250);
        var diagEvents = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 5_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 2 },
            new ReplayTimelineEvent { Sequence = 2, AtMs = 8_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
        };
        var diagReport = DeathwallBoundaryMiner.Mine(BuildTimeline("diag_rect", 1258u, 20_000, [boss, diagPlayer, diagNegU, diagNegV], diagEvents));

        Assert.Equal(DeathwallGeometryKind.Rect, diagReport.BaseArena.Shape);
        Assert.InRange(MathF.Abs(diagReport.BaseArena.RotationRad - rot), 0f, 0.05f);
        Assert.InRange(diagReport.BaseArena.RecommendedHalfWidthYalms!.Value, 17.2f, 18.0f);
        Assert.InRange(diagReport.BaseArena.RecommendedHalfLengthYalms!.Value, 17.2f, 18.0f);
    }

    [Fact]
    public void MapEffectSegmentation_DetectsShrinkAndReset_IgnoresNoChangeVisual()
    {
        // 0..10s: 大圆 r=19.2; 10..20s: 无关视觉 MapEffect (0x01, 0x00020001) 仍是大圆;
        // 20..30s: 缩圈 (0x02, 0x00020001) 小圆 r=13.3; 30..40s: 恢复 (0x02, 0x00080004) 大圆 r=19.2
        var wps = new List<ReplayActorWaypoint>();
        AppendCircleWaypoints(wps, DefaultCenter, 19.2f, 0, 9_750, 250, 0f);
        AppendCircleWaypoints(wps, DefaultCenter, 19.1f, 10_250, 19_750, 250, 0.3f);
        AppendCircleWaypoints(wps, DefaultCenter, 13.3f, 20_250, 29_750, 250, 0.6f);
        AppendCircleWaypoints(wps, DefaultCenter, 19.2f, 30_250, 40_000, 250, 0.9f);

        var p1 = new ReplayActorTrack
        {
            ActorId = 1, ObjectId = 1, Name = "P1", Kind = ReplayEntityKind.Player, MaxHp = 100_000, Waypoints = wps,
        };
        var negLarge = BuildWallHitPlayer(2, "NegLarge", DefaultCenter + new Vector2(10f, 0f), DefaultCenter + new Vector2(20.1f, 0f), hitAtMs: 5_000, endMs: 40_000, stepMs: 250);
        var negSmall = BuildWallHitPlayer(3, "NegSmall", DefaultCenter + new Vector2(8f, 0f), DefaultCenter + new Vector2(14.1f, 0f), hitAtMs: 25_000, endMs: 40_000, stepMs: 250);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 40_000);

        var events = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 5_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 2 },
            new ReplayTimelineEvent { Sequence = 2, AtMs = 10_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 0x01, MapEffectState = 0x00020001u },
            new ReplayTimelineEvent { Sequence = 3, AtMs = 20_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 0x02, MapEffectState = 0x00020001u },
            new ReplayTimelineEvent { Sequence = 4, AtMs = 25_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
            new ReplayTimelineEvent { Sequence = 5, AtMs = 30_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 0x02, MapEffectState = 0x00080004u },
        };

        var report = DeathwallBoundaryMiner.Mine(BuildTimeline("me_fight", 1263u, 40_000, [boss, p1, negLarge, negSmall], events));

        Assert.Equal(2, report.Clusters.Count);
        Assert.Contains(report.MapEffectRules, r => r.Index == 0x01 && r.State == 0x00020001u && r.TransitionKind == MapEffectTransitionKind.NoChange);
        Assert.Contains(report.MapEffectRules, r => r.Index == 0x02 && r.State == 0x00020001u && r.TransitionKind == MapEffectTransitionKind.Shrink);
        Assert.Contains(report.MapEffectRules, r => r.Index == 0x02 && r.State == 0x00080004u && r.TransitionKind == MapEffectTransitionKind.Reset);
    }

    [Fact]
    public void PositiveOnlyTimeline_ReturnsLowConfidenceLowerBoundWithWarning()
    {
        var p1 = BuildCircularPlayer(1, "P1", DefaultCenter, maxRadius: 19.0f, startAngle: 0f, durationMs: 12_000, stepMs: 250);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 12_000);

        var report = DeathwallBoundaryMiner.Mine(BuildTimeline("pos_only", 1238u, 12_000, [boss, p1], []));

        Assert.Equal(DeathwallConfidenceLevel.Low, report.BaseArena.Confidence);
        Assert.Null(report.BaseArena.OuterBoundYalms);
        Assert.Null(report.BaseArena.GapYalms);
        Assert.InRange(report.BaseArena.RecommendedRadiusYalms, 18.8f, 19.1f);
        Assert.Contains(report.Warnings, w => w.Contains("negative", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MultiFightAggregation_AndSamePlayerDotDeduplication()
    {
        var boss = BuildBoss(99, "Boss", DefaultCenter, 15_000);

        // 第一场：1 次独立触墙 + 同玩家 500ms 内连跳 4 次流血（应去重为 1 条）。
        var f1P1 = BuildCircularPlayer(1, "P1", DefaultCenter, 19.3f, 0f, 15_000, 250);
        var f1Neg = BuildWallHitPlayer(2, "P2", DefaultCenter + new Vector2(10f, 0f), DefaultCenter + new Vector2(20.1f, 0f), hitAtMs: 5_000, endMs: 15_000, stepMs: 250);
        var f1Events = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 5_000, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 0, TargetActorId = 2, ActionId = 273, Label = "Bleed" },
            new ReplayTimelineEvent { Sequence = 2, AtMs = 5_150, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 0, TargetActorId = 2, ActionId = 273, Label = "Bleed" },
            new ReplayTimelineEvent { Sequence = 3, AtMs = 5_300, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 0, TargetActorId = 2, ActionId = 273, Label = "Bleed" },
            new ReplayTimelineEvent { Sequence = 4, AtMs = 5_450, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 0, TargetActorId = 2, ActionId = 273, Label = "Bleed" },
        };

        // 第二场：另 1 次独立触墙样本。
        var f2P1 = BuildCircularPlayer(1, "P1", DefaultCenter, 19.2f, 1f, 15_000, 250);
        var f2Neg = BuildWallHitPlayer(3, "P3", DefaultCenter + new Vector2(-10f, 0f), DefaultCenter + new Vector2(-20.2f, 0f), hitAtMs: 6_000, endMs: 15_000, stepMs: 250);
        var f2Events = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 6_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
        };

        var singleReport = DeathwallBoundaryMiner.Mine(BuildTimeline("fight_1", 1238u, 15_000, [boss, f1P1, f1Neg], f1Events));
        Assert.Equal(1, singleReport.Clusters[0].NegativeSampleCount);
        Assert.Equal(DeathwallConfidenceLevel.Medium, singleReport.BaseArena.Confidence);

        var multiReport = DeathwallBoundaryMiner.Mine([
            BuildTimeline("fight_1", 1238u, 15_000, [boss, f1P1, f1Neg], f1Events),
            BuildTimeline("fight_2", 1238u, 15_000, [boss, f2P1, f2Neg], f2Events),
        ]);
        Assert.Equal(2, multiReport.InputFightCount);
        Assert.Equal(2, multiReport.Clusters[0].NegativeSampleCount);
        Assert.Equal(DeathwallConfidenceLevel.High, multiReport.BaseArena.Confidence);
    }

    [Fact]
    public void CSharpEmitter_ProducesValidSnippet_PassingArenaScriptInvariantChecker()
    {
        var wps = new List<ReplayActorWaypoint>();
        AppendCircleWaypoints(wps, DefaultCenter, 19.2f, 0, 10_000, 250, 0f);
        AppendCircleWaypoints(wps, DefaultCenter, 13.3f, 10_000, 20_000, 250, 0.5f);
        AppendCircleWaypoints(wps, DefaultCenter, 19.2f, 20_000, 30_000, 250, 1.0f);

        var p1 = new ReplayActorTrack
        {
            ActorId = 1, ObjectId = 1, Name = "P1", Kind = ReplayEntityKind.Player, MaxHp = 100_000, Waypoints = wps,
        };
        var negLarge = BuildWallHitPlayer(2, "NegLarge", DefaultCenter + new Vector2(10f, 0f), DefaultCenter + new Vector2(20.1f, 0f), hitAtMs: 4_000, endMs: 30_000, stepMs: 250);
        var negSmall = BuildWallHitPlayer(3, "NegSmall", DefaultCenter + new Vector2(8f, 0f), DefaultCenter + new Vector2(14.0f, 0f), hitAtMs: 15_000, endMs: 30_000, stepMs: 250);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 30_000);
        var events = new[]
        {
            new ReplayTimelineEvent { Sequence = 1, AtMs = 4_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 2 },
            new ReplayTimelineEvent { Sequence = 2, AtMs = 10_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 0x02, MapEffectState = 0x00020001u },
            new ReplayTimelineEvent { Sequence = 3, AtMs = 15_000, Kind = ReplayTimelineEventKind.Death, SourceActorId = 0, TargetActorId = 3 },
            new ReplayTimelineEvent { Sequence = 4, AtMs = 20_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 0x02, MapEffectState = 0x00080004u },
        };

        var report = DeathwallBoundaryMiner.Mine(BuildTimeline("fru_test", 1238u, 30_000, [boss, p1, negLarge, negSmall], events));
        var cs = DeathwallCSharpEmitter.Emit(report);

        Assert.Contains("[Unverified]", cs, StringComparison.Ordinal);
        Assert.Contains("ArenaBoundsSpec", cs, StringComparison.Ordinal);
        Assert.Contains("OnMapEffect", cs, StringComparison.Ordinal);
        Assert.Contains("SetArenaModifier", cs, StringComparison.Ordinal);
        Assert.Contains("ClearArenaModifier", cs, StringComparison.Ordinal);
        Assert.Contains("Reset()", cs, StringComparison.Ordinal);

        var errors = new List<string>();
        var warnings = new List<string>();
        ArenaScriptInvariantChecker.CheckSyntaxTrees(
            report.DutyKey,
            [new ScriptSource("FruTest.cs", "FruTest.cs", cs)],
            errors.Add,
            warnings.Add);

        Assert.Empty(errors);
        Assert.Empty(warnings);
    }

    [Fact]
    public void MineDeathwallCli_EndToEnd_CombatLogJsonl_WritesReportAndCSharp()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae4_dw_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var jsonlPath = Path.Combine(tempDir, "sample.jsonl");
            var reportPath = Path.Combine(tempDir, "out", "report.json");
            var csPath = Path.Combine(tempDir, "out", "snippet.cs");

            var sb = new StringBuilder();
            sb.AppendLine("""{"ev":"combat.start","t":0,"d":{"territoryId":1238,"fightKey":"cli_test","dutyName":"FRU","durationMs":12000}}""");
            for (var t = 0; t <= 12_000; t += 250)
            {
                var angle = t * 0.002f;
                var px = 100f + MathF.Cos(angle) * 19.2f;
                var pz = 100f + MathF.Sin(angle) * 19.2f;
                sb.AppendLine(FormattableString.Invariant(
                    $"{{\"ev\":\"frame.actors\",\"t\":{t},\"d\":{{\"actors\":[{{\"id\":1,\"kind\":\"Player\",\"name\":\"P1\",\"x\":{px:F2},\"z\":{pz:F2},\"maxHp\":100000,\"hp\":100000}},{{\"id\":2,\"kind\":\"Player\",\"name\":\"P2\",\"x\":120.1,\"z\":100.0,\"maxHp\":100000,\"hp\":100000}},{{\"id\":99,\"kind\":\"Boss\",\"name\":\"Boss\",\"x\":100.0,\"z\":100.0,\"maxHp\":10000000,\"hp\":10000000}}]}}}}"));
            }
            sb.AppendLine("""{"ev":"enc.event","t":6000,"d":{"kind":"death","actorId":0,"targetId":2}}""");
            sb.AppendLine("""{"ev":"enc.event","t":9000,"d":{"kind":"statusapplied","actorId":0,"targetId":2,"actionId":273,"label":"Bleeding"}}""");
            sb.AppendLine("""{"ev":"combat.end","t":12000,"d":{"durationMs":12000}}""");
            File.WriteAllText(jsonlPath, sb.ToString(), new UTF8Encoding(false));

            var exitCode = Program.Main([
                "mine-deathwall",
                "--input", jsonlPath,
                "--out", reportPath,
                "--emit-cs", csPath,
                "--duty-key", "fru_cli",
            ]);

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(reportPath));
            Assert.True(File.Exists(csPath));

            using var doc = JsonDocument.Parse(File.ReadAllText(reportPath));
            var root = doc.RootElement;
            Assert.Equal("fru_cli", root.GetProperty("DutyKey").GetString());
            Assert.Equal("Circle", root.GetProperty("BaseArena").GetProperty("Shape").GetString());
            Assert.True(root.GetProperty("InvariantChecks").GetProperty("IsValid").GetBoolean());
            Assert.Contains("[Unverified]", File.ReadAllText(csPath), StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* ignore cleanup error */ }
        }
    }

    [Fact]
    public void HpZeroWaypointTransition_WithoutExplicitDeathEvent_CapturedAsWallHitNegative()
    {
        var safePlayers = new[]
        {
            BuildCircularPlayer(1, "P1", DefaultCenter, maxRadius: 19.2f, startAngle: 0f, durationMs: 16_000, stepMs: 250),
            BuildCircularPlayer(2, "P2", DefaultCenter, maxRadius: 19.0f, startAngle: MathF.PI, durationMs: 16_000, stepMs: 250),
        };
        // 模拟真机日志：无任何 Death 事件，仅在 frame.actors 中出现 CurrentHp > 0 -> 0 跳变。
        var outerVictim = BuildWallHitPlayer(3, "OuterHpZero", DefaultCenter + new Vector2(10f, 0f), DefaultCenter + new Vector2(20.1f, 0f), hitAtMs: 6_000, endMs: 16_000, stepMs: 250);
        var innerVictim = BuildWallHitPlayer(4, "InnerHpZero", DefaultCenter + new Vector2(2f, 0f), DefaultCenter + new Vector2(5.0f, 0f), hitAtMs: 8_000, endMs: 16_000, stepMs: 250);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 16_000);

        var timeline = BuildTimeline("hp_zero_fight", 1320u, 16_000, [boss, .. safePlayers, outerVictim, innerVictim], []);
        var report = DeathwallBoundaryMiner.Mine(timeline);

        var negs = report.Clusters[0].NegativeEvidence;
        Assert.Single(negs);
        Assert.Equal("OuterHpZero", negs[0].ActorName);
        Assert.Equal(DeathwallNegativeEvidenceKind.EnvironmentalDeath, negs[0].EvidenceKind);
        Assert.InRange(report.BaseArena.OuterBoundYalms!.Value, 20.0f, 20.2f);
        Assert.InRange(report.BaseArena.RecommendedRadiusYalms, 19.2f, 20.0f);
    }

    [Fact]
    public void FrequentVisualMapEffects_WithSubsetMovement_MergeIntoBaseArenaWithoutFalseShrink()
    {
        // 60s 方形 (100,100) 40x40 场地，插入 12 条高频视觉/机关 MapEffect（含同毫秒并发 4 条），
        // 每段玩家仅在方形局部区域活动且无缩圈负样本。
        var boss = BuildBoss(99, "Boss", DefaultCenter, 60_000);
        var wps = new List<ReplayActorWaypoint>();
        var rng = new Random(42);
        for (var t = 0L; t <= 60_000L; t += 250L)
        {
            var segIdx = (int)(t / 5_000L) % 4;
            var baseX = segIdx is 0 or 1 ? -10f : 10f;
            var baseZ = segIdx is 0 or 2 ? -10f : 10f;
            var x = DefaultCenter.X + baseX + ((float)rng.NextDouble() * 18f - 9f);
            var z = DefaultCenter.Y + baseZ + ((float)rng.NextDouble() * 18f - 9f);
            // 确保四角边缘有采样覆盖。
            if (t % 2_000L == 0L)
            {
                x = DefaultCenter.X + (segIdx is 0 or 1 ? -19f : 19f);
                z = DefaultCenter.Y + (segIdx is 0 or 2 ? -19f : 19f);
            }
            wps.Add(new ReplayActorWaypoint(t, x, z, 0f, true, 100_000));
        }

        var player = new ReplayActorTrack
        {
            ActorId = 1, ObjectId = 1, Name = "P1", Kind = ReplayEntityKind.Player, MaxHp = 100_000, Waypoints = wps,
        };

        var events = new List<ReplayTimelineEvent>
        {
            // 同毫秒并发 4 条机关特效。
            new() { Sequence = 1, AtMs = 10_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 9, MapEffectState = 0x00020001u },
            new() { Sequence = 2, AtMs = 10_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 10, MapEffectState = 0x00020001u },
            new() { Sequence = 3, AtMs = 10_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 11, MapEffectState = 0x00020001u },
            new() { Sequence = 4, AtMs = 10_000, Kind = ReplayTimelineEventKind.MapEffect, MapEffectIndex = 12, MapEffectState = 0x00020001u },
        };
        var seq = 5;
        for (var i = 1; i <= 8; i++)
        {
            events.Add(new ReplayTimelineEvent
            {
                Sequence = seq++,
                AtMs = 15_000 + i * 5_000,
                Kind = ReplayTimelineEventKind.MapEffect,
                MapEffectIndex = (byte)(i % 4),
                MapEffectState = 0x00020001u + (uint)i,
            });
        }

        var report = DeathwallBoundaryMiner.Mine(BuildTimeline("burst_me", 1320u, 60_000, [boss, player], events));

        Assert.Single(report.Clusters);
        Assert.DoesNotContain(report.MapEffectRules, r => r.TransitionKind != MapEffectTransitionKind.NoChange);
        Assert.Equal(DeathwallGeometryKind.Rect, report.BaseArena.Shape);
        Assert.Equal(0f, report.BaseArena.RotationRad, 2);
        Assert.InRange(report.EstimatedCenterX, 99.0f, 101.0f);
        Assert.InRange(report.EstimatedCenterZ, 99.0f, 101.0f);
        Assert.InRange(report.BaseArena.InnerHalfWidthYalms!.Value, 17.5f, 19.5f);
        Assert.InRange(report.BaseArena.InnerHalfLengthYalms!.Value, 17.5f, 19.5f);
    }

    private static ReplayFightTimeline BuildTimeline(
        string key,
        uint territoryId,
        long durationMs,
        IReadOnlyList<ReplayActorTrack> actors,
        IReadOnlyList<ReplayTimelineEvent> events) => new()
        {
            SourceKind = ReplayInputSourceKind.CombatLogV1,
            FightKey = key,
            TerritoryId = territoryId,
            DurationMs = durationMs,
            Actors = actors,
            Events = events,
        };

    private static ReplayActorTrack BuildBoss(long id, string name, Vector2 pos, long durationMs) => new()
    {
        ActorId = id,
        ObjectId = (ulong)id,
        Name = name,
        Kind = ReplayEntityKind.Boss,
        MaxHp = 10_000_000,
        Waypoints =
        [
            new ReplayActorWaypoint(0, pos.X, pos.Y, 0f, true, 10_000_000),
            new ReplayActorWaypoint(durationMs, pos.X, pos.Y, 0f, true, 10_000_000),
        ],
    };

    private static ReplayActorTrack BuildWallHitPlayer(long id, string name, Vector2 safePos, Vector2 wallPos, long hitAtMs, long endMs, long stepMs)
    {
        var wps = new List<ReplayActorWaypoint>();
        for (var t = 0L; t <= endMs; t += stepMs)
        {
            var isAtWall = t >= hitAtMs - 250L;
            var pos = isAtWall ? wallPos : safePos;
            var hp = t >= hitAtMs ? 0L : 100_000L;
            wps.Add(new ReplayActorWaypoint(t, pos.X, pos.Y, 0f, true, hp));
        }
        return new ReplayActorTrack
        {
            ActorId = id,
            ObjectId = (ulong)id,
            Name = name,
            Kind = ReplayEntityKind.Player,
            MaxHp = 100_000,
            Waypoints = wps,
        };
    }

    private static ReplayActorTrack BuildStationaryPlayer(long id, string name, Vector2 pos, long startMs, long endMs, long stepMs)
    {
        var wps = new List<ReplayActorWaypoint>();
        for (var t = startMs; t <= endMs; t += stepMs)
            wps.Add(new ReplayActorWaypoint(t, pos.X, pos.Y, 0f, true, 100_000));
        return new ReplayActorTrack
        {
            ActorId = id,
            ObjectId = (ulong)id,
            Name = name,
            Kind = ReplayEntityKind.Player,
            MaxHp = 100_000,
            Waypoints = wps,
        };
    }

    private static ReplayActorTrack BuildCircularPlayer(
        long id,
        string name,
        Vector2 center,
        float maxRadius,
        float startAngle,
        long durationMs,
        long stepMs)
    {
        var wps = new List<ReplayActorWaypoint>();
        AppendCircleWaypoints(wps, center, maxRadius, 0, durationMs, stepMs, startAngle);
        return new ReplayActorTrack
        {
            ActorId = id,
            ObjectId = (ulong)id,
            Name = name,
            Kind = ReplayEntityKind.Player,
            MaxHp = 100_000,
            Waypoints = wps,
        };
    }

    private static void AppendCircleWaypoints(
        List<ReplayActorWaypoint> wps,
        Vector2 center,
        float maxRadius,
        long startMs,
        long endMs,
        long stepMs,
        float startAngle)
    {
        var count = Math.Max(1, (int)((endMs - startMs) / stepMs));
        for (var i = 0; i <= count; i++)
        {
            var t = startMs + i * stepMs;
            var angle = startAngle + (MathF.Tau * i / Math.Max(1, count));
            var r = (i % 5 == 0) ? maxRadius : maxRadius * (0.4f + 0.55f * ((i % 7) / 6f));
            wps.Add(new ReplayActorWaypoint(t, center.X + MathF.Cos(angle) * r, center.Y + MathF.Sin(angle) * r, angle, true, 100_000));
        }
    }

    private static ReplayActorTrack BuildSquarePerimeterPlayer(
        long id,
        string name,
        Vector2 center,
        float halfExtent,
        float rotationRad,
        long durationMs,
        long stepMs)
    {
        var wps = new List<ReplayActorWaypoint>();
        var uAxis = new Vector2(MathF.Cos(rotationRad), MathF.Sin(rotationRad));
        var vAxis = new Vector2(-MathF.Sin(rotationRad), MathF.Cos(rotationRad));
        var count = Math.Max(4, (int)(durationMs / stepMs));
        for (var i = 0; i <= count; i++)
        {
            var t = i * stepMs;
            var frac = (float)i / count;
            var edge = (int)(frac * 4f) % 4;
            var s = ((frac * 4f) - MathF.Floor(frac * 4f)) * 2f - 1f;
            float u = 0f, v = 0f;
            switch (edge)
            {
                case 0: u = s * halfExtent; v = halfExtent; break;
                case 1: u = halfExtent; v = -s * halfExtent; break;
                case 2: u = -s * halfExtent; v = -halfExtent; break;
                default: u = -halfExtent; v = s * halfExtent; break;
            }
            // 掺入少量内部点使分位数与中心估计更接近真实对局。
            if (i % 4 == 1) { u *= 0.45f; v *= 0.45f; }
            var p = center + uAxis * u + vAxis * v;
            wps.Add(new ReplayActorWaypoint(t, p.X, p.Y, 0f, true, 100_000));
        }

        return new ReplayActorTrack
        {
            ActorId = id,
            ObjectId = (ulong)id,
            Name = name,
            Kind = ReplayEntityKind.Player,
            MaxHp = 100_000,
            Waypoints = wps,
        };
    }

    [Fact]
    public void Electrocution288EnvironmentalDot_RecognizedWithoutLabelAndDuringAutoAttacks()
    {
        var opts = new DeathwallMiningOptions();
        Assert.Contains(288u, opts.BoundaryDotStatusIds);
        Assert.Contains(270u, opts.BoundaryDotStatusIds);
        Assert.Contains(289u, opts.BoundaryDotStatusIds);
        Assert.Contains(2920u, opts.BoundaryDotStatusIds);
        Assert.Contains(3071u, opts.BoundaryDotStatusIds);
        Assert.Contains(4504u, opts.BoundaryDotStatusIds);

        var safePlayer = BuildCircularPlayer(1, "SafeP", DefaultCenter, maxRadius: 15.2f, startAngle: 0f, durationMs: 20_000, stepMs: 250);
        var electricVictim = BuildWallHitPlayer(2, "BluPlayer", DefaultCenter + new Vector2(8f, 0f), DefaultCenter + new Vector2(16.79f, 0f), hitAtMs: 8_000, endMs: 20_000, stepMs: 250);
        var boss = BuildBoss(99, "Boss", DefaultCenter, 20_000);

        var events = new[]
        {
            // Boss auto-attack 500ms before stepping into outer electric ring.
            new ReplayTimelineEvent { Sequence = 1, AtMs = 7_500, Kind = ReplayTimelineEventKind.ActionEffect, SourceActorId = 99, TargetActorId = 2, ActionId = 6497 },
            // Environmental Electrocution (288) with empty label (tests ID-based detection, not English label fallback).
            new ReplayTimelineEvent { Sequence = 2, AtMs = 8_000, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 0, TargetActorId = 2, ActionId = 288, Label = string.Empty },
        };

        var timeline = BuildTimeline("carnivale_15", 796u, 20_000, [boss, safePlayer, electricVictim], events);
        var report = DeathwallBoundaryMiner.Mine(timeline, opts);

        var neg = Assert.Single(report.Clusters[0].NegativeEvidence);
        Assert.Equal(DeathwallNegativeEvidenceKind.BoundaryDotStatus, neg.EvidenceKind);
        Assert.StartsWith("status_id:288", neg.Reason, StringComparison.Ordinal);
        Assert.InRange(neg.RadialDistanceYalms, 16.5f, 17.0f);
    }
}

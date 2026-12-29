using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Benchmarks;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mobility;

/// <summary>
/// 四轴自动化评测引擎（<see cref="FourAxisMetricsCalculator"/> / <see cref="FourAxisMetricsTracker"/> /
/// <see cref="FourAxisReportFormatter"/>）对合成回放帧序列的精确统计验证与边界防护测试。
/// </summary>
public sealed class FourAxisMetricsCalculatorTests
{
    [Fact]
    public void ComputesAxis1MechanismReliabilityStayStillAndLookAwayAccurately()
    {
        // FFXIV 朝向 f=0 对应 (sin 0, cos 0) = (0, +1) 正北；凝视源在 (0, +10)：
        // f=0 正对凝视源（违规），f=PI 背对凝视源（安全）。
        var frames = new List<FourAxisFrameSample>
        {
            new(0L, 100L, 0f, 0f, PlayerFacingRad: 0f),
            // 同一窗口 ID=101 内连续移动 2 帧，只应去重计为 1 次静止违规。
            new(100L, 100L, 1f, 0f, PlayerFacingRad: 0f, RequireStayStill: true, StayStillWindowId: 101L),
            new(200L, 100L, 2f, 0f, PlayerFacingRad: 0f, RequireStayStill: true, StayStillWindowId: 101L),
            // 窗口 ID=102 静止不动：无违规。
            new(300L, 100L, 2f, 0f, PlayerFacingRad: 0f, RequireStayStill: true, StayStillWindowId: 102L),
            // 凝视窗口 ID=201 面向 (2, 10)（f=0 指向正北）：应计 1 次背对违规。
            new(400L, 100L, 2f, 0f, PlayerFacingRad: 0f, RequireLookAway: true, GazeOriginX: 2f, GazeOriginZ: 10f, LookAwayWindowId: 201L),
            // 凝视窗口 ID=202 转向正南 f=PI 背对 (2, 10)：无违规。
            new(500L, 100L, 2f, 0f, PlayerFacingRad: MathF.PI, RequireLookAway: true, GazeOriginX: 2f, GazeOriginZ: 10f, LookAwayWindowId: 202L),
        };

        var sequence = new FourAxisReplaySequence
        {
            FightKey = "SYNTH_AXIS1",
            EncounterKey = "synth-enc",
            PerspectiveJob = "Monk",
            StrategyPresetId = "game8",
            Frames = frames,
            MechanicEvents =
            [
                new(150L, FourAxisMechanicEventKind.UnplannedHit),
                new(250L, FourAxisMechanicEventKind.FatalHit),
                new(300L, FourAxisMechanicEventKind.MandatoryGoalSucceeded),
                new(350L, FourAxisMechanicEventKind.MandatoryGoalSucceeded),
                new(400L, FourAxisMechanicEventKind.MandatoryGoalSucceeded),
                new(450L, FourAxisMechanicEventKind.MandatoryGoalFailed),
            ],
        };

        var report = FourAxisMetricsCalculator.Compute(sequence);
        Assert.Equal(2, report.Mechanism.UnplannedHits);
        Assert.Equal(1, report.Mechanism.FatalViolations);
        Assert.Equal(4, report.Mechanism.MandatoryGoalsTotal);
        Assert.Equal(3, report.Mechanism.MandatoryGoalsSucceeded);
        Assert.Equal(0.75, report.Mechanism.MandatoryGoalSuccessRate, 6);
        Assert.Equal(1, report.Mechanism.StayStillViolations);
        Assert.Equal(1, report.Mechanism.LookAwayViolations);
        Assert.Equal(2, report.Mechanism.TotalSpecialMechanicViolations);
        Assert.False(report.Mechanism.PassedZeroErrorGate);
        Assert.False(report.PassedAllHardGates);
    }

    [Fact]
    public void ComputesAxis2OutputRetentionMeleeOutOfRangeAndTrueNorthPositionalCoverage()
    {
        // 10 帧，每帧 500ms（共 5000ms）：
        // 前 8 帧 Boss 可攻击（4000ms），其中 6 帧 GCD 活跃（3000ms -> 75%），2 帧近战超距（1000ms -> 25%）；
        // 后 2 帧 Boss 上天不可攻击（1000ms），即使超距也不计入近战超距或可攻击分母。
        var frames = new List<FourAxisFrameSample>(10);
        for (var i = 0; i < 10; i++)
        {
            var bossTargetable = i < 8;
            var gcdActive = i < 6;
            var outOfMelee = i is 6 or 7 or 8 or 9;
            frames.Add(new FourAxisFrameSample(
                AtMs: i * 500L,
                StepMs: 500L,
                PlayerX: 0f,
                PlayerZ: 0f,
                BossTargetable: bossTargetable,
                GcdActiveThisFrame: gcdActive,
                IsMeleeRole: true,
                OutOfMeleeRange: outOfMelee));
        }

        // 身位样本 5 次：2 次自然命中，2 次靠真北救回，1 次纯失误 -> 总命中率 4/5 = 0.80，自然 2/5 = 0.40，真北救场率 2/3。
        var sequence = new FourAxisReplaySequence
        {
            FightKey = "SYNTH_AXIS2",
            EncounterKey = "synth-enc",
            PerspectiveJob = "Samurai",
            StrategyPresetId = "game8",
            CompletedGcdCount = 2,
            Frames = frames,
            CastInterruptEvents =
            [
                new(1_000L, IsInvoluntary: true, IsUnforced: true),
                new(2_000L, IsInvoluntary: true, IsUnforced: false),
                new(3_000L, IsInvoluntary: false, IsUnforced: false),
            ],
            PositionalEvents =
            [
                new(500L, 7481u, HitNaturally: true, CoveredByTrueNorth: false),
                new(1_000L, 7482u, HitNaturally: true, CoveredByTrueNorth: false),
                new(1_500L, 7481u, HitNaturally: false, CoveredByTrueNorth: true),
                new(2_000L, 7482u, HitNaturally: false, CoveredByTrueNorth: true),
                new(2_500L, 7481u, HitNaturally: false, CoveredByTrueNorth: false),
            ],
        };

        var report = FourAxisMetricsCalculator.Compute(sequence);
        Assert.Equal(4_000L, report.Output.BossTargetableMs);
        Assert.Equal(3_000L, report.Output.ActiveGcdMs);
        Assert.Equal(0.75, report.Output.GcdUptimeRatio, 6);
        Assert.Equal(2, report.Output.TotalGcdCount);
        Assert.Equal(3, report.Output.TotalCastInterrupts);
        Assert.Equal(2, report.Output.InvoluntaryCastInterrupts);
        Assert.Equal(1, report.Output.UnforcedCastInterrupts);
        Assert.Equal(1_000L, report.Output.OutOfMeleeRangeMs);
        Assert.Equal(0.25, report.Output.OutOfMeleeRangeRatio, 6);
        Assert.Equal(5, report.Output.PositionalAttempts);
        Assert.Equal(2, report.Output.PositionalNaturalHits);
        Assert.Equal(2, report.Output.PositionalTrueNorthCoveredHits);
        Assert.Equal(4, report.Output.PositionalTotalHits);
        Assert.Equal(0.80, report.Output.PositionalHitRate, 6);
        Assert.Equal(0.40, report.Output.PositionalNaturalHitRate, 6);
        Assert.Equal(2.0 / 3.0, report.Output.TrueNorthCoverageRate, 5);
        Assert.True(report.Mechanism.PassedZeroErrorGate);
    }

    [Fact]
    public void ComputesAxis3PriorityTargetSwitchPercentilesAndMissedWindows()
    {
        // 5 个优先小怪命中延迟：100, 200, 300, 400, 500 ms -> P50 = 300, P95 = 480, Max = 500, Mean = 300；
        // 切换延迟：50, 100, 150, 200, 250 ms -> P50 = 150, P95 = 240, Max = 250；
        // 另加第 6 个小怪从出现到消失从未被命中 -> MissedWindows = 1。
        var prioEvents = new List<FourAxisPriorityTargetEvent>();
        for (var i = 0; i < 5; i++)
        {
            var id = 1000UL + (ulong)i;
            var spawnAt = (i + 1) * 2_000L;
            var switchDelay = (i + 1) * 50L;
            var hitDelay = (i + 1) * 100L;
            prioEvents.Add(new(spawnAt, id, FourAxisPriorityTargetEventKind.BecameAttackable, Label: $"Add{i + 1}"));
            prioEvents.Add(new(spawnAt + switchDelay, id, FourAxisPriorityTargetEventKind.SwitchedTo));
            prioEvents.Add(new(spawnAt + hitDelay, id, FourAxisPriorityTargetEventKind.FirstEffectiveHit, ActionId: 16461u));
            prioEvents.Add(new(spawnAt + 1_500L, id, FourAxisPriorityTargetEventKind.Ended));
        }

        // 第 6 个小怪漏转火。
        prioEvents.Add(new(14_000L, 2000UL, FourAxisPriorityTargetEventKind.BecameAttackable, Label: "MissedAdd"));
        prioEvents.Add(new(16_000L, 2000UL, FourAxisPriorityTargetEventKind.Ended));

        var sequence = new FourAxisReplaySequence
        {
            FightKey = "SYNTH_AXIS3",
            EncounterKey = "adds-test",
            PerspectiveJob = "Bard",
            StrategyPresetId = "game8",
            Frames = [new(0L, 100L, 0f, 0f), new(17_000L, 100L, 0f, 0f)],
            PriorityTargetEvents = prioEvents,
        };

        var report = FourAxisMetricsCalculator.Compute(sequence);
        Assert.Equal(6, report.TargetSwitch.PriorityTargetWindows);
        Assert.Equal(5, report.TargetSwitch.SwitchedWindows);
        Assert.Equal(5, report.TargetSwitch.HitWindows);
        Assert.Equal(1, report.TargetSwitch.MissedWindows);

        Assert.Equal(150.0, report.TargetSwitch.SwitchLatencyP50Ms, 2);
        Assert.Equal(240.0, report.TargetSwitch.SwitchLatencyP95Ms, 2);
        Assert.Equal(250L, report.TargetSwitch.SwitchLatencyMaxMs);
        Assert.Equal(150.0, report.TargetSwitch.SwitchLatencyMeanMs, 2);

        Assert.Equal(300.0, report.TargetSwitch.FirstHitLatencyP50Ms, 2);
        Assert.Equal(480.0, report.TargetSwitch.FirstHitLatencyP95Ms, 2);
        Assert.Equal(500L, report.TargetSwitch.FirstHitLatencyMaxMs);
        Assert.Equal(300.0, report.TargetSwitch.FirstHitLatencyMeanMs, 2);

        Assert.Equal(6, report.PriorityTargetDetails.Count);
        Assert.True(report.PriorityTargetDetails[^1].Missed);
    }

    [Fact]
    public void ComputesAxis4OscillationRatioSprintAndMobilitySavingsWithoutDoubleCounting()
    {
        // 1. 直线 + 90 度折弯 + 跨时间窗（> 1s）反向回位不应误判为抖动。
        var smoothReport = FourAxisMetricsCalculator.Compute(new FourAxisReplaySequence
        {
            FightKey = "SMOOTH",
            Frames =
            [
                new(0L, 100L, 0f, 0f),
                new(100L, 100L, 2f, 0f),
                new(200L, 100L, 4f, 0f),
                new(300L, 100L, 4f, 2f), // 90 度转弯
                new(3_000L, 100L, 4f, 0f), // 间隔 2700ms > 1000ms 的下一机制回位
            ],
        });
        Assert.Equal(0, smoothReport.Movement.ReversalCount);
        Assert.Equal(0.0, smoothReport.Movement.OscillationRatio, 6);
        Assert.Equal(8.0, smoothReport.Movement.TotalMoveDistanceYalms, 4);

        // 2. 高频来回折返（每 100ms +1, -1, +1, -1）：总徒步 4y，3 次反转，折返距离 3y -> 抖动率 0.75。
        var jitterReport = FourAxisMetricsCalculator.Compute(new FourAxisReplaySequence
        {
            FightKey = "JITTER",
            Frames =
            [
                new(0L, 100L, 0f, 0f),
                new(100L, 100L, 1f, 0f),
                new(200L, 100L, 0f, 0f),
                new(300L, 100L, 1f, 0f),
                new(400L, 100L, 0f, 0f),
            ],
        });
        Assert.Equal(3, jitterReport.Movement.ReversalCount);
        Assert.Equal(3.0, jitterReport.Movement.OscillationDistanceYalms, 4);
        Assert.Equal(0.75, jitterReport.Movement.OscillationRatio, 6);

        // 3. 冲刺 + 位移收益统计 + 瞬移坐标基线同步不重复计入徒步距离 + 浪费位移记 0 收益。
        // 冲刺徒步 15.6y：耗时 2.0s vs 常态 2.6s -> 节省 0.6s / 等效距离 3.6y；
        // Tier 0 彩绘滑步 15y（有效）：节省 15/6 = 2.5s / 15y；
        // Tier 2 突进 10y（落地进危险浪费）：计入总位移距离 10y 与 Tier2 次数，但不计入节省收益。
        // 合计节省时间 = 0.6 + 2.5 = 3.1s -> 挽回 GCD = 3.1 / 2.5 = 1.24。
        var gainReport = FourAxisMetricsCalculator.Compute(new FourAxisReplaySequence
        {
            FightKey = "GAIN",
            EncounterKey = "fru",
            PerspectiveJob = "Pictomancer",
            StrategyPresetId = "game8",
            StandardGcdSec = 2.5,
            Frames =
            [
                new(0L, 1000L, 0f, 0f, SprintActive: true),
                new(1000L, 1000L, 7.8f, 0f, SprintActive: true),
                new(2000L, 1000L, 15.6f, 0f, SprintActive: true),
                // 在 2500ms 触发 15y 滑步落地到 (30.6, 0)，随后 3000ms 帧坐标就在 (30.6, 0) 不得被重复计入徒步。
                new(3000L, 1000L, 30.6f, 0f, SprintActive: false),
                // 在 3500ms 触发浪费突进 10y 到 (40.6, 0)。
                new(4000L, 1000L, 40.6f, 0f, SprintActive: false),
            ],
            MobilityEvents =
            [
                new(0L, 3u, IsSprint: true, MobilityTier.Tier0PureUtility, 0f),
                new(2500L, 34684u, IsSprint: false, MobilityTier.Tier0PureUtility, 15f, WasWasted: false, NewPlayerX: 30.6f, NewPlayerZ: 0f),
                new(3500L, 7506u, IsSprint: false, MobilityTier.Tier2Damaging, 10f, WasWasted: true, NewPlayerX: 40.6f, NewPlayerZ: 0f),
            ],
        });

        Assert.Equal(15.6, gainReport.Movement.WalkMoveDistanceYalms, 3);
        Assert.Equal(25.0, gainReport.Movement.DisplacementDistanceYalms, 3);
        Assert.Equal(40.6, gainReport.Movement.TotalMoveDistanceYalms, 3);
        Assert.Equal(1, gainReport.Movement.SprintTriggerCount);
        Assert.Equal(15.6, gainReport.Movement.SprintMovingDistanceYalms, 3);
        Assert.Equal(2, gainReport.Movement.MobilityActionTriggerCount);
        Assert.Equal(1, gainReport.Movement.Tier0MobilityCount);
        Assert.Equal(0, gainReport.Movement.Tier1MobilityCount);
        Assert.Equal(1, gainReport.Movement.Tier2MobilityCount);
        Assert.Equal(1, gainReport.Movement.WastedMobilityActionCount);
        Assert.Equal(18.6, gainReport.Movement.EstimatedWalkDistanceSavedYalms, 3);
        Assert.Equal(3.1, gainReport.Movement.EstimatedTimeSavedSec, 3);
        Assert.Equal(1.24, gainReport.Movement.EstimatedGcdsSaved, 3);

        // JSON 往返与纯 ASCII 文本摘要格式化校验。
        var json = FourAxisReportFormatter.ToJson(gainReport);
        var roundTrip = FourAxisReportFormatter.FromJson(json);
        Assert.Equal(gainReport.FightKey, roundTrip.FightKey);
        Assert.Equal(gainReport.Movement.EstimatedGcdsSaved, roundTrip.Movement.EstimatedGcdsSaved, 4);

        var summary = FourAxisReportFormatter.FormatTextSummary(gainReport);
        Assert.Contains("[Axis 1: Mechanism]", summary, StringComparison.Ordinal);
        Assert.Contains("[Axis 2: Output]", summary, StringComparison.Ordinal);
        Assert.Contains("[Axis 3: TargetSwitch]", summary, StringComparison.Ordinal);
        Assert.Contains("[Axis 4: Movement]", summary, StringComparison.Ordinal);

        var singleLine = FourAxisReportFormatter.FormatSingleLineSummary(gainReport);
        Assert.Contains("4AXIS gate=PASS", singleLine, StringComparison.Ordinal);
    }

    [Fact]
    public void HandlesEmptyOrNonFiniteSequencesSafelyAndAlignsReplayDisplacementIds()
    {
        var emptyReport = FourAxisMetricsCalculator.Compute(new FourAxisReplaySequence
        {
            FightKey = "EMPTY",
            Frames = [new(0L, 50L, float.NaN, float.PositiveInfinity, float.NegativeInfinity)],
        });

        Assert.True(emptyReport.PassedAllHardGates);
        Assert.Equal(1.0, emptyReport.Mechanism.MandatoryGoalSuccessRate, 6);
        Assert.Equal(0.0, emptyReport.Movement.TotalMoveDistanceYalms, 6);
        Assert.Equal(0.0, emptyReport.Movement.OscillationRatio, 6);
        Assert.Equal(0L, emptyReport.TargetSwitch.FirstHitLatencyMaxMs);

        // 核对回放位移目录已修复真实 7.x 技能 ID 并计算精确位移。
        Assert.True(ActionDisplacementCatalog.TryGet(36926u, out var shadowstride));
        Assert.True(ActionDisplacementCatalog.TryGet(94u, out var elusive));
        Assert.True(ActionDisplacementCatalog.TryGet(36951u, out var wingedGlide));
        Assert.True(ActionDisplacementCatalog.TryGet(2262u, out var shukuchi));
        Assert.True(ActionDisplacementCatalog.TryGet(24295u, out var icarus));
        Assert.True(ActionDisplacementCatalog.TryGet(37008u, out var aetherialShift));

        var backPos = ActionDisplacementCatalog.ApplyDisplacement(elusive, Vector2.Zero, 0f, null, 0f);
        Assert.Equal(0f, backPos.X, 3);
        Assert.Equal(-15f, backPos.Y, 3);

        var fwdPos = ActionDisplacementCatalog.ApplyDisplacement(aetherialShift, Vector2.Zero, 0f, null, 0f);
        Assert.Equal(0f, fwdPos.X, 3);
        Assert.Equal(15f, fwdPos.Y, 3);

        var dashPos = ActionDisplacementCatalog.ApplyDisplacement(shadowstride, Vector2.Zero, 0f, new Vector2(0f, 15f), 2f);
        Assert.Equal(0f, dashPos.X, 3);
        Assert.Equal(12.5f, dashPos.Y, 3);

        Assert.Equal(20f, wingedGlide.DistanceYalms);
        Assert.Equal(20f, shukuchi.DistanceYalms);
        Assert.Equal(25f, icarus.DistanceYalms);

        // 镰刀回归 (24403) 无锚点时原地不动，有锚点时瞬移回锚点。
        Assert.True(ActionDisplacementCatalog.TryGet(24403u, out var regress));
        Assert.Equal(DisplacementKind.TeleportToAnchor, regress.Kind);
        Assert.Equal(Vector2.Zero, ActionDisplacementCatalog.ApplyDisplacement(regress, Vector2.Zero, 0f, null, 0f));
        Assert.Equal(new Vector2(12f, -4f), ActionDisplacementCatalog.ApplyAllyOrLeyLinesDisplacement(regress, Vector2.Zero, null, new Vector2(12f, -4f)));
    }

    [Fact]
    public void FflogsReplayRunnerPopulatesFourAxisEvaluationReportEndToEnd()
    {
        var timeline = new ReplayFightTimeline
        {
            FightKey = "E2E_FOUR_AXIS",
            TerritoryId = 0u,
            DurationMs = 1_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 0x1000_0001UL,
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Monk,
                    Role = JobRole.MeleeDps,
                    PartyPosition = PartyPosition.D1,
                    Waypoints = [new(0L, 0f, 0f, 0f), new(1_000L, 0f, 0f, 0f)],
                },
                new ReplayActorTrack
                {
                    ActorId = 2,
                    ObjectId = 0x2000_0001UL,
                    Kind = ReplayEntityKind.Boss,
                    HitboxRadiusYalms = 3f,
                    Waypoints = [new(0L, 0f, 2f, 0f), new(1_000L, 0f, 2f, 0f)],
                },
            ],
            Events = [],
        };

        var runner = new FflogsCombatReplayRunner();
        var report = runner.Run(timeline, new CombatReplayOptions
        {
            PerspectivePosition = PartyPosition.D1,
            PerspectiveJobId = JobId.Monk,
            StepMs = 100L,
            CaptureFrameTrace = false,
            MeasureSteadyStateAllocations = false,
        });

        Assert.NotNull(report.FourAxisReport);
        Assert.Equal("E2E_FOUR_AXIS", report.FourAxisReport!.FightKey);
        Assert.Equal("Monk", report.FourAxisReport.PerspectiveJob);
        Assert.True(report.FourAxisReport.TotalFrames >= 10);
        Assert.True(report.FourAxisReport.PassedAllHardGates);
        Assert.Equal(0L, report.FourAxisReport.Output.OutOfMeleeRangeMs);
        Assert.Equal(1.0, report.FourAxisReport.Mechanism.MandatoryGoalSuccessRate, 6);

        var serialized = FourAxisReportFormatter.ToJson(report.FourAxisReport);
        var parsed = FourAxisReportFormatter.FromJson(serialized);
        Assert.Equal("E2E_FOUR_AXIS", parsed.FightKey);
    }

    [Theory]
    [InlineData(JobId.BlackMage, JobRole.MagicDps, PartyPosition.D4, false)]
    [InlineData(JobId.Bard, JobRole.RangedDps, PartyPosition.D3, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, PartyPosition.H1, false)]
    [InlineData(JobId.Paladin, JobRole.Tank, PartyPosition.MT, true)]
    [InlineData(JobId.Monk, JobRole.MeleeDps, PartyPosition.D1, true)]
    public void FflogsReplayRunnerFiltersOutOfMeleeRangeByRoleInFourAxisReport(
        JobId job,
        JobRole role,
        PartyPosition pos,
        bool expectOutOfMeleeRange)
    {
        // 玩家站位 (0, 0)，Boss 站位 (0, 15) 且 Hitbox=3y（超出 6y 近战环）：
        // 法系/远敏/治疗在四轴报告中必须保持 OutOfMeleeRangeMs == 0；近战与坦克应准确计入超距毫秒。
        var timeline = new ReplayFightTimeline
        {
            FightKey = $"E2E_ROLE_OOR_{job}",
            TerritoryId = 0u,
            DurationMs = 1_000L,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 0x1000_0001UL,
                    Kind = ReplayEntityKind.Player,
                    JobId = job,
                    Role = role,
                    PartyPosition = pos,
                    Waypoints = [new(0L, 0f, 0f, 0f), new(1_000L, 0f, 0f, 0f)],
                },
                new ReplayActorTrack
                {
                    ActorId = 2,
                    ObjectId = 0x2000_0001UL,
                    Kind = ReplayEntityKind.Boss,
                    HitboxRadiusYalms = 3f,
                    Waypoints = [new(0L, 0f, 15f, 0f), new(1_000L, 0f, 15f, 0f)],
                },
            ],
            Events = [],
        };

        var runner = new FflogsCombatReplayRunner();
        var report = runner.Run(timeline, new CombatReplayOptions
        {
            PerspectivePosition = pos,
            PerspectiveJobId = job,
            StepMs = 100L,
            CaptureFrameTrace = false,
            MeasureSteadyStateAllocations = false,
        });

        Assert.NotNull(report.FourAxisReport);
        if (expectOutOfMeleeRange)
        {
            Assert.True(report.FourAxisReport!.Output.OutOfMeleeRangeMs >= 1_000L);
            Assert.Equal(1.0, report.FourAxisReport.Output.OutOfMeleeRangeRatio, 4);
        }
        else
        {
            Assert.Equal(0L, report.FourAxisReport!.Output.OutOfMeleeRangeMs);
            Assert.Equal(0.0, report.FourAxisReport.Output.OutOfMeleeRangeRatio, 6);
        }
    }

    [Theory]
    [InlineData(1073, 733u)] // 7.x UCOB
    [InlineData(1074, 777u)] // 7.x UWU
    [InlineData(1075, 887u)] // 7.x TEA
    [InlineData(1076, 968u)] // 7.x DSR/DSW2
    [InlineData(1077, 1122u)] // 7.x TOP
    [InlineData(1079, 1238u)] // 7.x FRU
    public void ReplayInputLoaderMapsDawntrailUltimateEncounterIdsToTerritories(int encounterId, uint expectedTerritoryId)
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TESTCODE12345678",
            FightId = 1,
            EncounterId = encounterId,
            StartTime = 0L,
            EndTime = 1_000L,
            Actors = [],
            Events = [],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        Assert.Equal(expectedTerritoryId, timeline.TerritoryId);
    }

    [Fact]
    public void ActionDisplacementCatalog_GroundTargetMovesTowardExactLocationClampedToRange()
    {
        Assert.True(ActionDisplacementCatalog.TryGet(2262u, out var shukuchi));
        Assert.Equal(DisplacementKind.GroundTarget, shukuchi.Kind);

        var near = ActionDisplacementCatalog.ApplyGroundTargetDisplacement(
            in shukuchi,
            playerXZ: new Vector2(100f, 100f),
            groundTargetXZ: new Vector2(106f, 108f),
            playerFacingRad: 0f);
        Assert.Equal(106f, near.X, 3);
        Assert.Equal(108f, near.Y, 3);

        var clamped = ActionDisplacementCatalog.ApplyGroundTargetDisplacement(
            in shukuchi,
            playerXZ: new Vector2(100f, 100f),
            groundTargetXZ: new Vector2(130f, 100f),
            playerFacingRad: 0f);
        Assert.Equal(120f, clamped.X, 3);
        Assert.Equal(100f, clamped.Y, 3);
    }

    [Fact]
    public void SimulatedCombatWorld_UseActionDetailLogCapturesGroundTargetLocation()
    {
        var world = new AEAssist4.Simulation.SimulatedCombatWorld();
        world.SetPlayer(AEAssist4.Simulation.SimulatedPlayer.Default with { PositionYalms = Vector3.Zero });
        world.Declare(AEAssist4.Jobs.SimulatedActionSpec.Ogcd(2262u, recastMs: 60_000, rangeYalms: 20));

        var targetLoc = new Vector3(12f, 0f, -5f);
        var res = world.TryUseAction(
            2262u,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForLocation(targetLoc));

        Assert.True(res.Succeeded);
        Assert.Single(world.UseActionDetailLog);
        var rec = world.UseActionDetailLog[0];
        Assert.Equal(2262u, rec.ActionId);
        Assert.True(rec.HasTargetLocation);
        Assert.Equal(targetLoc, rec.TargetLocation);
    }

    [Fact]
    public void ReplayInputLoader_InfersFriendlyNpcHelper_WithoutExcludingRealAdds()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TESTFRIENDLY0001",
            FightId = 1,
            EncounterId = 1076,
            StartTime = 0L,
            EndTime = 10_000L,
            Actors =
            [
                new FflogsEncounterActor(1, 0, "Hero", "Player", "Samurai"),
                new FflogsEncounterActor(2, 2000002, "Thordan", "Boss", "Boss"),
                new FflogsEncounterActor(3, 13117, "ProtectedAlly", "NPC", "NPC"),
                new FflogsEncounterActor(4, 12591, "RealAdd", "NPC", "NPC"),
            ],
            Events =
            [
                new FflogsEncounterEvent { Timestamp = 1_000L, Type = "damage", SourceId = 1, TargetId = 2, AbilityGameId = 7477u, Amount = 10_000 },
                new FflogsEncounterEvent { Timestamp = 2_000L, Type = "damage", SourceId = 2, TargetId = 3, AbilityGameId = 25580u, Amount = 5_000 },
                new FflogsEncounterEvent { Timestamp = 3_000L, Type = "damage", SourceId = 1, TargetId = 4, AbilityGameId = 7477u, Amount = 8_000 },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        var ally = Assert.Single(timeline.Actors, a => a.ActorId == 3);
        var add = Assert.Single(timeline.Actors, a => a.ActorId == 4);
        Assert.True(ally.IsFriendlyNpc);
        Assert.False(add.IsFriendlyNpc);
    }

    [Fact]
    public void ReplayInputLoader_BackfillsCastStartedCoordinatesFromMatchingActionEffect()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TESTBACKFILL0001",
            FightId = 1,
            EncounterId = 1074,
            StartTime = 0L,
            EndTime = 10_000L,
            Actors =
            [
                new FflogsEncounterActor(1, 0, "Hero", "Player", "Samurai"),
                new FflogsEncounterActor(2, 8728, "EruptionHelper", "NPC", "NPC"),
            ],
            Events =
            [
                new FflogsEncounterEvent { Timestamp = 1_000L, Type = "begincast", SourceId = 2, AbilityGameId = 11098u, Duration = 3_000L },
                new FflogsEncounterEvent
                {
                    Timestamp = 4_000L,
                    Type = "cast",
                    SourceId = 2,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 9850f, Y: 9120f, Facing: 157f),
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        var begin = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.CastStarted && e.ActionId == 11098u);
        var effect = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.ActionEffect && e.ActionId == 11098u);
        Assert.True(begin.X.HasValue);
        Assert.True(begin.Z.HasValue);
        Assert.True(begin.FacingRad.HasValue);
        Assert.Equal(effect.X!.Value, begin.X!.Value, 3);
        Assert.Equal(effect.Z!.Value, begin.Z!.Value, 3);
        Assert.Equal(effect.FacingRad!.Value, begin.FacingRad!.Value, 3);
    }

    [Fact]
    public void ReplayInputLoader_BackfillsOverlappingCastsOneToOneWithoutStealing()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TESTOVERLAP00001",
            FightId = 1,
            EncounterId = 1074,
            StartTime = 0L,
            EndTime = 12_000L,
            Actors =
            [
                new FflogsEncounterActor(1, 0, "Hero", "Player", "BlackMage"),
                new FflogsEncounterActor(2, 8728, "EruptionHelper", "NPC", "NPC"),
                new FflogsEncounterActor(3, 0, "Ally", "Player", "Warrior"),
            ],
            Events =
            [
                new FflogsEncounterEvent { Timestamp = 1_000L, Type = "begincast", SourceId = 2, AbilityGameId = 11098u, Duration = 2_700L },
                new FflogsEncounterEvent { Timestamp = 3_000L, Type = "begincast", SourceId = 2, AbilityGameId = 11098u, Duration = 2_700L },
                // 多目标命中事件（同源同技能同毫秒 2 条）验证重叠读条不会偷走上一个读条的坐标。
                new FflogsEncounterEvent
                {
                    Timestamp = 4_000L,
                    Type = "cast",
                    SourceId = 2,
                    TargetId = 1,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 1000f, Y: 1000f, Facing: 0f),
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 4_000L,
                    Type = "cast",
                    SourceId = 2,
                    TargetId = 3,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 1000f, Y: 1000f, Facing: 0f),
                },
                new FflogsEncounterEvent { Timestamp = 5_000L, Type = "begincast", SourceId = 2, AbilityGameId = 11098u, Duration = 2_700L },
                new FflogsEncounterEvent
                {
                    Timestamp = 6_000L,
                    Type = "cast",
                    SourceId = 2,
                    TargetId = 1,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 2000f, Y: 2000f, Facing: 0f),
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 6_000L,
                    Type = "cast",
                    SourceId = 2,
                    TargetId = 3,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 2000f, Y: 2000f, Facing: 0f),
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 8_000L,
                    Type = "cast",
                    SourceId = 2,
                    TargetId = 1,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 3000f, Y: 3000f, Facing: 0f),
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 8_000L,
                    Type = "cast",
                    SourceId = 2,
                    TargetId = 3,
                    AbilityGameId = 11098u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, X: 3000f, Y: 3000f, Facing: 0f),
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        var begins = timeline.Events
            .Where(e => e.Kind == ReplayTimelineEventKind.CastStarted && e.ActionId == 11098u)
            .OrderBy(e => e.AtMs)
            .ToArray();

        Assert.Equal(3, begins.Length);
        Assert.Equal(10f, begins[0].X!.Value, 3);
        Assert.Equal(10f, begins[0].Z!.Value, 3);
        Assert.Equal(20f, begins[1].X!.Value, 3);
        Assert.Equal(20f, begins[1].Z!.Value, 3);
        Assert.Equal(30f, begins[2].X!.Value, 3);
        Assert.Equal(30f, begins[2].Z!.Value, 3);
    }

    [Fact]
    public void MechanicAdjudicator_RecordsIndependentGroundTruthAndUnmodeledHitsWithoutChangingUnplannedHits()
    {
        var adjudicator = new MechanicAdjudicator();
        adjudicator.RecordIndependentGroundTruthHit(
            atMs: 5_000L,
            actionId: 9001u,
            actionName: "ModeledCone",
            modeledInHazards: true,
            serverPlayerXZ: new Vector2(1f, 2f),
            ghostXZ: Vector2.Zero,
            signedDistanceYalms: -0.75f,
            shapeLabel: "Cone");
        adjudicator.RecordIndependentGroundTruthHit(
            atMs: 7_000L,
            actionId: 9002u,
            actionName: "UnmodeledCircle",
            modeledInHazards: false,
            serverPlayerXZ: new Vector2(3f, 4f),
            ghostXZ: Vector2.Zero,
            signedDistanceYalms: -1.25f,
            shapeLabel: "Circle");

        var substitution = new AEAssist4.CombatReplay.Data.SubstitutionDecision
        {
            Fidelity = AEAssist4.CombatReplay.Data.SubstitutionFidelity.ExactJob,
            SubstituteJobId = JobId.Samurai,
            Ghost = new AEAssist4.CombatReplay.Data.HumanGhostReference { JobId = JobId.Samurai },
        };

        var (scorecard, _) = adjudicator.Finalize(
            substitution,
            activeDurationSec: 10.0,
            bossTargetableSec: 10.0,
            totalActionsUsed: 4,
            totalGcdCount: 4,
            totalBasePotency: 1000,
            totalWeightedPotency: 1000,
            castInterrupts: 0,
            positionalHitRate: 1.0,
            outOfRangeFailures: 0,
            outOfRangeLossMs: 0L,
            displacementActionsApplied: 0,
            totalMoveDistanceYalms: 0.0,
            sprintActivations: 0,
            actionsInRaidBuffRatio: 0.0);

        Assert.Equal(0, scorecard.UnplannedHits);
        Assert.Equal(0, scorecard.FatalViolations);
        Assert.True(scorecard.PassedSurvivalGate);
        Assert.Equal(2, scorecard.IndependentGroundTruthHits);
        Assert.Equal(1, scorecard.UnmodeledGroundTruthHits);
    }

    [Fact]
    public void FourAxisBenchmarkSuite_Scenario6PassesBothApproachAndChoreographyTracks()
    {
        var report = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions { ScenarioFilter = "S6" });
        Assert.Equal(2, report.TotalScenarios);
        Assert.True(report.Passed, FourAxisBenchmarkFormatter.FormatScoreboard(report));
    }

    [Fact]
    public void TriEngineReplayRunner_AutoDiscoversBaselineEncounterTimeline()
    {
        // 绝未来 (FRU) 区域 ID 为 1238，应在官方内容包 data/packs/_official/duties/fru/timeline/encounter.json 下被自动探测。
        var path = TriEngineReplayRunner.ResolveAutoEncounterTimelinePath(1238u);
        Assert.NotNull(path);
        Assert.EndsWith("encounter.json", path, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(path));
    }
}

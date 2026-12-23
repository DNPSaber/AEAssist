using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Optimize;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.CombatReplay;

/// <summary>
/// V2.0 BLM 炮台 P0 回放保真度回归测试：
/// 覆盖非紧急打断去掩蔽、矩阵单场评分卡与分职能 ΔGCD、非预期受击 EPPS 惩罚及高保真 60Hz 停步冲刷延迟。
/// </summary>
public sealed class CombatReplayP0V2FidelityTests
{
    private const uint TestHardcastGcdId = 9001u;

    [Fact]
    public void SlidecastRatchetMoveInterruptCountsAsUnforcedInterrupt()
    {
        Assert.False(TriEngineReplayRunner.IsEmergencyCastInterrupt(false, CasterMovementRegime.SlidecastRatchet));
        Assert.False(TriEngineReplayRunner.IsEmergencyCastInterrupt(false, CasterMovementRegime.TurretHold));
        Assert.False(TriEngineReplayRunner.IsEmergencyCastInterrupt(false, CasterMovementRegime.PlannedInstant));
        Assert.True(TriEngineReplayRunner.IsEmergencyCastInterrupt(false, CasterMovementRegime.EmergencyBreak));
        Assert.True(TriEngineReplayRunner.IsEmergencyCastInterrupt(true, CasterMovementRegime.SlidecastRatchet));

        var world = CreateHardcastWorld();
        var startResult = world.TryUseAction(TestHardcastGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(0x2000_0001UL));
        Assert.True(startResult.Succeeded);
        Assert.Equal(TestHardcastGcdId, world.CurrentCastingActionId());

        // 推进 1000ms，仍在 2800ms 读条的滑步窗（500ms）外。
        world.Advance(1_000L);
        Assert.True(world.CastRemainingMs > world.EffectiveSlidecastWindowMs);

        // 非紧急（如 SlidecastRatchet 下普通 HazardAvoidance）不得被掩蔽为 emergency。
        world.NextMoveInterruptIsEmergency = TriEngineReplayRunner.IsEmergencyCastInterrupt(
            forceCancelCast: false,
            regime: CasterMovementRegime.SlidecastRatchet);
        world.SetPlayer(world.Player with { IsMoving = true });

        Assert.Equal(1, world.MoveInterruptedCastCount);
        Assert.Equal(1, world.UnforcedMoveInterruptedCastCount);
        Assert.Equal(0u, world.CurrentCastingActionId());
    }

    [Fact]
    public void MatrixPersistsFightScorecardsSeparatesRoleDeltaGcdAndPenalizesUnplannedHits()
    {
        var tapes = new[]
        {
            MakeTape("FIGHT_BLM"),
            MakeTape("FIGHT_PCT"),
            MakeTape("FIGHT_SAM"),
        };

        var timelineVariant = new MatrixVariantSpec("with-timeline", new TriEngineReplayOptions { EnableTimeline = true });
        var noTimelineVariant = new MatrixVariantSpec("no-timeline", new TriEngineReplayOptions { EnableTimeline = false });

        var runner = new TriAxisMatrixRunner((tape, opts) =>
        {
            var (ghostJob, fidelity, deltaGcd) = tape.Timeline.FightKey switch
            {
                "FIGHT_BLM" => ("BlackMage", SubstitutionFidelity.ExactJob, 2),
                "FIGHT_PCT" => ("Pictomancer", SubstitutionFidelity.SameSubRole, 4),
                _ => ("Samurai", SubstitutionFidelity.Explicit, -10),
            };

            var isNoTimeline = !opts.EnableTimeline;
            return new TriEngineReplayReport
            {
                FightKey = tape.Timeline.FightKey,
                TimelineLoaded = opts.EnableTimeline,
                TimelineScriptLoaded = opts.EnableTimeline,
                Scorecard = new FourDimScorecard
                {
                    UnplannedHits = isNoTimeline ? 14 : 0,
                    FatalViolations = 0,
                    UnforcedCastInterrupts = isNoTimeline ? 2 : 0,
                    CastInterrupts = isNoTimeline ? 3 : 1,
                    TotalMoveDistanceYalms = isNoTimeline ? 85.0 : 40.0,
                    LeyLinesSpatialHasteEfficiency = isNoTimeline ? 0.65 : 0.96,
                    EffectivePotencyPerSec = isNoTimeline ? 210.0 : 200.0,
                    HazardActiveFrameRatio = 0.42,
                    HarnessSuppressedMoveFrames = isNoTimeline ? 0L : 7L,
                    ActiveGcdUptime = isNoTimeline ? 0.88 : 0.97,
                },
                GhostComparison = new HumanGhostComparison
                {
                    Fidelity = fidelity,
                    IsCrossJob = ghostJob != "BlackMage",
                    GhostJob = ghostJob,
                    SubstituteJob = "BlackMage",
                    DeltaGcdCount = deltaGcd,
                },
            };
        });

        var report = runner.Run("timeline", tapes, [noTimelineVariant, timelineVariant]);
        Assert.Equal("with-timeline", report.WinnerLabel);
        Assert.True(report.Promoted);

        var json = JsonSerializer.Serialize(report);
        using var doc = JsonDocument.Parse(json);
        var variantsEl = doc.RootElement.GetProperty("variants");
        Assert.Equal(2, variantsEl.GetArrayLength());

        var winnerEl = variantsEl[0];
        var loserEl = variantsEl[1];
        Assert.Equal("with-timeline", winnerEl.GetProperty("label").GetString());
        Assert.Equal("no-timeline", loserEl.GetProperty("label").GetString());

        // 单场评分卡必须完整持久化。
        var scorecardsEl = winnerEl.GetProperty("fightScorecards");
        Assert.Equal(3, scorecardsEl.GetArrayLength());
        var blmCard = scorecardsEl[0];
        Assert.Equal("FIGHT_BLM", blmCard.GetProperty("fightId").GetString());
        Assert.Equal("BlackMage", blmCard.GetProperty("ghostJob").GetString());
        Assert.Equal(0, blmCard.GetProperty("unplannedHits").GetInt32());
        Assert.Equal(0, blmCard.GetProperty("unforcedInterrupts").GetInt32());
        Assert.Equal(1, blmCard.GetProperty("totalInterrupts").GetInt32());
        Assert.Equal(40.0, blmCard.GetProperty("moveDist").GetDouble(), 6);
        Assert.Equal(0.96, blmCard.GetProperty("llHasteEff").GetDouble(), 6);
        Assert.Equal(200.0, blmCard.GetProperty("epps").GetDouble(), 6);
        Assert.Equal(0.42, blmCard.GetProperty("hazardFrameRatio").GetDouble(), 6);
        Assert.Equal(2, blmCard.GetProperty("deltaGcdVsGhost").GetInt32());
        Assert.Equal(7L, blmCard.GetProperty("harnessSuppressedMoveFrames").GetInt64());

        // 同职能（法系：BLM + PCT -> (2+4)/2 = 3.0）与跨职能（SAM -> -10.0）独立上报，不混入混合均值 (-4/3)。
        Assert.Equal(2, winnerEl.GetProperty("sameRoleFightCount").GetInt32());
        Assert.Equal(3.0, winnerEl.GetProperty("meanDeltaGcdSameRole").GetDouble(), 6);
        Assert.Equal(1, winnerEl.GetProperty("crossRoleFightCount").GetInt32());
        Assert.Equal(-10.0, winnerEl.GetProperty("meanDeltaGcdCrossRole").GetDouble(), 6);
        Assert.Equal(-4.0 / 3.0, winnerEl.GetProperty("meanDeltaGcdVsGhost").GetDouble(), 6);

        // 14 次受击的 No-Timeline 生存校正 EPPS 必须显著低于 0 受击方案。
        var winnerAdjEpps = winnerEl.GetProperty("meanSurvivalAdjustedEpps").GetDouble();
        var loserAdjEpps = loserEl.GetProperty("meanSurvivalAdjustedEpps").GetDouble();
        Assert.Equal(200.0, winnerAdjEpps, 6);
        Assert.True(loserAdjEpps < winnerAdjEpps * 0.35);
        Assert.False(loserEl.GetProperty("allSurvived").GetBoolean());
    }

    [Fact]
    public void HighFidelityModeUses17MsStepAndTwoFrameStopFlushLag()
    {
        var standardOpts = new TriEngineReplayOptions();
        Assert.Equal(50L, standardOpts.ResolveEffectiveStepMs());
        Assert.Equal(0, standardOpts.ResolveEffectiveStopFlushFrames());

        var hiFiOpts = new TriEngineReplayOptions { HighFidelity = true };
        Assert.Equal(17L, hiFiOpts.ResolveEffectiveStepMs());
        Assert.Equal(2, hiFiOpts.ResolveEffectiveStopFlushFrames());

        var world = CreateHardcastWorld();
        var stopFlushFrames = hiFiOpts.ResolveEffectiveStopFlushFrames();
        var remaining = 0;

        // 帧 0：正在移动。
        var moving0 = TriEngineReplayRunner.StepStopFlushIsMoving(movedThisFrame: true, stopFlushFrames, ref remaining);
        Assert.True(moving0);
        Assert.Equal(2, remaining);
        world.SetPlayer(world.Player with { IsMoving = moving0 });
        Assert.False(world.TryUseAction(TestHardcastGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(0x2000_0001UL)).Succeeded);

        // 帧 1：停步后第 1 帧，仍受冲刷延迟影响。
        var moving1 = TriEngineReplayRunner.StepStopFlushIsMoving(movedThisFrame: false, stopFlushFrames, ref remaining);
        Assert.True(moving1);
        Assert.Equal(1, remaining);
        world.SetPlayer(world.Player with { IsMoving = moving1 });
        Assert.False(world.TryUseAction(TestHardcastGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(0x2000_0001UL)).Succeeded);

        // 帧 2：停步后第 2 帧，仍受冲刷延迟影响。
        var moving2 = TriEngineReplayRunner.StepStopFlushIsMoving(movedThisFrame: false, stopFlushFrames, ref remaining);
        Assert.True(moving2);
        Assert.Equal(0, remaining);
        world.SetPlayer(world.Player with { IsMoving = moving2 });
        Assert.False(world.TryUseAction(TestHardcastGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(0x2000_0001UL)).Succeeded);

        // 帧 3：冲刷完成，允许正常开始读条。
        var moving3 = TriEngineReplayRunner.StepStopFlushIsMoving(movedThisFrame: false, stopFlushFrames, ref remaining);
        Assert.False(moving3);
        Assert.Equal(0, remaining);
        world.SetPlayer(world.Player with { IsMoving = moving3 });
        Assert.True(world.TryUseAction(TestHardcastGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(0x2000_0001UL)).Succeeded);
        Assert.Equal(TestHardcastGcdId, world.CurrentCastingActionId());
    }

    [Fact]
    public void RunTrainHoldoutRejectsPromotionWhenTrainHasUnplannedHits()
    {
        var trainTapes = new[] { MakeTape("TRAIN_GYJP9") };
        var holdoutTapes = new[] { MakeTape("HOLDOUT_CLEAN") };
        var variant = new MatrixVariantSpec("game8", new TriEngineReplayOptions { EnableTimeline = true });

        var runner = new TriAxisMatrixRunner((tape, _) =>
        {
            var isTrain = string.Equals(tape.Timeline.FightKey, "TRAIN_GYJP9", StringComparison.Ordinal);
            return new TriEngineReplayReport
            {
                FightKey = tape.Timeline.FightKey,
                TimelineLoaded = true,
                TimelineScriptLoaded = true,
                TimelineScriptTripped = false,
                Scorecard = new FourDimScorecard
                {
                    UnplannedHits = isTrain ? 8 : 0,
                    FatalViolations = 0,
                    UnforcedCastInterrupts = 0,
                    EffectivePotencyPerSec = 245.0,
                    LeyLinesSpatialHasteEfficiency = 0.98,
                    StationaryTimeRatio = 0.9,
                    ActiveGcdUptime = 0.99,
                },
            };
        });

        var report = runner.RunTrainHoldout("strategy", trainTapes, holdoutTapes, [variant]);
        var winner = Assert.Single(report.Variants);

        Assert.False(winner.AllSurvived);
        Assert.Equal(8, winner.TotalUnplannedHits);
        Assert.NotNull(winner.HoldoutSummary);
        Assert.True(winner.HoldoutSummary.AllSurvived);
        Assert.False(winner.OverfitAlert);
        Assert.False(report.OverfitAlert);
        Assert.False(report.Promoted);
        Assert.Equal("train-survival-failed(hits=8,fatal=0)", report.WinnerReason);

        var cvReport = runner.RunCrossValidation("strategy", [trainTapes[0], holdoutTapes[0]], [variant], folds: 2);
        Assert.False(cvReport.Promoted);

        // CompareParetoV2 must treat any non-zero hit/fatal count as failed survival even if AllSurvived is stale.
        var clean = new MatrixVariantSummary
        {
            Label = "clean",
            AllSurvived = true,
            TotalUnplannedHits = 0,
            TotalFatalViolations = 0,
            Cvar20EffectivePotencyPerSec = 200.0,
            MeanEffectivePotencyPerSec = 200.0,
        };
        var staleHits = new MatrixVariantSummary
        {
            Label = "stale-hits",
            AllSurvived = true,
            TotalUnplannedHits = 8,
            TotalFatalViolations = 0,
            Cvar20EffectivePotencyPerSec = 300.0,
            MeanEffectivePotencyPerSec = 300.0,
        };
        Assert.True(TriAxisMatrixRunner.CompareParetoV2(clean, staleHits) < 0);

        // Between two failing variants with identical hit counts, prefer higher survival-adjusted CVaR-20% EPPS.
        var betterAdj = new MatrixVariantSummary
        {
            Label = "better-adj",
            AllSurvived = false,
            TotalUnplannedHits = 2,
            Cvar20EffectivePotencyPerSec = 240.0,
            Cvar20SurvivalAdjustedEpps = 216.0,
        };
        var worseAdj = new MatrixVariantSummary
        {
            Label = "worse-adj",
            AllSurvived = false,
            TotalUnplannedHits = 2,
            Cvar20EffectivePotencyPerSec = 250.0,
            Cvar20SurvivalAdjustedEpps = 202.5,
        };
        Assert.True(TriAxisMatrixRunner.CompareParetoV2(betterAdj, worseAdj) < 0);
    }

    private static EncounterTape MakeTape(string key) => new()
    {
        EncounterKey = "fru",
        Timeline = new ReplayFightTimeline
        {
            FightKey = key,
            DurationMs = 10_000L,
            Actors = [],
            Events = [],
        },
    };

    private static SimulatedCombatWorld CreateHardcastWorld()
    {
        var world = new SimulatedCombatWorld
        {
            Mode = SimulationMode.MechanicsOnly,
        };

        world.SetPlayer(SimulatedPlayer.Default with
        {
            ObjectId = 0x1000_0001UL,
            Job = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Level = 100,
            IsMoving = false,
        });

        world.SetEntities(
        [
            new SimEntity(
                new EntitySnapshot(
                    ObjectId: 0x2000_0001UL,
                    DataId: 17822u,
                    Category: CombatEntityCategory.Hostile,
                    PositionYalms: System.Numerics.Vector3.Zero,
                    HitboxRadiusYalms: 4f,
                    FacingRadians: 0f,
                    IsMoving: false,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsTargetable: true,
                    IsHostile: true,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: 1_000_000u,
                    MaxHp: 1_000_000u,
                    CurrentMp: null,
                    MaxMp: null,
                    CurrentTargetObjectId: null)
                {
                    IsBoss = true,
                    ObjectKind = EntityObjectKind.BattleNpc,
                },
                "Boss"),
        ]);
        world.SetCurrentTarget(0x2000_0001UL);

        world.Declare(new SimulatedActionSpec(
            ActionId: TestHardcastGcdId,
            CanonicalId: 0,
            Kind: SimulatedActionKind.Gcd,
            RecastMs: 2_500f,
            Charges: 1,
            RangeYalms: 25f,
            ResourceCost: 0,
            ReplacementInto: 0,
            CastMs: 2_800L,
            AnimationLockMs: 100f,
            RecastGroup: SimulatedActionTiming.GcdRecastGroup)
        {
            Potency = 320f,
        });

        return world;
    }
}

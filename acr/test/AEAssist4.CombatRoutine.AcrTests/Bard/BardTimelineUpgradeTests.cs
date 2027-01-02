using System.Numerics;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.BardAI.Core;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人 ACR 自治修复（A1–A6）与时间轴控制面扩展（C1–C5）回归测试：
/// 覆盖 IsOffensiveAoe 修复、停手战歌保护、倒计时与停手爆发药、开场起手延迟保留、
/// 双 Boss DoT 与副目标猛者快照、停手低魂声绝峰、1G 压缩与 2 层诗心防溢出、
/// 光阴神多目标选择、战歌模式与时长、单技能暂缓、停手预开增益、强制续毒/泻绝峰/攒碎心、
/// 对称变更键及 <c>bard.coda_count</c> 实时事实。
/// </summary>
public sealed class BardTimelineUpgradeTests
{
    private static readonly ulong PlayerId = SimulatedPlayer.Default.ObjectId;
    private const ulong TargetId = 10;
    private const ulong SecondaryId = 11;
    private const ulong AddId = 12;

    // ─────────────────────────── BRD-A1 ───────────────────────────

    [Fact]
    public void IsOffensiveAoeOnlyMarksPureMultiTargetReplacementsAndAllowsSingleTargetFinishersWhenAoeDisabled()
    {
        Assert.True(BardActions.EntryOf(BardAction.Ladonsbite).IsOffensiveAoe);
        Assert.True(BardActions.EntryOf(BardAction.Shadowbite).IsOffensiveAoe);
        Assert.True(BardActions.EntryOf(BardAction.RainOfDeath).IsOffensiveAoe);

        Assert.False(BardActions.EntryOf(BardAction.ApexArrow).IsOffensiveAoe);
        Assert.False(BardActions.EntryOf(BardAction.BlastArrow).IsOffensiveAoe);
        Assert.False(BardActions.EntryOf(BardAction.ResonantArrow).IsOffensiveAoe);
        Assert.False(BardActions.EntryOf(BardAction.RadiantEncore).IsOffensiveAoe);
        Assert.False(BardActions.EntryOf(BardAction.PitchPerfect).IsOffensiveAoe);
        Assert.True(BardActions.EntryOf(BardAction.PitchPerfect).DealsAreaDamage);
        var pitchPerfect = Assert.Single(BardActions.Entries,
            action => action.CanonicalId == BardActionIds.PitchPerfect);
        Assert.Equal(BardActions.EntryOf(BardAction.PitchPerfect), pitchPerfect);

        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.PutOnRecast(BardActionIds.RagingStrikes, 5_000);
        world.PutOnRecast(BardActionIds.BattleVoice, 5_000);
        world.PutOnRecast(BardActionIds.RadiantFinale, 5_000);
        world.PutOnRecast(BardActionIds.Barrage, 5_000);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 15_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 15_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 15_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantEncoreReady, PlayerId, 20_000, 3),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 25_000, 3, 100,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var (gcdEncore, ogcdPp) = Evaluate(world, publisher, entry, control, aoeDisabled: true);
        Assert.Equal(BardActions.Of(BardAction.RadiantEncore).Key, gcdEncore.Intent.ActionKey);
        Assert.Equal(BardActions.Of(BardAction.PitchPerfect).Key, ogcdPp.Intent.ActionKey);

        world.Advance(100);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BlastArrowReady, PlayerId, 10_000, 1),
        ]);
        var (gcdBlast, _) = Evaluate(world, publisher, entry, control, aoeDisabled: true);
        Assert.Equal(BardActions.Of(BardAction.BlastArrow).Key, gcdBlast.Intent.ActionKey);

        world.Advance(100);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.ResonantArrowReady, PlayerId, 10_000, 1),
        ]);
        var (gcdResonant, _) = Evaluate(world, publisher, entry, control, aoeDisabled: true);
        Assert.Equal(BardActions.Of(BardAction.ResonantArrow).Key, gcdResonant.Intent.ActionKey);

        world.Advance(100);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 5_000, 1),
        ]);
        var (gcdApex, _) = Evaluate(world, publisher, entry, control, aoeDisabled: true);
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcdApex.Intent.ActionKey);
    }

    // ─────────────────────────── BRD-A2 & BRD-C2 ───────────────────────────

    [Fact]
    public void SongCycleSkipsAutoSongsDuringDowntimeOrNoTargetButHonorsExplicitCutSong()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [new TimelineSegment(20_000, 40_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);

        var entry = new BardAiRotationEntry();
        entry.Timeline.Refresh(new StaticTimeline(schedule));
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 1. In timeline downtime (t=25s) while boss is actually untargetable and songless: auto SongCycle must NOT start any song.
        var originalEntities = world.Entities.ToArray();
        var untargetableEntities = originalEntities
            .Select(e => e.Snapshot.Category == CombatEntityCategory.Hostile
                ? new SimEntity(e.Snapshot with { IsTargetable = false }, e.Name)
                : e)
            .ToArray();
        world.SetEntities(untargetableEntities);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 25_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        var (_, ogcdDowntime) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.WanderersMinuet).Key, ogcdDowntime.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.MagesBallad).Key, ogcdDowntime.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.ArmysPaeon).Key, ogcdDowntime.Intent.ActionKey);

        // 1b. Inside boss Untargetable window (t=25s) with a live targetable add/boss present (e.g. DSR Spear/dual dragons): SongCycle proceeds.
        world.SetEntities(originalEntities);
        var liveAddEntry = new BardAiRotationEntry();
        liveAddEntry.Timeline.Refresh(new StaticTimeline(schedule));
        var (_, ogcdLiveAdd) = Evaluate(world, publisher, liveAddEntry, control);
        Assert.Equal(BardActions.Of(BardAction.WanderersMinuet).Key, ogcdLiveAdd.Intent.ActionKey);

        // 2. No primary target (boss vanished) while in combat: auto SongCycle must NOT start or cut songs.
        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 10_000 });
        world.SetCurrentTarget(null);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 1_500, 0, 0, BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
        var (_, ogcdNoTarget) = Evaluate(world, publisher, entry, control);
        Assert.Equal(ResolverOutcome.NoDecision, ogcdNoTarget.Outcome);

        // 3. Explicit bard.cut_song("ap") executes even with no target and idle-only oGCD window.
        Assert.True(publisher.TryPublish(frame =>
        {
            var cutCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["target"] = TimelineValue.FromUtf8String("ap"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.CutSong(frame, cutCtx));
        }));
        world.Advance(100);
        ResolverResult ogcdExplicit = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleOnly = OpenWindow() with { CanSubmitOgcd = false, GcdRemainingMs = 0, SubmittedReservations = 0 };
            ogcdExplicit = entry.ResolveOgcd(frame with { ExecutionWindow = idleOnly }, null, control);
        }));
        Assert.Equal(ResolverOutcome.Execute, ogcdExplicit.Outcome);
        Assert.Equal(BardActions.Of(BardAction.ArmysPaeon).Key, ogcdExplicit.Intent.ActionKey);
        Assert.True(ogcdExplicit.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void SetSongModeAndSetSongDurationsControlSongCutBehaviorAndResetOnRestoreOrPullExit()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 1. song_mode = hold prevents auto song start while explicit cut_song still works.
        Assert.True(publisher.TryPublish(frame =>
        {
            var holdCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["mode"] = TimelineValue.FromUtf8String("hold"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetSongMode(frame, holdCtx));
        }));
        var (_, ogcdHeld) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.WanderersMinuet).Key, ogcdHeld.Intent.ActionKey);

        Assert.True(publisher.TryPublish(frame =>
        {
            var cutCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["target"] = TimelineValue.FromUtf8String("wm"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.CutSong(frame, cutCtx));
        }));
        world.Advance(100);
        var (_, ogcdExplicitWm) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.WanderersMinuet).Key, ogcdExplicitWm.Intent.ActionKey);

        // Resume auto mode.
        world.Advance(1_200);
        control.ClearSongCutRequest();
        Assert.True(publisher.TryPublish(frame =>
        {
            var autoCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["mode"] = TimelineValue.FromUtf8String("auto"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetSongMode(frame, autoCtx));
        }));

        // 2. set_song_durations(43, 39, 45) validation and behavior.
        Assert.True(publisher.TryPublish(frame =>
        {
            var invalidCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["wm_sec"] = TimelineValue.FromInt64(43),
                ["mb_sec"] = TimelineValue.FromInt64(0),
                ["ap_sec"] = TimelineValue.FromInt64(45),
            });
            Assert.Equal(NamedCommandResult.Rejected, commands.SetSongDurations(frame, invalidCtx));

            var validCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["wm_sec"] = TimelineValue.FromInt64(43),
                ["mb_sec"] = TimelineValue.FromInt64(39),
                ["ap_sec"] = TimelineValue.FromInt64(45),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetSongDurations(frame, validCtx));
        }));

        // In MB with 5.5s remaining (39.5s elapsed >= 39s): cuts early to AP.
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 5_500, 0, 0, BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
        world.PutOnRecast(BardActionIds.MagesBallad, 80_000);
        var (_, ogcdMbCut) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.ArmysPaeon).Key, ogcdMbCut.Intent.ActionKey);

        // In AP with 8s remaining (37s elapsed < 45s) and burst not imminent: does NOT cut early at default 34s.
        world.Advance(1_200);
        world.PutOnRecast(BardActionIds.RagingStrikes, 40_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 8_000, 0, 0, BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        var (_, ogcdApHold) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.WanderersMinuet).Key, ogcdApHold.Intent.ActionKey);

        // restore_defaults resets durations and song mode.
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.RestoreDefaults(frame, CommandContext(60f)));
        }));
        Assert.False(control.HasCustomSongDurations);
        Assert.Equal(BardSongMode.Auto, control.SongMode);
    }

    // ─────────────────────────── BRD-A3 ───────────────────────────

    [Fact]
    public void CountdownPrePullPotionAndDowntimeExplicitPotionWorkCleanly()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.Declare(BardActionTable.BardPotion);
        world.SetPotionItemId(BardActionTable.BardPotionItemId);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = 0, IsHighEndDuty = true });

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 1. PrePullOpenMs = 3000ms (> 1500ms): StopLane, no auto potion.
        ResolverResult earlyPrePull = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var win = OpenWindow() with { PrePullOpenMs = 3_000 };
            earlyPrePull = entry.ResolveOgcd(frame with { ExecutionWindow = win }, null, control);
        }));
        Assert.Equal(ResolverOutcome.NoDecision, earlyPrePull.Outcome);

        // 2. PrePullOpenMs = 1200ms (<= 1500ms) with AutoPotionEnabled & boss/dummy present: PrePull Potion!
        world.Advance(100);
        ResolverResult autoPrePull = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var win = OpenWindow() with { PrePullOpenMs = 1_200 };
            autoPrePull = entry.ResolveOgcd(frame with { ExecutionWindow = win, AutoPotionEnabled = true }, null, control);
        }));
        Assert.Equal(ResolverOutcome.Execute, autoPrePull.Outcome);
        Assert.Equal(BardActions.PotionKey, autoPrePull.Intent.ActionKey);
        Assert.True(autoPrePull.Intent.PrePull);

        // 3. Next frame within hold window: does not double-drink.
        world.Advance(100);
        ResolverResult afterPrePull = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var win = OpenWindow() with { PrePullOpenMs = 1_100 };
            afterPrePull = entry.ResolveOgcd(frame with { ExecutionWindow = win }, null, control);
        }));
        Assert.Equal(ResolverOutcome.NoDecision, afterPrePull.Outcome);

        // 4. In-combat downtime with NO primary target and idle-only oGCD window: explicit bard.potion fires!
        world.Advance(3_000);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 120_000, IsHighEndDuty = true });
        world.SetCurrentTarget(null);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.Potion(frame, CommandContext(60f)));
        }));
        world.Advance(100);
        ResolverResult downtimePot = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleOnly = OpenWindow() with { CanSubmitOgcd = false, GcdRemainingMs = 0, SubmittedReservations = 0 };
            downtimePot = entry.ResolveOgcd(frame with { ExecutionWindow = idleOnly }, null, control);
        }));
        Assert.Equal(ResolverOutcome.Execute, downtimePot.Outcome);
        Assert.Equal(BardActions.PotionKey, downtimePot.Intent.ActionKey);
        Assert.True(downtimePot.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    // ─────────────────────────── BRD-A4 & BRD-C5 (set_opener) ───────────────────────────

    [Fact]
    public void OpeningPhaseRespectsUserOpenerEvenWithTimelineBurstWindowsUnlessOverridden()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 1_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 42_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new TimelineBurstWindow(0, 25_000, TimelineBurstMode.Allowed)]);

        var entry = new BardAiRotationEntry();
        entry.Timeline.Refresh(new StaticTimeline(schedule));
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        var ctx4g = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.Opener] = SettingValue.FromOptionKey("4g100"),
        });

        // At t=1000ms (< 5000ms for 4g100), RS must be held even though timeline allows burst at 0..25s.
        ResolverResult ogcdHeld = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcdHeld = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, ctx4g, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcdHeld.Intent.ActionKey);

        // Overriding opener via bard.set_opener("2g100") allows RS immediately at t=1100ms.
        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 1_100 });
        Assert.True(publisher.TryPublish(frame =>
        {
            var openerCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["preset"] = TimelineValue.FromUtf8String("2g100"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetOpener(frame, openerCtx));
        }));

        ResolverResult ogcdOverridden = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcdOverridden = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, ctx4g, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcdOverridden.Intent.ActionKey);
    }

    // ─────────────────────────── BRD-A5 ───────────────────────────

    [Fact]
    public void DualBossDotUpkeepWorksWithTransientAddAndSecondaryGetsRagingTailSnapshot()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 1f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = true }, "BossA"),
            new(new EntitySnapshot(SecondaryId, 2, CombatEntityCategory.Hostile, new Vector3(1, 0, 5), 1f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = true }, "BossB"),
            new(new EntitySnapshot(AddId, 3, CombatEntityCategory.Hostile, new Vector3(-1, 0, 5), 0.5f, 0,
                false, false, null, null, true, true, false, true, 10_000, 10_000, 0, 0, null, IsDummy: false) { IsBoss = false }, "TransientAdd"),
        ]);

        // 1. Even with 3 hostile targets in 5y circle (2 bosses + 1 transient add), 2nd boss still gets Stormbite!
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var (gcdApply, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.Stormbite).Key, gcdApply.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(SecondaryId), gcdApply.Intent.Target);

        // 2. Secondary boss gets Raging Strikes tail snapshot (primary already refreshed inside RS, secondary predates RS).
        world.Advance(100);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 36_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 36_000, 1),
            new StatusSnapshot(SecondaryId, BardJobStatusIds.CausticBite, PlayerId, 27_500, 1),
            new StatusSnapshot(SecondaryId, BardJobStatusIds.Stormbite, PlayerId, 27_500, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 3_500, 1),
        ]);
        var (gcdSnap, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.IronJaws).Key, gcdSnap.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(SecondaryId), gcdSnap.Intent.Target);
    }

    [Fact]
    public void ApexArrowDumpsAt60SoulVoiceBeforeImminentDowntime()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        // Next burst > 30s away (RS elapsed 50s -> 70s remaining CD): 65 SV dumps before imminent downtime.
        world.PutOnRecast(BardActionIds.RagingStrikes, 50_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 25_000, 0, 65,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        ResolverResult gcd65 = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 },
            };
            gcd65 = entry.ResolveGcd(hintFrame, null, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcd65.Intent.ActionKey);

        // Below 60 Soul Voice (e.g. 55) does NOT dump on downtime.
        world.Advance(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 24_900, 0, 55,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        ResolverResult gcd55 = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 },
            };
            gcd55 = entry.ResolveGcd(hintFrame, null, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, gcd55.Intent.ActionKey);

        // When burst is imminent (15s away) and not in RS: holds 65 SV across downtime for burst instead of dumping without Blast Arrow.
        world.Advance(100);
        world.PutOnRecast(BardActionIds.RagingStrikes, 105_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 24_800, 0, 65,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        ResolverResult gcdHoldForBurst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 },
            };
            gcdHoldForBurst = entry.ResolveGcd(hintFrame, null, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, gcdHoldForBurst.Intent.ActionKey);
    }

    // ─────────────────────────── BRD-A6 ───────────────────────────

    [Fact]
    public void Compress1GBurstFiresBattleVoiceAndRadiantFinaleBeforeRagingStrikes()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 500 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 44_000, 0, 0,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        Assert.True(publisher.TryPublish(frame =>
        {
            var modeCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["mode"] = TimelineValue.FromUtf8String("compress_1g"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetBurstMode(frame, modeCtx));
        }));

        // 1st oGCD: Battle Voice fires immediately without waiting for Raging Strikes.
        var (_, ogcd1) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.BattleVoice).Key, ogcd1.Intent.ActionKey);

        // 2nd oGCD: once BV is active, Radiant Finale fires before Raging Strikes.
        world.Advance(600);
        world.PutOnRecast(BardActionIds.BattleVoice, 600);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 19_400, 1),
        ]);
        var (_, ogcd2) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.RadiantFinale).Key, ogcd2.Intent.ActionKey);

        // 3rd oGCD: once BV + RF are active, Raging Strikes fires next.
        world.Advance(600);
        world.PutOnRecast(BardActionIds.RadiantFinale, 600);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_800, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 19_400, 1),
        ]);
        var (_, ogcd3) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcd3.Intent.ActionKey);
    }

    [Fact]
    public void PitchPerfectDumpsTwoStacksBeforeEmpyrealArrowWhenOvercapRiskExists()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        // Put burst on CD so EA/PP are evaluated directly.
        world.PutOnRecast(BardActionIds.RagingStrikes, 40_000);
        world.PutOnRecast(BardActionIds.BattleVoice, 40_000);
        world.PutOnRecast(BardActionIds.RadiantFinale, 40_000);
        world.PutOnRecast(BardActionIds.Barrage, 40_000);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        // Single weave left + 2 stacks + EA ready + tick imminent (31_000 % 3_000 = 1_000 <= 1_200) -> dump 2-stack PP first!
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 31_000, 2, 20,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        ResolverResult singleWeaveOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var win = OpenWindow() with { RemainingWeaveCapacity = 1 };
            singleWeaveOgcd = entry.ResolveOgcd(frame with { ExecutionWindow = win }, null, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.PitchPerfect).Key, singleWeaveOgcd.Intent.ActionKey);

        // Two weaves left -> EA fires first so weave 2 can spend 3-stack PP without overcap.
        world.Advance(100);
        var (_, doubleWeaveOgcd) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.EmpyrealArrow).Key, doubleWeaveOgcd.Intent.ActionKey);

        // Single weave left + tick not imminent (32_500 % 3_000 = 2_500 > 1_200) -> safe to press EA first!
        world.Advance(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 32_500, 2, 20,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        ResolverResult safeSingleWeaveOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var win = OpenWindow() with { RemainingWeaveCapacity = 1 };
            safeSingleWeaveOgcd = entry.ResolveOgcd(frame with { ExecutionWindow = win }, null, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.EmpyrealArrow).Key, safeSingleWeaveOgcd.Intent.ActionKey);
    }

    // ─────────────────────────── BRD-C1 ───────────────────────────

    [Fact]
    public void WardensPaeanSupportsAutoSelfTargetOfTargetMtStAndSlotModes()
    {
        const ulong mtId = 201;
        const ulong stId = 202;
        const ulong healerId = 203;

        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetParty([
            new PartyMemberSnapshot(2, mtId, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(0, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
            new PartyMemberSnapshot(3, stId, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(2, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
            new PartyMemberSnapshot(4, healerId, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(-2, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
        ]);
        // Boss currently targets ST (simulating a tank swap).
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 12), 1f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, stId, IsDummy: true), "Boss"),
        ]);

        var commands = new BardAiCommands(new BardControl(), host: null);

        Assert.True(publisher.TryPublish(frame =>
        {
            // Default (no args) -> auto -> self (no dispellable debuffs).
            var autoRes = commands.WardensPaean(frame, CommandContext(60f));
            Assert.Equal(NamedCommandOutcome.Execute, autoRes.Outcome);
            Assert.Equal(ActionTarget.Self, autoRes.Intent.Target);

            // self -> Self.
            var selfRes = commands.WardensPaean(frame, CommandContext(60f, Args(("target", TimelineValue.FromUtf8String("self")))));
            Assert.Equal(NamedCommandOutcome.Execute, selfRes.Outcome);
            Assert.Equal(ActionTarget.Self, selfRes.Intent.Target);

            // target_of_target -> ST (boss's CurrentTargetObjectId).
            var totRes = commands.WardensPaean(frame, CommandContext(60f, Args(("target", TimelineValue.FromUtf8String("target_of_target")))));
            Assert.Equal(NamedCommandOutcome.Execute, totRes.Outcome);
            Assert.Equal(ActionTarget.ForObjectId(stId), totRes.Intent.Target);

            // mt -> Paladin (slot 2).
            var mtRes = commands.WardensPaean(frame, CommandContext(60f, Args(("target", TimelineValue.FromUtf8String("mt")))));
            Assert.Equal(NamedCommandOutcome.Execute, mtRes.Outcome);
            Assert.Equal(ActionTarget.ForObjectId(mtId), mtRes.Intent.Target);

            // st -> Warrior (slot 3).
            var stRes = commands.WardensPaean(frame, CommandContext(60f, Args(("target", TimelineValue.FromUtf8String("st")))));
            Assert.Equal(NamedCommandOutcome.Execute, stRes.Outcome);
            Assert.Equal(ActionTarget.ForObjectId(stId), stRes.Intent.Target);

            // slot=4 -> Healer; slot=1 -> Self fallback; invalid slot -> Rejected.
            var slot4Res = commands.WardensPaean(frame, CommandContext(60f, Args(
                ("target", TimelineValue.FromUtf8String("slot")),
                ("slot", TimelineValue.FromInt64(4)))));
            Assert.Equal(NamedCommandOutcome.Execute, slot4Res.Outcome);
            Assert.Equal(ActionTarget.ForObjectId(healerId), slot4Res.Intent.Target);

            var slot1Res = commands.WardensPaean(frame, CommandContext(60f, Args(
                ("target", TimelineValue.FromUtf8String("slot")),
                ("slot", TimelineValue.FromInt64(1)))));
            Assert.Equal(NamedCommandOutcome.Execute, slot1Res.Outcome);
            Assert.Equal(ActionTarget.Self, slot1Res.Intent.Target);

            var badSlotRes = commands.WardensPaean(frame, CommandContext(60f, Args(
                ("target", TimelineValue.FromUtf8String("slot")),
                ("slot", TimelineValue.FromInt64(9)))));
            Assert.Equal(NamedCommandOutcome.Rejected, badSlotRes.Outcome);
        }));
    }

    // ─────────────────────────── BRD-C3 ───────────────────────────

    [Fact]
    public void HoldActionUseBuffAndStrictWmBurstModeWorkAndResetOnRestoreDefaults()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null, entry.Timeline, entry.Runtime);

        // 1. hold_action("barrage", true) holds Barrage while allowing other actions; invalid key rejected.
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 16_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 18_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 0, 0,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Rejected, commands.HoldAction(frame, CommandContext(60f, Args(
                ("action", TimelineValue.FromUtf8String("burst-shot")),
                ("hold", TimelineValue.FromBool(true))))));

            Assert.Equal(NamedCommandResult.Completed, commands.HoldAction(frame, CommandContext(60f, Args(
                ("action", TimelineValue.FromUtf8String("barrage")),
                ("hold", TimelineValue.FromBool(true))))));
        }));

        var (_, ogcdHoldBarrage) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.Barrage).Key, ogcdHoldBarrage.Intent.ActionKey);

        // 2. use_buff during downtime (no primary target): rejected when allow_downtime=false, succeeds when true.
        world.Advance(100);
        world.SetCurrentTarget(null);
        Assert.True(publisher.TryPublish(frame =>
        {
            var denied = commands.UseBuff(frame, CommandContext(60f, Args(
                ("action", TimelineValue.FromUtf8String("barrage")),
                ("allow_downtime", TimelineValue.FromBool(false)))));
            Assert.Equal(NamedCommandOutcome.Rejected, denied.Outcome);

            var barragePrePop = commands.UseBuff(frame, CommandContext(60f, Args(
                ("action", TimelineValue.FromUtf8String("barrage")),
                ("allow_downtime", TimelineValue.FromBool(true)))));
            Assert.Equal(NamedCommandOutcome.Execute, barragePrePop.Outcome);
            Assert.Equal(BardActions.Of(BardAction.Barrage).Key, barragePrePop.Intent.ActionKey);
            Assert.True(barragePrePop.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

            var rfPrePop = commands.UseBuff(frame, CommandContext(60f, Args(
                ("action", TimelineValue.FromUtf8String("radiant-finale")),
                ("allow_downtime", TimelineValue.FromBool(true)))));
            Assert.Equal(NamedCommandOutcome.Execute, rfPrePop.Outcome);
            Assert.Equal(BardActions.Of(BardAction.RadiantFinale).Key, rfPrePop.Intent.ActionKey);
            Assert.True(rfPrePop.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
        }));

        // RF rejected when CodaCount == 0.
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        Assert.True(publisher.TryPublish(frame =>
        {
            var rfNoCoda = commands.UseBuff(frame, CommandContext(60f, Args(
                ("action", TimelineValue.FromUtf8String("radiant-finale")),
                ("allow_downtime", TimelineValue.FromBool(true)))));
            Assert.Equal(NamedCommandOutcome.Rejected, rfNoCoda.Outcome);
        }));

        // 3. strict_wm burst mode holds RS in Mage's Ballad and opens RS once in Wanderer's Minuet.
        world.Advance(100);
        world.SetCurrentTarget(TargetId);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 30_000, 0, 0,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.SetBurstMode(frame, CommandContext(60f, Args(
                ("mode", TimelineValue.FromUtf8String("strict_wm"))))));
        }));

        var (_, ogcdStrictMb) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcdStrictMb.Intent.ActionKey);

        world.Advance(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 40_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        var (_, ogcdStrictWm) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcdStrictWm.Intent.ActionKey);

        // restore_defaults clears action holds and burst mode.
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.RestoreDefaults(frame, CommandContext(60f)));
        }));
        Assert.Equal(0UL, control.HeldActions);
        Assert.Equal(BardBurstMode.Standard, control.BurstMode);
    }

    // ─────────────────────────── BRD-C4 ───────────────────────────

    [Fact]
    public void ForceIronJawsDumpApexPoolHeartbreakAndSymmetricMutationsWork()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 1. bard.force_iron_jaws forces Iron Jaws even with 30s DoT remaining and imminent downtime (< 6s), then clears.
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.ForceIronJaws(frame, CommandContext(60f)));
        }));
        ResolverResult forcedIj = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 },
            };
            forcedIj = entry.ResolveGcd(hintFrame, null, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.IronJaws).Key, forcedIj.Intent.ActionKey);

        world.Advance(100);
        var (afterIj, _) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.IronJaws).Key, afterIj.Intent.ActionKey);

        // 2. bard.dump_apex(60) overrides hold_apex and dumps at 65 SV, then clears; invalid threshold rejected.
        control.SetHoldApexOverride(true);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 25_000, 0, 65,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Rejected, commands.DumpApex(frame, CommandContext(60f, Args(
                ("min_soul_voice", TimelineValue.FromInt64(50))))));
            Assert.Equal(NamedCommandResult.Completed, commands.DumpApex(frame, CommandContext(60f, Args(
                ("min_soul_voice", TimelineValue.FromInt64(60))))));
        }));
        var (forcedApex, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, forcedApex.Intent.ActionKey);

        world.Advance(100);
        var (afterApex, _) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, afterApex.Intent.ActionKey);

        // 3. bard.pool_heartbreak(true) holds 2-charge HB in Mage's Ballad; pool=false dumps in Army's Paeon before burst.
        world.PutOnRecast(BardActionIds.RagingStrikes, 100_000);
        world.PutOnRecast(BardActionIds.BattleVoice, 100_000);
        world.PutOnRecast(BardActionIds.RadiantFinale, 100_000);
        world.PutOnRecast(BardActionIds.EmpyrealArrow, 0);
        world.PutOnRecast(BardActionIds.Sidewinder, 0);
        world.PutOnRecast(BardActionIds.HeartbreakShot, 35_000); // 2 charges
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 30_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.PoolHeartbreak(frame, CommandContext(60f, Args(
                ("pool", TimelineValue.FromBool(true))))));
        }));
        var (_, ogcdPoolMb) = Evaluate(world, publisher, entry, control);
        Assert.Equal(ResolverOutcome.NoDecision, ogcdPoolMb.Outcome);

        world.Advance(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 28_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.PoolHeartbreak(frame, CommandContext(60f, Args(
                ("pool", TimelineValue.FromBool(false))))));
        }));
        var (_, ogcdDumpAp) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.HeartbreakShot).Key, ogcdDumpAp.Intent.ActionKey);

        // 4. Symmetric mutation hold_apex.on + 1g100 opener option (auto_mitigation moved to host).
        var ui = BardAiSettings.Ui;
        var apexOn = Assert.Single(ui.Mutations, m => m.Key == BardAiSettings.MutHoldApexOn);
        Assert.Equal(BardAiSettings.HoldApex, apexOn.SettingKey);
        Assert.True(apexOn.Value.Bool);

        var openerCtrl = Assert.Single(ui.Controls, c => c.Key == BardAiSettings.Opener);
        Assert.Contains(openerCtrl.Options, o => o.Key == "1g100");
    }

    // ─────────────────────────── BRD-C5 (bard.coda_count) ───────────────────────────

    [Fact]
    public void CodaCountFactIsDeclaredAndPublishedAccurately()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 50,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));

        var entry = new BardAiRotationEntry();
        var frozen = entry.Create().Freeze();
        Assert.Contains(frozen.Facts, f => f.Name == BardAiRotationEntry.FactCodaCount && f.Kind == RotationFactKind.Int64);

        var facts = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        var lifecycle = new CapturingLifecycleContext(facts);
        var control = new BardControl();
        Assert.True(publisher.TryPublish(frame =>
        {
            entry.ResolveGcd(frame with { ExecutionWindow = OpenWindow() }, lifecycle, control);
        }));

        Assert.True(facts.TryGetValue(BardAiRotationEntry.FactCodaCount, out var codaVal));
        Assert.Equal(3L, codaVal.Integer);
    }

    // ─────────────────────────── Helpers ───────────────────────────

    private static (SimulatedCombatWorld World, CombatFramePublisher Publisher) CreateReadyWorldWithActiveDots()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(TargetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, TargetId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 1f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: true), "Boss"),
        ]);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        return (world, publisher);
    }

    private static (ResolverResult Gcd, ResolverResult Ogcd) Evaluate(
        SimulatedCombatWorld world,
        CombatFramePublisher publisher,
        BardAiRotationEntry entry,
        BardControl control,
        bool aoeDisabled = false)
    {
        ResolverResult gcd = ResolverResult.NoDecision;
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with
            {
                AoeDisabled = aoeDisabled,
                ExecutionWindow = OpenWindow(),
            };
            gcd = entry.ResolveGcd(openFrame, null, control);
            ogcd = entry.ResolveOgcd(openFrame, null, control);
        }));
        return (gcd, ogcd);
    }

    private static ExecutionWindow OpenWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    private static Dictionary<string, TimelineValue> Args(params (string Key, TimelineValue Value)[] items)
    {
        var dict = new Dictionary<string, TimelineValue>(items.Length, StringComparer.Ordinal);
        foreach (var (key, value) in items)
            dict[key] = value;
        return dict;
    }

    private static NamedCommandContext CommandContext(float lockSeconds, IReadOnlyDictionary<string, TimelineValue>? arguments = null) =>
        new(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.LockSeconds] = SettingValue.FromFiniteDouble(lockSeconds),
        },
        arguments: arguments);

    private sealed class StaticTimeline(TimelineSchedule schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class CapturingLifecycleContext(Dictionary<string, SettingValue> facts) : IResolverContext, ILifecycleContext
    {
        public long ExecutionEpoch => 1;
        public InvocationIdentity Invocation => default;
        public bool TryGetSetting(string key, out SettingValue value)
        {
            value = default;
            return false;
        }
        public void SetFact(string key, SettingValue value) => facts[key] = value;
    }
}

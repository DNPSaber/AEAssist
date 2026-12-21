using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.Viper;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Wave 4.2C 跨 ACR 清扫回归测试：验证公共起手爆发助手、5 个 ACR（AST/SGE/SCH/WHM/VPR）的
/// <c>HasBurstWindows</c> 起手延迟与 2m 开场药对齐，以及 3 个治疗 ACR（WHM/SCH/SGE）的倒计时预读守卫。
/// </summary>
public sealed class Wave4AcrSweepTests
{
    private const ulong PlayerId = 1;
    private const ulong AllyBufferId = 2;
    private const ulong BossId = 10;

    [Fact]
    public void SharedOpenerBurstHelpersRespectOpenerDelayAndTwoMinutePhaseWithTimelineWindows()
    {
        var boss = BossEntity();
        var noSettleOptions = new BurstWindowOptions(
            OpenerDelayMs: 5_000,
            SelfBurstDurationMs: 20_000,
            CarryHorizonMs: 30_000,
            ExcludePlayerSource: true,
            AllowNullBossInHighEndDuty: true);
        var settleOptions = noSettleOptions with
        {
            TimelineSettleDelayMs = 5_000,
            MinSettledWindowMs = 15_000,
        };

        // 1. AllowBurstWindow("p1", 0, 20_000): t=2000ms 时仍应等待起手延迟（无团辅），且属于首轮 2m 阶段（不拒喝开场药）。
        var openAtZero = BuildTimelineView(0, 20_000);
        var frame2s = BuildAcrFrame(JobId.WhiteMage, WhiteMageActions.Catalog, elapsedMs: 2_000, withPartyBuffer: true);
        var snapNoSettle2s = BurstWindowSnapshot.Read(
            frame2s, boss, openAtZero, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in noSettleOptions);
        var snapSettle2s = BurstWindowSnapshot.Read(
            frame2s, boss, openAtZero, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in settleOptions);

        Assert.True(snapNoSettle2s.IsWaitingForOpenerBurst(openAtZero, 2_000, 5_000, hasOpenedOwnBurst: false));
        Assert.Equal(3_000L, snapNoSettle2s.RemainingOpenerDelayMs(openAtZero, 2_000, 5_000, hasOpenedOwnBurst: false));
        Assert.True(snapSettle2s.IsWaitingForOpenerBurst(openAtZero, 2_000, 5_000, hasOpenedOwnBurst: false));
        Assert.True(snapNoSettle2s.IsInOpenerTwoMinutePhase(openAtZero, hasOpenedOwnBurst: false));
        Assert.True(snapSettle2s.IsInOpenerTwoMinutePhase(openAtZero, hasOpenedOwnBurst: false));
        Assert.True(snapSettle2s.IsInTwoMinuteBurstPhase(openAtZero, hasOpenedOwnBurst: false));

        // 队友提前交出团辅（战斗之声 141）后，不再等待起手延迟。
        var frameWithRaidBuff = frame2s with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 141u, AllyBufferId, 18_000, 1) },
        };
        var snapWithRaid = BurstWindowSnapshot.Read(
            frameWithRaidBuff, boss, openAtZero, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in noSettleOptions);
        Assert.False(snapWithRaid.IsWaitingForOpenerBurst(openAtZero, 2_000, 5_000, hasOpenedOwnBurst: false));
        Assert.Equal(0L, snapWithRaid.RemainingOpenerDelayMs(openAtZero, 2_000, 5_000, hasOpenedOwnBurst: false));

        // 达到 5000ms 后结束等待。
        var frame5s = BuildAcrFrame(JobId.WhiteMage, WhiteMageActions.Catalog, elapsedMs: 5_000, withPartyBuffer: true);
        var snap5s = BurstWindowSnapshot.Read(
            frame5s, boss, openAtZero, 5_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in noSettleOptions);
        Assert.False(snap5s.IsWaitingForOpenerBurst(openAtZero, 5_000, 5_000, hasOpenedOwnBurst: false));
        Assert.Equal(0L, snap5s.RemainingOpenerDelayMs(openAtZero, 5_000, 5_000, hasOpenedOwnBurst: false));

        // 2. AllowBurstWindow("p1", 5_000, 25_000): t=2000ms 时等待；t=2500ms（窗前 2.5s）与 t=5000ms（入窗瞬间）均判定在首轮 2m 阶段。
        var openAtFive = BuildTimelineView(5_000, 25_000);
        var snapBeforeFive2s = BurstWindowSnapshot.Read(
            frame2s, boss, openAtFive, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in settleOptions);
        Assert.True(snapBeforeFive2s.IsWaitingForOpenerBurst(openAtFive, 2_000, 5_000, hasOpenedOwnBurst: false, treatForbiddenAsWaiting: true));
        Assert.True(snapBeforeFive2s.IsInOpenerTwoMinutePhase(openAtFive, hasOpenedOwnBurst: false, preStartMs: 3_000));

        var frame1s = BuildAcrFrame(JobId.WhiteMage, WhiteMageActions.Catalog, elapsedMs: 1_000, withPartyBuffer: true);
        var snapBeforeFive1s = BurstWindowSnapshot.Read(
            frame1s, boss, openAtFive, 1_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in settleOptions);
        Assert.False(snapBeforeFive1s.IsInOpenerTwoMinutePhase(openAtFive, hasOpenedOwnBurst: false, preStartMs: 3_000));

        var snapAtFive = BurstWindowSnapshot.Read(
            frame5s, boss, openAtFive, 5_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in settleOptions);
        Assert.True(snapAtFive.IsInOpenerTwoMinutePhase(openAtFive, hasOpenedOwnBurst: false));
        Assert.True(snapAtFive.IsInTwoMinuteBurstPhase(openAtFive, hasOpenedOwnBurst: false));

        // 3. 1m 窗外且已开过起手爆发时，不再误判为 2m 阶段。
        var frame65s = BuildAcrFrame(JobId.WhiteMage, WhiteMageActions.Catalog, elapsedMs: 65_000, withPartyBuffer: true);
        var snap65s = BurstWindowSnapshot.Read(
            frame65s, boss, openAtFive, 65_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 55_000, in settleOptions);
        Assert.False(snap65s.IsInOpenerTwoMinutePhase(openAtFive, hasOpenedOwnBurst: true));
        Assert.False(snap65s.IsInTwoMinuteBurstPhase(openAtFive, hasOpenedOwnBurst: true));
    }

    [Fact]
    public void AstrologianRespectsOpenerDelayAndOpenerTwoMinutePotionUnderTimelineBurstWindows()
    {
        var openAtZero = new StaticTimeline(BuildSchedule(0, 20_000));
        using (var loaded = LoadAcr("AstrologianAI", "AstrologianAI.dll", openAtZero))
        {
            var settings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(true),
            };
            // t=1500ms（< 4500ms）：暂缓占卜，但在首轮 2m 阶段允许喝开场爆发药。
            var earlyFrame = BuildAcrFrame(JobId.Astrologian, loaded.Frozen.ActionCatalog, elapsedMs: 1_500, withPartyBuffer: true);
            var earlyDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, earlyFrame, settings);
            Assert.Equal(ResolverOutcome.Execute, earlyDecision.Outcome);
            Assert.Equal(AstrologianActions.Potion.Key, earlyDecision.Intent.ActionKey);

            // 禁用爆发药时，t=2000ms 不抢跑占卜。
            var noPotSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(false),
            };
            var holdFrame = BuildAcrFrame(JobId.Astrologian, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true);
            var holdDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame, noPotSettings);
            Assert.NotEqual(AstrologianActions.Divination.Key, holdDecision.Intent.ActionKey);

            // t=4600ms（>= 4500ms）：正常开启占卜。
            var readyFrame = BuildAcrFrame(JobId.Astrologian, loaded.Frozen.ActionCatalog, elapsedMs: 4_600, withPartyBuffer: true);
            var readyDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, readyFrame, noPotSettings);
            Assert.Equal(ResolverOutcome.Execute, readyDecision.Outcome);
            Assert.Equal(AstrologianActions.Divination.Key, readyDecision.Intent.ActionKey);
        }

        // AllowBurstWindow("p1", 5_000, 25_000): t=2000ms 暂缓占卜；t=5000ms 刚入窗即可喝开场爆发药。
        var openAtFive = new StaticTimeline(BuildSchedule(5_000, 25_000));
        using (var loaded = LoadAcr("AstrologianAI", "AstrologianAI.dll", openAtFive))
        {
            var settings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(true),
            };
            var beforeFrame = BuildAcrFrame(JobId.Astrologian, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true);
            var beforeDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, beforeFrame, settings);
            Assert.NotEqual(AstrologianActions.Divination.Key, beforeDecision.Intent.ActionKey);

            var atFiveFrame = BuildAcrFrame(JobId.Astrologian, loaded.Frozen.ActionCatalog, elapsedMs: 5_000, withPartyBuffer: true);
            var atFiveDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, atFiveFrame, settings);
            Assert.Equal(ResolverOutcome.Execute, atFiveDecision.Outcome);
            Assert.Equal(AstrologianActions.Potion.Key, atFiveDecision.Intent.ActionKey);
        }
    }

    [Fact]
    public void SageRespectsOpenerDelayAndOpenerTwoMinutePotionUnderTimelineBurstWindows()
    {
        var openAtZero = new StaticTimeline(BuildSchedule(0, 20_000));
        using (var loaded = LoadAcr("SageAI", "SageAI.dll", openAtZero))
        {
            var noPotSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["auto_kardia"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(false),
            };
            // t=2000ms（< 5000ms）且有团辅队友无生效团辅：心神风息暂缓等待团辅落地。
            var holdFrame = BuildAcrFrame(JobId.Sage, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true);
            var holdDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame, noPotSettings);
            Assert.NotEqual(SageActions.Psyche.Key, holdDecision.Intent.ActionKey);

            // 开启爆发药时，t=1500ms 处于首轮 2m 阶段允许喝开场药。
            var potSettings = new Dictionary<string, SettingValue>(noPotSettings)
            {
                ["potion"] = SettingValue.FromBool(true),
            };
            var potFrame = BuildAcrFrame(JobId.Sage, loaded.Frozen.ActionCatalog, elapsedMs: 1_500, withPartyBuffer: true);
            var potDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, potFrame, potSettings);
            Assert.Equal(ResolverOutcome.Execute, potDecision.Outcome);
            Assert.Equal(SageActions.Potion.Key, potDecision.Intent.ActionKey);

            // t=5200ms（>= 5000ms）：心神风息正常施放。
            var readyFrame = BuildAcrFrame(JobId.Sage, loaded.Frozen.ActionCatalog, elapsedMs: 5_200, withPartyBuffer: true);
            var readyDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, readyFrame, noPotSettings);
            Assert.Equal(ResolverOutcome.Execute, readyDecision.Outcome);
            Assert.Equal(SageActions.Psyche.Key, readyDecision.Intent.ActionKey);
        }

        // AllowBurstWindow("p1", 5_000, 25_000): t=2000ms 暂缓；t=5000ms 刚入窗允许喝开场药。
        var openAtFive = new StaticTimeline(BuildSchedule(5_000, 25_000));
        using (var loaded = LoadAcr("SageAI", "SageAI.dll", openAtFive))
        {
            var potSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["auto_kardia"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(true),
            };
            var beforeFrame = BuildAcrFrame(JobId.Sage, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true);
            var beforeDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, beforeFrame, potSettings);
            Assert.NotEqual(SageActions.Psyche.Key, beforeDecision.Intent.ActionKey);

            var atFiveFrame = BuildAcrFrame(JobId.Sage, loaded.Frozen.ActionCatalog, elapsedMs: 5_000, withPartyBuffer: true);
            var atFiveDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, atFiveFrame, potSettings);
            Assert.Equal(ResolverOutcome.Execute, atFiveDecision.Outcome);
            Assert.Equal(SageActions.Potion.Key, atFiveDecision.Intent.ActionKey);
        }
    }

    [Fact]
    public void ScholarRespectsOpenerDelayAndOpenerTwoMinutePotionUnderTimelineBurstWindows()
    {
        var openAtZero = new StaticTimeline(BuildSchedule(0, 20_000));
        using (var loaded = LoadAcr("ScholarAI", "ScholarAI.dll", openAtZero))
        {
            var noPotSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["auto_fairy"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(false),
            };
            var gauge = new JobGaugePayload(JobGaugeKind.Scholar, 1, null)
            {
                Scholar = new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
            };
            // t=2000ms（< 5000ms）：持有 3 豆跳过以太超流后，连环计应尊重起手延迟不抢跑。
            var holdFrame = BuildAcrFrame(JobId.Scholar, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true) with
            {
                JobGauge = gauge,
            };
            var holdDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame, noPotSettings);
            Assert.NotEqual(ScholarActions.ChainStratagem.Key, holdDecision.Intent.ActionKey);

            // 开启爆发药时，t=1500ms 允许喝开场爆发药。
            var potSettings = new Dictionary<string, SettingValue>(noPotSettings)
            {
                ["potion"] = SettingValue.FromBool(true),
            };
            var potFrame = BuildAcrFrame(JobId.Scholar, loaded.Frozen.ActionCatalog, elapsedMs: 1_500, withPartyBuffer: true) with
            {
                JobGauge = gauge,
            };
            var potDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, potFrame, potSettings);
            Assert.Equal(ResolverOutcome.Execute, potDecision.Outcome);
            Assert.Equal(ScholarActions.Potion.Key, potDecision.Intent.ActionKey);

            // t=5200ms（>= 5000ms）：连环计正常施放。
            var readyFrame = BuildAcrFrame(JobId.Scholar, loaded.Frozen.ActionCatalog, elapsedMs: 5_200, withPartyBuffer: true) with
            {
                JobGauge = gauge,
            };
            var readyDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, readyFrame, noPotSettings);
            Assert.Equal(ResolverOutcome.Execute, readyDecision.Outcome);
            Assert.Equal(ScholarActions.ChainStratagem.Key, readyDecision.Intent.ActionKey);
        }

        // AllowBurstWindow("p1", 5_000, 25_000): t=2000ms 暂缓连环计；t=5000ms 刚入窗允许喝开场药。
        var openAtFive = new StaticTimeline(BuildSchedule(5_000, 25_000));
        using (var loaded = LoadAcr("ScholarAI", "ScholarAI.dll", openAtFive))
        {
            var potSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["auto_fairy"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(true),
            };
            var gauge = new JobGaugePayload(JobGaugeKind.Scholar, 1, null)
            {
                Scholar = new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
            };
            var beforeFrame = BuildAcrFrame(JobId.Scholar, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true) with
            {
                JobGauge = gauge,
            };
            var beforeDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, beforeFrame, potSettings);
            Assert.NotEqual(ScholarActions.ChainStratagem.Key, beforeDecision.Intent.ActionKey);

            var atFiveFrame = BuildAcrFrame(JobId.Scholar, loaded.Frozen.ActionCatalog, elapsedMs: 5_000, withPartyBuffer: true) with
            {
                JobGauge = gauge,
            };
            var atFiveDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, atFiveFrame, potSettings);
            Assert.Equal(ResolverOutcome.Execute, atFiveDecision.Outcome);
            Assert.Equal(ScholarActions.Potion.Key, atFiveDecision.Intent.ActionKey);
        }
    }

    [Fact]
    public void WhiteMageRespectsOpenerDelayAndOpenerTwoMinutePotionUnderTimelineBurstWindows()
    {
        var openAtZero = new StaticTimeline(BuildSchedule(0, 20_000));
        using (var loaded = LoadAcr("WhiteMageAI", "WhiteMageAI.dll", openAtZero))
        {
            var noPotSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(false),
            };
            // t=2000ms（< 5000ms）：神速咏唱应等待起手延迟不抢跑。
            var holdFrame = BuildAcrFrame(JobId.WhiteMage, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true);
            var holdDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame, noPotSettings);
            Assert.NotEqual(WhiteMageActions.Presence.Key, holdDecision.Intent.ActionKey);

            // 开启爆发药时，t=1500ms 处于首轮 2m 阶段允许喝开场爆发药。
            var potSettings = new Dictionary<string, SettingValue>(noPotSettings)
            {
                ["potion"] = SettingValue.FromBool(true),
            };
            var potFrame = BuildAcrFrame(JobId.WhiteMage, loaded.Frozen.ActionCatalog, elapsedMs: 1_500, withPartyBuffer: true);
            var potDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, potFrame, potSettings);
            Assert.Equal(ResolverOutcome.Execute, potDecision.Outcome);
            Assert.Equal(WhiteMageActions.Potion.Key, potDecision.Intent.ActionKey);

            // t=5200ms（>= 5000ms）：神速咏唱正常施放。
            var readyFrame = BuildAcrFrame(JobId.WhiteMage, loaded.Frozen.ActionCatalog, elapsedMs: 5_200, withPartyBuffer: true);
            var readyDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, readyFrame, noPotSettings);
            Assert.Equal(ResolverOutcome.Execute, readyDecision.Outcome);
            Assert.Equal(WhiteMageActions.Presence.Key, readyDecision.Intent.ActionKey);
        }

        // AllowBurstWindow("p1", 5_000, 25_000): t=2000ms 暂缓神速咏唱；t=5000ms 正常开启。
        var openAtFive = new StaticTimeline(BuildSchedule(5_000, 25_000));
        using (var loaded = LoadAcr("WhiteMageAI", "WhiteMageAI.dll", openAtFive))
        {
            var noPotSettings = new Dictionary<string, SettingValue>
            {
                ["heal"] = SettingValue.FromBool(false),
                ["potion"] = SettingValue.FromBool(false),
            };
            var beforeFrame = BuildAcrFrame(JobId.WhiteMage, loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withPartyBuffer: true);
            var beforeDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, beforeFrame, noPotSettings);
            Assert.NotEqual(WhiteMageActions.Presence.Key, beforeDecision.Intent.ActionKey);

            var atFiveFrame = BuildAcrFrame(JobId.WhiteMage, loaded.Frozen.ActionCatalog, elapsedMs: 5_000, withPartyBuffer: true);
            var atFiveDecision = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, atFiveFrame, noPotSettings);
            Assert.Equal(ResolverOutcome.Execute, atFiveDecision.Outcome);
            Assert.Equal(WhiteMageActions.Presence.Key, atFiveDecision.Intent.ActionKey);
        }
    }

    [Fact]
    public void ViperRespectsOpenerPartyBufferWaitUnderTimelineBurstWindows()
    {
        var openAtZero = new StaticTimeline(BuildSchedule(0, 20_000));
        using (var loaded = LoadAcr("ViperAI", "ViperAI.dll", openAtZero))
        {
            // t=2000ms（< 5000ms），已吃飞蛇之魂（ReadyToReawakenMs=28s），双 buff 齐备，但团辅尚未落地：
            // 即使时间轴从 0ms 允许爆发，也不得提前跳进祖灵降临。
            var holdFrame = BuildViperOpenerFrame(loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withRaidBuff: false);
            var holdDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, holdFrame);
            Assert.NotEqual(ViperActions.Reawaken.Key, holdDecision.Intent.ActionKey);

            // 队友团辅落地后，t=2100ms 立即进入祖灵降临。
            var raidFrame = BuildViperOpenerFrame(loaded.Frozen.ActionCatalog, elapsedMs: 2_100, withRaidBuff: true);
            var raidDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, raidFrame);
            Assert.Equal(ResolverOutcome.Execute, raidDecision.Outcome);
            Assert.Equal(ViperActions.Reawaken.Key, raidDecision.Intent.ActionKey);

            // t=5200ms（>= 5000ms）：即使无队友团辅，起手等待期已过，进入祖灵降临。
            var afterDelayFrame = BuildViperOpenerFrame(loaded.Frozen.ActionCatalog, elapsedMs: 5_200, withRaidBuff: false);
            var afterDelayDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, afterDelayFrame);
            Assert.Equal(ResolverOutcome.Execute, afterDelayDecision.Outcome);
            Assert.Equal(ViperActions.Reawaken.Key, afterDelayDecision.Intent.ActionKey);
        }

        // AllowBurstWindow("p1", 5_000, 25_000): t=2000ms 暂缓，t=5000ms 进入祖灵降临。
        var openAtFive = new StaticTimeline(BuildSchedule(5_000, 25_000));
        using (var loaded = LoadAcr("ViperAI", "ViperAI.dll", openAtFive))
        {
            var beforeFrame = BuildViperOpenerFrame(loaded.Frozen.ActionCatalog, elapsedMs: 2_000, withRaidBuff: false);
            var beforeDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, beforeFrame);
            Assert.NotEqual(ViperActions.Reawaken.Key, beforeDecision.Intent.ActionKey);

            var atFiveFrame = BuildViperOpenerFrame(loaded.Frozen.ActionCatalog, elapsedMs: 5_000, withRaidBuff: false);
            var atFiveDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, atFiveFrame);
            Assert.Equal(ResolverOutcome.Execute, atFiveDecision.Outcome);
            Assert.Equal(ViperActions.Reawaken.Key, atFiveDecision.Intent.ActionKey);
        }
    }

    [Theory]
    [InlineData("WhiteMageAI", "WhiteMageAI.dll", JobId.WhiteMage, 100, "stone", 25859u)]
    [InlineData("WhiteMageAI", "WhiteMageAI.dll", JobId.WhiteMage, 1, "stone", 119u)]
    [InlineData("ScholarAI", "ScholarAI.dll", JobId.Scholar, 100, "ruin", 25865u)]
    [InlineData("ScholarAI", "ScholarAI.dll", JobId.Scholar, 1, "ruin", 17869u)]
    [InlineData("SageAI", "SageAI.dll", JobId.Sage, 100, "dosis", 24312u)]
    [InlineData("SageAI", "SageAI.dll", JobId.Sage, 70, "dosis", 24283u)]
    public void HealersPrecastFillerInCountdownWindowAndHoldWhenEarlyMovingOrDisabled(
        string folder,
        string assemblyName,
        JobId job,
        byte level,
        string expectedActionKey,
        uint resolvedFillerId)
    {
        using var loaded = LoadAcr(folder, assemblyName, timeline: null);
        var defaultSettings = new Dictionary<string, SettingValue>();

        // 1. PrePullOpenMs = 1500ms（静止 + 有效目标）：预读对应等级单体填充魔法且标记 PrePull = true。
        var castAt1500 = BuildHealerPrePullFrame(
            job, level, loaded.Frozen.ActionCatalog, expectedActionKey, resolvedFillerId,
            prePullOpenMs: 1_500, isMoving: false, hasTarget: true);
        var decision1500 = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, castAt1500, defaultSettings);
        Assert.Equal(ResolverOutcome.Execute, decision1500.Outcome);
        Assert.Equal(expectedActionKey, decision1500.Intent.ActionKey.Value);
        Assert.Equal(BossId, decision1500.Intent.Target.Value);
        Assert.True(decision1500.Intent.PrePull);

        // 2. PrePullOpenMs = 1200ms：同样安全预读。
        var castAt1200 = castAt1500 with
        {
            ExecutionWindow = castAt1500.ExecutionWindow with { PrePullOpenMs = 1_200 },
        };
        var decision1200 = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, castAt1200, defaultSettings);
        Assert.Equal(ResolverOutcome.Execute, decision1200.Outcome);
        Assert.Equal(expectedActionKey, decision1200.Intent.ActionKey.Value);
        Assert.True(decision1200.Intent.PrePull);

        // 3. PrePullOpenMs = 1700ms（> 1600ms）：严禁提前拉怪，必须 StopLane。
        var earlyFrame = castAt1500 with
        {
            ExecutionWindow = castAt1500.ExecutionWindow with { PrePullOpenMs = 1_700 },
        };
        var earlyDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, earlyFrame, defaultSettings);
        Assert.Equal(ResolverOutcome.StopLane, earlyDecision.Outcome);

        // 4. 移动中（IsMoving == true）：停止预读。
        var movingFrame = BuildHealerPrePullFrame(
            job, level, loaded.Frozen.ActionCatalog, expectedActionKey, resolvedFillerId,
            prePullOpenMs: 1_200, isMoving: true, hasTarget: true);
        var movingDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, movingFrame, defaultSettings);
        Assert.Equal(ResolverOutcome.StopLane, movingDecision.Outcome);

        // 5. 关闭 countdown-pull 用户开关：停止预读。
        var disabledSettings = new Dictionary<string, SettingValue>
        {
            ["countdown-pull"] = SettingValue.FromBool(false),
        };
        var disabledDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, castAt1200, disabledSettings);
        Assert.Equal(ResolverOutcome.StopLane, disabledDecision.Outcome);

        // 6. 无有效目标：停止预读。
        var noTargetFrame = BuildHealerPrePullFrame(
            job, level, loaded.Frozen.ActionCatalog, expectedActionKey, resolvedFillerId,
            prePullOpenMs: 1_200, isMoving: false, hasTarget: false);
        var noTargetDecision = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, noTargetFrame, defaultSettings);
        Assert.Equal(ResolverOutcome.StopLane, noTargetDecision.Outcome);
    }

    private static TimelineSchedule BuildSchedule(long startMs, long endMs) =>
        new(
            300_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(startMs, endMs, TimelineBurstMode.Allowed)]);

    private static AcrTimelineView BuildTimelineView(long startMs, long endMs)
    {
        var view = new AcrTimelineView();
        view.SetSchedule(BuildSchedule(startMs, endMs));
        return view;
    }

    private static EntitySnapshot BossEntity(bool inCombat = true) =>
        new EntitySnapshot(
            BossId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2), 0.5f, 0f,
            false, false, null, null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: inCombat,
            1_000_000, 1_000_000, 0, 0, null)
        {
            IsBoss = true,
            IsDummy = false,
        };

    private static CombatFrame BuildAcrFrame(
        JobId job,
        ActionCatalog catalog,
        long elapsedMs,
        bool withPartyBuffer)
    {
        var harness = new HeadlessCombatHarness { NowMs = elapsedMs };
        harness.Player = new PlayerSnapshot(
            PlayerId, job, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(BossId);
        harness.Encounter = new EncounterSnapshot(
            true, elapsedMs, null, 1200, 1, DutyState.InProgress, 1, false, true, false, 100)
        {
            DutyMode = CombatDutyMode.HighEnd,
            IsHighEndDuty = true,
            InBossBattle = true,
        };
        harness.Entities.Clear();
        harness.Entities.Add(BossEntity(inCombat: true));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        if (withPartyBuffer)
        {
            harness.Party.Add(new PartyMemberSnapshot(2, AllyBufferId, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(2, 0, 0),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            });
        }

        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        var entryMap = catalog.Entries.ToDictionary(static e => e.Key);
        var states = captured.ActionStates.ToArray();
        for (var i = 0; i < states.Length; i++)
        {
            var entry = entryMap[states[i].ActionKey];
            states[i] = states[i] with
            {
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsUsable = true,
                IsOffCooldown = true,
                CooldownRemainingMs = 0,
                CurrentCharges = 1,
                MaximumCharges = 1,
                NextChargeRemainingMs = 0,
                CastTimeMs = entry.Kind == ActionKind.Gcd ? 1_500 : 0,
                NativeAcceptedTargetObjectId = entry.TargetCompatibility == ActionTargetCompatibility.Hostile ? BossId : null,
            };
        }

        captured = captured with
        {
            ActionStates = states,
            ExecutionWindow = captured.ExecutionWindow with
            {
                CanSubmitGcd = true,
                CanSubmitOgcd = true,
                GcdRemainingMs = 1_800,
                GcdDurationMs = 2_500,
                EstimatedLatencyMs = 50,
                SafetyMarginMs = 50,
            },
        };
        if (JobCatalog.For(job) is { } jobDef)
            captured = captured with { JobGauge = jobDef.World.CreateGaugeModel().GetPayload() };
        return captured;
    }

    private static CombatFrame BuildViperOpenerFrame(
        ActionCatalog catalog,
        long elapsedMs,
        bool withRaidBuff)
    {
        var baseFrame = BuildAcrFrame(JobId.Viper, catalog, elapsedMs, withPartyBuffer: true);
        var actions = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < actions.Length; i++)
        {
            if (actions[i].ActionKey == ViperActions.SerpentsIre.Key)
            {
                actions[i] = actions[i] with
                {
                    IsUsable = false,
                    IsOffCooldown = false,
                    CooldownRemainingMs = 118_000,
                    CurrentCharges = 0,
                };
            }
            else if (actions[i].ActionKey == ViperActions.Vicewinder.Key || actions[i].ActionKey == ViperActions.Vicepit.Key)
            {
                actions[i] = actions[i] with
                {
                    IsUsable = false,
                    IsOffCooldown = false,
                    CooldownRemainingMs = 38_000,
                    CurrentCharges = 0,
                };
            }
        }

        var statuses = new List<StatusSnapshot>
        {
            new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 38_000, 1),
            new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 38_000, 1),
            new(PlayerId, ViperJobFacts.ReadyToReawakenStatus, PlayerId, 28_000, 1),
        };
        if (withRaidBuff)
            statuses.Add(new StatusSnapshot(PlayerId, 141u, AllyBufferId, 18_000, 1));

        return baseFrame with
        {
            ActionStates = actions,
            Statuses = statuses.ToArray(),
            StatusIndex = default,
            JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(1, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            },
            ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 0, CanSubmitGcd = true, CanSubmitOgcd = false },
        };
    }

    private static CombatFrame BuildHealerPrePullFrame(
        JobId job,
        byte level,
        ActionCatalog catalog,
        string fillerKey,
        uint resolvedFillerId,
        long prePullOpenMs,
        bool isMoving,
        bool hasTarget)
    {
        var harness = new HeadlessCombatHarness { NowMs = Math.Max(0L, 10_000 - prePullOpenMs) };
        harness.Player = new PlayerSnapshot(
            PlayerId, job, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: isMoving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: false, CurrentTargetObjectId: hasTarget ? BossId : null)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(hasTarget ? BossId : null);
        harness.Encounter = new EncounterSnapshot(
            false, null, prePullOpenMs, 1200, 1, DutyState.InProgress, 1, false, true, level < 100, level < 100 ? level : null)
        {
            DutyMode = CombatDutyMode.HighEnd,
            IsHighEndDuty = true,
            InBossBattle = true,
        };
        harness.Entities.Clear();
        if (hasTarget)
            harness.Entities.Add(BossEntity(inCombat: false));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, job, level, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        var entryMap = catalog.Entries.ToDictionary(static e => e.Key);
        var states = captured.ActionStates.ToArray();
        for (var i = 0; i < states.Length; i++)
        {
            var entry = entryMap[states[i].ActionKey];
            var isFiller = entry.Key.Value == fillerKey;
            states[i] = states[i] with
            {
                ResolvedId = isFiller ? resolvedFillerId : entry.CanonicalId,
                IsUnlocked = true,
                IsUsable = true,
                IsOffCooldown = true,
                CooldownRemainingMs = 0,
                CurrentCharges = 1,
                MaximumCharges = 1,
                CastTimeMs = isFiller ? 1_500 : 0,
                NativeAcceptedTargetObjectId = hasTarget && entry.TargetCompatibility == ActionTargetCompatibility.Hostile ? BossId : null,
            };
        }

        captured = captured with
        {
            ActionStates = states,
            ExecutionWindow = captured.ExecutionWindow with
            {
                CanSubmitGcd = true,
                CanSubmitOgcd = false,
                GcdRemainingMs = 0,
                GcdDurationMs = 2_500,
                PrePullOpenMs = prePullOpenMs,
            },
        };
        if (JobCatalog.For(job) is { } jobDef)
            captured = captured with { JobGauge = jobDef.World.CreateGaugeModel().GetPayload() };
        return captured;
    }

    private static ResolverResult EvaluateLane(
        FrozenRotation frozen,
        ResolverLane lane,
        CombatFrame frame,
        IReadOnlyDictionary<string, SettingValue>? settings = null)
    {
        var context = new ResolverContext(1, default, settings);
        for (var i = 0; i < frozen.Resolvers.Count; i++)
        {
            var reg = frozen.Resolvers[i];
            if (reg.Lane != lane)
                continue;

            var result = frozen.ResolverHandlers[reg.Key](frame, context);
            if (result.Outcome != ResolverOutcome.NoDecision)
                return result;
        }

        return ResolverResult.NoDecision;
    }

    private static LoadedAcr LoadAcr(string folder, string assemblyName, ICombatTimeline? timeline)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, assemblyName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var alc = new AcrLoadContext(packageDir);
        try
        {
            var assembly = alc.LoadEntry(assemblyPath);
            var packageType = assembly.GetTypes()
                .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            if (package is ICombatRoutinePackageHost hostAware && timeline is not null)
                hostAware.Start(new StubHostAbilities(timeline));

            var info = Assert.Single(package.GetRotations());
            var rotation = package.CreateRotation(info.RotationId);
            var frozen = rotation.Freeze();
            return new LoadedAcr(package, frozen, alc);
        }
        catch
        {
            alc.Unload();
            throw;
        }
    }

    /// <summary>单测静态时间轴替身。</summary>
    private sealed class StaticTimeline(TimelineSchedule? schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    /// <summary>向 ACR 包注入单测时间轴的轻量宿主能力替身。</summary>
    private sealed class StubHostAbilities(ICombatTimeline timeline) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new StubHostServices(timeline);
        public IChatCommandHost Commands => throw new NotSupportedException();
        public IInterPluginHost Ipc => throw new NotSupportedException();
        public IGameChatHost Chat => throw new NotSupportedException();
        public IGameLogHost Log => throw new NotSupportedException();
    }

    /// <summary>按类型返回单测时间轴实例的服务定位替身。</summary>
    private sealed class StubHostServices(ICombatTimeline timeline) : ICombatRoutineHostServices
    {
        public T? Get<T>() where T : class => typeof(T) == typeof(ICombatTimeline) ? timeline as T : null;
        public object? Get(Type serviceType) => serviceType == typeof(ICombatTimeline) ? timeline : null;
    }

    /// <summary>已装载 ACR 包及可回收上下文句柄。</summary>
    private sealed class LoadedAcr(IRoutinePackage package, FrozenRotation frozen, AssemblyLoadContext alc) : IDisposable
    {
        public FrozenRotation Frozen { get; } = frozen;

        public void Dispose()
        {
            if (package is ICombatRoutinePackageHost hostAware)
                hostAware.Stop();
            alc.Unload();
        }
    }

    /// <summary>可回收测试包加载上下文：优先从宿主共享上下文解析契约，从包目录加载包内依赖。</summary>
    private sealed class AcrLoadContext(string packageDir) : AssemblyLoadContext(isCollectible: true)
    {
        public Assembly LoadEntry(string assemblyPath)
        {
            using var stream = File.OpenRead(assemblyPath);
            return LoadFromStream(stream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var shared = Default.Assemblies.FirstOrDefault(a =>
                string.Equals(a.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase));
            if (shared is not null)
                return shared;

            var local = Path.Combine(packageDir, $"{assemblyName.Name}.dll");
            if (File.Exists(local))
            {
                using var stream = File.OpenRead(local);
                return LoadFromStream(stream);
            }

            return null;
        }
    }
}

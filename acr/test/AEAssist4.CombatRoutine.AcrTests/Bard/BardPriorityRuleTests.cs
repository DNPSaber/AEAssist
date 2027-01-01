using System.Numerics;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using Xunit;
using ContractsActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人纯优先级规则直接求值测试：验证规则链顺序、轨迹环精确匹配 ID、
/// 紧急安全续 DoT、绝峰箭 8s/12s 暂缓门、切歌前泄 PP 与稳态零堆分配。
/// </summary>
public sealed class BardPriorityRuleTests
{
    private static readonly ulong PlayerId = SimulatedPlayer.Default.ObjectId;
    private const ulong TargetId = 10;

    [Fact]
    public void PriorityChainAndDecisionTraceRingRecordExactMatchedRuleIds()
    {
        var (world, publisher) = CreateReadyWorld();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        // 1. 无歌状态 → 命中 ogcd.song-cycle 开唱放浪神的小步舞曲。
        var (gcd1, ogcd1) = EvaluateOnce(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.Stormbite).Key, gcd1.Intent.ActionKey);
        Assert.Equal(BardActions.Of(BardAction.WanderersMinuet).Key, ogcd1.Intent.ActionKey);

        Assert.True(entry.Runtime.Trace.TryGetLatest(out var latest));
        Assert.Equal(ResolverLane.Ogcd, latest.Lane);
        Assert.Equal("ogcd.song-cycle", latest.RuleId);

        Span<DecisionTraceEntry> entries = new DecisionTraceEntry[4];
        var copied = entry.Runtime.Trace.CopyTo(entries);
        Assert.Equal(2, copied);
        Assert.Equal("gcd.dot-maintenance", entries[0].RuleId);
        Assert.Equal("ogcd.song-cycle", entries[1].RuleId);
    }

    [Fact]
    public void EmergencyDotSafetyTakesPrecedenceOverBurstFinishersAndApexArrow()
    {
        var (world, publisher) = CreateReadyWorld();
        // 目标双 DoT 均只剩 1500ms（<= DefaultIronJawsSafetyMs 2000ms），同时玩家拥有 100 魂声与爆裂箭预备。
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 1_500, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 1_500, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BlastArrowReady, PlayerId, 8_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 100,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var (gcd, _) = EvaluateOnce(world, publisher, entry, control);

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(BardActions.Of(BardAction.IronJaws).Key, gcd.Intent.ActionKey);

        Span<DecisionTraceEntry> trace = new DecisionTraceEntry[4];
        var count = entry.Runtime.Trace.CopyTo(trace);
        Assert.True(count >= 1);
        Assert.Equal("gcd.emergency-dot-safety", trace[0].RuleId);
    }

    [Fact]
    public void BurstTailRefreshesDotAppliedBeforeRagingStrikesWindow()
    {
        var (world, publisher) = CreateReadyWorld();
        // 猛者剩 3.5s（尾段），双 DoT 剩 27.5s：45 - (20 - 3.5) = 28.5s > 27.5s，说明 DoT 施加于开窗之前，
        // 快照里没有猛者，必须在本窗尾段续一次。旧口径固定上界 25s，此帧会被漏判。
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 27_500, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 27_500, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 3_500, 1),
        ]);

        var entry = new BardAiRotationEntry();
        var (gcd, _) = EvaluateOnce(world, publisher, entry, new BardControl());

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(BardActions.Of(BardAction.IronJaws).Key, gcd.Intent.ActionKey);
        Span<DecisionTraceEntry> trace = new DecisionTraceEntry[4];
        Assert.True(entry.Runtime.Trace.CopyTo(trace) >= 1);
        Assert.Equal("gcd.emergency-dot-safety", trace[0].RuleId);
    }

    [Fact]
    public void BurstTailSkipsDotAlreadyAppliedInsideRagingStrikesWindow()
    {
        var (world, publisher) = CreateReadyWorld();
        // 猛者剩 1.5s，双 DoT 剩 33s：45 - (20 - 1.5) = 26.5s < 33s，说明 DoT 施加于开窗之内，快照已含猛者，不必续。
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 33_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 33_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 1_500, 1),
        ]);

        var entry = new BardAiRotationEntry();
        var (gcd, _) = EvaluateOnce(world, publisher, entry, new BardControl());

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.NotEqual(BardActions.Of(BardAction.IronJaws).Key, gcd.Intent.ActionKey);
    }

    [Fact]
    public void ApexArrowRespectsEightSecondAndTwelveSecondRagingHoldGates()
    {
        // 场景 A：猛者还剩 12s（>= 8s），85 灵魂之声必须暂缓绝峰箭，保留资源进猛者尾段。
        var (worldA, pubA) = CreateReadyWorldWithActiveDots();
        worldA.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 12_000, 1),
        ]);
        worldA.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 28_000, 1, 85,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entryA = new BardAiRotationEntry();
        var (gcdHoldInRaging, _) = EvaluateOnce(worldA, pubA, entryA, new BardControl());
        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, gcdHoldInRaging.Intent.ActionKey);

        // 场景 B：猛者只剩 6s（< 8s），85 灵魂之声立即打出绝峰箭（使爆裂箭落入猛者内）。
        worldA.Advance(6_000);
        var (gcdFireInTail, _) = EvaluateOnce(worldA, pubA, entryA, new BardControl());
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcdFireInTail.Intent.ActionKey);

        // 场景 C：无猛者且猛者 CD 剩余 9s（已转 111s / 120s），85 灵魂之声暂缓绝峰箭；但满 100 灵魂之声直接打防溢出。
        var (worldC, pubC) = CreateReadyWorldWithActiveDots();
        worldC.PutOnRecast(BardActionIds.RagingStrikes, 111_000);
        worldC.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 25_000, 0, 85,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));

        var entryC = new BardAiRotationEntry();
        var (gcdHoldBeforeRaging, _) = EvaluateOnce(worldC, pubC, entryC, new BardControl());
        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, gcdHoldBeforeRaging.Intent.ActionKey);

        worldC.Advance(100);
        worldC.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 24_900, 0, 100,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
        var (gcdCapFire, _) = EvaluateOnce(worldC, pubC, entryC, new BardControl());
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcdCapFire.Intent.ActionKey);
    }

    [Theory]
    [InlineData(20_000, 80, 52_000, false, true)]
    [InlineData(20_000, 75, 52_000, false, false)]
    [InlineData(20_000, 85, 52_000, true, false)]
    [InlineData(20_000, 85, 30_000, false, false)]
    [InlineData(23_000, 85, 55_000, false, false)]
    [InlineData(17_000, 85, 52_000, false, false)]
    public void BalladSpendsApexOnlyWithBlastAndTimeToRebuild(
        long songMs, byte soul, long ragingCooldownMs, bool hold, bool spend)
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.PutOnRecast(BardActionIds.RagingStrikes, 120_000 - ragingCooldownMs);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, songMs, 0, soul,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
        var control = new BardControl();
        control.SetHoldApexOverride(hold);

        var (gcd, _) = EvaluateOnce(world, publisher, new BardAiRotationEntry(), control);

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(spend, gcd.Intent.ActionKey == BardActions.Of(BardAction.ApexArrow).Key);
    }

    [Fact]
    public void PreCutPitchPerfectFlushesBeforeSongCycleCut()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        // 放浪神仅剩 2.2s（触发切歌点），且身上有 1 层诗心。
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 2_200, 1, 40,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        world.PutOnRecast(BardActionIds.WanderersMinuet, 77_200);

        var entry = new BardAiRotationEntry();
        var (_, ogcd) = EvaluateOnce(world, publisher, entry, new BardControl());

        Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
        Assert.Equal(BardActions.Of(BardAction.PitchPerfect).Key, ogcd.Intent.ActionKey);
        Assert.True(entry.Runtime.Trace.TryGetLatest(out var latest));
        Assert.Equal("ogcd.pre-cut-pitch-perfect", latest.RuleId);
    }

    [Fact]
    public void SteadyStateBardEvaluationAllocatesZeroManagedMemory()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var timeline = new StaticTimeline(new TimelineSchedule(
            300_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(0, 300_000, TimelineBurstMode.Allowed)]));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        entry.Timeline.Refresh(timeline);

        // 充分预热规则求值与帧视图路径。
        for (var i = 0; i < 64; i++)
        {
            world.Advance(100);
            EvaluateOnce(world, publisher, entry, control);
        }

        // 在连续稳态帧中验证热路径零堆分配。
        long totalAllocated = 0;
        for (var i = 0; i < 200; i++)
        {
            world.Advance(100);
            Assert.True(publisher.TryPublish(frame =>
            {
                ICombatFrame openFrame = frame with { ExecutionWindow = OpenWindow() };
                var before = GC.GetAllocatedBytesForCurrentThread();
                var gcd = entry.ResolveGcd(openFrame, null, control);
                var ogcd = entry.ResolveOgcd(openFrame, null, control);
                totalAllocated += GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.True(gcd.Outcome is ResolverOutcome.Execute or ResolverOutcome.NoDecision or ResolverOutcome.StopLane);
                Assert.True(ogcd.Outcome is ResolverOutcome.Execute or ResolverOutcome.NoDecision or ResolverOutcome.StopLane);
            }));
        }

        Assert.Equal(0, totalAllocated);
    }

    [Fact]
    public void BurstHeadPendingHoldsSidewinderAndHeartbreakUntilBuffsSettle()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 17_500, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 40_000, 0, 20,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        world.PutOnRecast(BardActionIds.RagingStrikes, 2_500);
        world.PutOnRecast(BardActionIds.WanderersMinuet, 5_000);
        world.PutOnRecast(BardActionIds.EmpyrealArrow, 0);
        // 战斗之声还有 2s、光明神终章还有 3s 就绪（<=5s 未落齐），爆发头待落齐：应暂缓侧风诱导箭与未满层碎心箭。
        world.PutOnRecast(BardActionIds.BattleVoice, 118_000);
        world.PutOnRecast(BardActionIds.RadiantFinale, 107_000);
        world.PutOnRecast(BardActionIds.HeartbreakShot, 35_000);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var (_, ogcdPending) = EvaluateOnce(world, publisher, entry, control);
        Assert.Equal(ResolverOutcome.NoDecision, ogcdPending.Outcome);

        // 当战斗之声、光明神终章与纷乱箭均已落齐进入爆发窗，立即释放侧风诱导箭。
        world.PutOnRecast(BardActionIds.BattleVoice, 2_000);
        world.PutOnRecast(BardActionIds.RadiantFinale, 2_000);
        world.PutOnRecast(BardActionIds.Barrage, 2_000);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 28_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 28_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 15_500, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 18_000, 1),
        ]);
        var (_, ogcdReady) = EvaluateOnce(world, publisher, entry, control);
        Assert.Equal(ResolverOutcome.Execute, ogcdReady.Outcome);
        Assert.Equal(BardActions.Of(BardAction.Sidewinder).Key, ogcdReady.Intent.ActionKey);
    }

    [Fact]
    public void HeartbreakPoolsInArmysAndPrioritizesOverEmpyrealAtMaxChargesInMages()
    {
        // 军神期且距下一波爆发 20s（<=36s），2 层碎心箭（非将满溢出）应留层待爆发。
        var (worldAp, pubAp) = CreateReadyWorldWithActiveDots();
        worldAp.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 28_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        worldAp.PutOnRecast(BardActionIds.RagingStrikes, 100_000);
        worldAp.PutOnRecast(BardActionIds.BattleVoice, 100_000);
        worldAp.PutOnRecast(BardActionIds.RadiantFinale, 100_000);
        worldAp.PutOnRecast(BardActionIds.EmpyrealArrow, 0);
        worldAp.PutOnRecast(BardActionIds.Sidewinder, 0);
        worldAp.PutOnRecast(BardActionIds.HeartbreakShot, 35_000);

        var entryAp = new BardAiRotationEntry();
        var (_, ogcdAp) = EvaluateOnce(worldAp, pubAp, entryAp, new BardControl());
        Assert.Equal(ResolverOutcome.NoDecision, ogcdAp.Outcome);

        // 贤者期 2 层自由倾泻；满 3 层时在贤者期甚至优先于九天连箭（防暴击刷新 7.5s 溢出）。
        var (worldMb, pubMb) = CreateReadyWorldWithActiveDots();
        worldMb.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.MagesBallad, 30_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));
        worldMb.PutOnRecast(BardActionIds.RagingStrikes, 75_000);
        worldMb.PutOnRecast(BardActionIds.Sidewinder, 0);

        var entryMb = new BardAiRotationEntry();
        var (_, ogcdMb) = EvaluateOnce(worldMb, pubMb, entryMb, new BardControl());
        Assert.Equal(ResolverOutcome.Execute, ogcdMb.Outcome);
        Assert.Equal(BardActions.Of(BardAction.HeartbreakShot).Key, ogcdMb.Intent.ActionKey);
    }

    [Fact]
    public void UrgentProcRescueAndBarrageEmpowerOutrankBurstFinishersAndApex()
    {
        // 临期爆裂箭（剩余 3s）必须抢在共鸣箭/满魂绝峰箭前打出，防止过期浪费。
        var (worldUrgent, pubUrgent) = CreateReadyWorldWithActiveDots();
        worldUrgent.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BlastArrowReady, PlayerId, 3_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.ResonantArrowReady, PlayerId, 18_000, 1),
        ]);
        worldUrgent.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 100,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entryUrgent = new BardAiRotationEntry();
        var (gcdUrgent, _) = EvaluateOnce(worldUrgent, pubUrgent, entryUrgent, new BardControl());
        Assert.Equal(BardActions.Of(BardAction.BlastArrow).Key, gcdUrgent.Intent.ActionKey);
        Span<DecisionTraceEntry> urgentTrace = new DecisionTraceEntry[4];
        Assert.True(entryUrgent.Runtime.Trace.CopyTo(urgentTrace) >= 1);
        Assert.Equal("gcd.urgent-proc-rescue", urgentTrace[0].RuleId);

        // 纷乱箭强化的三段辉煌箭/影噬箭优先级高于终结技与绝峰箭。
        var (worldBarrage, pubBarrage) = CreateReadyWorldWithActiveDots();
        worldBarrage.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.Barrage, PlayerId, 9_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantEncoreReady, PlayerId, 18_000, 3),
            new StatusSnapshot(PlayerId, BardJobStatusIds.ResonantArrowReady, PlayerId, 18_000, 1),
        ]);
        worldBarrage.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 100,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entryBarrage = new BardAiRotationEntry();
        var (gcdBarrage, _) = EvaluateOnce(worldBarrage, pubBarrage, entryBarrage, new BardControl());
        Assert.Equal(BardActions.Of(BardAction.RefulgentArrow).Key, gcdBarrage.Intent.ActionKey);
    }

    [Fact]
    public void ApexArrowHoldsAtMaxSoulVoiceWithin8sOfBurstAndDumpsInFightEnd()
    {
        // 满 100 魂声但距爆发仅剩 7.5s（<=8s），且爆发头未封锁：暂缓绝峰箭进爆发窗。
        var (worldHold, pubHold) = CreateReadyWorldWithActiveDots();
        worldHold.PutOnRecast(BardActionIds.RagingStrikes, 112_500);
        worldHold.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 15_000, 0, 100,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));

        var entry = new BardAiRotationEntry();
        var (gcdHold, _) = EvaluateOnce(worldHold, pubHold, entry, new BardControl());
        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, gcdHold.Intent.ActionKey);

        // 距离爆发 > 8s（如 9s），为防溢出应立即泄出满魂绝峰箭（已在 Existing Test 覆盖；再验证终战 < 3s 时 40+ 魂声收尾泄出）。
        var (worldEnd, pubEnd) = CreateReadyWorldWithActiveDots();
        worldEnd.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 15_000, 0, 45,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        var endEntry = new BardAiRotationEntry();
        endEntry.Timeline.Refresh(new StaticTimeline(new TimelineSchedule(
            7_500, [], [], [], [new TimelineBurstWindow(0, 7_500, TimelineBurstMode.Allowed)])));

        var (gcdEnd, _) = EvaluateOnce(worldEnd, pubEnd, endEntry, new BardControl());
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcdEnd.Intent.ActionKey);
    }

    [Fact]
    public void EmergencyDotSafetyRefreshesSecondaryTargetAndPitchPerfectFlushesAtFightEnd()
    {
        const ulong secondaryId = 11;
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "BossA"),
            new(new EntitySnapshot(secondaryId, 2, CombatEntityCategory.Hostile, new Vector3(2, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "BossB"),
        ]);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 28_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 28_000, 1),
            new StatusSnapshot(secondaryId, BardJobStatusIds.CausticBite, PlayerId, 2_500, 1),
            new StatusSnapshot(secondaryId, BardJobStatusIds.Stormbite, PlayerId, 2_500, 1),
        ]);

        var entry = new BardAiRotationEntry();
        var (gcd, _) = EvaluateOnce(world, publisher, entry, new BardControl());
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(BardActions.Of(BardAction.IronJaws).Key, gcd.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(secondaryId), gcd.Intent.Target);

        // 战斗倒数 <= 2.5s 时，即使仅有 1 层诗心也应泄出完美音调。
        var (worldFlush, pubFlush) = CreateReadyWorldWithActiveDots();
        worldFlush.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 20_000, 1, 20,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        var flushEntry = new BardAiRotationEntry();
        flushEntry.Timeline.Refresh(new StaticTimeline(new TimelineSchedule(
            7_000, [], [], [], [new TimelineBurstWindow(0, 7_000, TimelineBurstMode.Allowed)])));

        var (_, ogcdFlush) = EvaluateOnce(worldFlush, pubFlush, flushEntry, new BardControl());
        Assert.Equal(ResolverOutcome.Execute, ogcdFlush.Outcome);
        Assert.Equal(BardActions.Of(BardAction.PitchPerfect).Key, ogcdFlush.Intent.ActionKey);
    }

    [Fact]
    public void SkipsConeAoeAndFallsBackToSingleTargetWhenConeUnreachable()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Dummy1"),
            new(new EntitySnapshot(TargetId + 1, 2, CombatEntityCategory.Hostile, new Vector3(1, 0, 6), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Dummy2"),
            new(new EntitySnapshot(TargetId + 2, 3, CombatEntityCategory.Hostile, new Vector3(-1, 0, 6), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Dummy3"),
        ]);

        var entryReachable = new BardAiRotationEntry();
        var (gcdReachable, _) = EvaluateOnce(world, publisher, entryReachable, new BardControl());
        Assert.Equal(BardActions.Of(BardAction.Ladonsbite).Key, gcdReachable.Intent.ActionKey);

        world.Advance(100);
        var entryBlocked = new BardAiRotationEntry();
        var ladonsbiteKey = BardActions.Of(BardAction.Ladonsbite).Key;
        var (gcdBlocked, _) = EvaluateWithSpy(world, publisher, entryBlocked, new BardControl(),
            (key, _) => key == ladonsbiteKey ? false : null);
        Assert.Equal(ResolverOutcome.Execute, gcdBlocked.Outcome);
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcdBlocked.Intent.ActionKey);
    }

    [Fact]
    public void SkipsSecondaryDotTargetWhenUnreachable()
    {
        const ulong secondaryId = 11;
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "TargetA"),
            new(new EntitySnapshot(secondaryId, 2, CombatEntityCategory.Hostile, new Vector3(10, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "TargetB"),
        ]);

        var entry = new BardAiRotationEntry();
        var (gcdUnreachable, _) = EvaluateWithSpy(world, publisher, entry, new BardControl(),
            (_, targetId) => targetId == secondaryId ? false : null);

        Assert.Equal(ResolverOutcome.Execute, gcdUnreachable.Outcome);
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcdUnreachable.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(TargetId), gcdUnreachable.Intent.Target);

        world.Advance(100);
        var (gcdReachable, _) = EvaluateOnce(world, publisher, new BardAiRotationEntry(), new BardControl());
        Assert.Equal(BardActions.Of(BardAction.Stormbite).Key, gcdReachable.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(secondaryId), gcdReachable.Intent.Target);
    }

    [Fact]
    public void AutoWardensPaeanSkipsNativeUnreachableAlliesWithoutStarvingOgcdLane()
    {
        const ulong blockedAllyId = 201UL;
        const ulong reachableAllyId = 202UL;
        var (world, publisher) = CreateReadyWorld();
        world.SetParty([
            new PartyMemberSnapshot(2, blockedAllyId, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(0, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
            new PartyMemberSnapshot(3, reachableAllyId, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(2, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
        ]);
        world.SetStatuses([
            new StatusSnapshot(blockedAllyId, 999, TargetId, 15_000, 1) { CanDispel = true },
            new StatusSnapshot(reachableAllyId, 999, TargetId, 15_000, 1) { CanDispel = true },
        ]);
        var wardensKey = BardActions.Of(BardAction.WardensPaean).Key;
        Func<ActionCatalogKey, ulong, bool?> nativeReachability = (key, targetId) =>
            key == wardensKey && targetId == blockedAllyId ? false : null;

        // 首位队友几何距离合法但原生射程/视线不可达：跳过并驱散后续可达队友。
        var entry = new BardAiRotationEntry();
        var (_, ogcd) = EvaluateWithSpy(world, publisher, entry, new BardControl(), nativeReachability);
        Assert.Equal(wardensKey, ogcd.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(reachableAllyId), ogcd.Intent.Target);

        // 没有其他可达目标时不得回退自身空放，也不得持续抢占战歌与输出 oGCD。
        world.Advance(100);
        world.SetParty([
            new PartyMemberSnapshot(2, blockedAllyId, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(0, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
        ]);
        world.SetStatuses([
            new StatusSnapshot(blockedAllyId, 999, TargetId, 15_000, 1) { CanDispel = true },
        ]);
        var (_, fallback) = EvaluateWithSpy(
            world, publisher, new BardAiRotationEntry(), new BardControl(), nativeReachability);
        Assert.Equal(ResolverOutcome.Execute, fallback.Outcome);
        Assert.NotEqual(wardensKey, fallback.Intent.ActionKey);
    }

    [Fact]
    public void SavesBurstAndDotsOnDyingDungeonTrashButCastsNormallyOnBossOrDummy()
    {
        // 1. 4 人本残血小怪（20% 血量）：保留 120s 猛者/战声/光明神与新补 DoT。
        var (worldTrash, pubTrash) = CreateReadyWorld();
        worldTrash.SetEncounter(worldTrash.Encounter with { IsDungeon = true, InBossBattle = false, InCombat = true, CombatElapsedMs = 10_000 });
        worldTrash.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, true, 20_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = false }, "Trash"),
        ]);
        worldTrash.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var (gcdTrash, ogcdTrash) = EvaluateOnce(worldTrash, pubTrash, new BardAiRotationEntry(), new BardControl());
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcdTrash.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcdTrash.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.BattleVoice).Key, ogcdTrash.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.RadiantFinale).Key, ogcdTrash.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.Barrage).Key, ogcdTrash.Intent.ActionKey);

        // 2. 4 人本 4+ 群怪：DotMaintenance 跳过新铺 DoT，直接交百首龙牙箭群攻。
        var (worldPack, pubPack) = CreateReadyWorld();
        worldPack.SetEncounter(worldPack.Encounter with { IsDungeon = true, InBossBattle = false, InCombat = true, CombatElapsedMs = 10_000 });
        worldPack.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = false }, "Trash1"),
            new(new EntitySnapshot(TargetId + 1, 2, CombatEntityCategory.Hostile, new Vector3(1, 0, 6), 0.5f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = false }, "Trash2"),
            new(new EntitySnapshot(TargetId + 2, 3, CombatEntityCategory.Hostile, new Vector3(-1, 0, 6), 0.5f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = false }, "Trash3"),
            new(new EntitySnapshot(TargetId + 3, 4, CombatEntityCategory.Hostile, new Vector3(0, 0, 7), 0.5f, 0,
                false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = false }, "Trash4"),
        ]);
        var (gcdPack, _) = EvaluateOnce(worldPack, pubPack, new BardAiRotationEntry(), new BardControl());
        Assert.Equal(BardActions.Of(BardAction.Ladonsbite).Key, gcdPack.Intent.ActionKey);

        // 3. Boss 战同样 20% 血量：正常施放狂风蚀箭与猛者强击。
        var (worldBoss, pubBoss) = CreateReadyWorld();
        worldBoss.SetEncounter(worldBoss.Encounter with { IsDungeon = true, InBossBattle = true, InCombat = true, CombatElapsedMs = 10_000 });
        worldBoss.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, true, 20_000, 100_000, 0, 0, null, IsDummy: false) { IsBoss = true }, "Boss"),
        ]);
        worldBoss.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var (gcdBoss, ogcdBoss) = EvaluateOnce(worldBoss, pubBoss, new BardAiRotationEntry(), new BardControl());
        Assert.Equal(BardActions.Of(BardAction.Stormbite).Key, gcdBoss.Intent.ActionKey);
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcdBoss.Intent.ActionKey);
    }

    [Fact]
    public void SpendsHawksEyeWithRefulgentArrowBeforeLadonsbiteOnTwoSpreadTargets()
    {
        const ulong secondId = 11;
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "DummyA"),
            new(new EntitySnapshot(secondId, 2, CombatEntityCategory.Hostile, new Vector3(0, 0, 11), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "DummyB"),
        ]);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(secondId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(secondId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.HawksEye, PlayerId, 15_000, 1),
        ]);

        var (gcd, _) = EvaluateOnce(world, publisher, new BardAiRotationEntry(), new BardControl());
        Assert.Equal(BardActions.Of(BardAction.RefulgentArrow).Key, gcd.Intent.ActionKey);
    }

    [Fact]
    public void BarragePendingGuardHoldsBurstShotAndLadonsbiteUntilBarrageStatusLands()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var barrageDef = BardActions.Of(BardAction.Barrage);

        ResolverResult gcdDecision = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var pendingFrame = frame with
            {
                ExecutionWindow = OpenWindow(),
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(
                        1, new(1, 1), null, barrageDef.Key, barrageDef.CanonicalId,
                        PlayerId, PlayerId, null, frame.Header.SampledAtMs - 200,
                        ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            gcdDecision = entry.ResolveGcd(pendingFrame, null, control);
        }));

        Assert.NotEqual(BardActions.Of(BardAction.BurstShot).Key, gcdDecision.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.Ladonsbite).Key, gcdDecision.Intent.ActionKey);
    }

    [Fact]
    public void WorldHintsDowntimeTriggersApexDumpAndSkipsBarrageWithoutTimeline()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 15_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 15_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 15_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 25_000, 0, 85,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        ResolverResult gcd = ResolverResult.NoDecision;
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 },
            };
            gcd = entry.ResolveGcd(hintFrame, null, control);
            ogcd = entry.ResolveOgcd(hintFrame, null, control);
        }));

        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcd.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.Barrage).Key, ogcd.Intent.ActionKey);
    }

    [Fact]
    public void ShiftedBurstSongResyncDoesNotCutWanderersMinuetEarly()
    {
        // 首轮放浪神于 1s 锚定后，次轮因长停手延迟 10s 于 131s 重起；应重锚至 131s，在 164s（仅唱 33s）时不提前切歌。
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 1_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 44_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(119_000);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 120_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.None, 0, 0, 0,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(11_000);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 131_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 44_500, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(33_000);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 164_000 });
        world.PutOnRecast(BardActions.Of(BardAction.RagingStrikes).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.BattleVoice).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.RadiantFinale).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.Barrage).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.EmpyrealArrow).CanonicalId, 1_000);
        world.PutOnRecast(BardActions.Of(BardAction.Sidewinder).CanonicalId, 1_000);
        world.PutOnRecast(BardActions.Of(BardAction.HeartbreakShot).CanonicalId, 1_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 11_500, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var (_, ogcd) = EvaluateOnce(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.MagesBallad).Key, ogcd.Intent.ActionKey);
    }

    [Fact]
    public void LatePaeonIgnoresStaleCycleAnchorButHonorsExplicitCut()
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 45_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(120_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 29_000, 4, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        world.PutOnRecast(BardActionIds.ArmysPaeon, 16_000);
        world.PutOnRecast(BardActionIds.RagingStrikes, 30_000);
        var minuet = BardActions.Of(BardAction.WanderersMinuet).Key;
        Assert.NotEqual(minuet, EvaluateOnce(world, publisher, entry, control).Ogcd.Intent.ActionKey);

        control.RequestSongCut(BardSong.WanderersMinuet, BardSong.ArmysPaeon, 2_000, world.MonotonicTimeMs);
        world.Advance(100);
        Assert.Equal(minuet, EvaluateOnce(world, publisher, entry, control).Ogcd.Intent.ActionKey);
    }

    [Theory]
    [InlineData(88_500, false, false)]
    [InlineData(85_500, false, true)]
    [InlineData(88_500, true, true)]
    public void MinuetChecksPaeonCoverageBeforeAnEarlyBalladCut(int paeonStartMs, bool custom, bool shouldCut)
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        if (custom)
            control.SetSongDurations(40_000, 45_000, 35_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 45_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(paeonStartMs);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 45_000, 4, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        world.PutOnRecast(BardActionIds.ArmysPaeon, 0);
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(122_500 - paeonStartMs);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 45_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        _ = EvaluateOnce(world, publisher, entry, control);

        world.Advance(40_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 5_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        var ballad = BardActions.Of(BardAction.MagesBallad).Key;
        var decision = EvaluateOnce(world, publisher, entry, control).Ogcd;
        if (shouldCut)
        {
            Assert.Equal(ballad, decision.Intent.ActionKey);
            return;
        }
        Assert.NotEqual(ballad, decision.Intent.ActionKey);

        world.Advance(3_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 2_000, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        Assert.Equal(ballad, EvaluateOnce(world, publisher, entry, control).Ogcd.Intent.ActionKey);
    }

    [Theory]
    [InlineData(10_000, 0, 1_600, 0, 0, 800)]
    [InlineData(8_800, 800, 1_600, 0, 0, 800)]
    [InlineData(8_680, 0, 1_460, 80, 100, 680)]
    public void StrictMinuetUsesAShortAllowedBurstWindowBeforeLatePaeonCanFinish(
        int windowMs, int ragingCooldownMs, int gcdRemainingMs, int latencyMs, int safetyMs, int elapsedMs)
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        entry.Timeline.Refresh(new StaticTimeline(new TimelineSchedule(
            300_000, [], [], [], [new TimelineBurstWindow(120_000, 120_000 + windowMs, TimelineBurstMode.Allowed)])));
        var control = new BardControl();
        control.SetBurstMode(BardBurstMode.StrictWm);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 120_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 29_000, 4, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        world.PutOnRecast(BardActionIds.ArmysPaeon, 16_000);

        if (ragingCooldownMs > 0)
            world.PutOnRecast(BardActionIds.RagingStrikes, 120_000 - ragingCooldownMs);

        var window = OpenWindow() with
        {
            GcdRemainingMs = gcdRemainingMs, CanSubmitGcd = false,
            EstimatedLatencyMs = latencyMs, SafetyMarginMs = safetyMs,
        };
        var cut = EvaluateOnce(world, publisher, entry, control, window).Ogcd;
        Assert.Equal(BardActions.Of(BardAction.WanderersMinuet).Key, cut.Intent.ActionKey);

        world.Advance(elapsedMs);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 120_000 + elapsedMs });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 45_000 - elapsedMs, 0, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        var second = window with
        {
            GcdRemainingMs = gcdRemainingMs - elapsedMs, ConfirmedWeaveCount = 1,
            WeavesThatFit = 1, RemainingWeaveCapacity = 1,
        };
        var burst = EvaluateOnce(world, publisher, entry, control, second).Ogcd;
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, burst.Intent.ActionKey);
    }

    [Theory]
    [InlineData(BardBurstMode.Standard, 10_000, 0, 2)]
    [InlineData(BardBurstMode.StrictWm, 0, 0, 2)]
    [InlineData(BardBurstMode.StrictWm, 7_999, 0, 2)]
    [InlineData(BardBurstMode.StrictWm, 8_000, 0, 2)]
    [InlineData(BardBurstMode.StrictWm, 8_679, 0, 2, 1_460, 80, 100)]
    [InlineData(BardBurstMode.StrictWm, 8_680, 0, 2, 1_459, 80, 100)]
    [InlineData(BardBurstMode.StrictWm, 8_799, 800, 2)]
    [InlineData(BardBurstMode.StrictWm, 10_000, 1_100, 2)]
    [InlineData(BardBurstMode.StrictWm, 10_000, 2_900, 2)]
    [InlineData(BardBurstMode.StrictWm, 10_000, 0, 1)]
    [InlineData(BardBurstMode.StrictWm, 35_000, 0, 2)]
    public void LatePaeonWaitsOutsideAnUrgentStrictMinuetWindow(
        BardBurstMode mode, int windowMs, int ragingCooldownMs, int weaves,
        int gcdRemainingMs = 1_600, int latencyMs = 0, int safetyMs = 0)
    {
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var entry = new BardAiRotationEntry();
        if (windowMs > 0)
            entry.Timeline.Refresh(new StaticTimeline(new TimelineSchedule(
                300_000, [], [], [], [new TimelineBurstWindow(120_000, 120_000 + windowMs, TimelineBurstMode.Allowed)])));
        var control = new BardControl();
        control.SetBurstMode(mode);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 120_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 29_000, 4, 20,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
        world.PutOnRecast(BardActionIds.ArmysPaeon, 16_000);

        if (ragingCooldownMs > 0)
            world.PutOnRecast(BardActionIds.RagingStrikes, 120_000 - ragingCooldownMs);

        var window = OpenWindow() with
        {
            GcdRemainingMs = gcdRemainingMs, RemainingWeaveCapacity = weaves, CanSubmitGcd = false,
            EstimatedLatencyMs = latencyMs, SafetyMarginMs = safetyMs,
        };
        var ogcd = EvaluateOnce(world, publisher, entry, control, window).Ogcd;
        Assert.NotEqual(BardActions.Of(BardAction.WanderersMinuet).Key, ogcd.Intent.ActionKey);
        if (mode == BardBurstMode.Standard)
            Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcd.Intent.ActionKey);
    }

    [Fact]
    public void FightEndWithinThreeSecondsSkipsZeroPotencySongCutAndFourTargetsSkipsFreshDots()
    {
        // 1. 终战剩余 <= 3s 时跳过 0 威力切歌，避免抢占收尾能力技插槽。
        var (world, publisher) = CreateReadyWorldWithActiveDots();
        var timeline = new StaticTimeline(new TimelineSchedule(100_000, [], [], [], []));
        var entry = new BardAiRotationEntry();
        entry.Timeline.Refresh(timeline);
        var control = new BardControl();

        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 97_500 });
        world.PutOnRecast(BardActions.Of(BardAction.RagingStrikes).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.BattleVoice).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.RadiantFinale).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.Barrage).CanonicalId, 30_000);
        world.PutOnRecast(BardActions.Of(BardAction.EmpyrealArrow).CanonicalId, 1_000);
        world.PutOnRecast(BardActions.Of(BardAction.HeartbreakShot).CanonicalId, 1_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 1_500, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var (_, ogcd) = EvaluateOnce(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.Sidewinder).Key, ogcd.Intent.ActionKey);

        // 2. 非迷宫 4 目标波次不新挂双毒，直接打群体填充连珠箭。
        var (aoeWorld, aoePublisher) = CreateReadyWorld();
        aoeWorld.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Add1"),
            new(new EntitySnapshot(TargetId + 1, 2, CombatEntityCategory.Hostile, new Vector3(1, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Add2"),
            new(new EntitySnapshot(TargetId + 2, 3, CombatEntityCategory.Hostile, new Vector3(-1, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Add3"),
            new(new EntitySnapshot(TargetId + 3, 4, CombatEntityCategory.Hostile, new Vector3(0, 0, 4), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Add4"),
        ]);
        aoeWorld.SetStatuses([]);
        var aoeEntry = new BardAiRotationEntry();
        var (aoeGcd, _) = EvaluateOnce(aoeWorld, aoePublisher, aoeEntry, control);
        Assert.Equal(BardActions.Of(BardAction.Ladonsbite).Key, aoeGcd.Intent.ActionKey);
    }

    private static (ResolverResult Gcd, ResolverResult Ogcd) EvaluateWithSpy(
        SimulatedCombatWorld world,
        CombatFramePublisher publisher,
        BardAiRotationEntry entry,
        BardControl control,
        Func<ActionCatalogKey, ulong, bool?> reachability)
    {
        ResolverResult gcd = ResolverResult.NoDecision;
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var spy = new ReachabilitySpyFrame(frame with { ExecutionWindow = OpenWindow() }, reachability);
            gcd = entry.ResolveGcd(spy, null, control);
            ogcd = entry.ResolveOgcd(spy, null, control);
        }));
        return (gcd, ogcd);
    }

    private sealed class ReachabilitySpyFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
    {
        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => inner.Statuses;
        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => reachability(action, targetObjectId);
        public EncounterSnapshot Encounter => inner.Encounter;
        public ExecutionWindow ExecutionWindow => inner.ExecutionWindow;
        public CombatEventBatch Events => inner.Events;
        public ExecutionHistory ExecutionHistory => inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => inner.TargetMemory;
        public ActionStateIndex ActionIndex => inner.ActionIndex;
        public StatusIndex StatusIndex => inner.StatusIndex;
        public EntityIndex EntityIndex => inner.EntityIndex;
        public EnemyListSnapshot EnemyList => inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => inner.AoeTargeting;
        public bool AutoMitigationEnabled => inner.AutoMitigationEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
    }

    private static (SimulatedCombatWorld World, CombatFramePublisher Publisher) CreateReadyWorldWithActiveDots()
    {
        var (world, publisher) = CreateReadyWorld();
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        return (world, publisher);
    }

    private static (SimulatedCombatWorld World, CombatFramePublisher Publisher) CreateReadyWorld()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(TargetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, TargetId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Boss"),
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        return (world, publisher);
    }

    private static (ResolverResult Gcd, ResolverResult Ogcd) EvaluateOnce(
        SimulatedCombatWorld world,
        CombatFramePublisher publisher,
        BardAiRotationEntry entry,
        BardControl control,
        ExecutionWindow? window = null)
    {
        ResolverResult gcd = ResolverResult.NoDecision;
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with { ExecutionWindow = window ?? OpenWindow() };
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

    private sealed class StaticTimeline(TimelineSchedule schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }
}

using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 近战六职业（SAM/MNK/RPR/NIN/DRG/VPR）身位协同与全局真北回归测试：
/// 验证 4 步前瞻 <see cref="MeleePositionalPlan"/>（含 4.5y 躲机制不置空）、
/// <see cref="TrueNorthDirectiveMode"/> 暂缓/提前穿插/停手抑制、安全扇区重排以及无机制反馈时的向后兼容。
/// </summary>
public sealed class MeleePositionalCoDesignTests
{
    private const ulong PlayerId = 1;
    private const ulong BossId = 10;

    [Fact]
    public void SamuraiPublishesFourSlotPlanAcrossDodgeAndHonorsDirectivesAndReordering()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("SamuraiAI", "SamuraiAI.dll", planChannel);
        var facts = new DictionaryFactStore();
        var lifecycle = new LifecycleContext(1, default, named: facts);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(Kenki: 50, MeditationStacks: 3, Sen: SamuraiSen.None, Kaeshi: SamuraiKaeshi.None),
        };
        StatusSnapshot[] healthyBuffs =
        [
            new(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 25_000, 1),
            new(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 25_000, 1),
            new(BossId, SamuraiJobFacts.HiganbanaStatus, PlayerId, 45_000, 1),
        ];

        // 1. 4.5y 躲机制且携带阵风连击：前瞻计划不置空，标注 RangeUnconstrainedForecast，Slot[0]=背(月光)，legacy fact 仍为 Rear。
        var dodgeFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 6.0f), // boss at (0,0,0) facing +Z -> player at Front, hitboxDist = 6.0 - 1.0 - 0.5 = 4.5y
            combo: new ComboSnapshot(SamuraiActions.Jinpu.CanonicalId, 20_000),
            statuses: healthyBuffs);
        loaded.Frozen.Update?.Invoke(dodgeFrame, lifecycle);
        Assert.True(planChannel.Current.HasSteps);
        Assert.True(planChannel.Current.RangeUnconstrainedForecast);
        Assert.Equal(JobActionPositional.Rear, planChannel.Current.Primary.RequiredSide);
        Assert.Equal((ushort)50, planChannel.Current.Primary.MissedPotency);
        Assert.True(facts.TryGet("melee.desired_positional", out var dodgeFact));
        Assert.Equal(JobActionPositional.Rear, dodgeFact.Integer);

        // 2. 明镜止水双 buff 健康（含彼岸花已挂）：发布规范化 2 步月光↔花车计划（HasReorderableCombo + BurstWeaveCongested，
        //    计划通道不因反馈翻转主身位以防 60Hz 振荡），而实际 GCD 选招按 RecommendedSide 无损重排为花车。
        StatusSnapshot[] meikyoHealthy =
        [
            .. healthyBuffs,
            new(PlayerId, SamuraiJobFacts.MeikyoShisuiStatus, PlayerId, 15_000, 3),
        ];
        var reorderFlankFeedback = MakeFeedback(
            recommendedSide: JobActionPositional.Flank,
            canReorder: true,
            safeNow: PositionalSectorMask.Flank,
            safeNext: PositionalSectorMask.Flank);
        var meikyoFlankFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f), // Rear sector
            statuses: meikyoHealthy,
            feedback: reorderFlankFeedback);
        loaded.Frozen.Update?.Invoke(meikyoFlankFrame, lifecycle);
        Assert.True(planChannel.Current.HasReorderableCombo);
        Assert.True(planChannel.Current.BurstWeaveCongested);
        Assert.Equal(JobActionPositional.Rear, planChannel.Current.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.Flank, planChannel.Current.GetStep(0).AlternateSide);
        Assert.Equal(JobActionPositional.Flank, planChannel.Current.GetStep(1).RequiredSide);

        var meikyoFlankGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, meikyoFlankFrame);
        Assert.Equal(ResolverOutcome.Execute, meikyoFlankGcd.Outcome);
        Assert.Equal(SamuraiActions.Kasha.Key, meikyoFlankGcd.Intent.ActionKey);

        // 刃风 2 段双 buff 健康时：实际选招按 RecommendedSide=Flank 选士风分支，计划仍发布规范化可重排后续步。
        var branchFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            combo: new ComboSnapshot(SamuraiActions.Hakaze.CanonicalId, 20_000),
            statuses: healthyBuffs,
            feedback: reorderFlankFeedback);
        loaded.Frozen.Update?.Invoke(branchFrame, lifecycle);
        Assert.True(planChannel.Current.HasReorderableCombo);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.Rear, planChannel.Current.GetStep(1).RequiredSide);
        Assert.Equal(JobActionPositional.Flank, planChannel.Current.GetStep(1).AlternateSide);

        var branchGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, branchFrame);
        Assert.Equal(ResolverOutcome.Execute, branchGcd.Outcome);
        Assert.Equal(SamuraiActions.Shifu.Key, branchGcd.Intent.ActionKey);

        // 3. 全局真北指令门控：HoldMechanicsWillArrive / HoldReservedForUpcomingLock / SuppressDowntimeOrOmni 均严格抑制真北。
        ActionCatalogKey[] samBurstOnCd =
        [
            SamuraiActions.Ikishoten.Key, SamuraiActions.MeikyoShisui.Key,
            SamuraiActions.Senei.Key, SamuraiActions.Guren.Key,
            SamuraiActions.Shoha.Key, SamuraiActions.Zanshin.Key,
            SamuraiActions.Potion.Key,
        ];
        foreach (var holdDirective in new[]
        {
            TrueNorthDirectiveMode.HoldMechanicsWillArrive,
            TrueNorthDirectiveMode.HoldReservedForUpcomingLock,
            TrueNorthDirectiveMode.SuppressDowntimeOrOmni,
        })
        {
            var holdFrame = BuildFrame(
                JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
                playerPos: new Vector3(0f, 0f, 2.5f), // Front -> wrong sector for Gekko
                combo: new ComboSnapshot(SamuraiActions.Jinpu.CanonicalId, 20_000),
                statuses: healthyBuffs,
                disabledActions: samBurstOnCd,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 650,
                feedback: MakeFeedback(directive: holdDirective));
            var holdOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame);
            AssertNotAction(holdOgcd, SamuraiActions.TrueNorth.Key);
        }

        // 4. EarlyWeaveNow：爆发拥挤（闪影/照破均就绪且 GCD 剩余 1800ms 尚未进入末段窗）时，抢先穿插真北而不被饿死。
        var earlyWeaveFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            statuses: meikyoHealthy,
            disabledActions: [SamuraiActions.Ikishoten.Key, SamuraiActions.MeikyoShisui.Key, SamuraiActions.Potion.Key],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_800,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow));
        var earlyOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, earlyWeaveFrame);
        Assert.Equal(ResolverOutcome.Execute, earlyOgcd.Outcome);
        Assert.Equal(SamuraiActions.TrueNorth.Key, earlyOgcd.Intent.ActionKey);

        // 5. 明镜在途双插（刚提交 MeikyoShisui，状态 1233 尚未落地）+ 无机制反馈降级：正常末段双插真北。
        var meikyoPendingFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f), // Front
            statuses: healthyBuffs,
            disabledActions: samBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            recentSubmittedAction: (SamuraiActions.MeikyoShisui.Key, 4_800));
        var pendingOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, meikyoPendingFrame);
        Assert.Equal(ResolverOutcome.Execute, pendingOgcd.Outcome);
        Assert.Equal(SamuraiActions.TrueNorth.Key, pendingOgcd.Intent.ActionKey);

        // 6. 停手在即（NextDowntimeInMs = 1000ms）：即使站错身位也不浪费真北。
        var downtimeFrame = BuildFrame(
            JobId.Samurai, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            combo: new ComboSnapshot(SamuraiActions.Jinpu.CanonicalId, 20_000),
            statuses: healthyBuffs,
            disabledActions: samBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            nextDowntimeInMs: 1_000);
        var downtimeOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, downtimeFrame);
        AssertNotAction(downtimeOgcd, SamuraiActions.TrueNorth.Key);

        // 7. OnExit 清空通道。
        loaded.Frozen.Exit?.Invoke(lifecycle);
        Assert.Equal(MeleePositionalPlan.None, planChannel.Current);
    }

    [Fact]
    public void MonkPublishesPlanSupportsSafeCoeurlReorderAndHonorsTrueNorthDirectives()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("MonkAI", "MonkAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var furyOneGauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 1, 0),
        };

        // 1. 盗龙身形：Slot[0]=无身位，Slot[1]=猛豹侧身位（含 AlternateSide=Rear 备选），供机制预站位。
        var raptorFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            statuses: [new(PlayerId, MonkJobFacts.RaptorFormStatus, PlayerId, 20_000, 1)]);
        loaded.Frozen.Update?.Invoke(raptorFrame, lifecycle);
        Assert.True(planChannel.Current.Count >= 2);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.Flank, planChannel.Current.GetStep(1).RequiredSide);
        Assert.Equal(JobActionPositional.Rear, planChannel.Current.GetStep(1).AlternateSide);

        // 2. 猛豹身形 4.5y 躲机制：计划不置空，RangeUnconstrainedForecast=true，Slot[0]=Flank。
        var coeurlDodge = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
            playerPos: new Vector3(0f, 0f, 6.0f),
            statuses: [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)]);
        loaded.Frozen.Update?.Invoke(coeurlDodge, lifecycle);
        Assert.True(planChannel.Current.RangeUnconstrainedForecast);
        Assert.Equal(JobActionPositional.Flank, planChannel.Current.Primary.RequiredSide);

        // 3. 1 层猛豹功力且机制反馈推荐安全背面：重排为破碎拳（背）避免侧面封锁。
        var reorderRearFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            statuses: [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)],
            disabledActions: [MonkActions.MasterfulBlitz.Key, MonkActions.FiresReply.Key, MonkActions.WindsReply.Key, MonkActions.SixSidedStar.Key],
            feedback: MakeFeedback(recommendedSide: JobActionPositional.Rear, canReorder: true, safeNow: PositionalSectorMask.Rear, safeNext: PositionalSectorMask.Rear));
        var reorderGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, reorderRearFrame);
        Assert.Equal(ResolverOutcome.Execute, reorderGcd.Outcome);
        Assert.Equal(MonkActions.Demolish.Key, reorderGcd.Intent.ActionKey);

        // 4. TrueNorthDirective：HoldMechanicsWillArrive 抑制真北，EarlyWeaveNow 在 1800ms 提前穿插真北。
        ActionCatalogKey[] mnkBurstOnCd =
        [
            MonkActions.Brotherhood.Key, MonkActions.RiddleOfFire.Key,
            MonkActions.RiddleOfWind.Key, MonkActions.PerfectBalance.Key,
            MonkActions.Potion.Key,
        ];
        var holdFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
            playerPos: new Vector3(0f, 0f, 2.5f), // Front -> wrong sector for SnapPunch
            statuses: [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)],
            disabledActions: mnkBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.HoldMechanicsWillArrive));
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame), MonkActions.TrueNorth.Key);

        var earlyFrame = BuildFrame(
            JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            statuses: [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)],
            disabledActions: mnkBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_800,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow));
        var earlyOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, earlyFrame);
        Assert.Equal(ResolverOutcome.Execute, earlyOgcd.Outcome);
        Assert.Equal(MonkActions.TrueNorth.Key, earlyOgcd.Intent.ActionKey);
    }

    [Fact]
    public void ReaperPublishesTwoStepPlanReordersOnRecommendedSideAndHonorsDirectives()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("ReaperAI", "ReaperAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var gauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
        {
            Reaper = new ReaperGauge(0, 0, 0, 0, 0),
        };
        StatusSnapshot[] execStatuses =
        [
            new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
            new(PlayerId, ReaperJobFacts.ExecutionerStatus, PlayerId, 20_000, 2),
        ];

        // 1. 4.5y 躲机制持有 2 层无强化处刑人：发布 2 步对立身位（附无损 AlternateSide）且 RangeUnconstrainedForecast=true。
        var dodgeFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 6.0f),
            statuses: execStatuses);
        loaded.Frozen.Update?.Invoke(dodgeFrame, lifecycle);
        Assert.True(planChannel.Current.RangeUnconstrainedForecast);
        Assert.True(planChannel.Current.HasReorderableCombo);
        Assert.True(planChannel.Current.Count >= 2);
        Assert.Equal(JobActionPositional.OppositePositionalSide(planChannel.Current.GetStep(0).RequiredSide), planChannel.Current.GetStep(1).RequiredSide);

        // 2. 玩家位于背面，但机制反馈推荐安全侧面（如背面半场刀）：自动选处刑人绞决（侧）而非处刑人缢杀（背）。
        var safeFlankFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, -2.5f), // Rear
            statuses: execStatuses,
            feedback: MakeFeedback(recommendedSide: JobActionPositional.Flank, canReorder: true, safeNow: PositionalSectorMask.Flank, safeNext: PositionalSectorMask.Flank));
        var flankGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, safeFlankFrame);
        Assert.Equal(ResolverOutcome.Execute, flankGcd.Outcome);
        Assert.Equal(ReaperActions.ExecutionersGibbet.Key, flankGcd.Intent.ActionKey);

        // 3. 灵魂 50 未开妖异之镰：Slot[0]=无身位，Slot[1]=即将到来的背/侧身位预站位。
        var soul50Gauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
        {
            Reaper = new ReaperGauge(50, 0, 0, 0, 0),
        };
        var prePosFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, soul50Gauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            statuses: [new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1), new(PlayerId, ReaperJobFacts.EnhancedGallowsStatus, PlayerId, 25_000, 1)]);
        loaded.Frozen.Update?.Invoke(prePosFrame, lifecycle);
        Assert.True(planChannel.Current.Count >= 2);
        Assert.Equal(JobActionPositional.None, planChannel.Current.GetStep(0).RequiredSide);
        Assert.Equal(JobActionPositional.Rear, planChannel.Current.GetStep(1).RequiredSide);

        // 4. HoldReservedForUpcomingLock 抑制真北；EarlyWeaveNow 在 1800ms 提前穿插真北。
        ActionCatalogKey[] rprBurstOnCd = [ReaperActions.ArcaneCircle.Key, ReaperActions.Potion.Key, ReaperActions.Gluttony.Key, ReaperActions.BloodStalk.Key];
        var holdFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f), // Front
            statuses: execStatuses,
            disabledActions: rprBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.HoldReservedForUpcomingLock));
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame), ReaperActions.TrueNorth.Key);

        var earlyFrame = BuildFrame(
            JobId.Reaper, loaded.Frozen.ActionCatalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            statuses: execStatuses,
            disabledActions: rprBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_800,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow));
        var earlyOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, earlyFrame);
        Assert.Equal(ResolverOutcome.Execute, earlyOgcd.Outcome);
        Assert.Equal(ReaperActions.TrueNorth.Key, earlyOgcd.Intent.ActionKey);
    }

    [Fact]
    public void NinjaPublishesPlanReordersMidBandKazematoiAndHonorsDirectives()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("NinjaAI", "NinjaAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var midKazematoiGauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
        {
            Ninja = new NinjaGauge(Ninki: 20, Kazematoi: 2),
        };
        ActionCatalogKey[] ninBurstOnCd =
        [
            NinjaActions.Ten.Key, NinjaActions.Chi.Key, NinjaActions.Jin.Key,
            NinjaActions.Ninjutsu.Key, NinjaActions.Mug.Key, NinjaActions.TrickAttack.Key,
            NinjaActions.Kassatsu.Key, NinjaActions.TenChiJin.Key, NinjaActions.Bunshin.Key,
            NinjaActions.Assassinate.Key, NinjaActions.Meisui.Key, NinjaActions.Potion.Key,
        ];

        // 1. 4.5y 躲机制且携带绝风连击 + 风缠 2 层：发布计划不置空，HasReorderableCombo=true。
        var dodgeFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, midKazematoiGauge,
            playerPos: new Vector3(0f, 0f, 6.0f),
            combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
            disabledActions: ninBurstOnCd);
        loaded.Frozen.Update?.Invoke(dodgeFrame, lifecycle);
        Assert.True(planChannel.Current.RangeUnconstrainedForecast);
        Assert.True(planChannel.Current.HasReorderableCombo);
        Assert.True(planChannel.Current.Primary.HasAlternate);

        // 2. 风缠 2 层非爆发通常打强甲破点突（侧），机制反馈推荐安全背面时无损改打旋风刃（背）。
        var reorderRearFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, midKazematoiGauge,
            playerPos: new Vector3(0f, 0f, -2.5f),
            combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
            disabledActions: ninBurstOnCd,
            feedback: MakeFeedback(recommendedSide: JobActionPositional.Rear, canReorder: true, safeNow: PositionalSectorMask.Rear, safeNext: PositionalSectorMask.Rear));
        var rearGcd = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, reorderRearFrame);
        Assert.Equal(ResolverOutcome.Execute, rearGcd.Outcome);
        Assert.Equal(NinjaActions.AeolianEdge.Key, rearGcd.Intent.ActionKey);

        // 3. HoldMechanicsWillArrive 抑制真北；EarlyWeaveNow 在 1800ms 提前穿插真北。
        var holdFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, midKazematoiGauge,
            playerPos: new Vector3(0f, 0f, 2.5f), // Front
            combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
            disabledActions: ninBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.HoldMechanicsWillArrive));
        AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, holdFrame), NinjaActions.TrueNorth.Key);

        var earlyFrame = BuildFrame(
            JobId.Ninja, loaded.Frozen.ActionCatalog, midKazematoiGauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
            disabledActions: ninBurstOnCd,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_800,
            feedback: MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow));
        var earlyOgcd = EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, earlyFrame);
        Assert.Equal(ResolverOutcome.Execute, earlyOgcd.Outcome);
        Assert.Equal(NinjaActions.TrueNorth.Key, earlyOgcd.Intent.ActionKey);
    }

    [Fact]
    public void DragoonAndViperPublishFourSlotPlansAcrossDodgeAndViperReordersCoils()
    {
        // 1. 龙骑士：开膛枪/螺旋刺后 4.5y 躲机制 -> Slot[0]=背(樱花), Slot[1]=背(山境)；贯通刺后 -> Slot[0]=无(苍穹刺), Slot[1]=侧(龙牙龙爪)。
        var drgChannel = new StubPositionalPlanChannel();
        using (var drg = LoadAcr("DragoonAI", "DragoonAI.dll", drgChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            drg.Frozen.Enter?.Invoke(lifecycle);
            var drgGauge = new JobGaugePayload(JobGaugeKind.Dragoon, 1, null)
            {
                Dragoon = new DragoonGauge(0, 0, false, 0),
            };

            var drgDodge = BuildFrame(
                JobId.Dragoon, drg.Frozen.ActionCatalog, drgGauge,
                playerPos: new Vector3(0f, 0f, 6.0f),
                combo: new ComboSnapshot(DragoonJobFacts.SpiralBlowId, 20_000));
            drg.Frozen.Update?.Invoke(drgDodge, lifecycle);
            Assert.True(drgChannel.Current.RangeUnconstrainedForecast);
            Assert.Equal(JobActionPositional.Rear, drgChannel.Current.GetStep(0).RequiredSide);
            Assert.Equal(JobActionPositional.Rear, drgChannel.Current.GetStep(1).RequiredSide);
            Assert.Equal((ushort)40, drgChannel.Current.GetStep(0).MissedPotency);

            var drgVorpal = BuildFrame(
                JobId.Dragoon, drg.Frozen.ActionCatalog, drgGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                combo: new ComboSnapshot(DragoonJobFacts.LanceBarrageId, 20_000));
            drg.Frozen.Update?.Invoke(drgVorpal, lifecycle);
            Assert.Equal(JobActionPositional.None, drgChannel.Current.GetStep(0).RequiredSide);
            Assert.Equal(JobActionPositional.Flank, drgChannel.Current.GetStep(1).RequiredSide);
        }

        // 2. 蝰蛇剑士：Dreadwinder 双 buff 健康 4.5y 躲机制 -> 2 步对立盘蛇计划（HasReorderableCombo），按 RecommendedSide=Flank 优先猛袭盘蛇。
        var vprChannel = new StubPositionalPlanChannel();
        using (var vpr = LoadAcr("ViperAI", "ViperAI.dll", vprChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            vpr.Frozen.Enter?.Invoke(lifecycle);
            var vprGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None),
            };
            StatusSnapshot[] vprHealthyBuffs =
            [
                new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 25_000, 1),
                new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 25_000, 1),
            ];

            var vprDodge = BuildFrame(
                JobId.Viper, vpr.Frozen.ActionCatalog, vprGauge,
                playerPos: new Vector3(0f, 0f, 6.0f),
                statuses: vprHealthyBuffs);
            vpr.Frozen.Update?.Invoke(vprDodge, lifecycle);
            Assert.True(vprChannel.Current.RangeUnconstrainedForecast);
            Assert.True(vprChannel.Current.HasReorderableCombo);
            Assert.Equal(JobActionPositional.Rear, vprChannel.Current.GetStep(0).RequiredSide);
            Assert.Equal(JobActionPositional.Flank, vprChannel.Current.GetStep(0).AlternateSide);
            Assert.Equal(JobActionPositional.Flank, vprChannel.Current.GetStep(1).RequiredSide);

            var vprFlankReorder = BuildFrame(
                JobId.Viper, vpr.Frozen.ActionCatalog, vprGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses: vprHealthyBuffs,
                feedback: MakeFeedback(recommendedSide: JobActionPositional.Flank, canReorder: true, safeNow: PositionalSectorMask.Flank, safeNext: PositionalSectorMask.Flank));
            var vprGcd = EvaluateLane(vpr.Frozen, ResolverLane.Gcd, vprFlankReorder);
            Assert.Equal(ResolverOutcome.Execute, vprGcd.Outcome);
            Assert.Equal(ViperActions.HuntersCoil.Key, vprGcd.Intent.ActionKey);
        }
    }

    [Fact]
    public void PlanPublisherHandlesNullHostAndLazyChannelResolutionSafely()
    {
        // 空宿主不抛异常，零副作用。
        var nullPublisher = new MeleePositionalPlanPublisher((ICombatRoutineHostAbilities?)null);
        var samplePlan = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, 500, 50, 1_000);
        nullPublisher.Publish(in samplePlan);
        nullPublisher.Clear();

        // 延迟注入宿主通道后正常发布与清空。
        var channel = new StubPositionalPlanChannel();
        ICombatRoutineHostAbilities? lateHost = null;
        var lazyPublisher = new MeleePositionalPlanPublisher(() => lateHost);
        lazyPublisher.Publish(in samplePlan);
        Assert.Equal(MeleePositionalPlan.None, channel.Current);

        lateHost = new StubHostAbilities(channel);
        lazyPublisher.Publish(in samplePlan);
        Assert.Equal(samplePlan, channel.Current);

        lazyPublisher.Clear();
        Assert.Equal(MeleePositionalPlan.None, channel.Current);
    }

    [Fact]
    public void ClosedLoopMultiTickMonkSafeReorderAndRecoveryDoesNotOscillateOrBurnTrueNorth()
    {
        var planChannel = new StubPositionalPlanChannel();
        using var loaded = LoadAcr("MonkAI", "MonkAI.dll", planChannel);
        var lifecycle = new LifecycleContext(1, default);
        loaded.Frozen.Enter?.Invoke(lifecycle);

        var furyOneGauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 1, 0),
        };
        StatusSnapshot[] coeurlStatus = [new(PlayerId, MonkJobFacts.CoeurlFormStatus, PlayerId, 20_000, 1)];
        ActionCatalogKey[] mnkDisabled =
        [
            MonkActions.MasterfulBlitz.Key, MonkActions.FiresReply.Key, MonkActions.WindsReply.Key,
            MonkActions.SixSidedStar.Key, MonkActions.Brotherhood.Key, MonkActions.RiddleOfFire.Key,
            MonkActions.RiddleOfWind.Key, MonkActions.PerfectBalance.Key, MonkActions.Potion.Key,
        ];

        // 阶段 1（6 帧连续闭环）：侧面被危险区封锁、玩家站背面 -> 计划恒定规范化 (Flank, Alt=Rear, Pen=40)，
        // 规划器每帧稳定输出 CanReorderSafely=true & RecommendedSide=Rear，GCD 每帧稳定打破碎拳，oGCD 零真北消耗。
        MeleePositionalFeedback feedback = default;
        for (var tick = 0; tick < 6; tick++)
        {
            var nowMs = 5_000L + tick * 50L;
            var gcdFrame = BuildFrame(
                JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
                playerPos: new Vector3(0f, 0f, -2.5f), // Rear
                sampledAtMs: nowMs,
                statuses: coeurlStatus,
                disabledActions: mnkDisabled,
                canSubmitGcd: true,
                canSubmitOgcd: false,
                gcdRemainingMs: 0,
                feedback: feedback);
            loaded.Frozen.Update?.Invoke(gcdFrame, lifecycle);

            var plan = planChannel.Current;
            Assert.Equal(JobActionPositional.Flank, plan.Primary.RequiredSide);
            Assert.Equal(JobActionPositional.Rear, plan.Primary.AlternateSide);
            Assert.Equal((ushort)40, plan.Primary.AlternatePenaltyPotency);

            feedback = EvaluatePlanner(
                in plan,
                nowMs: nowMs,
                playerSide: JobActionPositional.Rear,
                safeNow: PositionalSectorMask.Rear,
                safeNext: PositionalSectorMask.Rear,
                timeToReachRequiredMs: -1,
                timeToReachAlternateMs: 0,
                gcdRemainingMs: 650);

            Assert.True(feedback.CanReorderSafely);
            Assert.Equal(JobActionPositional.Rear, feedback.RecommendedSide);
            Assert.Equal(JobActionPositional.Rear, feedback.EffectiveDesiredSide);
            Assert.Equal(TrueNorthDirectiveMode.None, feedback.TrueNorthDirective);

            // 以最新反馈复查本帧 GCD 与末段 oGCD：零 60Hz 震荡、零真北浪费。
            var gcdWithFeedback = gcdFrame with { WorldHints = gcdFrame.WorldHints with { IsAvailable = true, MeleePositional = feedback } };
            var gcdResult = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, gcdWithFeedback);
            Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
            Assert.Equal(MonkActions.Demolish.Key, gcdResult.Intent.ActionKey);

            var ogcdFrame = BuildFrame(
                JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
                playerPos: new Vector3(0f, 0f, -2.5f), // Rear（与规范主身位 Flank 不同，但已安全重排至 Rear）
                sampledAtMs: nowMs + 16L,
                statuses: coeurlStatus,
                disabledActions: mnkDisabled,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 650,
                feedback: feedback);
            AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, ogcdFrame), MonkActions.TrueNorth.Key);
        }

        // 阶段 2（侧面危险解除，玩家回到侧面）：规划器立即取消 CanReorderSafely，GCD 立刻恢复崩拳（侧），仍零真北消耗。
        for (var tick = 0; tick < 3; tick++)
        {
            var nowMs = 5_500L + tick * 50L;
            var recoveryFrame = BuildFrame(
                JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
                playerPos: new Vector3(2.5f, 0f, 0f), // Flank
                sampledAtMs: nowMs,
                statuses: coeurlStatus,
                disabledActions: mnkDisabled,
                canSubmitGcd: true,
                canSubmitOgcd: false,
                gcdRemainingMs: 0,
                feedback: feedback);
            loaded.Frozen.Update?.Invoke(recoveryFrame, lifecycle);

            var plan = planChannel.Current;
            Assert.Equal(JobActionPositional.Flank, plan.Primary.RequiredSide);
            Assert.Equal(JobActionPositional.Rear, plan.Primary.AlternateSide);

            feedback = EvaluatePlanner(
                in plan,
                nowMs: nowMs,
                playerSide: JobActionPositional.Flank,
                safeNow: PositionalSectorMask.All,
                safeNext: PositionalSectorMask.All,
                timeToReachRequiredMs: 0,
                timeToReachAlternateMs: 600,
                gcdRemainingMs: 650);

            Assert.False(feedback.CanReorderSafely);
            Assert.Equal(JobActionPositional.Flank, feedback.EffectiveDesiredSide);

            var gcdAfterClear = recoveryFrame with { WorldHints = recoveryFrame.WorldHints with { IsAvailable = true, MeleePositional = feedback } };
            var gcdResult = EvaluateLane(loaded.Frozen, ResolverLane.Gcd, gcdAfterClear);
            Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
            Assert.Equal(MonkActions.SnapPunch.Key, gcdResult.Intent.ActionKey);

            var ogcdAfterClear = BuildFrame(
                JobId.Monk, loaded.Frozen.ActionCatalog, furyOneGauge,
                playerPos: new Vector3(2.5f, 0f, 0f),
                sampledAtMs: nowMs + 16L,
                statuses: coeurlStatus,
                disabledActions: mnkDisabled,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 650,
                feedback: feedback);
            AssertNotAction(EvaluateLane(loaded.Frozen, ResolverLane.Ogcd, ogcdAfterClear), MonkActions.TrueNorth.Key);
        }
    }

    [Fact]
    public void ClosedLoopMultiTickZeroLossReordersStayStableAndSkipTrueNorthAcrossJobs()
    {
        // 1. 武士（明镜双 buff 健康，背/侧均安全，玩家站侧）：连续 6 帧零振荡稳定打花车且零真北消耗。
        var samChannel = new StubPositionalPlanChannel();
        using (var sam = LoadAcr("SamuraiAI", "SamuraiAI.dll", samChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            sam.Frozen.Enter?.Invoke(lifecycle);
            var samGauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(Kenki: 50, MeditationStacks: 0, Sen: SamuraiSen.None, Kaeshi: SamuraiKaeshi.None),
            };
            StatusSnapshot[] samStatuses =
            [
                new(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 25_000, 1),
                new(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 25_000, 1),
                new(BossId, SamuraiJobFacts.HiganbanaStatus, PlayerId, 45_000, 1),
                new(PlayerId, SamuraiJobFacts.MeikyoShisuiStatus, PlayerId, 15_000, 3),
            ];
            ActionCatalogKey[] samBurstOnCd =
            [
                SamuraiActions.Ikishoten.Key, SamuraiActions.MeikyoShisui.Key,
                SamuraiActions.Senei.Key, SamuraiActions.Guren.Key,
                SamuraiActions.Shoha.Key, SamuraiActions.Zanshin.Key,
                SamuraiActions.Potion.Key,
            ];

            MeleePositionalFeedback samFeedback = default;
            for (var tick = 0; tick < 6; tick++)
            {
                var nowMs = 6_000L + tick * 50L;
                var frame = BuildFrame(
                    JobId.Samurai, sam.Frozen.ActionCatalog, samGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f), // Flank (= AlternateSide)
                    sampledAtMs: nowMs,
                    statuses: samStatuses,
                    disabledActions: samBurstOnCd,
                    feedback: samFeedback);
                sam.Frozen.Update?.Invoke(frame, lifecycle);

                var plan = samChannel.Current;
                Assert.Equal(JobActionPositional.Rear, plan.Primary.RequiredSide);
                Assert.Equal(JobActionPositional.Flank, plan.Primary.AlternateSide);
                Assert.Equal((ushort)0, plan.Primary.AlternatePenaltyPotency);

                samFeedback = EvaluatePlanner(
                    in plan,
                    nowMs: nowMs,
                    playerSide: JobActionPositional.Flank,
                    safeNow: PositionalSectorMask.All,
                    safeNext: PositionalSectorMask.All,
                    timeToReachRequiredMs: 700,
                    timeToReachAlternateMs: 0,
                    gcdRemainingMs: 650);

                Assert.True(samFeedback.CanReorderSafely);
                Assert.Equal(JobActionPositional.Flank, samFeedback.RecommendedSide);
                Assert.Equal(JobActionPositional.Flank, samFeedback.EffectiveDesiredSide);
                Assert.Equal(TrueNorthDirectiveMode.None, samFeedback.TrueNorthDirective);

                var gcdFrame = frame with { WorldHints = frame.WorldHints with { IsAvailable = true, MeleePositional = samFeedback } };
                var gcd = EvaluateLane(sam.Frozen, ResolverLane.Gcd, gcdFrame);
                Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
                Assert.Equal(SamuraiActions.Kasha.Key, gcd.Intent.ActionKey);

                var ogcdFrame = BuildFrame(
                    JobId.Samurai, sam.Frozen.ActionCatalog, samGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f),
                    sampledAtMs: nowMs + 16L,
                    statuses: samStatuses,
                    disabledActions: samBurstOnCd,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    gcdRemainingMs: 650,
                    feedback: samFeedback);
                AssertNotAction(EvaluateLane(sam.Frozen, ResolverLane.Ogcd, ogcdFrame), SamuraiActions.TrueNorth.Key);
            }

            // 无机制反馈（standalone）下，玩家站侧同样选花车且不误交真北。
            var standaloneGcd = EvaluateLane(sam.Frozen, ResolverLane.Gcd, BuildFrame(
                JobId.Samurai, sam.Frozen.ActionCatalog, samGauge,
                playerPos: new Vector3(2.5f, 0f, 0f),
                statuses: samStatuses,
                disabledActions: samBurstOnCd));
            Assert.Equal(ResolverOutcome.Execute, standaloneGcd.Outcome);
            Assert.Equal(SamuraiActions.Kasha.Key, standaloneGcd.Intent.ActionKey);

            var standaloneOgcd = EvaluateLane(sam.Frozen, ResolverLane.Ogcd, BuildFrame(
                JobId.Samurai, sam.Frozen.ActionCatalog, samGauge,
                playerPos: new Vector3(2.5f, 0f, 0f),
                statuses: samStatuses,
                disabledActions: samBurstOnCd,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 650));
            AssertNotAction(standaloneOgcd, SamuraiActions.TrueNorth.Key);
        }

        // 2. 忍者（绝风连击 + 风缠 2 层，默认侧强甲，背/侧均安全且玩家站背）：连续 6 帧零振荡稳定打旋风刃且零真北。
        var ninChannel = new StubPositionalPlanChannel();
        using (var nin = LoadAcr("NinjaAI", "NinjaAI.dll", ninChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            nin.Frozen.Enter?.Invoke(lifecycle);
            var ninGauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null)
            {
                Ninja = new NinjaGauge(Ninki: 20, Kazematoi: 2),
            };
            ActionCatalogKey[] ninBurstOnCd =
            [
                NinjaActions.Ten.Key, NinjaActions.Chi.Key, NinjaActions.Jin.Key,
                NinjaActions.Ninjutsu.Key, NinjaActions.Mug.Key, NinjaActions.TrickAttack.Key,
                NinjaActions.Kassatsu.Key, NinjaActions.TenChiJin.Key, NinjaActions.Bunshin.Key,
                NinjaActions.Assassinate.Key, NinjaActions.Meisui.Key, NinjaActions.Potion.Key,
            ];

            MeleePositionalFeedback ninFeedback = default;
            for (var tick = 0; tick < 6; tick++)
            {
                var nowMs = 7_000L + tick * 50L;
                var frame = BuildFrame(
                    JobId.Ninja, nin.Frozen.ActionCatalog, ninGauge,
                    playerPos: new Vector3(0f, 0f, -2.5f), // Rear (= AlternateSide)
                    sampledAtMs: nowMs,
                    combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
                    disabledActions: ninBurstOnCd,
                    feedback: ninFeedback);
                nin.Frozen.Update?.Invoke(frame, lifecycle);

                var plan = ninChannel.Current;
                Assert.Equal(JobActionPositional.Flank, plan.Primary.RequiredSide);
                Assert.Equal(JobActionPositional.Rear, plan.Primary.AlternateSide);

                ninFeedback = EvaluatePlanner(
                    in plan,
                    nowMs: nowMs,
                    playerSide: JobActionPositional.Rear,
                    safeNow: PositionalSectorMask.All,
                    safeNext: PositionalSectorMask.All,
                    timeToReachRequiredMs: 700,
                    timeToReachAlternateMs: 0,
                    gcdRemainingMs: 650);

                Assert.True(ninFeedback.CanReorderSafely);
                Assert.Equal(JobActionPositional.Rear, ninFeedback.RecommendedSide);
                Assert.Equal(JobActionPositional.Rear, ninFeedback.EffectiveDesiredSide);

                var gcdFrame = frame with { WorldHints = frame.WorldHints with { IsAvailable = true, MeleePositional = ninFeedback } };
                var gcd = EvaluateLane(nin.Frozen, ResolverLane.Gcd, gcdFrame);
                Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
                Assert.Equal(NinjaActions.AeolianEdge.Key, gcd.Intent.ActionKey);

                var ogcdFrame = BuildFrame(
                    JobId.Ninja, nin.Frozen.ActionCatalog, ninGauge,
                    playerPos: new Vector3(0f, 0f, -2.5f),
                    sampledAtMs: nowMs + 16L,
                    combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
                    disabledActions: ninBurstOnCd,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    gcdRemainingMs: 650,
                    feedback: ninFeedback);
                AssertNotAction(EvaluateLane(nin.Frozen, ResolverLane.Ogcd, ogcdFrame), NinjaActions.TrueNorth.Key);
            }

            // 2b. 队友团辅生效期间（InBurst=true，风缠 2 层默认主身位为背旋风刃，背/侧均安全且玩家站侧）：
            //     计划通道与 GCD 规则保持同一规范主身位，连续 3 帧稳定无损重排打强甲破点突且零真北消耗。
            StatusSnapshot[] raidBuffStatus = [new(PlayerId, DragoonJobFacts.BattleLitanyStatus, 2, 15_000, 1)];
            MeleePositionalFeedback ninBurstFeedback = default;
            for (var tick = 0; tick < 3; tick++)
            {
                var nowMs = 7_500L + tick * 50L;
                var frame = BuildFrame(
                    JobId.Ninja, nin.Frozen.ActionCatalog, ninGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f), // Flank (= AlternateSide during burst)
                    sampledAtMs: nowMs,
                    combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
                    statuses: raidBuffStatus,
                    disabledActions: ninBurstOnCd,
                    feedback: ninBurstFeedback);
                nin.Frozen.Update?.Invoke(frame, lifecycle);

                var plan = ninChannel.Current;
                Assert.Equal(JobActionPositional.Rear, plan.Primary.RequiredSide);
                Assert.Equal(JobActionPositional.Flank, plan.Primary.AlternateSide);

                ninBurstFeedback = EvaluatePlanner(
                    in plan,
                    nowMs: nowMs,
                    playerSide: JobActionPositional.Flank,
                    safeNow: PositionalSectorMask.All,
                    safeNext: PositionalSectorMask.All,
                    timeToReachRequiredMs: 700,
                    timeToReachAlternateMs: 0,
                    gcdRemainingMs: 650);

                Assert.True(ninBurstFeedback.CanReorderSafely);
                Assert.Equal(JobActionPositional.Flank, ninBurstFeedback.RecommendedSide);
                Assert.Equal(JobActionPositional.Flank, ninBurstFeedback.EffectiveDesiredSide);

                var gcdFrame = frame with { WorldHints = frame.WorldHints with { IsAvailable = true, MeleePositional = ninBurstFeedback } };
                var gcd = EvaluateLane(nin.Frozen, ResolverLane.Gcd, gcdFrame);
                Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
                Assert.Equal(NinjaActions.ArmorCrush.Key, gcd.Intent.ActionKey);

                var ogcdFrame = BuildFrame(
                    JobId.Ninja, nin.Frozen.ActionCatalog, ninGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f),
                    sampledAtMs: nowMs + 16L,
                    combo: new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000),
                    statuses: raidBuffStatus,
                    disabledActions: ninBurstOnCd,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    gcdRemainingMs: 650,
                    feedback: ninBurstFeedback);
                AssertNotAction(EvaluateLane(nin.Frozen, ResolverLane.Ogcd, ogcdFrame), NinjaActions.TrueNorth.Key);
            }
        }

        // 3. 蝰蛇剑士（Dreadwinder 双 buff 健康，默认背疾速盘蛇，背/侧均安全且玩家站侧）：连续 6 帧零振荡稳定打猛袭盘蛇。
        var vprChannel = new StubPositionalPlanChannel();
        using (var vpr = LoadAcr("ViperAI", "ViperAI.dll", vprChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            vpr.Frozen.Enter?.Invoke(lifecycle);
            var vprGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None),
            };
            StatusSnapshot[] vprBuffs =
            [
                new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 25_000, 1),
                new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 25_000, 1),
            ];

            MeleePositionalFeedback vprFeedback = default;
            for (var tick = 0; tick < 6; tick++)
            {
                var nowMs = 8_000L + tick * 50L;
                var frame = BuildFrame(
                    JobId.Viper, vpr.Frozen.ActionCatalog, vprGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f), // Flank (= AlternateSide)
                    sampledAtMs: nowMs,
                    statuses: vprBuffs,
                    feedback: vprFeedback);
                vpr.Frozen.Update?.Invoke(frame, lifecycle);

                var plan = vprChannel.Current;
                Assert.Equal(JobActionPositional.Rear, plan.Primary.RequiredSide);
                Assert.Equal(JobActionPositional.Flank, plan.Primary.AlternateSide);

                vprFeedback = EvaluatePlanner(
                    in plan,
                    nowMs: nowMs,
                    playerSide: JobActionPositional.Flank,
                    safeNow: PositionalSectorMask.All,
                    safeNext: PositionalSectorMask.All,
                    timeToReachRequiredMs: 700,
                    timeToReachAlternateMs: 0,
                    gcdRemainingMs: 650);

                Assert.True(vprFeedback.CanReorderSafely);
                Assert.Equal(JobActionPositional.Flank, vprFeedback.RecommendedSide);
                Assert.Equal(JobActionPositional.Flank, vprFeedback.EffectiveDesiredSide);
                Assert.Equal(TrueNorthDirectiveMode.None, vprFeedback.TrueNorthDirective);

                var gcdFrame = frame with { WorldHints = frame.WorldHints with { IsAvailable = true, MeleePositional = vprFeedback } };
                var gcd = EvaluateLane(vpr.Frozen, ResolverLane.Gcd, gcdFrame);
                Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
                Assert.Equal(ViperActions.HuntersCoil.Key, gcd.Intent.ActionKey);
            }
        }

        // 4. 钐镰客（无强化处刑人 Auto，玩家初始在背但背被封锁、侧安全 -> 走位至侧后单调收敛，全程稳定打绞决且零真北）。
        var rprChannel = new StubPositionalPlanChannel();
        using (var rpr = LoadAcr("ReaperAI", "ReaperAI.dll", rprChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            rpr.Frozen.Enter?.Invoke(lifecycle);
            var rprGauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
            {
                Reaper = new ReaperGauge(0, 0, 0, 0, 0),
            };
            StatusSnapshot[] rprStatuses =
            [
                new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
                new(PlayerId, ReaperJobFacts.ExecutionerStatus, PlayerId, 20_000, 2),
            ];
            ActionCatalogKey[] rprBurstOnCd = [ReaperActions.ArcaneCircle.Key, ReaperActions.Potion.Key, ReaperActions.Gluttony.Key, ReaperActions.BloodStalk.Key];

            MeleePositionalFeedback rprFeedback = default;
            for (var tick = 0; tick < 6; tick++)
            {
                var nowMs = 9_000L + tick * 50L;
                var arrivedFlank = tick >= 3;
                var playerPos = arrivedFlank ? new Vector3(2.5f, 0f, 0f) : new Vector3(0f, 0f, -2.5f);
                var playerSide = arrivedFlank ? JobActionPositional.Flank : JobActionPositional.Rear;
                var frame = BuildFrame(
                    JobId.Reaper, rpr.Frozen.ActionCatalog, rprGauge,
                    playerPos: playerPos,
                    sampledAtMs: nowMs,
                    statuses: rprStatuses,
                    disabledActions: rprBurstOnCd,
                    gcdRemainingMs: arrivedFlank ? 0 : 1_200,
                    feedback: rprFeedback);
                rpr.Frozen.Update?.Invoke(frame, lifecycle);

                var plan = rprChannel.Current;
                // Auto 模式下计划通道固定发布规范化主身位（Rear）与无损备选（Flank），跨 135° 角线后仍不翻转以彻底杜绝 60Hz 振荡。
                Assert.Equal(JobActionPositional.Rear, plan.Primary.RequiredSide);
                Assert.Equal(JobActionPositional.Flank, plan.Primary.AlternateSide);

                rprFeedback = EvaluatePlanner(
                    in plan,
                    nowMs: nowMs,
                    playerSide: playerSide,
                    safeNow: PositionalSectorMask.Flank,
                    safeNext: PositionalSectorMask.Flank,
                    timeToReachRequiredMs: -1,
                    timeToReachAlternateMs: arrivedFlank ? 0 : 300,
                    gcdRemainingMs: 1_200);

                Assert.True(rprFeedback.CanReorderSafely);
                Assert.Equal(JobActionPositional.Flank, rprFeedback.RecommendedSide);
                Assert.Equal(JobActionPositional.Flank, rprFeedback.EffectiveDesiredSide);

                var gcdFrame = frame with { WorldHints = frame.WorldHints with { IsAvailable = true, MeleePositional = rprFeedback } };
                var gcd = EvaluateLane(rpr.Frozen, ResolverLane.Gcd, gcdFrame);
                Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
                Assert.Equal(ReaperActions.ExecutionersGibbet.Key, gcd.Intent.ActionKey);

                var ogcdFrame = BuildFrame(
                    JobId.Reaper, rpr.Frozen.ActionCatalog, rprGauge,
                    playerPos: playerPos,
                    sampledAtMs: nowMs + 16L,
                    statuses: rprStatuses,
                    disabledActions: rprBurstOnCd,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    gcdRemainingMs: 650,
                    feedback: rprFeedback);
                AssertNotAction(EvaluateLane(rpr.Frozen, ResolverLane.Ogcd, ogcdFrame), ReaperActions.TrueNorth.Key);
            }

            // 4b. 背/侧均安全且玩家站定侧面：连续 3 帧零振荡保持绞决且零真北消耗。
            MeleePositionalFeedback rprBothSafeFeedback = default;
            for (var tick = 0; tick < 3; tick++)
            {
                var nowMs = 9_500L + tick * 50L;
                var frame = BuildFrame(
                    JobId.Reaper, rpr.Frozen.ActionCatalog, rprGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f),
                    sampledAtMs: nowMs,
                    statuses: rprStatuses,
                    disabledActions: rprBurstOnCd,
                    feedback: rprBothSafeFeedback);
                rpr.Frozen.Update?.Invoke(frame, lifecycle);

                var plan = rprChannel.Current;
                Assert.Equal(JobActionPositional.Rear, plan.Primary.RequiredSide);
                Assert.Equal(JobActionPositional.Flank, plan.Primary.AlternateSide);

                rprBothSafeFeedback = EvaluatePlanner(
                    in plan,
                    nowMs: nowMs,
                    playerSide: JobActionPositional.Flank,
                    safeNow: PositionalSectorMask.All,
                    safeNext: PositionalSectorMask.All,
                    timeToReachRequiredMs: 700,
                    timeToReachAlternateMs: 0,
                    gcdRemainingMs: 650);

                Assert.True(rprBothSafeFeedback.CanReorderSafely);
                Assert.Equal(JobActionPositional.Flank, rprBothSafeFeedback.RecommendedSide);
                Assert.Equal(JobActionPositional.Flank, rprBothSafeFeedback.EffectiveDesiredSide);

                var gcdFrame = frame with { WorldHints = frame.WorldHints with { IsAvailable = true, MeleePositional = rprBothSafeFeedback } };
                var gcd = EvaluateLane(rpr.Frozen, ResolverLane.Gcd, gcdFrame);
                Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
                Assert.Equal(ReaperActions.ExecutionersGibbet.Key, gcd.Intent.ActionKey);

                var ogcdFrame = BuildFrame(
                    JobId.Reaper, rpr.Frozen.ActionCatalog, rprGauge,
                    playerPos: new Vector3(2.5f, 0f, 0f),
                    sampledAtMs: nowMs + 16L,
                    statuses: rprStatuses,
                    disabledActions: rprBurstOnCd,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    gcdRemainingMs: 650,
                    feedback: rprBothSafeFeedback);
                AssertNotAction(EvaluateLane(rpr.Frozen, ResolverLane.Ogcd, ogcdFrame), ReaperActions.TrueNorth.Key);
            }
        }
    }

    [Fact]
    public void ShouldWeaveTrueNorthSkipsSafeReorderAndHonorsEffectiveDesiredSide()
    {
        var gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
        };
        var flankFrame = BuildFrame(
            JobId.Samurai, SamuraiActions.Catalog, gauge,
            playerPos: new Vector3(2.5f, 0f, 0f), // Flank
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650);
        Assert.True(TargetQuery.TryAttackTarget(flankFrame, out var target, out _));

        // 1. 安全重排（CanReorderSafely=true, Directive=None）：即使规范主身位 Rear != 玩家所站 Flank，也不消耗真北。
        var safeReorderFeedback = new MeleePositionalFeedback
        {
            TargetObjectId = BossId,
            Flags = MeleePositionalFeedbackFlags.IsAvailable | MeleePositionalFeedbackFlags.CanReorderSafely,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            RecommendedSide = JobActionPositional.Flank,
            EffectiveDesiredSide = JobActionPositional.Flank,
            TrueNorthDirective = TrueNorthDirectiveMode.None,
        };
        Assert.False(MeleePositionalQuery.CanWeaveTrueNorthForDirective(flankFrame, in SamuraiActions.TrueNorth, in target, in safeReorderFeedback));
        Assert.False(MeleePositionalQuery.ShouldWeaveTrueNorth(flankFrame, in SamuraiActions.TrueNorth, in target, JobActionPositional.Rear, in safeReorderFeedback));

        // 2. 非重排 Directive=None：按 EffectiveDesiredSide 裁决几何身位（玩家已在有效目标侧不交真北，站正面则交真北）。
        var effectiveFlankFeedback = new MeleePositionalFeedback
        {
            TargetObjectId = BossId,
            Flags = MeleePositionalFeedbackFlags.IsAvailable,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            EffectiveDesiredSide = JobActionPositional.Flank,
            TrueNorthDirective = TrueNorthDirectiveMode.None,
        };
        Assert.False(MeleePositionalQuery.ShouldWeaveTrueNorth(flankFrame, in SamuraiActions.TrueNorth, in target, JobActionPositional.Rear, in effectiveFlankFeedback));

        var frontFrame = BuildFrame(
            JobId.Samurai, SamuraiActions.Catalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f), // Front
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650);
        Assert.True(TargetQuery.TryAttackTarget(frontFrame, out var frontTarget, out _));
        Assert.True(MeleePositionalQuery.ShouldWeaveTrueNorth(frontFrame, in SamuraiActions.TrueNorth, in frontTarget, JobActionPositional.Rear, in effectiveFlankFeedback));
    }

    [Fact]
    public void EightStepPositionalPlansCoverSamuraiDragoonMonkAndViperLongHorizon()
    {
        var lifecycle = new LifecycleContext(1, default);

        // 1. 武士：燕回返雪月花 + 明镜止水即将就绪时，Step[0]=None(燕回返) 后直接预测明镜身位步（月光/花车），
        //    且常规连击路径可填充超过 4 步的长视野（最高 8 步）。
        var samChannel = new StubPositionalPlanChannel();
        using (var sam = LoadAcr("SamuraiAI", "SamuraiAI.dll", samChannel))
        {
            sam.Frozen.Enter?.Invoke(lifecycle);
            var kaeshiGauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
            };
            StatusSnapshot[] samBuffs =
            [
                new(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 25_000, 1),
                new(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 25_000, 1),
                new(BossId, SamuraiJobFacts.HiganbanaStatus, PlayerId, 45_000, 1),
            ];
            var kaeshiFrame = BuildFrame(
                JobId.Samurai, sam.Frozen.ActionCatalog, kaeshiGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses: samBuffs);
            sam.Frozen.Update?.Invoke(kaeshiFrame, lifecycle);

            var kaeshiPlan = samChannel.Current;
            Assert.True(kaeshiPlan.Count >= 3, $"Expected >=3 steps with Kaeshi+imminent Meikyo, got {kaeshiPlan.Count}.");
            Assert.Equal(JobActionPositional.None, kaeshiPlan.GetStep(0).RequiredSide);
            Assert.True(
                kaeshiPlan.GetStep(1).RequiredSide is JobActionPositional.Rear or JobActionPositional.Flank,
                "Expected predicted post-Kaeshi Meikyo positional in Step[1].");

            // 常规连击：验证前瞻步数突破旧 4 步上限，可规划 6~8 步（覆盖两轮以上连击）。
            var normalGauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            };
            var normalFrame = BuildFrame(
                JobId.Samurai, sam.Frozen.ActionCatalog, normalGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses: samBuffs,
                disabledActions: [SamuraiActions.MeikyoShisui.Key, SamuraiActions.Ikishoten.Key, SamuraiActions.KaeshiSetsugekka.Key, SamuraiActions.TendoKaeshiSetsugekka.Key, SamuraiActions.KaeshiGoken.Key, SamuraiActions.TendoKaeshiGoken.Key, SamuraiActions.KaeshiNamikiri.Key, SamuraiActions.OgiNamikiri.Key]);
            sam.Frozen.Update?.Invoke(normalFrame, lifecycle);
            Assert.True(samChannel.Current.Count >= 6, $"Expected >=6 steps in Samurai normal combo plan, got {samChannel.Current.Count}.");
        }

        // 2. 龙骑士：8 步计划覆盖完整 5-GCD 樱花循环（背+背）并平滑切入第二轮直刺循环（侧 龙牙龙爪）。
        var drgChannel = new StubPositionalPlanChannel();
        using (var drg = LoadAcr("DragoonAI", "DragoonAI.dll", drgChannel))
        {
            drg.Frozen.Enter?.Invoke(lifecycle);
            var drgGauge = new JobGaugePayload(JobGaugeKind.Dragoon, 1, null)
            {
                Dragoon = new DragoonGauge(0, 0, false, 0),
            };
            var drgFrame = BuildFrame(
                JobId.Dragoon, drg.Frozen.ActionCatalog, drgGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                combo: new ComboSnapshot(DragoonActions.TrueThrust.CanonicalId, 20_000),
                statuses: [new(PlayerId, DragoonJobFacts.PowerSurgeStatus, PlayerId, 25_000, 1)]);
            drg.Frozen.Update?.Invoke(drgFrame, lifecycle);

            var drgPlan = drgChannel.Current;
            Assert.Equal(8, drgPlan.Count);
            var hasRear = false;
            var hasFlank = false;
            for (var i = 0; i < drgPlan.Count; i++)
            {
                var side = drgPlan.GetStep(i).RequiredSide;
                if (side == JobActionPositional.Rear) hasRear = true;
                if (side == JobActionPositional.Flank) hasFlank = true;
            }
            Assert.True(hasRear, "Expected Dragoon 8-step plan to include Rear (Chaotic Spring / Wheeling Thrust).");
            Assert.True(hasFlank, "Expected Dragoon 8-step plan to transition into 2nd loop Flank (Fang and Claw).");
        }

        // 3. 武僧：震脚最后 1 层 -> 必杀技(None) -> 必杀后魔猿->盗龙->猛豹(侧/背) 在 8 步计划内完整延续。
        var mnkChannel = new StubPositionalPlanChannel();
        using (var mnk = LoadAcr("MonkAI", "MonkAI.dll", mnkChannel))
        {
            mnk.Frozen.Enter?.Invoke(lifecycle);
            var mnkGauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
            {
                Monk = new MonkGauge(
                    0,
                    MonkBeastChakra.OpoOpo,
                    MonkBeastChakra.Raptor,
                    MonkBeastChakra.None,
                    MonkNadi.None,
                    0,
                    0,
                    1,
                    2),
            };
            var mnkFrame = BuildFrame(
                JobId.Monk, mnk.Frozen.ActionCatalog, mnkGauge,
                playerPos: new Vector3(2.5f, 0f, 0f),
                statuses: [new(PlayerId, MonkJobFacts.PerfectBalanceStatus, PlayerId, 15_000, 1)]);
            mnk.Frozen.Update?.Invoke(mnkFrame, lifecycle);

            var mnkPlan = mnkChannel.Current;
            Assert.True(mnkPlan.Count >= 5, $"Expected >=5 steps continuing past PB+Blitz, got {mnkPlan.Count}.");
            Assert.Equal(JobActionPositional.None, mnkPlan.GetStep(1).RequiredSide); // Masterful Blitz
            var hasPostBlitzCoeurl = false;
            for (var i = 2; i < mnkPlan.Count; i++)
            {
                if (mnkPlan.GetStep(i).RequiredSide is JobActionPositional.Flank or JobActionPositional.Rear)
                {
                    hasPostBlitzCoeurl = true;
                    break;
                }
            }
            Assert.True(hasPostBlitzCoeurl, "Expected Monk 8-step plan to predict post-Blitz Coeurl positional.");
        }

        // 4. 蝰蛇剑士：常规连击 8 步前瞻可覆盖两轮以上连击终结（背/侧）。
        var vprChannel = new StubPositionalPlanChannel();
        using (var vpr = LoadAcr("ViperAI", "ViperAI.dll", vprChannel))
        {
            vpr.Frozen.Enter?.Invoke(lifecycle);
            var vprGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, 0),
            };
            var vprFrame = BuildFrame(
                JobId.Viper, vpr.Frozen.ActionCatalog, vprGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses:
                [
                    new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 30_000, 1),
                    new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 30_000, 1),
                ],
                disabledActions: [ViperActions.Vicewinder.Key, ViperActions.SerpentsIre.Key, ViperActions.Reawaken.Key]);
            vpr.Frozen.Update?.Invoke(vprFrame, lifecycle);

            Assert.True(vprChannel.Current.Count >= 6, $"Expected >=6 steps in Viper 8-step plan, got {vprChannel.Current.Count}.");
        }
    }

    [Fact]
    public void HorizonRecommendedSideGuidesComboBranchSelectionOnSamuraiAndViper()
    {
        var lifecycle = new LifecycleContext(1, default);

        // 1. 武士刃风二段（风月/风花均健康且无月/花闪）：根据 HorizonRecommendedSide 选择阵风(月光背)或士风(花车侧)。
        using (var sam = LoadAcr("SamuraiAI", "SamuraiAI.dll"))
        {
            sam.Frozen.Enter?.Invoke(lifecycle);
            var samGauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            };
            StatusSnapshot[] samBuffs =
            [
                new(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 30_000, 1),
                new(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 30_000, 1),
                new(BossId, SamuraiJobFacts.HiganbanaStatus, PlayerId, 45_000, 1),
            ];
            ActionCatalogKey[] noFinishers =
            [
                SamuraiActions.KaeshiSetsugekka.Key, SamuraiActions.TendoKaeshiSetsugekka.Key,
                SamuraiActions.KaeshiGoken.Key, SamuraiActions.TendoKaeshiGoken.Key,
                SamuraiActions.KaeshiNamikiri.Key, SamuraiActions.OgiNamikiri.Key,
            ];

            var horizonFlank = new MeleePositionalFeedback
            {
                TargetObjectId = BossId,
                Flags = MeleePositionalFeedbackFlags.IsAvailable,
                SafeSectorsNowMask = PositionalSectorMask.All,
                SafeSectorsAtNextPosMask = PositionalSectorMask.All,
                SafeSectorsAtHorizonMask = PositionalSectorMask.Flank,
                HorizonRecommendedSide = JobActionPositional.Flank,
                HorizonPositionalEtaMs = 4_500,
            };
            var samFlankFrame = BuildFrame(
                JobId.Samurai, sam.Frozen.ActionCatalog, samGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                combo: new ComboSnapshot(SamuraiActions.Hakaze.CanonicalId, 20_000),
                statuses: samBuffs,
                disabledActions: noFinishers,
                feedback: horizonFlank);
            var samFlankGcd = EvaluateLane(sam.Frozen, ResolverLane.Gcd, samFlankFrame);
            Assert.Equal(ResolverOutcome.Execute, samFlankGcd.Outcome);
            Assert.Equal(SamuraiActions.Shifu.Key, samFlankGcd.Intent.ActionKey);

            var horizonRear = horizonFlank with
            {
                SafeSectorsAtHorizonMask = PositionalSectorMask.Rear,
                HorizonRecommendedSide = JobActionPositional.Rear,
            };
            var samRearFrame = samFlankFrame with
            {
                WorldHints = samFlankFrame.WorldHints with { IsAvailable = true, MeleePositional = horizonRear },
            };
            var samRearGcd = EvaluateLane(sam.Frozen, ResolverLane.Gcd, samRearFrame);
            Assert.Equal(ResolverOutcome.Execute, samRearGcd.Outcome);
            Assert.Equal(SamuraiActions.Jinpu.Key, samRearGcd.Intent.ActionKey);
        }

        // 2. 蝰蛇剑士钢牙二段（双 Buff 均健康）：根据 HorizonRecommendedSide 选择飞蛇(背终结)或猛袭(侧终结)。
        using (var vpr = LoadAcr("ViperAI", "ViperAI.dll"))
        {
            vpr.Frozen.Enter?.Invoke(lifecycle);
            var vprGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, 0),
            };
            StatusSnapshot[] vprBuffs =
            [
                new(PlayerId, ViperJobFacts.HuntersInstinctStatus, PlayerId, 30_000, 1),
                new(PlayerId, ViperJobFacts.SwiftscaledStatus, PlayerId, 30_000, 1),
            ];
            ActionCatalogKey[] vprCoreOnly =
            [
                ViperActions.Vicewinder.Key, ViperActions.SerpentsIre.Key, ViperActions.Reawaken.Key,
                ViperActions.HuntersCoil.Key, ViperActions.SwiftskinsCoil.Key,
            ];

            var horizonRear = new MeleePositionalFeedback
            {
                TargetObjectId = BossId,
                Flags = MeleePositionalFeedbackFlags.IsAvailable,
                SafeSectorsNowMask = PositionalSectorMask.All,
                SafeSectorsAtNextPosMask = PositionalSectorMask.All,
                SafeSectorsAtHorizonMask = PositionalSectorMask.Rear,
                HorizonRecommendedSide = JobActionPositional.Rear,
                HorizonPositionalEtaMs = 4_000,
            };
            var vprRearFrame = BuildFrame(
                JobId.Viper, vpr.Frozen.ActionCatalog, vprGauge,
                playerPos: new Vector3(2.5f, 0f, 0f),
                combo: new ComboSnapshot(ViperActions.SteelFangs.CanonicalId, 20_000),
                statuses: vprBuffs,
                disabledActions: vprCoreOnly,
                feedback: horizonRear);
            var vprRearGcd = EvaluateLane(vpr.Frozen, ResolverLane.Gcd, vprRearFrame);
            Assert.Equal(ResolverOutcome.Execute, vprRearGcd.Outcome);
            Assert.Equal(ViperActions.SwiftskinsSting.Key, vprRearGcd.Intent.ActionKey);

            var horizonFlank = horizonRear with
            {
                SafeSectorsAtHorizonMask = PositionalSectorMask.Flank,
                HorizonRecommendedSide = JobActionPositional.Flank,
            };
            var vprFlankFrame = vprRearFrame with
            {
                WorldHints = vprRearFrame.WorldHints with { IsAvailable = true, MeleePositional = horizonFlank },
            };
            var vprFlankGcd = EvaluateLane(vpr.Frozen, ResolverLane.Gcd, vprFlankFrame);
            Assert.Equal(ResolverOutcome.Execute, vprFlankGcd.Outcome);
            Assert.Equal(ViperActions.HuntersSting.Key, vprFlankGcd.Intent.ActionKey);
        }
    }

    [Fact]
    public void PlanAwareTrueNorthHonorsEarlyWeaveApproachRangeAndStrictPrimaryReorderScope()
    {
        var gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
        };

        // 1. Step[0]=None -> Step[1]=Rear(月光)，指令 EarlyWeaveNow：允许在无身位 GCD 前一插槽提前穿插真北。
        var earlyWeavePlan = MeleePositionalPlan.Create(
            BossId,
            2_500,
            MeleePositionalPlanFlags.None,
            [
                new MeleePositionalStep(etaMs: 500, requiredSide: JobActionPositional.None, missedPotency: 0, flags: MeleePositionalStepFlags.None),
                new MeleePositionalStep(etaMs: 3_000, requiredSide: JobActionPositional.Rear, missedPotency: 50, flags: MeleePositionalStepFlags.AllowsTrueNorth),
            ]);
        var earlyFeedback = MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow, safeNow: PositionalSectorMask.Front, safeNext: PositionalSectorMask.Front);
        var frontOgcdFrame = BuildFrame(
            JobId.Samurai, SamuraiActions.Catalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            feedback: earlyFeedback);
        Assert.True(TargetQuery.TryAttackTarget(frontOgcdFrame, out var meleeTarget, out _));
        Assert.True(MeleePositionalQuery.ShouldWeaveTrueNorth(
            frontOgcdFrame, in SamuraiActions.TrueNorth, in meleeTarget, in earlyWeavePlan, in earlyFeedback));

        // 2. 自身 Buff 真北进场预开距离放宽至 8y：6y 跑位进场途中允许提前开真北，12y 远距离不乱烧。
        var committedRearPlan = MeleePositionalPlan.Create(
            BossId,
            2_500,
            MeleePositionalPlanFlags.None,
            [
                new MeleePositionalStep(etaMs: 500, requiredSide: JobActionPositional.Rear, missedPotency: 50, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.Committed),
            ]);
        var weaveNowFeedback = MakeFeedback(directive: TrueNorthDirectiveMode.WeaveNow, safeNow: PositionalSectorMask.Front, safeNext: PositionalSectorMask.Front);
        var noDirectiveFeedback = MakeFeedback(directive: TrueNorthDirectiveMode.None, safeNow: PositionalSectorMask.All, safeNext: PositionalSectorMask.All);
        Assert.True(MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            withinMelee: false, distanceYalms: 6.0f, approachingMeleeSoon: true, in noDirectiveFeedback, BossId));
        Assert.True(MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            withinMelee: false, distanceYalms: 6.0f, approachingMeleeSoon: false, in weaveNowFeedback, BossId));
        Assert.False(MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            withinMelee: false, distanceYalms: 6.0f, approachingMeleeSoon: false, in noDirectiveFeedback, BossId));
        Assert.False(MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            withinMelee: false, distanceYalms: 12.0f, approachingMeleeSoon: true, in weaveNowFeedback, BossId));

        // 3. CanReorderSafely 仅在 Step[0].HasAlternate 时抑制真北；已锁死无备选的 Step[0]（如阵风->月光）即便反馈携带 CanReorderSafely 也不得误吞真北。
        var staleReorderFeedback = MakeFeedback(
            directive: TrueNorthDirectiveMode.None,
            recommendedSide: JobActionPositional.Flank,
            canReorder: true,
            safeNow: PositionalSectorMask.Flank,
            safeNext: PositionalSectorMask.Flank);
        var flankFrame = BuildFrame(
            JobId.Samurai, SamuraiActions.Catalog, gauge,
            playerPos: new Vector3(2.5f, 0f, 0f), // Flank, while committed Step[0] requires Rear with NO AlternateSide
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            feedback: staleReorderFeedback);
        Assert.True(TargetQuery.TryAttackTarget(flankFrame, out var flankTarget, out _));
        Assert.True(MeleePositionalQuery.ShouldWeaveTrueNorth(
            flankFrame, in SamuraiActions.TrueNorth, in flankTarget, in committedRearPlan, in staleReorderFeedback));
    }

    [Fact]
    public void Status3808_WithZeroRemainingMs_SuppressesMeleePositionalQueryAndTrueNorth()
    {
        var gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
        };
        var permanentStatus3808 = new StatusSnapshot(BossId, JobActionPositional.OmnidirectionalStatusId, null, 0L, 0) { IsPermanent = true };
        var rearPlan = MeleePositionalPlan.Create(
            BossId,
            2_500,
            MeleePositionalPlanFlags.None,
            [
                new MeleePositionalStep(etaMs: 650, requiredSide: JobActionPositional.Rear, missedPotency: 50, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.Committed),
            ]);
        var weaveNowFeedback = MakeFeedback(directive: TrueNorthDirectiveMode.WeaveNow, safeNow: PositionalSectorMask.Front, safeNext: PositionalSectorMask.Front);
        var earlyWeaveFeedback = MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow, safeNow: PositionalSectorMask.Front, safeNext: PositionalSectorMask.Front);

        var frame = BuildFrame(
            JobId.Samurai, SamuraiActions.Catalog, gauge,
            playerPos: new Vector3(0f, 0f, 2.5f),
            statuses: [permanentStatus3808],
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 650,
            feedback: weaveNowFeedback);
        Assert.True(TargetQuery.TryAttackTarget(frame, out var target, out _));
        Assert.False(target.IsOmnidirectional == true);

        Assert.False(MeleePositionalQuery.CanEvaluate(frame, JobActionPositional.TrueNorthStatusId, out _));
        Assert.False(MeleePositionalQuery.CanEvaluateForPlan(frame, out _, out _));
        Assert.False(MeleePositionalQuery.CanWeaveTrueNorth(frame, in SamuraiActions.TrueNorth, in target));
        Assert.False(MeleePositionalQuery.NeedsTrueNorth(frame, in target, JobActionPositional.Rear));
        Assert.False(MeleePositionalQuery.ShouldWeaveTrueNorth(frame, in SamuraiActions.TrueNorth, in target, JobActionPositional.Rear, in weaveNowFeedback));
        Assert.False(MeleePositionalQuery.ShouldWeaveTrueNorth(frame, in SamuraiActions.TrueNorth, in target, in rearPlan, in weaveNowFeedback));
        Assert.False(MeleePositionalQuery.ShouldWeaveTrueNorth(frame, in SamuraiActions.TrueNorth, in target, in rearPlan, in earlyWeaveFeedback));
    }

    [Fact]
    public void DragoonManagesTrueNorthAndAgesEightStepTimersAndReaperModelsEnshroudAndSoulSlicePlan()
    {
        // 1. 龙骑士：声明 ManagesAutoTrueNorth()；贯通刺/长枪连击起点的 8 步计划按步衰减龙枪与樱花 DoT，
        //    正确在 Step[1] 预测龙牙龙爪(侧)并在 Step[5]/Step[6] 预测樱花(背)/山境(背)，且在苍天龙血爆发期响应 EarlyWeaveNow。
        var drgChannel = new StubPositionalPlanChannel();
        using (var drg = LoadAcr("DragoonAI", "DragoonAI.dll", drgChannel))
        {
            Assert.True(drg.Frozen.ManagesAutoTrueNorth);
            var lifecycle = new LifecycleContext(1, default);
            drg.Frozen.Enter?.Invoke(lifecycle);
            var lifeGauge = new JobGaugePayload(JobGaugeKind.Dragoon, 1, null)
            {
                Dragoon = new DragoonGauge(0, 0, true, 15_000),
            };
            StatusSnapshot[] drgStatuses =
            [
                new(PlayerId, DragoonJobFacts.PowerSurgeStatus, PlayerId, 19_000, 1),
                new(BossId, DragoonJobFacts.ChaoticSpringStatus, PlayerId, 14_000, 1),
            ];
            var drgFrame = BuildFrame(
                JobId.Dragoon, drg.Frozen.ActionCatalog, lifeGauge,
                playerPos: new Vector3(0f, 0f, 2.5f),
                combo: new ComboSnapshot(DragoonJobFacts.LanceBarrageId, 20_000),
                statuses: drgStatuses);
            drg.Frozen.Update?.Invoke(drgFrame, lifecycle);

            var drgPlan = drgChannel.Current;
            Assert.Equal(MeleePositionalPlan.MaxSteps, drgPlan.Count);
            Assert.True(drgPlan.BurstWeaveCongested);
            Assert.Equal(JobActionPositional.Flank, drgPlan.GetStep(1).RequiredSide);
            Assert.True(drgPlan.GetStep(1).IsBurstCritical);
            Assert.Equal(JobActionPositional.Rear, drgPlan.GetStep(5).RequiredSide);
            Assert.Equal(JobActionPositional.Rear, drgPlan.GetStep(6).RequiredSide);

            // 爆发拥挤 + EarlyWeaveNow：即便坠星冲与高跳均就绪，真北仍抢先于坠星冲穿插（防 1.5s 单插饿死真北）。
            ActionCatalogKey[] drgPreRulesOnCd =
            [
                DragoonActions.BattleLitany.Key, DragoonActions.LanceCharge.Key,
                DragoonActions.Geirskogul.Key, DragoonActions.LifeSurge.Key,
                DragoonActions.Starcross.Key, DragoonActions.WyrmwindThrust.Key,
                DragoonActions.Potion.Key,
            ];
            var drgEarlyFrame = BuildFrame(
                JobId.Dragoon, drg.Frozen.ActionCatalog, lifeGauge,
                playerPos: new Vector3(0f, 0f, 2.5f), // Front
                combo: new ComboSnapshot(DragoonJobFacts.SpiralBlowId, 20_000),
                statuses: drgStatuses,
                disabledActions: drgPreRulesOnCd,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 1_800,
                feedback: MakeFeedback(directive: TrueNorthDirectiveMode.EarlyWeaveNow));
            var drgEarlyOgcd = EvaluateLane(drg.Frozen, ResolverLane.Ogcd, drgEarlyFrame);
            Assert.Equal(ResolverOutcome.Execute, drgEarlyOgcd.Outcome);
            Assert.Equal(DragoonActions.TrueNorth.Key, drgEarlyOgcd.Intent.ActionKey);
        }

        // 2. 钐镰客：夜游魂附体末段（1.5s 收割 -> 1.3s 团契 CastBeforeGcd -> 处刑人/妖异身位）、
        //    灵魂 0 + 灵魂切割就绪前瞻，以及本 GCD 即将穿插暴食时 Step[0] 直接落位（消除错位 1 GCD）。
        var rprChannel = new StubPositionalPlanChannel();
        using (var rpr = LoadAcr("ReaperAI", "ReaperAI.dll", rprChannel))
        {
            var lifecycle = new LifecycleContext(1, default);
            rpr.Frozen.Enter?.Invoke(lifecycle);

            var enshroudGauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
            {
                Reaper = new ReaperGauge(50, 0, 0, 2, 10_000),
            };
            StatusSnapshot[] enshroudStatuses =
            [
                new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
                new(PlayerId, ReaperJobFacts.EnshroudedStatus, PlayerId, 10_000, 1),
                new(PlayerId, ReaperJobFacts.EnhancedGallowsStatus, PlayerId, 25_000, 1),
            ];
            var enshroudFrame = BuildFrame(
                JobId.Reaper, rpr.Frozen.ActionCatalog, enshroudGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses: enshroudStatuses);
            rpr.Frozen.Update?.Invoke(enshroudFrame, lifecycle);
            var enshroudPlan = rprChannel.Current;
            Assert.True(enshroudPlan.Count >= 3);
            Assert.Equal(JobActionPositional.None, enshroudPlan.GetStep(0).RequiredSide);
            Assert.Equal(JobActionPositional.None, enshroudPlan.GetStep(1).RequiredSide);
            Assert.Equal(1_500, enshroudPlan.GetStep(1).EtaMs);
            Assert.Equal(JobActionPositional.Rear, enshroudPlan.GetStep(2).RequiredSide);
            Assert.Equal(4_000, enshroudPlan.GetStep(2).EtaMs);
            Assert.True(enshroudPlan.GetStep(2).HasCastBeforeGcd);

            var zeroSoulGauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
            {
                Reaper = new ReaperGauge(0, 0, 0, 0, 0),
            };
            var soulSliceFrame = BuildFrame(
                JobId.Reaper, rpr.Frozen.ActionCatalog, zeroSoulGauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses:
                [
                    new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
                    new(PlayerId, ReaperJobFacts.EnhancedGallowsStatus, PlayerId, 25_000, 1),
                ]);
            rpr.Frozen.Update?.Invoke(soulSliceFrame, lifecycle);
            Assert.True(rprChannel.Current.Count >= 2);
            Assert.Equal(JobActionPositional.None, rprChannel.Current.GetStep(0).RequiredSide);
            Assert.Equal(JobActionPositional.Rear, rprChannel.Current.GetStep(1).RequiredSide);

            var midGcdSoul50Gauge = new JobGaugePayload(JobGaugeKind.Reaper, 1, null)
            {
                Reaper = new ReaperGauge(50, 0, 0, 0, 0),
            };
            var midGcdWeaveFrame = BuildFrame(
                JobId.Reaper, rpr.Frozen.ActionCatalog, midGcdSoul50Gauge,
                playerPos: new Vector3(0f, 0f, -2.5f),
                statuses:
                [
                    new(BossId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 25_000, 1),
                    new(PlayerId, ReaperJobFacts.EnhancedGallowsStatus, PlayerId, 25_000, 1),
                ],
                canSubmitGcd: false,
                canSubmitOgcd: true,
                gcdRemainingMs: 1_800);
            rpr.Frozen.Update?.Invoke(midGcdWeaveFrame, lifecycle);
            Assert.True(rprChannel.Current.Count >= 2);
            Assert.Equal(JobActionPositional.Rear, rprChannel.Current.GetStep(0).RequiredSide);
            Assert.Equal(JobActionPositional.Flank, rprChannel.Current.GetStep(1).RequiredSide);
        }
    }

    private static MeleePositionalFeedback EvaluatePlanner(
        in MeleePositionalPlan plan,
        long nowMs,
        byte playerSide,
        PositionalSectorMask safeNow,
        PositionalSectorMask safeNext,
        int timeToReachRequiredMs,
        int timeToReachAlternateMs,
        int gcdRemainingMs)
    {
        var input = new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            TargetIsOmnidirectional = false,
            IsWallOrGeometricallyOmni = false,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            NextChargeRemainingMs = 0,
            TrueNorthBuffActive = false,
            RecentlyUsedTrueNorth = false,
            NowMs = nowMs,
            PhaseElapsedMs = nowMs,
            CombatElapsedMs = nowMs,
            GcdRemainingMs = gcdRemainingMs,
            WeaveWindowMs = 800,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 2,
            PlayerCurrentSide = playerSide,
            SafeSectorsNowMask = safeNow,
            SafeSectorsAtNextPosMask = safeNext,
            TimeToReachRequiredMs = timeToReachRequiredMs,
            TimeToReachAlternateMs = timeToReachAlternateMs,
            MechanicsNextLockInMs = -1,
            MechanicsNextLockDurationMs = 0,
            Plan = plan,
        };
        return GlobalTrueNorthPlanner.Evaluate(in input);
    }

    private static MeleePositionalFeedback MakeFeedback(
        TrueNorthDirectiveMode directive = TrueNorthDirectiveMode.None,
        byte recommendedSide = JobActionPositional.None,
        bool canReorder = false,
        PositionalSectorMask safeNow = PositionalSectorMask.All,
        PositionalSectorMask safeNext = PositionalSectorMask.All)
    {
        var flags = MeleePositionalFeedbackFlags.IsAvailable;
        if (canReorder)
            flags |= MeleePositionalFeedbackFlags.CanReorderSafely;
        return new MeleePositionalFeedback
        {
            TargetObjectId = BossId,
            Flags = flags,
            SafeSectorsNowMask = safeNow,
            SafeSectorsAtNextPosMask = safeNext,
            RecommendedSide = recommendedSide,
            TrueNorthDirective = directive,
        };
    }

    private static void AssertNotAction(ResolverResult result, ActionCatalogKey forbiddenKey)
    {
        if (result.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(forbiddenKey, result.Intent.ActionKey);
    }

    private static CombatFrame BuildFrame(
        JobId job,
        ActionCatalog catalog,
        JobGaugePayload gauge,
        Vector3 playerPos,
        long sampledAtMs = 5_000,
        ComboSnapshot? combo = null,
        StatusSnapshot[]? statuses = null,
        ActionCatalogKey[]? disabledActions = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        long gcdRemainingMs = 0,
        MeleePositionalFeedback feedback = default,
        long? nextDowntimeInMs = null,
        (ActionCatalogKey Key, long SubmittedAtMs)? recentSubmittedAction = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = sampledAtMs };
        harness.Player = new PlayerSnapshot(
            PlayerId, job, 100, playerPos, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f,
            Combo = combo,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(BossId);
        harness.Encounter = new EncounterSnapshot(
            true, sampledAtMs, null, 1200, 1, DutyState.InProgress, 1, false, true, false, 100)
        {
            DutyMode = CombatDutyMode.HighEnd,
            IsHighEndDuty = true,
            InBossBattle = true,
        };
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            BossId, (uint)BossId, CombatEntityCategory.Hostile, Vector3.Zero, 1.0f, 0f,
            false, false, null, null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            10_000_000, 10_000_000, 0, 0, null)
        {
            IsBoss = true,
            IsDummy = false,
            IsOmnidirectional = false,
        });
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = playerPos,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        var disabledSet = disabledActions is { Length: > 0 } ? new HashSet<ActionCatalogKey>(disabledActions) : null;
        var entryMap = catalog.Entries.ToDictionary(static e => e.Key);
        var states = captured.ActionStates.ToArray();
        for (var i = 0; i < states.Length; i++)
        {
            var entry = entryMap[states[i].ActionKey];
            var isDisabled = disabledSet is not null && disabledSet.Contains(entry.Key);
            states[i] = states[i] with
            {
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsUsable = !isDisabled,
                IsOffCooldown = !isDisabled,
                CooldownRemainingMs = isDisabled ? 60_000 : 0,
                CurrentCharges = isDisabled ? (byte)0 : (entry.Key.Value == "true-north" ? (byte)2 : (byte)1),
                MaximumCharges = entry.Key.Value == "true-north" ? (byte)2 : (byte)1,
                NextChargeRemainingMs = isDisabled ? 60_000 : 0,
                CastTimeMs = 0,
                NativeAcceptedTargetObjectId = null,
            };
        }

        var executionHistory = captured.ExecutionHistory;
        if (recentSubmittedAction is { } submitted)
        {
            var entry = entryMap[submitted.Key];
            var histEntry = new ExecutionHistoryEntry(
                Sequence: 1,
                AttemptId: new AttemptId(1, 1),
                RequestId: null,
                ActionKey: submitted.Key,
                ActualId: entry.CanonicalId,
                ActorObjectId: PlayerId,
                TargetObjectId: PlayerId,
                TargetLocationYalms: null,
                OccurredAtMs: submitted.SubmittedAtMs,
                State: ExecutionHistoryState.Submitted,
                Evidence: ExecutionEvidenceKind.RequestAccepted);
            executionHistory = new ExecutionHistory(new[] { histEntry });
        }

        var worldHints = new WorldHints
        {
            IsAvailable = feedback.IsAvailable || nextDowntimeInMs.HasValue,
            NextDowntimeInMs = nextDowntimeInMs,
            MeleePositional = feedback,
        };

        return captured with
        {
            ActionStates = states,
            Statuses = statuses ?? [],
            StatusIndex = default,
            JobGauge = gauge,
            AutoTrueNorthEnabled = true,
            AoeDisabled = false,
            ExecutionHistory = executionHistory,
            WorldHints = worldHints,
            ExecutionWindow = captured.ExecutionWindow with
            {
                CanSubmitGcd = canSubmitGcd,
                CanSubmitOgcd = canSubmitOgcd,
                RemainingWeaveCapacity = canSubmitOgcd ? 2 : 0,
                GcdRemainingMs = gcdRemainingMs,
                GcdDurationMs = 2_500,
                WeaveLockBudgetMs = 700,
                EstimatedLatencyMs = 50,
                SafetyMarginMs = 50,
            },
        };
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

    private static LoadedAcr LoadAcr(string folder, string assemblyName, IMeleePositionalPlanChannel? planChannel = null)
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
            if (package is ICombatRoutinePackageHost hostAware && planChannel is not null)
                hostAware.Start(new StubHostAbilities(planChannel));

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

    /// <summary>单测近战前瞻身位计划通道替身。</summary>
    private sealed class StubPositionalPlanChannel : IMeleePositionalPlanChannel
    {
        public MeleePositionalPlan Current { get; private set; }

        public void Publish(in MeleePositionalPlan plan) => Current = plan;

        public void Clear() => Current = MeleePositionalPlan.None;
    }

    /// <summary>向 ACR 包注入身位计划通道的轻量宿主能力替身。</summary>
    private sealed class StubHostAbilities(IMeleePositionalPlanChannel channel) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new StubHostServices(channel);
        public IChatCommandHost Commands => throw new NotSupportedException();
        public IInterPluginHost Ipc => throw new NotSupportedException();
        public IGameChatHost Chat => throw new NotSupportedException();
        public IGameLogHost Log => throw new NotSupportedException();
    }

    /// <summary>按类型返回近战身位计划通道的服务定位替身。</summary>
    private sealed class StubHostServices(IMeleePositionalPlanChannel channel) : ICombatRoutineHostServices
    {
        public T? Get<T>() where T : class => typeof(T) == typeof(IMeleePositionalPlanChannel) ? channel as T : null;
        public object? Get(Type serviceType) => serviceType == typeof(IMeleePositionalPlanChannel) ? channel : null;
    }

    /// <summary>单测命名事实键值接收器。</summary>
    private sealed class DictionaryFactStore : INamedValueSink
    {
        private readonly Dictionary<string, SettingValue> _values = new(StringComparer.Ordinal);

        public void SetFact(string name, SettingValue value) => _values[name] = value;

        public bool TryGet(string name, out SettingValue value) => _values.TryGetValue(name, out value);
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

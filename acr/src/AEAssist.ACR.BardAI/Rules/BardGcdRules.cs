using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Rules;

/// <summary>诗人 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
public static class BardGcdRules
{
    private const long PrePullLeadWindowMs = 800;
    private const long NormalDotRefreshMs = 4_500;
    // 猛者尾段续期提前量：一个 GCD（2.5s）+ 1.5s 落手余量。
    // 只留 3s 时最后一发战技常压在猛者剩 0.3~0.5 秒的同一个 GCD 上，真机延迟一抖快照就落到窗外。
    private const long RagingDotSnapshotLeadMs = 4_000;
    private const long RagingStrikesDurationMs = 20_000;
    private const long MinDotApplyLifeMs = 12_000;
    private const long MinDotApplyBeforeDowntimeMs = 9_000;
    private const long ApexRagingRemainingHoldMs = 8_000;
    private const long ApexRagingCooldownHoldMs = 12_000;
    private const long ApexCapHoldBeforeBurstMs = 8_000;
    private const long ApexRebuildLeadMs = 50_000;
    private const long ProcExpiryUrgentMs = 4_500;

    private static readonly PriorityRule<BardContext>[] EmergencyAndRescueRules =
    [
        new("gcd.emergency-dot-safety", EmergencyDotSafety),
        new("gcd.urgent-proc-rescue", UrgentProcRescue),
    ];

    private static readonly PriorityRule<BardContext>[] BurstAndGaugeRules =
    [
        new("gcd.barrage-empower", BarrageEmpower),
        new("gcd.burst-finishers", BurstFinishers),
        new("gcd.apex-arrow", ApexArrow),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<BardContext>[] Phases =
    [
        PriorityPhase<BardContext>.Rule(
            "gcd.pre-pull-guard",
            PrePullGuard,
            guard: static (in BardContext ctx) => ctx.IsPrePull),
        PriorityPhase<BardContext>.Table(guard: null, EmergencyAndRescueRules),
        PriorityPhase<BardContext>.Table(guard: null, BurstAndGaugeRules),
        PriorityPhase<BardContext>.Rule(
            "gcd.dot-maintenance",
            DotMaintenance,
            guard: CanMaintainDots),
        PriorityPhase<BardContext>.Rule("gcd.aoe-and-filler", AoeAndFiller),
    ];

    /// <summary>在给定帧上下文中按分层优先级链评估 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BardContext ctx, out string? matchedRuleId)
    {
        if ((!ctx.Forecast && !ctx.CanSubmitGcd) || !ctx.Targets.HasPrimary)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<BardContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanMaintainDots(in BardContext ctx) =>
        !ctx.DotBlocked && !ctx.SaveBurstOnDyingTrash && !ctx.SkipDotOnLargeTrashPack;

    private static bool CanMaintainSecondaryDot(in BardContext ctx) =>
        !ctx.SecondaryDotBlocked
        && ctx.Targets.HasSecondaryDotTarget
        && (ctx.Frame.AoeDisabled
            || ctx.Targets.AoeCircleCount <= 2
            || (ctx.Targets.Primary.IsBoss == true && ctx.Targets.SecondaryDotTarget.IsBoss == true));

    // 1. 倒计时预拉守卫：仅在临近开怪窗口尾段提交带 PrePull 标志的首发战技，避免提前拉怪。
    private static ResolverResult PrePullGuard(in BardContext ctx)
    {
        if (ctx.PrePullOpenMs > PrePullLeadWindowMs)
            return ResolverResult.StopLane;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (CanMaintainDots(in ctx)
            && !ctx.Targets.PrimaryDotBlacklisted
            && !ctx.Targets.PrimaryDying
            && ctx.IsReady(BardAction.Stormbite))
        {
            return ctx.Gcd(BardAction.Stormbite, targetId, prePull: true);
        }

        return ctx.IsReady(BardAction.BurstShot)
            ? ctx.Gcd(BardAction.BurstShot, targetId, prePull: true)
            : ResolverResult.StopLane;
    }

    // 2. 紧急 DoT 安全续期：优先响应显式强制续毒命令；主/副目标双 DoT 临期或猛者尾段对齐高倍率快照、军神尾段防断时强制续期。
    private static ResolverResult EmergencyDotSafety(in BardContext ctx)
    {
        if (ctx.Control.HasRequestedForceIronJaws(ctx.SampledAtMs)
            && !ctx.Targets.PrimaryDotBlacklisted
            && ctx.Targets.PrimaryCausticRemainingMs > 0
            && ctx.Targets.PrimaryStormRemainingMs > 0
            && ctx.IsReady(BardAction.IronJaws))
        {
            return ctx.Gcd(BardAction.IronJaws, ctx.Targets.Primary.ObjectId);
        }

        if (!CanMaintainDots(in ctx) || !ctx.IsReady(BardAction.IronJaws))
            return ResolverResult.NoDecision;

        var fightRemainingMs = ctx.FightRemainingMs;
        if (fightRemainingMs < 8_000 || ctx.NextDowntimeInMs < 6_000)
            return ResolverResult.NoDecision;

        var effectiveRemainingMs = Math.Min(fightRemainingMs, ctx.NextDowntimeInMs);
        var minSafetyMs = Math.Max(ctx.IronJawsSafetyMs, 3_000L);

        if (!ctx.Targets.PrimaryDotBlacklisted && !ctx.Targets.PrimaryDying)
        {
            var caustic = ctx.Targets.PrimaryCausticRemainingMs;
            var storm = ctx.Targets.PrimaryStormRemainingMs;
            if (caustic > 0 && storm > 0)
            {
                var low = Math.Min(caustic, storm);
                var primaryLifeMs = Math.Min(fightRemainingMs, TargetDespawnRemainingMs(in ctx, ctx.Targets.Primary.DataId));
                if (ShouldEmergencyRefreshDots(in ctx, low, minSafetyMs, primaryLifeMs))
                    return ctx.Gcd(BardAction.IronJaws, ctx.Targets.Primary.ObjectId);
            }
        }

        if (CanMaintainSecondaryDot(in ctx))
        {
            var secCaustic = ctx.Targets.SecondaryCausticRemainingMs;
            var secStorm = ctx.Targets.SecondaryStormRemainingMs;
            if (secCaustic > 0 && secStorm > 0)
            {
                var secId = ctx.Targets.SecondaryDotTarget.ObjectId;
                var secLow = Math.Min(secCaustic, secStorm);
                var secondaryLifeMs = Math.Min(fightRemainingMs, TargetDespawnRemainingMs(in ctx, ctx.Targets.SecondaryDotTarget.DataId));
                if (ShouldEmergencyRefreshDots(in ctx, secLow, minSafetyMs, secondaryLifeMs)
                    && ctx.IsReady(BardAction.IronJaws, secId))
                {
                    return ctx.Gcd(BardAction.IronJaws, secId);
                }
            }
        }

        return ResolverResult.NoDecision;
    }

    private static bool ShouldEmergencyRefreshDots(in BardContext ctx, long lowMs, long minSafetyMs, long effectiveLifeMs)
    {
        var safetyHit = ctx.IronJawsSafetyMs > 0 && lowMs <= minSafetyMs;
        var ragingRemainingMs = ctx.RagingRemainingMs;
        // 本窗开始前施加的 DoT，快照里不含猛者：`剩余 < DoT 时长 - 猛者时长 + 猛者剩余` 即"施加于开窗之前"。
        var snapshotPredatesWindow = lowMs < BardJobFacts.DotDurationMs - RagingStrikesDurationMs + ragingRemainingMs;
        var ragingSnapshot = ragingRemainingMs is > 0 and <= RagingDotSnapshotLeadMs
            && snapshotPredatesWindow
            && effectiveLifeMs >= 15_000;
        var armysSafety = ctx.ActiveSong == BardSong.ArmysPaeon && lowMs <= minSafetyMs;
        return safetyHit || ragingSnapshot || armysSafety;
    }

    private static int EffectiveAoeCount(in BardContext ctx) =>
        ctx.Frame.AoeDisabled ? 1 : Math.Max(ctx.Targets.AoeCircleCount, ctx.Targets.AoeConeCount);

    private static long TargetDespawnRemainingMs(in BardContext ctx, uint dataId) =>
        ctx.Timeline.TargetDespawnMs(dataId, ctx.TimelineNowMs) is { } despawnMs
            ? Math.Max(0L, despawnMs - ctx.TimelineNowMs)
            : long.MaxValue;

    // 3. 临期预备抢救：仅剩不足两个 GCD 时立刻兑现爆裂箭/纷乱箭/返场余音/共鸣箭，杜绝过期浪费。
    private static ResolverResult UrgentProcRescue(in BardContext ctx)
    {
        var targetId = ctx.Targets.Primary.ObjectId;

        if (ctx.BlastArrowRemainingMs is > 0 and <= ProcExpiryUrgentMs && ctx.IsReady(BardAction.BlastArrow))
            return ctx.Gcd(BardAction.BlastArrow, targetId);

        var barrageMs = ctx.BarrageRemainingMs;
        if (barrageMs is > 0 and <= ProcExpiryUrgentMs)
        {
            var barrageResult = BarrageEmpower(in ctx);
            if (barrageResult.Outcome != ResolverOutcome.NoDecision)
                return barrageResult;
        }

        if (ctx.RadiantEncoreRemainingMs is > 0 and <= ProcExpiryUrgentMs && ctx.IsReady(BardAction.RadiantEncore))
            return ctx.Gcd(BardAction.RadiantEncore, targetId);

        if (ctx.ResonantArrowRemainingMs is > 0 and <= ProcExpiryUrgentMs && ctx.IsReady(BardAction.ResonantArrow))
            return ctx.Gcd(BardAction.ResonantArrow, targetId);

        return ResolverResult.NoDecision;
    }

    // 4. 纷乱箭强化（置于终结技前、避免 10 秒窗超时）：>=3 目标优先影噬箭，否则优先三段辉煌箭。
    private static ResolverResult BarrageEmpower(in BardContext ctx)
    {
        if (!ctx.HasBarrage)
            return ResolverResult.NoDecision;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (!ctx.Frame.AoeDisabled && ctx.Targets.AoeCircleCount >= 3 && ctx.IsReady(BardAction.Shadowbite))
            return ctx.Gcd(BardAction.Shadowbite, targetId);

        if (ctx.IsReady(BardAction.RefulgentArrow))
            return ctx.Gcd(BardAction.RefulgentArrow, targetId);

        if (!ctx.Frame.AoeDisabled && ctx.Targets.AoeCircleCount >= 2 && ctx.IsReady(BardAction.Shadowbite))
            return ctx.Gcd(BardAction.Shadowbite, targetId);

        return ResolverResult.NoDecision;
    }

    // 5. 高威力爆发终结技：在满爆发窗内按 3尾音返场(1100) -> 爆裂箭(700) -> 1-2尾音返场 -> 共鸣箭(640) 兑现；爆发头未落齐或临近爆发时短暂暂缓。
    private static ResolverResult BurstFinishers(in BardContext ctx)
    {
        var fightRemainingMs = ctx.FightRemainingMs;
        if ((ctx.BurstHeadPending || ctx.IsBarragePending) && fightRemainingMs > 5_000)
            return ResolverResult.NoDecision;

        var targetId = ctx.Targets.Primary.ObjectId;
        var inBurst = ctx.InFullBurst || ctx.HasRaidBuffActive;
        var burstSoon = ctx.RagingRemainingMs == 0 && ctx.TimeToNextBurstMs is > 0 and <= 7_500;
        var fightEndingSoon = fightRemainingMs <= 6_000 || ctx.NextDowntimeInMs <= 4_500;

        if (!inBurst && burstSoon && !fightEndingSoon)
            return ResolverResult.NoDecision;

        var encoreMs = ctx.RadiantEncoreRemainingMs;
        if (encoreMs > 0 && ctx.RadiantEncoreStacks >= 3 && ctx.IsReady(BardAction.RadiantEncore))
            return ctx.Gcd(BardAction.RadiantEncore, targetId);

        if (ctx.BlastArrowRemainingMs > 0 && ctx.IsReady(BardAction.BlastArrow))
            return ctx.Gcd(BardAction.BlastArrow, targetId);

        if (encoreMs > 0 && ctx.IsReady(BardAction.RadiantEncore))
            return ctx.Gcd(BardAction.RadiantEncore, targetId);

        if (ctx.ResonantArrowRemainingMs > 0 && ctx.IsReady(BardAction.ResonantArrow))
            return ctx.Gcd(BardAction.ResonantArrow, targetId);

        return ResolverResult.NoDecision;
    }

    // 6. 绝峰箭：优先响应显式泻绝峰命令；受留绝峰开关约束，满 100 防溢出（临近爆发极短暂缓），>=80 对齐猛者/团辅尾段，停手 <6s 支持 >=60 保底泄尽。
    private static ResolverResult ApexArrow(in BardContext ctx)
    {
        var soulVoice = ctx.SoulVoice;
        if (ctx.Control.TryGetRequestedApexDumpThreshold(ctx.SampledAtMs, out var forcedDumpMinSv)
            && soulVoice >= forcedDumpMinSv
            && ctx.IsReady(BardAction.ApexArrow))
        {
            return ctx.Gcd(BardAction.ApexArrow, ctx.Targets.Primary.ObjectId);
        }

        var fightRemainingMs = ctx.FightRemainingMs;
        var lastGcdMinSv = EffectiveAoeCount(in ctx) >= 2 ? (byte)25 : (ctx.HasHawksEye ? (byte)40 : (byte)35);
        var lastGcdDump = fightRemainingMs < 3_000 && soulVoice >= lastGcdMinSv;
        if (ctx.HoldApex || (!lastGcdDump && soulVoice < 40) || !ctx.IsReady(BardAction.ApexArrow))
            return ResolverResult.NoDecision;

        var ragingMs = ctx.RagingRemainingMs;
        var timeToNextBurstMs = ctx.TimeToNextBurstMs;
        var burstWillOpen = !ctx.BurstBlocked
            && !ctx.Runtime.IsBurstLockedForRecovery(ctx.SampledAtMs)
            && !ctx.IsBlocked(BardAction.RagingStrikes);

        var downtimeLowDump = ctx.NextDowntimeInMs < 6_000
            && soulVoice >= 60
            && (!burstWillOpen || ragingMs > 0 || timeToNextBurstMs > 30_000);
        if (!lastGcdDump && !downtimeLowDump && soulVoice < 80)
            return ResolverResult.NoDecision;

        if (fightRemainingMs < 8_000 || ctx.NextDowntimeInMs < 6_000)
            return ctx.Gcd(BardAction.ApexArrow, ctx.Targets.Primary.ObjectId);

        if (ctx.BurstHeadPending)
            return ResolverResult.NoDecision;

        if (burstWillOpen)
        {
            if (ragingMs >= ApexRagingRemainingHoldMs && soulVoice < 100)
                return ResolverResult.NoDecision;

            if (ragingMs == 0 && soulVoice < 100 && timeToNextBurstMs is > 0 and < ApexRagingCooldownHoldMs)
                return ResolverResult.NoDecision;

            if (ragingMs == 0 && soulVoice >= 100 && timeToNextBurstMs is > 0 and <= ApexCapHoldBeforeBurstMs)
                return ResolverResult.NoDecision;
        }

        // 贤者剩 21～19 秒时兑现本轮绝峰与爆裂，避免等满魂太晚，挤掉下轮爆发。
        // 43/43/34 周期此时距猛者约 52 秒，时间轴提前开窗时保留魂声。
        var balladSpend = ctx.ActiveSong == BardSong.MagesBallad
            && ctx.SongRemainingMs is > 18_000 and <= 21_000
            && timeToNextBurstMs >= ApexRebuildLeadMs;
        if (balladSpend || soulVoice >= 100
            || (soulVoice >= 80 && (ragingMs is > 0 and < ApexRagingRemainingHoldMs
                || (ctx.AnyRaidBuffRemainingMs is > 0 and < 6_000 && !ctx.BurstHeadPending))))
        {
            return ctx.Gcd(BardAction.ApexArrow, ctx.Targets.Primary.ObjectId);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 双目标 DoT 施加与维护：尊重 DoT 开关、限时抑制、TTK/停手与时间轴黑名单。
    private static ResolverResult DotMaintenance(in BardContext ctx)
    {
        var effectiveRemainingMs = Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs);
        if (ctx.FightRemainingMs < MinDotApplyLifeMs || ctx.NextDowntimeInMs < MinDotApplyBeforeDowntimeMs)
            return ResolverResult.NoDecision;

        var aoeCount = EffectiveAoeCount(in ctx);
        if (aoeCount >= 5)
            return ResolverResult.NoDecision;

        if (!ctx.Targets.PrimaryDotBlacklisted && !ctx.Targets.PrimaryDying)
        {
            var primaryLifeMs = Math.Min(effectiveRemainingMs, TargetDespawnRemainingMs(in ctx, ctx.Targets.Primary.DataId));
            var primaryResult = TryMaintainDots(
                in ctx,
                ctx.Targets.Primary.ObjectId,
                ctx.Targets.PrimaryCausticRemainingMs,
                ctx.Targets.PrimaryStormRemainingMs,
                targetOverride: null,
                aoeCount,
                primaryLifeMs);
            if (primaryResult.Outcome != ResolverOutcome.NoDecision)
                return primaryResult;
        }

        if (CanMaintainSecondaryDot(in ctx))
        {
            var secondaryId = ctx.Targets.SecondaryDotTarget.ObjectId;
            var secondaryLifeMs = Math.Min(effectiveRemainingMs, TargetDespawnRemainingMs(in ctx, ctx.Targets.SecondaryDotTarget.DataId));
            var secondaryResult = TryMaintainDots(
                in ctx,
                secondaryId,
                ctx.Targets.SecondaryCausticRemainingMs,
                ctx.Targets.SecondaryStormRemainingMs,
                targetOverride: secondaryId,
                aoeCount,
                secondaryLifeMs);
            if (secondaryResult.Outcome != ResolverOutcome.NoDecision)
                return secondaryResult;
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult TryMaintainDots(
        in BardContext ctx,
        ulong targetId,
        long causticMs,
        long stormMs,
        ulong? targetOverride,
        int aoeCount,
        long targetLifeMs)
    {
        if (causticMs > 0 && stormMs > 0)
        {
            if (Math.Min(causticMs, stormMs) <= NormalDotRefreshMs && ctx.IsReady(BardAction.IronJaws, targetOverride))
                return ctx.Gcd(BardAction.IronJaws, targetId);
            return ResolverResult.NoDecision;
        }

        // 4+ 目标群怪新铺单毒收益恒负。
        if (aoeCount >= 4)
            return ResolverResult.NoDecision;

        if (stormMs == 0 && targetLifeMs >= MinDotApplyLifeMs && ctx.IsReady(BardAction.Stormbite, targetOverride))
            return ctx.Gcd(BardAction.Stormbite, targetId);

        if (causticMs == 0 && targetLifeMs >= MinDotApplyLifeMs && ctx.IsReady(BardAction.CausticBite, targetOverride))
            return ctx.Gcd(BardAction.CausticBite, targetId);

        return ResolverResult.NoDecision;
    }

    // 8. AoE 与常规触发填充：影噬箭 (>=2 圆) -> 百首龙牙箭 (>=2 扇) -> 辉煌箭 (鹰眼) -> 爆发射击保底。
    private static ResolverResult AoeAndFiller(in BardContext ctx)
    {
        if (ctx.IsBarragePending)
            return ResolverResult.NoDecision;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (!ctx.Frame.AoeDisabled && ctx.Targets.AoeCircleCount >= 2 && ctx.IsReady(BardAction.Shadowbite))
            return ctx.Gcd(BardAction.Shadowbite, targetId);

        // 2 目标分散且已持有鹰眼触发时，先打辉煌箭消耗触发再用百首龙牙箭，避免 35% 新触发覆盖浪费。
        if (!ctx.Frame.AoeDisabled
            && ctx.Targets.AoeCircleCount < 2
            && ctx.Targets.AoeConeCount == 2
            && ctx.HasHawksEye
            && ctx.IsReady(BardAction.RefulgentArrow))
        {
            return ctx.Gcd(BardAction.RefulgentArrow, targetId);
        }

        if (!ctx.Frame.AoeDisabled && ctx.Targets.AoeConeCount >= 2)
        {
            var primary = ctx.Targets.Primary;
            if (TargetQuery.CanReach(
                    ctx.Frame,
                    BardActions.EntryOf(BardAction.Ladonsbite).Key,
                    in primary,
                    BardTargetAnalyzer.AoeConeRangeYalms)
                && ctx.IsReady(BardAction.Ladonsbite))
            {
                return ctx.Gcd(BardAction.Ladonsbite, targetId);
            }
        }

        if (ctx.IsReady(BardAction.RefulgentArrow))
            return ctx.Gcd(BardAction.RefulgentArrow, targetId);

        return ctx.IsReady(BardAction.BurstShot)
            ? ctx.Gcd(BardAction.BurstShot, targetId)
            : ResolverResult.NoDecision;
    }
}

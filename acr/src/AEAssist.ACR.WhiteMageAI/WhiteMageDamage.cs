using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.WhiteMage;
using static AEAssist.ACR.WhiteMageAI.WhiteMagePolicy;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>以纯优先级规则链、时间轴前瞻与团辅对齐裁决白魔法师伤害 GCD 与 oGCD（零堆分配）。</summary>
internal static class WhiteMageDamage
{
    internal static bool NeedsLilyCapProtection(WhiteMageGauge? gauge, long queueMs) =>
        gauge is { Lily: >= LilyCap }
        || gauge is { Lily: LilyCap - 1 } lilies && lilies.LilyRemainingMs <= 2_500 + Math.Max(0, queueMs);

    private const long DotRefreshMs = 2400;
    private const long DotMovementRefreshMs = 7500;
    private const long OpenerPresenceMs = 5000;
    private const long SacredSightRescueMs = 4500;
    private const long LilyNearCapMs = 3500;
    private const long MiseryPoolWindowMs = 28_000;
    private const long FightEndDumpMs = 10_000;
    private const long DowntimeDumpMs = 4_000;
    private const long MinDotLifeFightEndMs = 12_000;
    private const long MinDotLifeDowntimeMs = 12_000;
    private const long DowntimeLilyBankWindowMs = 45_000;
    private const int MultiDotMaxTargets = 4;
    private const int DyingTrashHpPercent = 5;
    private const int DyingDungeonTargetHpPercent = 25;
    private const uint LucidDreamingStatus = 1204;
    private const long AssizeBurstHoldMs = 5_000;
    private const long AssizeCooldownMs = 40_000;
    private static readonly uint[] GlareIVFollowUpIds = [GlareIV.CanonicalId];
    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: OpenerPresenceMs,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: MiseryPoolWindowMs,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true);

    private static readonly PriorityRule<GcdContext>[] NoTargetGcdRules =
    [
        new("whm.gcd.holy", static (in GcdContext ctx) =>
            ctx.CanHoly ? IntentBuild.Gcd(Holy.Key, ActionTarget.Self) : ResolverResult.NoDecision),
        new("whm.gcd.lily-blood-feed", static (in GcdContext ctx) =>
            ctx.AllowLilyForDamage
            && ctx.Frame.Encounter.InCombat == true
            && ctx.Level >= BloodLilyLevel
            && ctx.Gauge is { Lily: > 0, BloodLily: < LilyCap }
                ? ctx.SelectLilySpell()
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<GcdContext>[] TargetGcdRules =
    [
        new("whm.gcd.glare4-rescue", static (in GcdContext ctx) =>
            ctx.GlareExpiring ? IntentBuild.Gcd(GlareIV.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
        new("whm.gcd.misery", static (in GcdContext ctx) =>
            ctx.MiseryValue is var miseryValue && miseryValue > 0
            && miseryValue >= Math.Max(ctx.GlareValue, ctx.HolyPotency)
            && !ctx.HoldMisery
                ? IntentBuild.Gcd(Misery.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("whm.gcd.lily-cap-rescue", static (in GcdContext ctx) =>
            ctx.ShouldRescueLilyCap
                ? ctx.SelectLilySpell()
                : ResolverResult.NoDecision),
        new("whm.gcd.dot-primary", static (in GcdContext ctx) =>
            ctx.ShouldRefreshPrimaryDot
                ? IntentBuild.Gcd(Dot.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("whm.gcd.glare4", static (in GcdContext ctx) =>
            ctx.GlareValue is var glareValue && glareValue > 0 && glareValue >= ctx.HolyPotency
                ? IntentBuild.Gcd(GlareIV.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("whm.gcd.dot-secondary", static (in GcdContext ctx) =>
            ctx.SecondaryDotTargetId is var secondaryId and not 0
                ? IntentBuild.Gcd(Dot.Key, ActionTarget.ForObjectId(secondaryId))
                : ResolverResult.NoDecision),
        new("whm.gcd.lily-blood-feed", static (in GcdContext ctx) =>
            ctx.ShouldSpendLilyForBloodState
                ? ctx.SelectLilySpell()
                : ResolverResult.NoDecision),
        new("whm.gcd.holy", static (in GcdContext ctx) =>
            ctx.CanHoly ? IntentBuild.Gcd(Holy.Key, ActionTarget.Self) : ResolverResult.NoDecision),
        new("whm.gcd.filler", static (in GcdContext ctx) =>
            ctx.CanCastFiller ? IntentBuild.Gcd(Filler.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
    ];

    private static readonly PriorityPhase<GcdContext>[] GcdPhases =
    [
        PriorityPhase<GcdContext>.Table(
            guard: static (in GcdContext ctx) => !ctx.HasTarget,
            NoTargetGcdRules),
        PriorityPhase<GcdContext>.Table(
            guard: static (in GcdContext ctx) => ctx.HasTarget,
            TargetGcdRules),
        PriorityPhase<GcdContext>.Rule(
            "whm.gcd.dot-movement",
            static (in GcdContext ctx) =>
                ctx.ShouldRefreshMovementDot
                    ? IntentBuild.Gcd(Dot.Key, ctx.PrimaryTarget)
                    : ResolverResult.NoDecision,
            guard: static (in GcdContext ctx) => ctx.HasTarget && ctx.CannotHardcast),
    ];

    private static readonly PriorityRule<OgcdContext>[] OgcdRules =
    [
        new("whm.ogcd.potion", static (in OgcdContext ctx) =>
            ctx.ShouldPotion ? IntentBuild.Potion(Potion.Key) : ResolverResult.NoDecision),
        new("whm.ogcd.presence", static (in OgcdContext ctx) =>
            ctx.ShouldPresence ? IntentBuild.Ogcd(Presence.Key, target: ActionTarget.Self) : ResolverResult.NoDecision),
        new("whm.ogcd.assize", static (in OgcdContext ctx) =>
            ctx.ShouldAssize ? IntentBuild.Ogcd(Assize.Key, target: ActionTarget.Self) : ResolverResult.NoDecision),
    ];

    public static ResolverResult Gcd(
        ICombatFrame frame,
        byte level,
        WhiteMageGauge? gauge,
        AcrTimelineView timeline,
        in WhiteMageTrackerSnapshot tracker,
        bool allowLilyForDamage,
        bool dungeonSaveBurst,
        out string? ruleId) =>
        Gcd(frame, level, gauge, timeline, in tracker, allowLilyForDamage, dungeonSaveBurst, usePotion: false, out ruleId);

    public static ResolverResult Gcd(
        ICombatFrame frame,
        byte level,
        WhiteMageGauge? gauge,
        AcrTimelineView timeline,
        in WhiteMageTrackerSnapshot tracker,
        bool allowLilyForDamage,
        bool dungeonSaveBurst,
        bool usePotion,
        out string? ruleId,
        EntitySnapshot? aimedAt = null)
    {
        bool hasTarget;
        EntitySnapshot target;
        ulong? nativeTarget;
        if (aimedAt is { } explicitTarget)
        {
            hasTarget = true;
            target = explicitTarget;
            nativeTarget = explicitTarget.IsHostile == true ? null : (ulong?)explicitTarget.ObjectId;
        }
        else
        {
            hasTarget = AttackTarget(frame, out target, out nativeTarget);
        }

        var ctx = new GcdContext(
            frame,
            level,
            gauge,
            timeline,
            tracker,
            allowLilyForDamage,
            dungeonSaveBurst,
            usePotion,
            hasTarget,
            target,
            nativeTarget);

        return PriorityChain.EvaluatePhases(GcdPhases, in ctx, out ruleId);
    }

    public static ResolverResult Ogcd(
        ICombatFrame frame,
        byte level,
        AcrTimelineView timeline,
        in WhiteMageTrackerSnapshot tracker,
        bool dungeonSaveBurst,
        bool usePotion,
        out string? ruleId)
    {
        var hasTarget = AttackTarget(frame, out var target, out _);
        var ctx = new OgcdContext(frame, level, timeline, tracker, dungeonSaveBurst, usePotion, hasTarget, target);
        return PriorityChain.Evaluate(OgcdRules, in ctx, out ruleId);
    }

    private static bool TryFindDungeonTrashHostile(ICombatFrame frame, out EntitySnapshot enemy)
    {
        enemy = default;
        if (frame.Encounter.IsDungeon != true || frame.Encounter.InBossBattle == true)
            return false;

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile == true
                && !entity.IsInvincible
                && entity.IsTargetable == true
                && entity.IsDead != true
                && entity.InCombat == true
                && DungeonTrashQuery.IsDungeonTrash(frame, in entity))
            {
                enemy = entity;
                return true;
            }
        }

        return false;
    }

    private static BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView timeline,
        in WhiteMageTrackerSnapshot tracker,
        long timelineNowMs,
        long leadMs = 0,
        long? cachedRaidRemainingMs = null,
        bool? hasPresenceOverride = null,
        long? presenceCdOverride = null)
    {
        var hasPresence = hasPresenceOverride ?? HasStatus(frame, frame.Player.ObjectId, PresenceStatus);
        long? presenceCd = presenceCdOverride;
        if (presenceCd is null)
        {
            var cd = Ready(frame, Presence)
                ? 0L
                : (FrameQuery.Action(frame, Presence.Key)?.CooldownRemainingMs ?? long.MaxValue);
            if (cd is >= 0 and < long.MaxValue)
                presenceCd = cd;
        }

        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            tracker.BurstCadence,
            hasPresence,
            presenceCd,
            in BurstOptions,
            leadMs: leadMs,
            cachedRaidRemainingMs: cachedRaidRemainingMs);
    }

    private static bool ShouldHoldMisery(
        ICombatFrame frame,
        in EntitySnapshot target,
        WhiteMageGauge? gauge,
        AcrTimelineView timeline,
        in WhiteMageTrackerSnapshot tracker,
        long timelineNowMs,
        long gcdMs,
        long gcdLeadMs,
        bool canHoly,
        bool usePotion,
        bool hasInstantGlare,
        bool hasAlternativeGcd)
    {
        // 满红花时防溢出需要先打苦难，再用下一轮 GCD 消耗蓝花。
        if (frame.BurstDisabled || NeedsLilyCapProtection(gauge, gcdLeadMs + gcdMs))
            return false;

        var self = frame.Player.ObjectId;
        var hasPresenceBuff = HasStatus(frame, self, PresenceStatus);
        var raidBuffRem = RaidBuffQuery.ActiveRemainingMs(frame, target.ObjectId, excludePlayerSource: true);
        var presenceState = FrameQuery.Action(frame, Presence.Key);
        var presenceReady = Ready(frame, Presence);
        var presenceCd = presenceReady ? 0L : (presenceState?.CooldownRemainingMs ?? long.MaxValue);
        var burstWindow = ReadBurstWindow(
            frame,
            target,
            timeline,
            in tracker,
            timelineNowMs,
            leadMs: gcdLeadMs,
            cachedRaidRemainingMs: raidBuffRem,
            hasPresenceOverride: hasPresenceBuff,
            presenceCdOverride: presenceCd is >= 0 and < long.MaxValue ? presenceCd : null);

        // 爆发药已就绪且手头有瞬发闪飒时，先打闪飒开出稳定织入窗喝药，再让 1400 威力苦难吃满强化药加成。
        var fightRemainingMs = timeline.FightRemainingMs(frame, timelineNowMs);
        var nextDowntimeInMs = timeline.EffectiveDowntimeInMs(frame, timelineNowMs, target.ObjectId != 0);
        if (usePotion
            && hasInstantGlare
            && TargetQuery.IsBossOrHighEndTarget(frame, in target)
            && (FrameQuery.OwnedStatusRemaining(frame, self, BurstPotionGuard.MedicatedStatusId) ?? 0) <= 0
            && !FrameQuery.RecentlyUsedAction(frame, Potion.Key, BurstPotionGuard.HoldMs)
            && FrameQuery.ActionReady(frame, Potion.Key)
            && timeline.IsBurstAllowed(timelineNowMs)
            && fightRemainingMs > BurstPotionGuard.DefaultMinRemainingMs
            && nextDowntimeInMs > BurstPotionGuard.DefaultMinRemainingMs)
        {
            var inTwoMinutePhase = burstWindow.IsInTwoMinuteBurstPhase(timeline, tracker.BurstCadence.HasOwnBurst);
            if (inTwoMinutePhase)
                return true;
        }

        // 单人无团辅队友且时间轴未声明爆发窗时立即打出，保证单人木桩合约。
        var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
        if (!hasPartyBuffer && !timeline.HasBurstWindows)
            return false;

        var hasPartySupport = raidBuffRem > 0;
        var waitingForCycleSupport = hasPartyBuffer
            && !hasPartySupport
            && burstWindow.IsWaitingForOpenerBurst(
                timeline,
                timelineNowMs,
                OpenerPresenceMs,
                tracker.BurstCadence.HasOwnBurst,
                leadMs: gcdLeadMs);
        var inTimelineBurst = burstWindow.IsTimelineAllowed
            && !waitingForCycleSupport
            && burstWindow.RemainingMs > 0;

        // 已处于队友真实团辅窗内时立即打出。
        if (hasPartySupport)
            return false;
        // 神速咏唱仅为 0.8× 急速而非增伤；无临近队友团辅时立即打出，若队友团辅即将在 5.5s 内落齐则短暂等待。
        if (hasPresenceBuff)
        {
            var waitingForImminentPartyBuff = hasPartyBuffer
                && hasAlternativeGcd
                && (frame.Player.CurrentMp ?? 0u) >= 800
                && (waitingForCycleSupport
                    || (burstWindow.ExpectedInMs is > 0 and <= 5_500 && fightRemainingMs > 8_000 && nextDowntimeInMs > 8_000));
            return waitingForImminentPartyBuff;
        }
        if (burstWindow.RemainingMs > 0 && !waitingForCycleSupport)
        {
            // 已身处时间轴爆发窗但队友团辅尚未落齐：若神速或团辅即将在短窗内落齐则短暂等待；否则立即打出。
            var presenceWaitCapMs = burstWindow.RemainingMs >= presenceCd + 8_000 ? 5_500L : 3_500L;
            return hasAlternativeGcd
                && (frame.Player.CurrentMp ?? 0u) >= 800
                && presenceCd is >= 0 && presenceCd <= presenceWaitCapMs
                && timeline.IsBurstAllowed(timelineNowMs + gcdLeadMs);
        }

        // 刚进入时间轴允许爆发窗，但神速咏唱正准备在 1-2 个 GCD 内转好：等神速咏唱/团辅落齐再打。
        if (inTimelineBurst && !presenceReady && presenceCd > 12_000)
            return false;

        var nextBurstInMs = EstimateNextBurstInMs(timeline, timelineNowMs, gcdLeadMs, presenceCd, inTimelineBurst, waitingForCycleSupport, in burstWindow);

        if (fightRemainingMs <= FightEndDumpMs || nextBurstInMs >= fightRemainingMs - 5000)
            return false;
        if (nextDowntimeInMs <= DowntimeDumpMs && nextBurstInMs > nextDowntimeInMs)
            return false;

        // MP 保护：低蓝时不为了攒苦难而透支 MP 导致断天辉或空转。
        var mp = frame.Player.CurrentMp ?? 0u;
        var lilies = gauge?.Lily ?? 0;
        var lilySafeForCycleWait = lilies < LilyCap
            && (lilies < LilyCap - 1 || (gauge?.LilyRemainingMs ?? 0) > nextBurstInMs);
        if (waitingForCycleSupport && lilySafeForCycleWait && nextBurstInMs is > 0 and <= OpenerPresenceMs)
            return true;

        if (!hasAlternativeGcd)
            return false;

        var poolCapMs = MiseryPoolWindowMs;

        // 停在爆发窗临近区间且蓝量充裕时，把血百合攒进 2m 团辅与神速咏唱窗内打出。
        if (nextBurstInMs > 0 && nextBurstInMs <= poolCapMs)
        {
            var requiredMp = nextBurstInMs <= 12_000 ? 800u : 1600u;
            if (mp >= requiredMp && (lilies < LilyCap || nextBurstInMs <= 10_000))
                return true;
        }

        // 神速咏唱马上就绪（<= 1 GCD）且在允许爆发窗内时，等 1 拍先开神速。
        if (mp >= 800 && presenceCd is >= 0 and <= 3000 && timeline.IsBurstAllowed(timelineNowMs + gcdLeadMs))
            return true;

        return false;
    }

    private static long EstimateNextBurstInMs(
        AcrTimelineView timeline,
        long timelineNowMs,
        long gcdLeadMs,
        long presenceCd,
        bool inTimelineBurst,
        bool waitingForCycleSupport,
        in BurstWindowSnapshot burstWindow)
    {
        if (waitingForCycleSupport)
            return timeline.HasBurstWindows && burstWindow.ExpectedInMs is > 0 and var settledWait
                ? settledWait
                : Math.Max(0L, OpenerPresenceMs - (timelineNowMs + gcdLeadMs));

        if (timeline.HasBurstWindows)
        {
            if (inTimelineBurst || timeline.CurrentAllowedBurstEndMs(timelineNowMs + gcdLeadMs) is not null)
                return presenceCd < 15_000 ? presenceCd : 0;
            var nextAllowed = burstWindow.ExpectedInMs is > 0 and var settledIn
                ? settledIn
                : timeline.NextAllowedBurstInMs(timelineNowMs + gcdLeadMs);
            return presenceCd < long.MaxValue ? Math.Max(presenceCd, nextAllowed) : nextAllowed;
        }

        if (burstWindow.ExpectedInMs is > 0 and var partyExpected)
            return presenceCd is >= 0 and < long.MaxValue ? Math.Min(presenceCd, partyExpected) : partyExpected;

        if (presenceCd is >= 0 and < long.MaxValue)
            return presenceCd;

        if (burstWindow.UntilNextBurstMs > 0)
            return burstWindow.UntilNextBurstMs;

        if (!burstWindow.HasOpenedBurst && timelineNowMs + gcdLeadMs < OpenerPresenceMs)
            return OpenerPresenceMs - (timelineNowMs + gcdLeadMs);

        return long.MaxValue;
    }

    private static bool TryComputeDotMinLifeMs(in SimulatedActionSpec dotSpec, float comparisonPotency, out long minLifeMs)
    {
        minLifeMs = MinDotLifeFightEndMs;
        if (dotSpec.AppliedStatuses is not { Count: > 0 } statuses)
            return false;

        var dot = statuses[0];
        if (dot.Potency <= 0 || dot.DurationMs <= 0)
            return false;

        var tickIntervalMs = dot.TickIntervalMs > 0 ? dot.TickIntervalMs : 3_000L;
        var totalTicks = dot.DurationMs / tickIntervalMs;
        var totalPotency = dotSpec.Potency + dot.Potency * totalTicks;
        if (totalPotency <= comparisonPotency)
            return false;

        var neededAfterHit = comparisonPotency - dotSpec.Potency;
        var minTicks = neededAfterHit <= 0f
            ? 1L
            : (long)Math.Floor(neededAfterHit / dot.Potency) + 1L;
        minLifeMs = Math.Min(dot.DurationMs, Math.Max(MinDotLifeFightEndMs, minTicks * tickIntervalMs));
        return true;
    }

    private static bool ShouldApplyDot(
        ICombatFrame frame,
        in EntitySnapshot target,
        long dotRemaining,
        AcrTimelineView timeline,
        long timelineNowMs,
        long fightRemainingMs,
        long nextDowntimeInMs,
        long minDotLifeMs,
        bool dungeonSaveBurst,
        in DungeonPackMetrics pack)
    {
        if (timeline.IsDotBlacklisted(target.DataId))
            return false;

        if (target.IsDummy == true && !timeline.HasFacts)
            return true;

        var requiredFightLifeMs = Math.Max(MinDotLifeFightEndMs, minDotLifeMs);
        var requiredDowntimeLifeMs = Math.Max(MinDotLifeDowntimeMs, minDotLifeMs);
        if (fightRemainingMs < requiredFightLifeMs || nextDowntimeInMs < requiredDowntimeLifeMs)
            return false;

        if (dotRemaining > 0 && (fightRemainingMs <= dotRemaining || nextDowntimeInMs <= dotRemaining))
            return false;

        if (timeline.TargetDespawnMs(target.DataId, timelineNowMs) is { } despawn && despawn - timelineNowMs < requiredFightLifeMs)
            return false;

        if (dungeonSaveBurst && pack.IsDungeonTrash
            && (pack.IsDyingPack() || FrameQuery.HpPercent(in target) is <= DyingDungeonTargetHpPercent))
            return false;

        if (!TargetQuery.IsBossOrHighEndTarget(frame, in target) && FrameQuery.HpPercent(in target) is <= DyingTrashHpPercent)
            return false;

        return true;
    }

    private static ulong FindSecondaryDotTarget(
        ICombatFrame frame,
        ulong primaryId,
        uint dotStatusId,
        long gcdLeadMs,
        AcrTimelineView timeline,
        long timelineNowMs,
        long fightRemainingMs,
        long nextDowntimeInMs,
        long minDotLifeMs,
        bool canHoly,
        bool dungeonSaveBurst,
        in DungeonPackMetrics pack)
    {
        Span<ulong> candidateIds = stackalloc ulong[8];
        var candidateCount = TargetSelection.Collect(frame, candidateIds);
        if (candidateCount <= 1 || candidateCount > MultiDotMaxTargets)
            return 0;

        for (var i = 0; i < candidateCount; i++)
        {
            var id = candidateIds[i];
            if (id == 0 || id == primaryId)
                continue;
            if (!FrameQuery.TryFindEntity(frame, id, out var candidate))
                continue;
            if (candidate.IsHostile != true || candidate.IsTargetable != true || candidate.IsDead != false)
                continue;
            if (canHoly && candidate.IsBoss != true && candidate.IsDummy != true)
                continue;
            if (FrameQuery.HitboxDistanceYalms(frame.Player, candidate) is { } dist && dist > AttackRange)
                continue;

            var remaining = FrameQuery.OwnedStatusRemaining(frame, candidate.ObjectId, dotStatusId) ?? 0;
            if (remaining > DotRefreshMs + gcdLeadMs)
                continue;
            if (!ShouldApplyDot(frame, in candidate, remaining, timeline, timelineNowMs, fightRemainingMs, nextDowntimeInMs, minDotLifeMs, dungeonSaveBurst, in pack))
                continue;

            return candidate.ObjectId;
        }

        return 0;
    }

    private static bool AttackTarget(ICombatFrame frame, out EntitySnapshot target, out ulong? nativeTarget) =>
        TargetQuery.TryAttackTarget(frame, out target, out nativeTarget, AttackRange);

    private static bool CanCastOnTarget(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget) =>
        CanCast(frame, entry) && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, entry.Key), nativeTarget);

    // AoE可用时，比较三次百合加一次苦难这一整组，避免为防溢出牺牲更高的AoE收益；
    // 即将进入停手转场时蓄留非临满百合以便停手期零损倾泻，常规期平滑倾泻百合喂养血百合，并在临近终战时防止无效孤立百合。
    private static bool ShouldSpendLilyForBlood(
        ICombatFrame frame,
        in EntitySnapshot target,
        byte level,
        float holyPotency,
        bool canHoly,
        WhiteMageGauge lilies,
        bool inBurstNow,
        long burstRemainingMs,
        long nextBurstInMs,
        long nextDowntimeInMs,
        long fightRemainingMs,
        long gcdMs)
    {
        // 即使百合已满，也必须留够每次消耗后再打苦难的 GCD。
        if (fightRemainingMs <= (LilyCap - lilies.BloodLily) * gcdMs)
            return false;

        if (!ShouldSpendCappedLily(frame, target, level, holyPotency, canHoly))
            return false;

        var extraLiliesNeeded = Math.Max(0, LilyCap - lilies.BloodLily - lilies.Lily);
        var timeToMiseryMs = extraLiliesNeeded > 0
            ? lilies.LilyRemainingMs + (extraLiliesNeeded - 1) * LilyIntervalMs + 3_000
            : 3_000;
        if (fightRemainingMs < timeToMiseryMs)
            return false;

        if (lilies.Lily >= LilyCap)
            return true;

        // 若当前差 1 朵红花且爆发窗剩余时长足够再落一发苦难，提前补出第 3 朵红花把苦难塞进团辅（含 3T 2800 威力苦难）。
        if (inBurstNow && lilies.BloodLily == LilyCap - 1 && burstRemainingMs >= gcdMs + 1_500 && fightRemainingMs >= 2 * gcdMs)
            return true;

        if (canHoly)
            return lilies.Lily == LilyCap - 1 && lilies.LilyRemainingMs <= LilyNearCapMs;

        if (inBurstNow)
            return lilies.Lily == LilyCap - 1 && lilies.LilyRemainingMs <= LilyNearCapMs;

        // 即将进入不可选中停手期时，保留非临满蓝花至停手期白嫖红花（若停手前有爆发窗且需补红花则照常补齐）。
        if (nextDowntimeInMs is > 0 and <= DowntimeLilyBankWindowMs)
        {
            if (lilies.Lily == LilyCap - 1 && lilies.LilyRemainingMs <= LilyNearCapMs)
                return true;

            var needForPreDowntimeBurst = nextBurstInMs is > 0 and < long.MaxValue
                && nextBurstInMs < nextDowntimeInMs
                && nextBurstInMs <= (LilyCap - lilies.BloodLily) * gcdMs + 3_000;
            return needForPreDowntimeBurst;
        }

        return true;
    }

    private static bool ShouldSpendCappedLily(ICombatFrame frame, in EntitySnapshot target, byte level, float holyPotency, bool canHoly) =>
        !canHoly || ExpectedHitPotency(frame, target, WhiteMageActionTable.Resolve(Misery, level)) >= (LilyCap + 1) * holyPotency;

    private static float ExpectedHitPotency(ICombatFrame frame, in EntitySnapshot target, SimulatedActionSpec? spec) =>
        spec is { } action
            ? action.Potency * (1 + Math.Max(0, CountHits(frame, target.PositionYalms, action.AoeRadiusYalms) - 1)
                * action.AoeSecondaryPotencyMultiplier)
            : 0;

    private static int CountHits(ICombatFrame frame, Vector3? origin, float radius) =>
        TargetQuery.CountHostileInCircle(frame.Entities.Span, origin, radius);

    private readonly ref struct GcdContext
    {
        private readonly WhiteMageTrackerSnapshot _tracker;

        public GcdContext(
            ICombatFrame frame,
            byte level,
            WhiteMageGauge? gauge,
            AcrTimelineView timeline,
            in WhiteMageTrackerSnapshot tracker,
            bool allowLilyForDamage,
            bool dungeonSaveBurst,
            bool usePotion,
            bool hasTarget,
            EntitySnapshot target,
            ulong? nativeTarget)
        {
            Frame = frame;
            Level = level;
            Gauge = gauge;
            Timeline = timeline;
            _tracker = tracker;
            TimelineNowMs = tracker.TimelineNowMs(frame);
            AllowLilyForDamage = allowLilyForDamage;
            DungeonSaveBurst = dungeonSaveBurst;
            UsePotion = usePotion;
            HasTarget = hasTarget;
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ICombatFrame Frame { get; }
        public byte Level { get; }
        public WhiteMageGauge? Gauge { get; }
        public AcrTimelineView Timeline { get; }
        public long TimelineNowMs { get; }
        public bool AllowLilyForDamage { get; }
        public bool DungeonSaveBurst { get; }
        public bool UsePotion { get; }
        public bool HasTarget { get; }
        public EntitySnapshot Target { get; }
        public ulong? NativeTarget { get; }

        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);
        public bool CannotHardcast => FrameQuery.CannotHardcast(Frame);
        private ulong SelfId => Frame.Player.ObjectId;
        private long GcdMs => Frame.ExecutionWindow.GcdDurationMs is > 0 and { } duration ? duration : 2500;
        private long GcdLeadMs => Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        private long FightRemainingMs => Timeline.FightRemainingMs(Frame, TimelineNowMs);
        private long NextDowntimeInMs => Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, HasTarget);
        private bool BloodFull => Gauge is { BloodLily: >= LilyCap };
        private bool HasSacredSight(out int stacks, out long remainingMs) =>
            StatusQuery.TryGetActive(Frame, SelfId, SacredSightStatus, out stacks, out remainingMs);
        private bool IsPresenceSacredSightPending =>
            Level >= SacredSightLevel
            && !HasSacredSight(out _, out _)
            && PendingEffectQuery.IsTransitionPending(Frame, Presence.Key, 1_500, GlareIVFollowUpIds);
        private SimulatedActionSpec? FillerSpec => WhiteMageActionTable.Resolve(Filler, Level);

        public float HolyPotency
        {
            get
            {
                var holy = CanCast(Frame, Holy) ? WhiteMageActionTable.Resolve(Holy, Level) : null;
                var hits = holy is { } area ? CountHits(Frame, Frame.Player.PositionYalms, area.AoeRadiusYalms) : 0;
                return holy?.Potency * hits ?? 0;
            }
        }

        public bool CanHoly
        {
            get
            {
                var holy = CanCast(Frame, Holy) ? WhiteMageActionTable.Resolve(Holy, Level) : null;
                if (holy is not { } area)
                    return false;

                var hits = CountHits(Frame, Frame.Player.PositionYalms, area.AoeRadiusYalms);
                var holyPotency = area.Potency * hits;
                return hits >= 2 && holyPotency >= (FillerSpec?.Potency ?? 0);
            }
        }

        private SimulatedActionSpec? GlareSpec =>
            HasSacredSight(out var stacks, out _) && stacks != 0 && CanCastOnTarget(Frame, GlareIV, NativeTarget)
                ? WhiteMageActionTable.Resolve(GlareIV, Level)
                : null;

        public bool GlareExpiring
        {
            get
            {
                if (!HasSacredSight(out var stacks, out var remaining) || stacks == 0 || remaining == long.MaxValue || !GlareSpec.HasValue)
                    return false;

                var glareStacks = Math.Max(1, stacks);
                return remaining <= Math.Max(SacredSightRescueMs, GcdMs * glareStacks + 1500);
            }
        }

        public float GlareValue
        {
            get
            {
                var target = Target;
                return ExpectedHitPotency(Frame, in target, GlareSpec);
            }
        }

        public float MiseryValue
        {
            get
            {
                if (!BloodFull || !CanCastOnTarget(Frame, Misery, NativeTarget))
                    return 0;

                var target = Target;
                return ExpectedHitPotency(Frame, in target, WhiteMageActionTable.Resolve(Misery, Level));
            }
        }

        private SimulatedActionSpec? DotSpec => WhiteMageActionTable.Resolve(Dot, Level);
        private uint DotStatusId => DotSpec?.AppliedStatuses is { Count: > 0 } statuses ? statuses[0].StatusId : 0u;
        private long DotRemainingMs => DotStatusId is var id and not 0
            ? FrameQuery.OwnedStatusRemaining(Frame, Target.ObjectId, id) ?? 0
            : 0;

        private DungeonPackMetrics Pack
        {
            get
            {
                var target = Target;
                return DungeonTrashQuery.Measure(Frame, in target);
            }
        }

        private bool SaveBurstOnDyingTrash
        {
            get
            {
                if (!DungeonSaveBurst)
                    return false;

                var target = Target;
                return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, Pack, FightRemainingMs);
            }
        }

        private float DotComparisonPotency => Math.Max(FillerSpec?.Potency ?? 0f, CanHoly ? HolyPotency : 0f);

        private bool MaintainPrimaryDot
        {
            get
            {
                if ((Target.IsBoss != true && Target.IsDummy != true && CanHoly) || DotSpec is not { } dotSpec)
                    return false;

                if (!TryComputeDotMinLifeMs(in dotSpec, DotComparisonPotency, out var minDotLifeMs))
                    return false;

                var target = Target;
                var pack = Pack;
                return ShouldApplyDot(Frame, in target, DotRemainingMs, Timeline, TimelineNowMs, FightRemainingMs, NextDowntimeInMs, minDotLifeMs, DungeonSaveBurst, in pack);
            }
        }

        public bool ShouldRefreshPrimaryDot =>
            MaintainPrimaryDot
            && (!IsPresenceSacredSightPending || DotRemainingMs == 0)
            && DotRemainingMs <= DotRefreshMs + GcdLeadMs
            && CanCastOnTarget(Frame, Dot, NativeTarget);

        public ulong SecondaryDotTargetId
        {
            get
            {
                if (CanHoly && Target.IsBoss != true && Target.IsDummy != true)
                    return 0;

                if (DotSpec is not { } dotSpec || !TryComputeDotMinLifeMs(in dotSpec, DotComparisonPotency, out var minDotLifeMs))
                    return 0;

                var dotStatusId = DotStatusId;
                if (dotStatusId == 0 || !CanCast(Frame, Dot))
                    return 0;

                var pack = Pack;
                return FindSecondaryDotTarget(
                    Frame,
                    Target.ObjectId,
                    dotStatusId,
                    GcdLeadMs,
                    Timeline,
                    TimelineNowMs,
                    FightRemainingMs,
                    NextDowntimeInMs,
                    minDotLifeMs,
                    CanHoly,
                    DungeonSaveBurst,
                    in pack);
            }
        }

        private bool ConserveMpForDot
        {
            get
            {
                if (!MaintainPrimaryDot || ShouldRefreshPrimaryDot)
                    return false;

                var mp = Frame.Player.CurrentMp ?? 0u;
                if (mp is < 400 or >= 800 || HasStatus(Frame, SelfId, ThinAirStatus))
                    return false;

                var lucidRemainingMs = FrameQuery.OwnedStatusRemaining(Frame, SelfId, LucidDreamingStatus) ?? 0;
                var assizeCd = Ready(Frame, Assize)
                    ? 0L
                    : (FrameQuery.Action(Frame, Assize.Key)?.CooldownRemainingMs ?? long.MaxValue);
                var dotWindowMs = Math.Max(0L, DotRemainingMs - (DotRefreshMs + GcdLeadMs));
                var mpIncomeBeforeDot = lucidRemainingMs > 3_500 || assizeCd <= dotWindowMs;
                return !mpIncomeBeforeDot;
            }
        }

        public bool CanCastFiller => !IsPresenceSacredSightPending && !ConserveMpForDot && CanCastOnTarget(Frame, Filler, NativeTarget);

        public bool ShouldRescueLilyCap =>
            ShouldSpendLilyForBloodState
            && DotRemainingMs > 0
            && NeedsLilyCapProtection(Gauge, GcdLeadMs);

        public bool ShouldSpendLilyForBloodState
        {
            get
            {
                if (IsPresenceSacredSightPending || !AllowLilyForDamage || Level < BloodLilyLevel || BloodFull || Gauge is not { Lily: > 0 } lilies)
                    return false;

                if (CannotHardcast && !CanHoly && !CanCastFiller)
                    return true;

                var target = Target;
                var hasPresence = HasStatus(Frame, SelfId, PresenceStatus);
                var presenceRem = FrameQuery.OwnedStatusRemaining(Frame, SelfId, PresenceStatus) ?? 0;
                var raidBuffRem = RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true);
                var hasMedicated = HasStatus(Frame, SelfId, BurstPotionGuard.MedicatedStatusId);
                var burstWindow = !Frame.BurstDisabled
                    ? ReadBurstWindow(Frame, target, Timeline, in _tracker, TimelineNowMs, GcdLeadMs, raidBuffRem, hasPresence)
                    : default;
                var burstRemainingMs = Math.Max(burstWindow.RemainingMs, Math.Max(presenceRem, raidBuffRem));
                var inBurstNow = hasPresence || raidBuffRem > 0 || hasMedicated || burstWindow.RemainingMs > 0;
                var nextBurstInMs = burstWindow.ExpectedInMs is > 0 and var exp
                    ? exp
                    : (burstWindow.UntilNextBurstMs > 0 ? burstWindow.UntilNextBurstMs : long.MaxValue);
                return ShouldSpendLilyForBlood(Frame, in target, Level, HolyPotency, CanHoly, lilies, inBurstNow, burstRemainingMs, nextBurstInMs, NextDowntimeInMs, FightRemainingMs, GcdMs);
            }
        }

        public bool ShouldRefreshMovementDot =>
            !IsPresenceSacredSightPending
            && CannotHardcast
            && MaintainPrimaryDot
            && DotRemainingMs <= DotMovementRefreshMs + GcdLeadMs
            && CanCastOnTarget(Frame, Dot, NativeTarget);

        public bool HoldMisery
        {
            get
            {
                if (SaveBurstOnDyingTrash)
                    return true;

                var target = Target;
                var hasAlternativeGcd = CanCastFiller || CanHoly || ShouldRefreshPrimaryDot || ShouldRefreshMovementDot || GlareValue > 0 || IsPresenceSacredSightPending;
                return ShouldHoldMisery(Frame, in target, Gauge, Timeline, in _tracker, TimelineNowMs, GcdMs, GcdLeadMs, CanHoly, UsePotion, GlareValue > 0, hasAlternativeGcd);
            }
        }

        public ResolverResult SelectLilySpell()
        {
            if (CanCast(Frame, Rapture))
                return IntentBuild.Gcd(Rapture.Key, ActionTarget.Self);
            if (CanCast(Frame, Solace))
                return IntentBuild.Gcd(Solace.Key, ActionTarget.Self);
            return ResolverResult.NoDecision;
        }
    }

    private readonly ref struct OgcdContext
    {
        private readonly WhiteMageTrackerSnapshot _tracker;

        public OgcdContext(
            ICombatFrame frame,
            byte level,
            AcrTimelineView timeline,
            in WhiteMageTrackerSnapshot tracker,
            bool dungeonSaveBurst,
            bool usePotion,
            bool hasTarget,
            EntitySnapshot target)
        {
            Frame = frame;
            Level = level;
            Timeline = timeline;
            _tracker = tracker;
            TimelineNowMs = tracker.TimelineNowMs(frame);
            DungeonSaveBurst = dungeonSaveBurst;
            UsePotion = usePotion;
            HasTarget = hasTarget;
            Target = target;
        }

        public ICombatFrame Frame { get; }
        public byte Level { get; }
        public AcrTimelineView Timeline { get; }
        public long TimelineNowMs { get; }
        public bool DungeonSaveBurst { get; }
        public bool UsePotion { get; }
        public bool HasTarget { get; }
        public EntitySnapshot Target { get; }

        private bool SaveBurstOnDyingTrash
        {
            get
            {
                if (!DungeonSaveBurst)
                    return false;

                var fightRemainingMs = Timeline.FightRemainingMs(Frame, TimelineNowMs);
                if (HasTarget)
                {
                    var target = Target;
                    return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, fightRemainingMs);
                }

                return TryFindDungeonTrashHostile(Frame, out var fallbackTarget)
                    && DungeonTrashQuery.Measure(Frame, in fallbackTarget).IsDyingPack();
            }
        }

        public bool ShouldPotion
        {
            get
            {
                if (!UsePotion || !HasTarget || SaveBurstOnDyingTrash || !Timeline.IsBurstAllowed(TimelineNowMs))
                    return false;

                var self = Frame.Player.ObjectId;
                var hasPresence = HasStatus(Frame, self, PresenceStatus);
                var presenceState = FrameQuery.Action(Frame, Presence.Key);
                var presenceCd = Ready(Frame, Presence) ? 0L : (presenceState?.CooldownRemainingMs ?? long.MaxValue);
                var presenceReadyOrSoon = hasPresence
                    || (presenceState is { IsUnlocked: true } && presenceCd <= 9_000);
                if (!presenceReadyOrSoon)
                    return false;

                var burstWindow = ReadBurstWindow(
                    Frame,
                    Target,
                    Timeline,
                    in _tracker,
                    TimelineNowMs,
                    cachedRaidRemainingMs: RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true),
                    hasPresenceOverride: hasPresence,
                    presenceCdOverride: presenceCd is >= 0 and < long.MaxValue ? presenceCd : null);
                var inTwoMinutePhase = burstWindow.IsInTwoMinuteBurstPhase(Timeline, _tracker.BurstCadence.HasOwnBurst);
                if (!inTwoMinutePhase)
                    return false;

                var target = Target;
                return BurstPotionGuard.CanUse(
                    Frame,
                    Potion.Key,
                    in target,
                    Timeline.FightRemainingMs(Frame, TimelineNowMs),
                    Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, HasTarget));
            }
        }

        private bool IsBurstWindowReadyForPresence
        {
            get
            {
                if (Level < SacredSightLevel || !TargetQuery.IsBossOrHighEndTarget(Frame, Target))
                    return true;

                var burstWindow = ReadBurstWindow(Frame, Target, Timeline, in _tracker, TimelineNowMs);
                return !burstWindow.IsWaitingForOpenerBurst(
                    Timeline,
                    TimelineNowMs,
                    OpenerPresenceMs,
                    _tracker.BurstCadence.HasOwnBurst,
                    treatForbiddenAsWaiting: true);
            }
        }

        public bool ShouldPresence =>
            !Frame.BurstDisabled
            && HasTarget
            && Ready(Frame, Presence)
            && !HasStatus(Frame, Frame.Player.ObjectId, SacredSightStatus)
            && !PendingEffectQuery.IsActionOnDebounce(Frame, Presence.Key, 1_500)
            && Timeline.IsBurstAllowed(TimelineNowMs)
            && Timeline.FightRemainingMs(Frame, TimelineNowMs) > 2000
            && Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, HasTarget) > 2500
            && IsBurstWindowReadyForPresence
            && !SaveBurstOnDyingTrash;

        public bool ShouldAssize
        {
            get
            {
                if (!Ready(Frame, Assize)
                    || CountHits(Frame, Frame.Player.PositionYalms, AssizeRadius) <= 0
                    || SaveBurstOnDyingTrash)
                    return false;

                if (!Frame.BurstDisabled
                    && HasTarget
                    && TargetQuery.IsBossOrHighEndTarget(Frame, Target)
                    && (RaidBuffQuery.HasPartyBuffer(Frame) || Timeline.HasBurstWindows)
                    && (Frame.Player.CurrentMp ?? 0u) >= 5_000
                    && !HasStatus(Frame, Frame.Player.ObjectId, PresenceStatus)
                    && RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true) == 0)
                {
                    var burstWindow = ReadBurstWindow(
                        Frame,
                        Target,
                        Timeline,
                        in _tracker,
                        TimelineNowMs,
                        cachedRaidRemainingMs: 0L,
                        hasPresenceOverride: false);
                    if (burstWindow.RemainingMs <= 0 && burstWindow.ExpectedInMs is > 0 and <= AssizeBurstHoldMs)
                    {
                        var fightRem = Timeline.FightRemainingMs(Frame, TimelineNowMs);
                        var downRem = Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, HasTarget);
                        var safeFight = fightRem == long.MaxValue || (fightRem > AssizeBurstHoldMs + 1_000 && fightRem % AssizeCooldownMs > AssizeBurstHoldMs + 1_000);
                        var safeDown = downRem == long.MaxValue || (downRem > AssizeBurstHoldMs + 1_000 && downRem % AssizeCooldownMs > AssizeBurstHoldMs + 1_000);
                        if (safeFight && safeDown)
                            return false;
                    }
                }

                return true;
            }
        }
    }
}

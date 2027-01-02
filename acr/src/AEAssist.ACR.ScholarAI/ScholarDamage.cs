using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Scholar;
using static AEAssist.ACR.ScholarAI.ScholarPolicy;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者 7.5x 零分配纯优先级输出裁决：连环计团辅对齐、埋伏之毒、以太超流倾泻、DoT、裂阵法与毁坏移动填充。</summary>
internal static class ScholarDamage
{
    private const long DotRefreshMs = 2400;
    private const long DotMovementRefreshMs = 7500;
    private const long DotMovementBeatsRuinIIMs = 5000;
    private const long OpenerChainMs = 5000;
    private const long MinDotLifeFightEndMs = 12_000;
    private const long MinDotLifeDowntimeMs = 12_000;
    private const int DyingTrashHpPercent = 5;
    private const int DyingSaveBurstTrashHpPercent = 25;
    private const int DissipationHealthyHp = 85;
    private const int AoeDotCutoverCount = 5;
    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: OpenerChainMs,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 35_000,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: OpenerChainMs,
        MinSettledWindowMs: 15_000);

    private static BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView timeline,
        in ScholarTrackerSnapshot tracker,
        long timelineNowMs,
        bool? hasChainOverride = null,
        long? chainCdOverride = null,
        long? cachedRaidRemainingMs = null)
    {
        var hasChain = hasChainOverride ?? (target is { } t && HasStatus(frame, t.ObjectId, ChainStratagemStatus));
        long? chainCd = chainCdOverride;
        if (chainCd is null)
        {
            var cd = Ready(frame, ChainStratagem)
                ? 0L
                : (FrameQuery.Action(frame, ChainStratagem.Key)?.CooldownRemainingMs ?? long.MaxValue);
            if (cd is >= 0 and < long.MaxValue)
                chainCd = cd;
        }

        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            tracker.BurstCadence,
            hasChain,
            chainCd,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs);
    }

    private static readonly PriorityRule<DamageContext>[] TargetPrimaryGcdRules =
    [
        new("sch.gcd.dot-primary", static (in ctx) =>
            ctx.ShouldRefreshPrimaryDot
                ? IntentBuild.Gcd(Dot.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sch.gcd.dot-secondary", static (in ctx) =>
            ctx.FindSecondaryDotTargetId() is var secId && secId != 0
                ? IntentBuild.Gcd(Dot.Key, ActionTarget.ForObjectId(secId))
                : ResolverResult.NoDecision),
        new("sch.gcd.art-of-war", static (in ctx) =>
            ctx.CanArtOfWar ? IntentBuild.Gcd(ArtOfWar.Key, ActionTarget.Self) : ResolverResult.NoDecision),
        new("sch.gcd.ruin2-potion-weave", static (in ctx) =>
            ctx.ShouldWeavePotionWithRuinII ? IntentBuild.Gcd(RuinII.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
        new("sch.gcd.filler", static (in ctx) =>
            ctx.CanCastFiller ? IntentBuild.Gcd(Filler.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<DamageContext>[] TargetMovementGcdRules =
    [
        new("sch.gcd.dot-movement", static (in ctx) =>
            ctx.ShouldRefreshMovementDot
                ? IntentBuild.Gcd(Dot.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sch.gcd.ruin2-movement", static (in ctx) =>
            ctx.CanCastRuinII ? IntentBuild.Gcd(RuinII.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
    ];

    private static readonly PriorityPhase<DamageContext>[] GcdPhases =
    [
        PriorityPhase<DamageContext>.Rule("sch.gcd.art-of-war", NoTargetArtOfWar, static (in DamageContext ctx) => !ctx.HasTarget),
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => ctx.HasTarget, TargetPrimaryGcdRules),
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => ctx.HasTarget && ctx.CannotHardcast, TargetMovementGcdRules),
    ];

    private static readonly PriorityRule<OgcdContext>[] TargetOgcdRules =
    [
        new("sch.ogcd.potion", PotionRule),
        new("sch.ogcd.chain-stratagem", ChainStratagemRule),
        new("sch.ogcd.baneful-impaction", BanefulImpactionRule),
        new("sch.ogcd.energy-drain", EnergyDrainRule),
        new("sch.ogcd.dissipation", DissipationRule),
    ];

    private static readonly PriorityPhase<OgcdContext>[] OgcdPhases =
    [
        PriorityPhase<OgcdContext>.Rule(
            "sch.ogcd.aetherflow",
            AetherflowRule,
            CanEvaluateAetherflow),
        PriorityPhase<OgcdContext>.Table(static (in OgcdContext ctx) => ctx.HasTarget, TargetOgcdRules),
    ];

    public static ResolverResult Gcd(
        ICombatFrame frame,
        byte level,
        ScholarGauge? gauge,
        AcrTimelineView timeline,
        in ScholarTrackerSnapshot tracker,
        bool dungeonSaveBurst,
        bool usePotion,
        out string? ruleId)
    {
        _ = gauge;
        var hasTarget = AttackTarget(frame, out var target, out var nativeTarget);
        var ctx = new DamageContext(
            frame,
            level,
            timeline,
            tracker,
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
        ScholarGauge? gauge,
        HealerPartySnapshot allies,
        bool heal,
        ScholarAetherflowReserveMode aetherflowReserveMode,
        ScholarRuntimeCounters? counters,
        AcrTimelineView timeline,
        in ScholarTrackerSnapshot tracker,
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

        var ctx = new OgcdContext(
            frame,
            level,
            gauge,
            allies,
            heal,
            aetherflowReserveMode,
            counters,
            timeline,
            tracker,
            dungeonSaveBurst,
            usePotion,
            hasTarget,
            target,
            nativeTarget);

        return PriorityChain.EvaluatePhases(OgcdPhases, in ctx, out ruleId);
    }

    private static ResolverResult NoTargetArtOfWar(in DamageContext ctx) =>
        ctx.CanArtOfWar
            ? IntentBuild.Gcd(ArtOfWar.Key, ActionTarget.Self)
            : ResolverResult.NoDecision;

    // 压力/濒危储备顶到上限且以太超流已转好时，允许先续到 3 层而不是让冷却空转；健康时仍留给能量吸收泄到 0 再续。
    private static bool CanEvaluateAetherflow(in OgcdContext ctx)
    {
        if (ctx.Frame.Encounter.InCombat != true || ctx.HoldOpenerAetherflowForDissipation)
            return false;
        if (ctx.RawAetherflow == 0)
            return true;
        return ctx.RawAetherflow < AetherflowCap
            && Ready(ctx.Frame, Aetherflow)
            && ctx.RawAetherflow <= ctx.ReserveForHeal(0, ctx.Aetherflow).Stacks;
    }

    // 1. 以太超流：在战斗中且叠层为 0 时立即施放（回 20% MP 并补充 3 层）；压力下储备已满时可提前续层。
    private static ResolverResult AetherflowRule(in OgcdContext ctx) =>
        !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Aetherflow.Key, 1_500)
        && Ready(ctx.Frame, Aetherflow)
            ? IntentBuild.Ogcd(Aetherflow.Key, target: ActionTarget.Self)
            : ResolverResult.NoDecision;

    // 2. 爆发药（可选开关，对齐连环计 2 分钟爆发窗）。
    private static ResolverResult PotionRule(in OgcdContext ctx) =>
        ctx.ShouldPotion
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;

    // 2. 连环计：对齐 2m 团辅与时间轴允许爆发窗；四人本残血小怪波次保留。
    private static ResolverResult ChainStratagemRule(in OgcdContext ctx) =>
        !ctx.Frame.BurstDisabled
        && !ctx.HoldBurstForDyingTrash
        && Ready(ctx.Frame, ChainStratagem)
        && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(ctx.Frame, ChainStratagem.Key), ctx.NativeTarget)
        && ctx.Timeline.IsBurstAllowed(ctx.TimelineNowMs)
        && ctx.FightRemainingMs > 6_000
        && ctx.NextDowntimeInMs > 6_000
        && !ctx.DelayOpenerChain
        && !ctx.WillOpenerDissipation
        && (FrameQuery.OwnedStatusRemaining(ctx.Frame, ctx.Target.ObjectId, ChainStratagemStatus) ?? 0) <= 2_000
            ? IntentBuild.Ogcd(ChainStratagem.Key, target: ctx.PrimaryTarget)
            : ResolverResult.NoDecision;

    // 3. 埋伏之毒（92+）：在连环计触发预备后尽快打进团辅（遵循 AoE 与 DoT 黑名单控制）。
    private static ResolverResult BanefulImpactionRule(in OgcdContext ctx) =>
        !ctx.Frame.BurstDisabled
        && HasStatus(ctx.Frame, ctx.Self, ImpactImminentStatus)
        && Ready(ctx.Frame, BanefulImpaction)
        && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(ctx.Frame, BanefulImpaction.Key), ctx.NativeTarget)
        && !ctx.Timeline.IsDotBlacklisted(ctx.Target.DataId)
        && ctx.FightRemainingMs > 3_000
        && ctx.NextDowntimeInMs > 3_000
            ? IntentBuild.Ogcd(BanefulImpaction.Key, target: ctx.PrimaryTarget)
            : ResolverResult.NoDecision;

    // 4. 每次插入前重新检查治疗储备。快速清豆跳过输出时机限制，不能跳过治疗保护。
    private static ResolverResult EnergyDrainRule(in OgcdContext ctx)
    {
        var stacks = ctx.Aetherflow;
        if (stacks == 0
            || ctx.Frame.Encounter.InCombat != true
            || !Ready(ctx.Frame, EnergyDrain)
            || !ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(ctx.Frame, EnergyDrain.Key), ctx.NativeTarget))
        {
            ctx.Counters?.ObserveReserveBlock(false);
            return ResolverResult.NoDecision;
        }

        var aetherflowCd = ctx.AetherflowCooldownMs;
        var reserve = ctx.ReserveForHeal(aetherflowCd, stacks);
        var gcdMs = ctx.Frame.ExecutionWindow.GcdDurationMs is > 0 and var duration ? duration : 2_500L;
        var dumpBeforeEnd = ScholarAetherflowReserve.ShouldDumpBeforeEnd(ctx.FightRemainingMs, ctx.NextDowntimeInMs, stacks, gcdMs);
        var dumpBeforeRefresh = !ctx.HoldOpenerAetherflowForDissipation
            && (reserve.Reason == ScholarAetherflowReserveReason.RefreshSoon
                || aetherflowCd <= Math.Max(ScholarAetherflowReserve.RefreshReleaseMs, stacks * 3_000L));
        var waitForOpenerChain = !ctx.Frame.BurstDisabled
            && !ctx.HoldBurstForDyingTrash
            && ctx.Timeline.IsBurstAllowed(ctx.TimelineNowMs)
            && (ctx.DelayOpenerChain || Ready(ctx.Frame, ChainStratagem));
        var dumpInBurst = !ctx.Frame.BurstDisabled && ctx.InBurstNow;
        var dumpForNextAetherflow = !ctx.Heal && aetherflowCd <= 20_000 && !ctx.BurstExpectedSoon;
        var wantsDump = ctx.ReserveMode == ScholarAetherflowReserveMode.QuickDrain
            || dumpBeforeEnd
            || (!waitForOpenerChain && (dumpBeforeRefresh || dumpInBurst || dumpForNextAetherflow));
        var blockedByReserve = wantsDump && stacks <= reserve.Stacks;
        ctx.Counters?.ObserveReserveBlock(blockedByReserve);

        return wantsDump && !blockedByReserve
            ? IntentBuild.Ogcd(EnergyDrain.Key, target: ctx.PrimaryTarget)
            : ResolverResult.NoDecision;
    }

    // 5. 转化：爆发内（或距下轮爆发 > 35s 的奇数分钟错峰期）以太超流已耗尽、炽天未在场、小队健康且未来 20s 无高压团伤时补充 3 层以太超流。
    private static ResolverResult DissipationRule(in OgcdContext ctx)
    {
        if (ctx.Frame.BurstDisabled
            || ctx.HoldBurstForDyingTrash
            || ctx.Frame.Encounter.InCombat != true
            || ctx.Level < 60
            || ctx.RawAetherflow != 0
            || PendingEffectQuery.IsTransitionPending(ctx.Frame, Aetherflow.Key, 1_500)
            || ctx.Gauge is { SeraphRemainingMs: > 0 }
            || HasStatus(ctx.Frame, ctx.Self, SeraphismStatus)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, SummonSeraph.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Seraphism.Key, 1_500)
            || (!ctx.CanOpenerDissipation
                && !ctx.CanOddMinuteDissipation
                && (ctx.AetherflowCooldownMs <= 15_000 || !ctx.InBurstNow))
            || ctx.FightRemainingMs <= 10_000
            || ctx.NextDowntimeInMs <= 6_000
            || ctx.AvoidDissipationForThreat
            || (ctx.Heal && (ctx.Allies.LowestWithoutLivingDead is { Hp: < DissipationHealthyHp }
                || ctx.Allies.WalkingDead is not null
                || ScholarHealing.IsOwnFeyUnionActiveOrPending(ctx.Frame, ctx.Self)))
            || !Ready(ctx.Frame, Dissipation))
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Ogcd(Dissipation.Key, target: ActionTarget.Self);
    }

    private static bool ShouldApplyDot(
        ICombatFrame frame,
        in EntitySnapshot target,
        long dotRemaining,
        AcrTimelineView timeline,
        long timelineNowMs,
        long fightRemainingMs,
        long nextDowntimeInMs,
        long minDotLife,
        bool holdLowHpTrashDot)
    {
        if (timeline.IsDotBlacklisted(target.DataId))
            return false;

        if (target.IsDummy == true && !timeline.HasFacts)
            return true;

        var minUptime = minDotLife > MinDotLifeFightEndMs ? minDotLife : MinDotLifeDowntimeMs;
        if (fightRemainingMs < minDotLife || nextDowntimeInMs < minUptime)
            return false;

        if (dotRemaining > 0 && (fightRemainingMs <= dotRemaining || nextDowntimeInMs <= dotRemaining))
            return false;

        if (timeline.TargetDespawnMs(target.DataId, timelineNowMs) is { } despawn && despawn - timelineNowMs < minDotLife)
            return false;

        var dyingThreshold = holdLowHpTrashDot ? DyingSaveBurstTrashHpPercent : DyingTrashHpPercent;
        if (!TargetQuery.IsBossOrHighEndTarget(frame, in target) && FrameQuery.HpPercent(in target) is { } hp && hp <= dyingThreshold)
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
        long minDotLife,
        int maxTargets,
        bool holdLowHpTrashDot)
    {
        Span<ulong> candidateIds = stackalloc ulong[8];
        var candidateCount = TargetSelection.Collect(frame, candidateIds);
        if (candidateCount <= 1 || candidateCount > maxTargets)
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
            if (FrameQuery.HitboxDistanceYalms(frame.Player, candidate) is { } dist && dist > AttackRange)
                continue;

            var remaining = FrameQuery.OwnedStatusRemaining(frame, candidate.ObjectId, dotStatusId) ?? 0;
            if (remaining > DotRefreshMs + gcdLeadMs)
                continue;
            if (!ShouldApplyDot(frame, in candidate, remaining, timeline, timelineNowMs, fightRemainingMs, nextDowntimeInMs, minDotLife, holdLowHpTrashDot))
                continue;

            return candidate.ObjectId;
        }

        return 0;
    }

    private static bool AttackTarget(ICombatFrame frame, out EntitySnapshot target, out ulong? nativeTarget) =>
        TargetQuery.TryAttackTarget(frame, out target, out nativeTarget, AttackRange);

    private static bool CanCastOnTarget(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget) =>
        CanCast(frame, entry) && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, entry.Key), nativeTarget);

    private static int CountHits(ICombatFrame frame, Vector3? origin, float radius) =>
        TargetQuery.CountHostileInCircle(frame.Entities.Span, origin, radius);

    private readonly ref struct DamageContext
    {
        public readonly ICombatFrame Frame;
        public readonly byte Level;
        public readonly AcrTimelineView Timeline;
        public readonly ScholarTrackerSnapshot Tracker;
        public readonly long TimelineNowMs;
        public readonly bool DungeonSaveBurst;
        public readonly bool UsePotion;
        public readonly bool HasTarget;
        public readonly EntitySnapshot Target;
        public readonly ulong? NativeTarget;

        public DamageContext(
            ICombatFrame frame,
            byte level,
            AcrTimelineView timeline,
            in ScholarTrackerSnapshot tracker,
            bool dungeonSaveBurst,
            bool usePotion,
            bool hasTarget,
            EntitySnapshot target,
            ulong? nativeTarget)
        {
            Frame = frame;
            Level = level;
            Timeline = timeline;
            Tracker = tracker;
            TimelineNowMs = tracker.TimelineNowMs(frame);
            DungeonSaveBurst = dungeonSaveBurst;
            UsePotion = usePotion;
            HasTarget = hasTarget;
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);
        public long GcdLeadMs => Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        public long FightRemainingMs => Timeline.FightRemainingMs(Frame, TimelineNowMs);
        public long NextDowntimeInMs => Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, HasTarget);
        public bool CannotHardcast => FrameQuery.CannotHardcast(Frame);

        private DungeonPackMetrics Pack
        {
            get
            {
                if (!HasTarget)
                    return default;

                var target = Target;
                return DungeonTrashQuery.Measure(Frame, in target);
            }
        }

        private bool HoldBurstForDyingTrash
        {
            get
            {
                if (!DungeonSaveBurst || !HasTarget)
                    return false;

                var target = Target;
                return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, Pack, FightRemainingMs);
            }
        }
        private bool HoldLowHpTrashDot => DungeonSaveBurst && Pack.IsDungeonTrash;

        public bool CanArtOfWar
        {
            get
            {
                ComputeArtOfWar(out var artHits, out var artPotency);
                var filler = ScholarActionTable.Resolve(Filler, Level);
                return artHits >= 2 && artPotency > (filler?.Potency ?? 0);
            }
        }

        private void ComputeArtOfWar(out int artHits, out float artPotency)
        {
            var artOfWar = CanCast(Frame, ArtOfWar) ? ScholarActionTable.Resolve(ArtOfWar, Level) : null;
            artHits = artOfWar is { } area ? CountHits(Frame, Frame.Player.PositionYalms, area.AoeRadiusYalms) : 0;
            artPotency = artOfWar?.Potency * artHits ?? 0f;
        }

        // 同步后按本级每跳威力计算回本时间。满级 2/3/4 目标分别需 5/7/9 跳，5 目标直接裂阵。
        private void ComputeDotWindow(
            in SimulatedActionSpec dot,
            out uint dotStatusId,
            out long minDotLife,
            out bool dotWorthwhile)
        {
            dotStatusId = dot.AppliedStatuses is { Count: > 0 } statuses ? statuses[0].StatusId : 0u;
            ComputeArtOfWar(out var artHits, out var artPotency);
            minDotLife = MinDotLifeFightEndMs;
            dotWorthwhile = artHits < AoeDotCutoverCount;
            if (artHits >= 2 && dot.AppliedStatuses is { Count: > 0 } effects && effects[0].Potency > 0)
            {
                minDotLife = Math.Max(minDotLife, ((long)(artPotency / effects[0].Potency) + 1) * 3_000);
                dotWorthwhile &= minDotLife <= effects[0].DurationMs;
            }
        }

        private bool TryComputeDotTargetState(
            out uint dotStatusId,
            out long minDotLife,
            out bool dotWorthwhile,
            out long dotRemaining,
            out bool maintainPrimaryDot)
        {
            dotStatusId = 0;
            minDotLife = MinDotLifeFightEndMs;
            dotWorthwhile = false;
            dotRemaining = 0;
            maintainPrimaryDot = false;

            if (HoldBurstForDyingTrash)
                return false;

            var dot = ScholarActionTable.Resolve(Dot, Level);
            if (!dot.HasValue)
                return false;

            var dotSpec = dot.Value;
            ComputeDotWindow(in dotSpec, out dotStatusId, out minDotLife, out dotWorthwhile);
            if (!dotWorthwhile)
                return false;

            dotRemaining = dotStatusId != 0
                ? FrameQuery.OwnedStatusRemaining(Frame, Target.ObjectId, dotStatusId) ?? 0
                : 0;

            var target = Target;
            maintainPrimaryDot = ShouldApplyDot(
                Frame,
                in target,
                dotRemaining,
                Timeline,
                TimelineNowMs,
                FightRemainingMs,
                NextDowntimeInMs,
                minDotLife,
                HoldLowHpTrashDot);
            return maintainPrimaryDot;
        }

        public bool ShouldRefreshPrimaryDot =>
            TryComputeDotTargetState(out _, out _, out _, out var dotRemaining, out var maintain)
            && maintain
            && dotRemaining <= DotRefreshMs + GcdLeadMs
            && CanCastOnTarget(Frame, Dot, NativeTarget);

        public ulong FindSecondaryDotTargetId()
        {
            if (HoldBurstForDyingTrash || !CanCast(Frame, Dot))
                return 0;

            var dot = ScholarActionTable.Resolve(Dot, Level);
            if (!dot.HasValue)
                return 0;

            var dotSpec = dot.Value;
            ComputeDotWindow(in dotSpec, out var dotStatusId, out var minDotLife, out var dotWorthwhile);
            if (!dotWorthwhile || dotStatusId == 0)
                return 0;

            var maxTargets = CanArtOfWar ? AoeDotCutoverCount - 1 : 2;
            return FindSecondaryDotTarget(
                Frame,
                Target.ObjectId,
                dotStatusId,
                GcdLeadMs,
                Timeline,
                TimelineNowMs,
                FightRemainingMs,
                NextDowntimeInMs,
                minDotLife,
                maxTargets,
                HoldLowHpTrashDot);
        }

        private bool ConserveMpForDot
        {
            get
            {
                var mp = Frame.Player.CurrentMp ?? 0u;
                if (mp is < 400 or >= 800 || HasStatus(Frame, Frame.Player.ObjectId, LucidDreamingStatus))
                    return false;

                return TryComputeDotTargetState(out _, out _, out _, out var dotRemaining, out var maintain)
                    && maintain
                    && dotRemaining <= 8_000
                    && !(dotRemaining <= DotRefreshMs && CanCastOnTarget(Frame, Dot, NativeTarget));
            }
        }

        public bool CanCastFiller =>
            !ConserveMpForDot && CanCastOnTarget(Frame, Filler, NativeTarget);

        public bool ShouldWeavePotionWithRuinII
        {
            get
            {
                if (!UsePotion
                    || Frame.BurstDisabled
                    || HoldBurstForDyingTrash
                    || !Timeline.IsBurstAllowed(TimelineNowMs)
                    || !TargetQuery.IsBossOrHighEndTarget(Frame, Target)
                    || FightRemainingMs <= 25_000
                    || NextDowntimeInMs <= 20_000
                    || ConserveMpForDot
                    || !HasStatus(Frame, Target.ObjectId, ChainStratagemStatus, 10_000)
                    || (FrameQuery.OwnedStatusRemaining(Frame, Frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) ?? 0) > 0
                    || FrameQuery.RecentlyUsedAction(Frame, Potion.Key, BurstPotionGuard.HoldMs)
                    || !FrameQuery.ActionReady(Frame, Potion.Key))
                {
                    return false;
                }

                var target = Target;
                var chainCd = Ready(Frame, ChainStratagem)
                    ? 0L
                    : (FrameQuery.Action(Frame, ChainStratagem.Key)?.CooldownRemainingMs ?? long.MaxValue);
                var burstWindow = ReadBurstWindow(
                    Frame,
                    target,
                    Timeline,
                    in Tracker,
                    TimelineNowMs,
                    hasChainOverride: true,
                    chainCdOverride: chainCd is >= 0 and < long.MaxValue ? chainCd : null,
                    cachedRaidRemainingMs: RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true));
                var inTwoMinutePhase = burstWindow.IsInTwoMinuteBurstPhase(Timeline, Tracker.BurstCadence.HasOwnBurst);
                return inTwoMinutePhase && CanCastOnTarget(Frame, RuinII, NativeTarget);
            }
        }

        public bool CanCastRuinII =>
            CannotHardcast && !CanCastFiller && !CanArtOfWar && !ConserveMpForDot && CanCastOnTarget(Frame, RuinII, NativeTarget);

        public bool ShouldRefreshMovementDot =>
            CannotHardcast
            && !CanArtOfWar
            && TryComputeDotTargetState(out _, out _, out _, out var dotRemaining, out var maintain)
            && maintain
            && dotRemaining <= (CanCastRuinII ? DotMovementBeatsRuinIIMs : DotMovementRefreshMs) + GcdLeadMs
            && CanCastOnTarget(Frame, Dot, NativeTarget);
    }

    private readonly ref struct OgcdContext
    {
        public readonly ICombatFrame Frame;
        public readonly byte Level;
        public readonly ScholarGauge? Gauge;
        public readonly HealerPartySnapshot Allies;
        public readonly bool Heal;
        public readonly ScholarAetherflowReserveMode ReserveMode;
        public readonly ScholarRuntimeCounters? Counters;
        public readonly AcrTimelineView Timeline;
        public readonly ScholarTrackerSnapshot Tracker;
        public readonly long TimelineNowMs;
        public readonly bool DungeonSaveBurst;
        public readonly bool UsePotion;
        public readonly bool HasTarget;
        public readonly EntitySnapshot Target;
        public readonly ulong? NativeTarget;

        public OgcdContext(
            ICombatFrame frame,
            byte level,
            ScholarGauge? gauge,
            HealerPartySnapshot allies,
            bool heal,
            ScholarAetherflowReserveMode reserveMode,
            ScholarRuntimeCounters? counters,
            AcrTimelineView timeline,
            in ScholarTrackerSnapshot tracker,
            bool dungeonSaveBurst,
            bool usePotion,
            bool hasTarget,
            EntitySnapshot target,
            ulong? nativeTarget)
        {
            Frame = frame;
            Level = level;
            Gauge = gauge;
            Allies = allies;
            Heal = heal;
            ReserveMode = reserveMode;
            Counters = counters;
            Timeline = timeline;
            Tracker = tracker;
            TimelineNowMs = tracker.TimelineNowMs(frame);
            DungeonSaveBurst = dungeonSaveBurst;
            UsePotion = usePotion;
            HasTarget = hasTarget;
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ulong Self => Frame.Player.ObjectId;
        public byte RawAetherflow => Gauge?.Aetherflow ?? 0;
        public byte Aetherflow => EffectiveAetherflow(Frame, Gauge);
        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);
        public long GcdLeadMs => Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        public long FightRemainingMs => Timeline.FightRemainingMs(Frame, TimelineNowMs);
        public long NextDowntimeInMs => Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, HasTarget);

        private BurstWindowSnapshot BurstWindow => HasTarget
            ? ReadBurstWindow(Frame, Target, Timeline, in Tracker, TimelineNowMs)
            : default;

        public bool HoldBurstForDyingTrash
        {
            get
            {
                if (!DungeonSaveBurst || !HasTarget)
                    return false;

                var target = Target;
                return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, FightRemainingMs);
            }
        }

        public bool ShouldPotion
        {
            get
            {
                if (!UsePotion || HoldBurstForDyingTrash || !Timeline.IsBurstAllowed(TimelineNowMs))
                    return false;

                var hasChain = HasStatus(Frame, Target.ObjectId, ChainStratagemStatus);
                var chainCd = Ready(Frame, ChainStratagem)
                    ? 0L
                    : (FrameQuery.Action(Frame, ChainStratagem.Key)?.CooldownRemainingMs ?? long.MaxValue);
                var chainReadyOrSoon = hasChain
                    || (FrameQuery.Action(Frame, ChainStratagem.Key) is { IsUnlocked: true } && chainCd <= 9_000);
                if (!chainReadyOrSoon)
                    return false;

                var burstWindow = ReadBurstWindow(
                    Frame,
                    Target,
                    Timeline,
                    in Tracker,
                    TimelineNowMs,
                    hasChainOverride: hasChain,
                    chainCdOverride: chainCd is >= 0 and < long.MaxValue ? chainCd : null,
                    cachedRaidRemainingMs: RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true));
                var inTwoMinutePhase = burstWindow.IsInTwoMinuteBurstPhase(Timeline, Tracker.BurstCadence.HasOwnBurst);
                if (!inTwoMinutePhase)
                    return false;

                var target = Target;
                return BurstPotionGuard.CanUse(Frame, Potion.Key, in target, FightRemainingMs, NextDowntimeInMs);
            }
        }

        public bool DelayOpenerChain
        {
            get
            {
                if (!TargetQuery.IsBossOrHighEndTarget(Frame, Target))
                    return false;

                if (!Timeline.HasBurstWindows && !RaidBuffQuery.HasPartyBuffer(Frame))
                    return false;

                var burst = BurstWindow;
                return burst.IsWaitingForOpenerBurst(
                    Timeline,
                    TimelineNowMs,
                    OpenerChainMs,
                    Tracker.BurstCadence.HasOwnBurst,
                    treatForbiddenAsWaiting: true);
            }
        }

        public bool CanOpenerDissipation =>
            !Frame.BurstDisabled
            && !HoldBurstForDyingTrash
            && HasTarget
            && Level >= 60
            && TargetQuery.IsBossOrHighEndTarget(Frame, Target)
            && (Frame.Encounter.IsHighEndDuty == true || Target.IsDummy == true || !Heal)
            && (!Tracker.BurstCadence.HasOwnBurst || Tracker.BurstCadence.OwnBurstCount <= 1)
            && TimelineNowMs < 15_000
            && (Frame.Player.CurrentMp ?? 10_000u) >= 8_000u
            && (Timeline.IsBurstAllowed(TimelineNowMs) || !Timeline.HasBurstWindows)
            && FightRemainingMs > 10_000
            && NextDowntimeInMs > 6_000
            && !AvoidDissipationForThreat
            && (!Heal || (Allies.LowestWithoutLivingDead is not { Hp: < DissipationHealthyHp }
                && Allies.WalkingDead is null
                && !ScholarHealing.IsOwnFeyUnionActiveOrPending(Frame, Self)))
            && Ready(Frame, Dissipation);

        public bool HoldOpenerAetherflowForDissipation =>
            CanOpenerDissipation
            && (Gauge?.HasPet == true || FrameQuery.RecentlyUsedAction(Frame, SummonEos.Key, 2_000));

        public bool WillOpenerDissipation =>
            Frame.Encounter.InCombat == true
            && RawAetherflow == 0
            && HoldOpenerAetherflowForDissipation
            && !PendingEffectQuery.IsTransitionPending(Frame, ScholarActions.Aetherflow.Key, 1_500)
            && Gauge is not { SeraphRemainingMs: > 0 }
            && !HasStatus(Frame, Self, SeraphismStatus)
            && !PendingEffectQuery.IsActionOnDebounce(Frame, SummonSeraph.Key, 1_500)
            && !PendingEffectQuery.IsActionOnDebounce(Frame, Seraphism.Key, 1_500);

        public bool BurstExpectedSoon
        {
            get
            {
                var burst = BurstWindow;
                return burst.RemainingMs > 0 || burst.ExpectedInMs is > 0 and <= 20_000;
            }
        }

        public bool CanOddMinuteDissipation
        {
            get
            {
                if (Frame.BurstDisabled
                    || HoldBurstForDyingTrash
                    || !HasTarget
                    || Level < 60
                    || !TargetQuery.IsBossOrHighEndTarget(Frame, Target)
                    || (Frame.Encounter.IsHighEndDuty != true && Target.IsDummy != true && Heal)
                    || (Frame.Player.CurrentMp ?? 10_000u) < 7_000u
                    || AetherflowCooldownMs < 14_000)
                {
                    return false;
                }

                var burst = BurstWindow;
                if (burst.RemainingMs > 0 || burst.ExpectedInMs is <= 30_000)
                    return false;

                var sinceLastBurst = burst.SinceBurstStartMs
                    ?? Tracker.BurstCadence.SinceLastOwnBurstMs(Frame)
                    ?? (Timeline.HasBurstWindows && Timeline.LastAllowedBurstStartMs(TimelineNowMs) is { } lastAllowed
                        ? Math.Max(0L, TimelineNowMs - lastAllowed)
                        : (long?)null);
                var untilNextBurst = Timeline.HasBurstWindows
                    ? burst.NextTimelineBurstInMs
                    : burst.UntilNextBurstMs;
                return (burst.HasOpenedBurst || sinceLastBurst is not null)
                    && !burst.InActiveBurst
                    && sinceLastBurst is >= 20_000 and <= 85_000
                    && untilNextBurst > 30_000;
            }
        }

        public bool InBurstNow =>
            HasStatus(Frame, Target.ObjectId, ChainStratagemStatus)
            || RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true) > 0;

        public long AetherflowCooldownMs => ScholarAetherflowReserve.CooldownMs(Frame);

        public ScholarAetherflowReserveDecision ReserveForHeal(long aetherflowCd, int stacks)
        {
            return ScholarAetherflowReserve.Evaluate(
                Frame,
                Allies,
                ReserveMode,
                stacks,
                Timeline,
                TimelineNowMs,
                aetherflowCd,
                FightRemainingMs,
                NextDowntimeInMs);
        }

        public bool AvoidDissipationForThreat =>
            Heal
            && HealerThreatQuery.HasActivePartyDamageUntilImpact(
                Frame,
                Timeline,
                TimelineNowMs,
                20_000,
                out _,
                out var dKind,
                out var dSeverity,
                TimelineEventSeverity.Medium)
            && (dSeverity >= TimelineEventSeverity.High
                || dKind is TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed);
    }
}

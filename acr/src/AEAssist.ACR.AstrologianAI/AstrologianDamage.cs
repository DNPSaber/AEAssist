using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using static AEAssist.ACR.AstrologianAI.AstrologianPolicy;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>以纯优先级规则链、时间轴前瞻与团辅对齐裁决占星术士伤害 GCD、抽卡/发卡与爆发能力技（零堆分配）。</summary>
internal static class AstrologianDamage
{
    private const long DotRefreshMs = 2400;
    private const long DotMovementRefreshMs = 7500;
    internal const long OpenerDivinationMs = 4500;
    private const long MinDotLifeFightEndMs = 12_000;
    private const long MinDotLifeDowntimeMs = 12_000;
    private const long HoldCardMaxWindowMs = 38_000;
    // 星极抽卡每两抽一轮，55s 抽卡 CD 会比 120s 占卜提前约 10s 转好。
    private const long AstralHoldWindowMs = 65_000;
    private const long DrawOvercapGuardMs = 3_500;
    private const long AstralDrawGraceMs = 10_000 + DrawOvercapGuardMs;
    private const long FightEndDumpMs = 18_000;
    private const long DowntimeDumpMs = 15_000;
    private const int DyingTrashHpPercent = 5;
    private const int DungeonDyingDotHpPercent = 25;
    private const int GravityMinTargets = 2;
    private const int MultiDotMaxTargets = 4;
    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: OpenerDivinationMs,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: HoldCardMaxWindowMs,
        ExcludePlayerSource: true,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: OpenerDivinationMs,
        MinSettledWindowMs: 15_000);

    private static readonly PriorityRule<GcdContext>[] DotGcdRules =
    [
        new("ast.gcd.dot-primary", static (in GcdContext ctx) =>
            ctx.ShouldRefreshPrimaryDot
                ? IntentBuild.Gcd(Dot.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("ast.gcd.dot-secondary", static (in GcdContext ctx) =>
            ctx.SecondaryDotTargetId is var secondaryId and not 0
                ? IntentBuild.Gcd(Dot.Key, ActionTarget.ForObjectId(secondaryId))
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<GcdContext>[] MainGcdRules =
    [
        new("ast.gcd.gravity", static (in GcdContext ctx) =>
            ctx.CanGravity ? IntentBuild.Gcd(Gravity.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
        new("ast.gcd.filler", static (in GcdContext ctx) =>
            ctx.CanCastFiller ? IntentBuild.Gcd(Filler.Key, ctx.PrimaryTarget) : ResolverResult.NoDecision),
    ];

    private static readonly PriorityPhase<GcdContext>[] GcdPhases =
    [
        PriorityPhase<GcdContext>.Table(
            guard: static (in GcdContext ctx) => !ctx.HoldDungeonDot,
            DotGcdRules),
        PriorityPhase<GcdContext>.Table(
            guard: null,
            MainGcdRules),
        PriorityPhase<GcdContext>.Rule(
            "ast.gcd.dot-movement",
            static (in GcdContext ctx) =>
                ctx.ShouldRefreshMovementDot
                    ? IntentBuild.Gcd(Dot.Key, ctx.PrimaryTarget)
                    : ResolverResult.NoDecision,
            guard: static (in GcdContext ctx) => !ctx.HoldDungeonDot && ctx.CannotHardcast),
    ];

    private static readonly PriorityRule<OgcdContext>[] OgcdRules =
    [
        new("ast.ogcd.divination", static (in OgcdContext ctx) =>
            ctx.ShouldDivination
                ? IntentBuild.Ogcd(Divination.Key, target: ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("ast.ogcd.potion", static (in OgcdContext ctx) =>
            ctx.ShouldPotion
                ? IntentBuild.Potion(Potion.Key)
                : ResolverResult.NoDecision),
        new("ast.ogcd.lightspeed", static (in OgcdContext ctx) =>
            ctx.ShouldLightspeed
                ? IntentBuild.Ogcd(Lightspeed.Key, target: ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("ast.ogcd.play-offensive-card", static (in OgcdContext ctx) =>
            ctx.ShouldPlayOffensiveCard
                ? IntentBuild.Ogcd(PlayI.Key, target: ctx.OffensiveCardTarget)
                : ResolverResult.NoDecision),
        new("ast.ogcd.oracle", static (in OgcdContext ctx) =>
            ctx.ShouldOracle
                ? IntentBuild.Ogcd(Oracle.Key, target: ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("ast.ogcd.lord-of-crowns", static (in OgcdContext ctx) =>
            ctx.ShouldLordOfCrowns
                ? IntentBuild.Ogcd(MinorArcana.Key, target: ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("ast.ogcd.stellar-detonation", static (in OgcdContext ctx) =>
            ctx.DetonateStarResult is { } detonate
                ? detonate
                : ResolverResult.NoDecision),
        new("ast.ogcd.draw", static (in OgcdContext ctx) =>
            ctx.ShouldDraw
                ? IntentBuild.Ogcd(AstralDraw.Key, target: ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("ast.ogcd.earthly-star", static (in OgcdContext ctx) =>
            ctx.StarLocation is { } starPos
                ? IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.ForLocation(starPos))
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityPhase<OgcdContext>[] OgcdPhases =
    [
        PriorityPhase<OgcdContext>.Rule(
            "ast.ogcd.draw",
            static (in OgcdContext ctx) =>
                ctx.ShouldDraw
                    ? IntentBuild.Ogcd(AstralDraw.Key, target: ActionTarget.Self)
                    : ResolverResult.NoDecision,
            guard: static (in OgcdContext ctx) => !ctx.HasTarget),
        PriorityPhase<OgcdContext>.Rule(
            "ast.ogcd.earthly-star-preplace",
            static (in OgcdContext ctx) => ctx.PreplaceStarResult ?? ResolverResult.NoDecision,
            guard: static (in OgcdContext ctx) => ctx.HasTarget && ctx.Star.Linked && !ctx.HoldDungeonBurst),
        PriorityPhase<OgcdContext>.Table(
            guard: static (in OgcdContext ctx) => ctx.HasTarget,
            OgcdRules),
    ];

    public static ResolverResult Gcd(
        ICombatFrame frame,
        byte level,
        AcrTimelineView timeline,
        in AstrologianTrackerSnapshot tracker,
        bool saveDungeonBurst,
        out string? ruleId,
        EntitySnapshot? aimedAt = null)
    {
        EntitySnapshot target;
        ulong? nativeTarget;
        if (aimedAt is { } explicitTarget)
        {
            target = explicitTarget;
            nativeTarget = explicitTarget.IsHostile == true ? null : (ulong?)explicitTarget.ObjectId;
        }
        else if (!AttackTarget(frame, out target, out nativeTarget))
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new GcdContext(
            frame,
            level,
            timeline,
            tracker.TimelineNowMs(frame),
            saveDungeonBurst,
            target,
            nativeTarget);

        return PriorityChain.EvaluatePhases(GcdPhases, in ctx, out ruleId);
    }

    public static ResolverResult Ogcd(
        ICombatFrame frame,
        AstrologianStar star,
        byte level,
        AcrTimelineView timeline,
        in AstrologianTrackerSnapshot tracker,
        bool saveDungeonBurst,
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
            star,
            level,
            timeline,
            tracker,
            saveDungeonBurst,
            usePotion,
            hasTarget,
            target,
            nativeTarget);

        return PriorityChain.EvaluatePhases(OgcdPhases, in ctx, out ruleId);
    }

    private static bool ShouldHoldBurstCard(
        ICombatFrame frame,
        bool hasAstralDamage,
        bool divinationActive,
        bool divinationInFlight,
        bool divinationPending,
        bool hasPartySupport,
        long nextBurstInMs,
        long drawCd,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (frame.BurstDisabled || divinationActive || hasPartySupport)
            return false;
        if (fightRemainingMs <= FightEndDumpMs || nextDowntimeInMs <= DowntimeDumpMs)
            return false;
        if (divinationInFlight)
            return true;
        // 保留太阳神之衡和王冠之领主到下次占卜，起手已持牌也要等占卜。
        // 仅为可预期的占卜延后抽卡，终战和停手前仍及时用掉。
        if (hasAstralDamage)
        {
            if (divinationPending)
                return true;
            if (nextBurstInMs >= Math.Min(fightRemainingMs, nextDowntimeInMs) - 5_000)
                return false;
            return nextBurstInMs is > 0 and <= AstralHoldWindowMs
                && (drawCd > DrawOvercapGuardMs || nextBurstInMs <= AstralDrawGraceMs);
        }
        if (drawCd <= DrawOvercapGuardMs)
            return false;
        if (divinationPending)
            return true;

        return nextBurstInMs is > 0 and <= HoldCardMaxWindowMs;
    }

    private static ActionTarget SelectPlayITarget(ICombatFrame frame, AstrologianGauge? gauge)
    {
        var resolvedId = FrameQuery.Action(frame, PlayI.Key)?.ResolvedId ?? 0u;
        var isSpear = resolvedId == TheSpearId
            || (resolvedId != TheBalanceId && gauge?.Card1 == AstrologianCard.Spear);
        return AstrologianHealing.SelectOffensiveCardTarget(frame, isSpear, isSpear ? SpearStatus : BalanceStatus);
    }

    private static bool IsLordOfCrownsReady(ICombatFrame frame, AstrologianGauge? gauge)
    {
        if (!Ready(frame, MinorArcana))
            return false;

        var resolvedId = FrameQuery.Action(frame, MinorArcana.Key)?.ResolvedId ?? 0u;
        if (resolvedId == LordOfCrownsId)
            return true;

        return resolvedId != LadyOfCrownsId && gauge?.CrownCard == AstrologianCard.Lord;
    }

    private static bool ShouldPlaceEarthlyStarForDamage(
        ICombatFrame frame,
        AcrTimelineView timeline,
        long timelineNowMs,
        long fightRemainingMs)
    {
        // 若时间轴已预告未来 19.5~26s 有团伤而现在放地星刚好 20s 到期白白错失，则稍等几秒再放以兼顾巨星群抬。
        if (fightRemainingMs > 30_000
            && HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, 26_000, out var soonestImpactInMs, out _, out _, TimelineEventSeverity.Medium)
            && soonestImpactInMs is > 19_500 and <= 26_000)
        {
            return false;
        }

        return true;
    }

    private static bool ShouldDetonateEarthlyStar(
        long starRemaining,
        ICombatFrame frame,
        AcrTimelineView timeline,
        long timelineNowMs,
        bool divinationActive,
        bool divinationInFlight,
        bool hasPartySupport,
        long nextBurstInMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (fightRemainingMs <= 2_500 || nextDowntimeInMs <= 2_500 || starRemaining <= 2_000)
            return true;

        if (divinationInFlight)
            return false;

        // 若未来 8s 内有时间轴/读条团伤（覆盖至落地 0ms）且巨星在伤害落地后仍不会过期，则留到吃伤后再炸掉这口 720 威力群抬。
        if (!divinationActive
            && !hasPartySupport
            && HealerThreatQuery.HasActivePartyDamageUntilImpact(frame, timeline, timelineNowMs, 8_000, out var soonestImpactInMs, out _, out _)
            && starRemaining > soonestImpactInMs + 1_200)
        {
            return false;
        }

        return divinationActive || hasPartySupport || starRemaining <= 3_500 || nextBurstInMs > 12_000;
    }

    private static BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView timeline,
        in AstrologianTrackerSnapshot tracker,
        long timelineNowMs,
        bool divinationActive,
        long divinationCd,
        long cachedRaidRemainingMs) =>
        BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            tracker.BurstCadence,
            divinationActive,
            divinationCd is >= 0 and < long.MaxValue ? divinationCd : null,
            in BurstOptions,
            cachedRaidRemainingMs: cachedRaidRemainingMs);

    private static long EstimateNextBurstInMs(
        AcrTimelineView timeline,
        long timelineNowMs,
        long divinationCd,
        bool inTimelineBurst,
        in BurstWindowSnapshot burstWindow)
    {
        if (timeline.HasBurstWindows)
        {
            if (inTimelineBurst)
                return divinationCd < 15_000 ? divinationCd : 0;
            var nextAllowed = burstWindow.ExpectedInMs is > 0 and var settledIn
                ? settledIn
                : timeline.NextAllowedBurstInMs(timelineNowMs);
            return divinationCd < long.MaxValue ? Math.Max(divinationCd, nextAllowed) : nextAllowed;
        }

        if (divinationCd == 0 && !burstWindow.HasOpenedBurst && timelineNowMs < OpenerDivinationMs)
            return OpenerDivinationMs - timelineNowMs;

        if (divinationCd is >= 0 and < long.MaxValue)
            return divinationCd;

        if (burstWindow.UntilNextBurstMs > 0)
            return burstWindow.UntilNextBurstMs;

        if (!burstWindow.HasOpenedBurst && timelineNowMs < OpenerDivinationMs)
            return OpenerDivinationMs - timelineNowMs;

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
        bool saveDungeonTrash)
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

        var hpPercent = FrameQuery.HpPercent(in target);
        if (!TargetQuery.IsBossOrHighEndTarget(frame, in target) && hpPercent is <= DyingTrashHpPercent)
            return false;

        if (saveDungeonTrash && !TargetQuery.IsBossOrHighEndTarget(frame, in target) && hpPercent is <= DungeonDyingDotHpPercent)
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
        bool canGravity,
        bool isDungeonTrash,
        bool saveDungeonTrash)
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
            if (canGravity && (isDungeonTrash || candidateCount >= 3) && candidate.IsBoss != true && candidate.IsDummy != true)
                continue;
            if (FrameQuery.HitboxDistanceYalms(frame.Player, candidate) is { } dist && dist > AttackRange)
                continue;

            var remaining = FrameQuery.OwnedStatusRemaining(frame, candidate.ObjectId, dotStatusId) ?? 0;
            if (remaining > DotRefreshMs + gcdLeadMs)
                continue;
            if (!ShouldApplyDot(frame, in candidate, remaining, timeline, timelineNowMs, fightRemainingMs, nextDowntimeInMs, minDotLifeMs, saveDungeonTrash))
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

    private readonly ref struct GcdContext
    {
        public GcdContext(
            ICombatFrame frame,
            byte level,
            AcrTimelineView timeline,
            long timelineNowMs,
            bool saveDungeonBurst,
            EntitySnapshot target,
            ulong? nativeTarget)
        {
            Frame = frame;
            Level = level;
            Timeline = timeline;
            TimelineNowMs = timelineNowMs;
            SaveDungeonBurst = saveDungeonBurst;
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ICombatFrame Frame { get; }
        public byte Level { get; }
        public AcrTimelineView Timeline { get; }
        public long TimelineNowMs { get; }
        public bool SaveDungeonBurst { get; }
        public EntitySnapshot Target { get; }
        public ulong? NativeTarget { get; }

        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);
        public bool CannotHardcast => FrameQuery.CannotHardcast(Frame);
        private long GcdLeadMs => Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        private long FightRemainingMs => Timeline.FightRemainingMs(Frame, TimelineNowMs);
        private long NextDowntimeInMs => Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, Target.ObjectId != 0);

        private DungeonPackMetrics Pack
        {
            get
            {
                var target = Target;
                return DungeonTrashQuery.Measure(Frame, in target);
            }
        }

        private bool SaveDungeonTrash => SaveDungeonBurst && Pack.IsDungeonTrash;
        public bool HoldDungeonDot => SaveDungeonBurst && Pack.IsDyingPack();

        private float GravityPotency
        {
            get
            {
                if (Frame.AoeDisabled || !CanCastOnTarget(Frame, Gravity, NativeTarget))
                    return 0f;

                var gravity = AstrologianActionTable.Resolve(Gravity, Level);
                if (gravity is not { } area)
                    return 0f;

                var hits = CountHits(Frame, Target.PositionYalms, area.AoeRadiusYalms);
                return hits >= GravityMinTargets ? area.Potency * hits : 0f;
            }
        }

        public bool CanGravity
        {
            get
            {
                var gravityPotency = GravityPotency;
                if (gravityPotency <= 0f)
                    return false;

                var filler = AstrologianActionTable.Resolve(Filler, Level);
                return gravityPotency >= (filler?.Potency ?? 0f);
            }
        }

        private float DotComparisonPotency => Math.Max(AstrologianActionTable.Resolve(Filler, Level)?.Potency ?? 0f, GravityPotency);

        private SimulatedActionSpec? DotSpec => AstrologianActionTable.Resolve(Dot, Level);
        private uint DotStatusId => DotSpec?.AppliedStatuses is { Count: > 0 } statuses ? statuses[0].StatusId : 0u;
        private long DotRemainingMs => DotStatusId is var id and not 0
            ? FrameQuery.OwnedStatusRemaining(Frame, Target.ObjectId, id) ?? 0
            : 0;

        private bool MaintainPrimaryDot
        {
            get
            {
                if (HoldDungeonDot || DotSpec is not { } dotSpec)
                    return false;
                if (Pack.IsDungeonTrash && Target.IsBoss != true && Target.IsDummy != true && CanGravity)
                    return false;
                if (!TryComputeDotMinLifeMs(in dotSpec, DotComparisonPotency, out var minDotLifeMs))
                    return false;

                var target = Target;
                return ShouldApplyDot(Frame, in target, DotRemainingMs, Timeline, TimelineNowMs, FightRemainingMs, NextDowntimeInMs, minDotLifeMs, SaveDungeonTrash);
            }
        }

        public bool ShouldRefreshPrimaryDot =>
            MaintainPrimaryDot
            && DotRemainingMs <= DotRefreshMs + GcdLeadMs
            && CanCastOnTarget(Frame, Dot, NativeTarget);

        public ulong SecondaryDotTargetId
        {
            get
            {
                var isDungeonTrash = Pack.IsDungeonTrash;
                if (HoldDungeonDot || (CanGravity && isDungeonTrash && Target.IsBoss != true && Target.IsDummy != true))
                    return 0;

                if (DotSpec is not { } dotSpec || !TryComputeDotMinLifeMs(in dotSpec, DotComparisonPotency, out var minDotLifeMs))
                    return 0;

                var dotStatusId = DotStatusId;
                if (dotStatusId == 0 || !CanCast(Frame, Dot))
                    return 0;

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
                    CanGravity,
                    isDungeonTrash,
                    SaveDungeonTrash);
            }
        }

        public bool CanCastFiller => CanCastOnTarget(Frame, Filler, NativeTarget);

        public bool ShouldRefreshMovementDot =>
            CannotHardcast
            && !IsLightspeedPending(Frame)
            && !CanCastFiller
            && MaintainPrimaryDot
            && DotRemainingMs <= DotMovementRefreshMs + GcdLeadMs
            && CanCastOnTarget(Frame, Dot, NativeTarget);
    }

    private readonly ref struct OgcdContext
    {
        private readonly AstrologianTrackerSnapshot _tracker;

        public OgcdContext(
            ICombatFrame frame,
            AstrologianStar star,
            byte level,
            AcrTimelineView timeline,
            in AstrologianTrackerSnapshot tracker,
            bool saveDungeonBurst,
            bool usePotion,
            bool hasTarget,
            EntitySnapshot target,
            ulong? nativeTarget)
        {
            Frame = frame;
            Star = star;
            Level = level;
            Timeline = timeline;
            _tracker = tracker;
            TimelineNowMs = tracker.TimelineNowMs(frame);
            SaveDungeonBurst = saveDungeonBurst;
            UsePotion = usePotion;
            HasTarget = hasTarget;
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ICombatFrame Frame { get; }
        public AstrologianStar Star { get; }
        public byte Level { get; }
        public AcrTimelineView Timeline { get; }
        public long TimelineNowMs { get; }
        public bool SaveDungeonBurst { get; }
        public bool UsePotion { get; }
        public bool HasTarget { get; }
        public EntitySnapshot Target { get; }
        public ulong? NativeTarget { get; }

        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);
        private ulong SelfId => Frame.Player.ObjectId;
        private AstrologianGauge? Gauge => Frame.JobGauge?.Astrologian;
        private long FightRemainingMs => Timeline.FightRemainingMs(Frame, TimelineNowMs);
        private long NextDowntimeInMs => Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, Target.ObjectId != 0);
        private BurstWindowSnapshot BurstWindow => HasTarget
            ? ReadBurstWindow(Frame, Target, Timeline, in _tracker, TimelineNowMs, DivinationActive, DivinationCd, ActiveRaidRemainingMs)
            : default;
        private static bool IsInTimelineBurst(in BurstWindowSnapshot burstWindow) =>
            burstWindow.IsTimelineAllowed
            && !(burstWindow.RemainingMs <= 0 && burstWindow.ExpectedInMs is > 0);

        public bool HoldDungeonBurst
        {
            get
            {
                if (!SaveDungeonBurst || !HasTarget)
                    return false;

                var target = Target;
                return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, FightRemainingMs);
            }
        }

        private bool DivinationReady => Ready(Frame, Divination);
        private long DivinationCd => DivinationReady
            ? 0L
            : (FrameQuery.Action(Frame, Divination.Key)?.CooldownRemainingMs ?? long.MaxValue);
        private bool DivinationActive => FrameQuery.OwnedStatusRemaining(Frame, SelfId, DivinationStatus) is > 0;
        private bool DivinationInFlight => IsDivinationInFlight(Frame);
        private long ActiveRaidRemainingMs => HasTarget
            ? RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId, excludePlayerSource: true)
            : 0;
        private bool OpenerReady
        {
            get
            {
                if (!TargetQuery.IsBossOrHighEndTarget(Frame, Target))
                    return true;
                var burstWindow = BurstWindow;
                return !burstWindow.IsWaitingForOpenerBurst(
                    Timeline,
                    TimelineNowMs,
                    OpenerDivinationMs,
                    _tracker.BurstCadence.HasOwnBurst,
                    treatForbiddenAsWaiting: true);
            }
        }
        private bool DivinationPending =>
            !Frame.BurstDisabled
            && !DivinationActive
            && (DivinationReady || DivinationInFlight)
            && Timeline.IsBurstAllowed(TimelineNowMs)
            && FightRemainingMs > 5_000
            && NextDowntimeInMs > 5_000;
        private bool HasPartySupport => ActiveRaidRemainingMs > 0;
        private long DrawCd => Ready(Frame, AstralDraw)
            ? 0L
            : (FrameQuery.Action(Frame, AstralDraw.Key)?.CooldownRemainingMs ?? long.MaxValue);
        private long NextBurstInMs
        {
            get
            {
                var burstWindow = BurstWindow;
                return EstimateNextBurstInMs(Timeline, TimelineNowMs, DivinationCd, IsInTimelineBurst(in burstWindow), in burstWindow);
            }
        }
        private bool LordReady => IsLordOfCrownsReady(Frame, Gauge);

        public bool ShouldDraw
        {
            get
            {
                if (!Ready(Frame, AstralDraw))
                    return false;

                // 仅当手头没有进攻性牌（Play I）和红王冠时再抽卡，防止覆盖未打出的进攻收益。
                var hasUnspentOffensiveCard = Ready(Frame, PlayI) || LordReady;
                return !hasUnspentOffensiveCard;
            }
        }

        public ResolverResult? PreplaceStarResult
        {
            get
            {
                var burstWindow = BurstWindow;
                var openerDelay = burstWindow.RemainingOpenerDelayMs(
                    Timeline,
                    TimelineNowMs,
                    OpenerDivinationMs,
                    _tracker.BurstCadence.HasOwnBurst);
                return AstrologianStar.Preplace(Frame, Timeline, TimelineNowMs, Math.Max(DivinationCd, openerDelay));
            }
        }

        public bool ShouldPotion
        {
            get
            {
                if (!UsePotion || HoldDungeonBurst || !Timeline.IsBurstAllowed(TimelineNowMs))
                    return false;

                var divinationReadyOrSoon = DivinationActive
                    || (FrameQuery.Action(Frame, Divination.Key) is { IsUnlocked: true }
                        && (DivinationReady || DivinationCd <= 5_000));
                if (!divinationReadyOrSoon)
                    return false;

                var burstWindow = BurstWindow;
                var inTwoMinutePhase = burstWindow.IsInTwoMinuteBurstPhase(Timeline, _tracker.BurstCadence.HasOwnBurst);
                if (!inTwoMinutePhase)
                    return false;

                var target = Target;
                return BurstPotionGuard.CanUse(Frame, Potion.Key, in target, FightRemainingMs, NextDowntimeInMs);
            }
        }

        public bool ShouldDivination =>
            !Frame.BurstDisabled
            && !HoldDungeonBurst
            && !DivinationActive
            && !DivinationInFlight
            && DivinationReady
            && Timeline.IsBurstAllowed(TimelineNowMs)
            && FightRemainingMs > 5_000
            && NextDowntimeInMs > 5_000
            && OpenerReady;

        public bool ShouldLightspeed
        {
            get
            {
                if (!Ready(Frame, Lightspeed)
                    || HoldDungeonBurst
                    || ShouldDivination
                    || HasStatus(Frame, SelfId, LightspeedStatus)
                    || PendingEffectQuery.IsActionOnDebounce(Frame, Lightspeed.Key, 1_500)
                    || FightRemainingMs <= 4_000)
                {
                    return false;
                }

                var lightspeedState = FrameQuery.Action(Frame, Lightspeed.Key);
                var burstWindow = BurstWindow;
                var gcdLeadMs = Math.Max(0L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
                var dotSpec = AstrologianActionTable.Resolve(Dot, Level);
                var dotStatusId = dotSpec?.AppliedStatuses is { Count: > 0 } statuses ? statuses[0].StatusId : 0u;
                var dotDueNext = dotStatusId != 0
                    && (FrameQuery.OwnedStatusRemaining(Frame, Target.ObjectId, dotStatusId) ?? 0) <= DotRefreshMs + gcdLeadMs;
                var needForImminentDivination = !Frame.BurstDisabled
                    && (DivinationActive
                        || (Timeline.IsBurstAllowed(TimelineNowMs)
                            && ((DivinationReady && OpenerReady && (burstWindow.HasOpenedBurst || burstWindow.ActiveRaidBuffRemainingMs > 0 || TimelineNowMs >= 2_000))
                                || (UsePotion && DivinationCd is > 0 and <= 2_500 && FightRemainingMs > 8_000 && NextDowntimeInMs > 8_000))));
                var needForMovement = Frame.Player.IsMoving == true
                    && !HasStatus(Frame, SelfId, SwiftcastStatus)
                    && !dotDueNext;
                return needForImminentDivination
                    || needForMovement
                    || (lightspeedState is { CurrentCharges: >= 2 })
                    || (lightspeedState is { CurrentCharges: >= 1, NextChargeRemainingMs: <= 5_000 });
            }
        }

        public bool ShouldOracle =>
            Level >= OracleLevel
            && Ready(Frame, Oracle)
            && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(Frame, Oracle.Key), NativeTarget);

        private bool HoldBurstCard
        {
            get
            {
                var gauge = Gauge;
                return ShouldHoldBurstCard(
                    Frame,
                    DivinationCd < long.MaxValue && (gauge is { Card1: AstrologianCard.Balance } or { CrownCard: AstrologianCard.Lord }),
                    DivinationActive,
                    DivinationInFlight,
                    DivinationPending,
                    HasPartySupport,
                    NextBurstInMs,
                    DrawCd,
                    FightRemainingMs,
                    NextDowntimeInMs);
            }
        }

        public bool ShouldPlayOffensiveCard => Ready(Frame, PlayI) && !HoldBurstCard;
        public ActionTarget OffensiveCardTarget => SelectPlayITarget(Frame, Gauge);
        public bool ShouldLordOfCrowns =>
            LordReady
            && !HoldBurstCard
            && Frame.Player.PositionYalms is { } origin
            && AoeTargetingHelper.CountCircleHits(origin, MinorArcanaRadius, Frame.Entities.Span, requireCanBeHitByAoe: true) > 0;

        public ResolverResult? DetonateStarResult
        {
            get
            {
                if (Star.Linked || Star.GiantRemainingMs is not { } remaining || remaining <= 0)
                    return null;

                return ShouldDetonateEarthlyStar(
                        remaining,
                        Frame,
                        Timeline,
                        TimelineNowMs,
                        DivinationActive,
                        DivinationInFlight,
                        HasPartySupport,
                        NextBurstInMs,
                        FightRemainingMs,
                        NextDowntimeInMs)
                    ? Star.TryDetonate(Frame)
                    : null;
            }
        }

        public Vector3? StarLocation =>
            !HoldDungeonBurst
            && !Star.Linked
            && AstrologianStar.CanPlace(Frame)
            && FightRemainingMs >= 4_000
            && NextDowntimeInMs >= 4_000
            && ShouldPlaceEarthlyStarForDamage(Frame, Timeline, TimelineNowMs, FightRemainingMs)
                ? AstrologianStar.TargetPosition(Frame, Star.WaitOnTrash)
                : null;
    }
}

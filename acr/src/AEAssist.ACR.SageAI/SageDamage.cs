using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Sage;
using static AEAssist.ACR.SageAI.SagePolicy;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>以零分配纯优先级规则链、时间轴前瞻与团辅对齐裁决贤者伤害 GCD 与 oGCD。</summary>
internal static class SageDamage
{
    private const long DotRefreshMs = 3400;
    private const long DotMovementRefreshMs = 7500;
    private const long OpenerBurstMs = 5000;
    private const long PhlegmaNearCapMs = 2600;
    private const long PhlegmaOpenerPoolMs = 7000;
    private const long PsycheBurstPoolMs = 10_000;
    private const long PsycheTimelineHoldMs = 25_000;
    private const long FightEndDumpMs = 10_000;
    private const long DowntimeDumpMs = 4_000;
    private const long MinDotLife94Ms = 15_000;
    private const long MinDotLifeLowMs = 11_000;
    private const long MinDotLifeDowntimeMs = 15_000;
    private const long MinDotLife3TargetMs = 18_000;
    private const int MultiDotMaxTargets = 3;
    private const int DyingTrashHpPercent = 5;
    private const int DyingDungeonTargetHpPercent = 25;
    private static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: OpenerBurstMs,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 45_000,
        AllowNullBossInHighEndDuty: true,
        TimelineSettleDelayMs: OpenerBurstMs,
        MinSettledWindowMs: 15_000);

    private static BurstWindowSnapshot ReadBurstWindow(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView timeline,
        in SageTrackerSnapshot tracker,
        long timelineNowMs,
        byte level,
        long leadMs = 0,
        long? cachedRaidRemainingMs = null)
    {
        var psycheActive = level >= PsycheLevel
            && FrameQuery.RecentlyUsedAction(frame, Psyche.Key, 15_000);
        var isCurrentMajor = level < PsycheLevel || tracker.BurstCadence.IsCurrentBurstMajorFor60sJob;
        var inOwnBurst = psycheActive && isCurrentMajor;

        long? ownMajorCd = null;
        if (level >= PsycheLevel)
        {
            var psycheCd = Ready(frame, Psyche)
                ? 0L
                : (FrameQuery.Action(frame, Psyche.Key)?.CooldownRemainingMs ?? long.MaxValue);
            ownMajorCd = tracker.BurstCadence.UntilNextMajorBurstMsFor60sJob(
                psycheCd is >= 0 and < long.MaxValue ? psycheCd : null,
                psycheActive);
        }

        return BurstWindowSnapshot.Read(
            frame,
            target,
            timeline,
            timelineNowMs,
            tracker.BurstCadence,
            inOwnBurst,
            ownMajorCd,
            in BurstOptions,
            leadMs: leadMs,
            cachedRaidRemainingMs: cachedRaidRemainingMs,
            isCurrentOwnBurstMajor: isCurrentMajor);
    }

    private static readonly PriorityRule<DamageContext>[] NoTargetGcdRules =
    [
        new("sge.gcd.eukrasian-dyskrasia-finish", static (in ctx) =>
            ctx.Eukrasia
            && !ctx.Frame.AoeDisabled
            && ctx.Level >= EukrasianDyskrasiaLevel
            && CountHits(ctx.Frame, ctx.Frame.Player.PositionYalms, DyskrasiaRadius) >= 1
                ? CastEukrasianDyskrasia(ctx.Frame) ?? ResolverResult.NoDecision
                : ResolverResult.NoDecision),
        new("sge.gcd.dyskrasia-aoe", static (in ctx) =>
            ctx.ShouldCastDyskrasiaNoTargetAoe
                ? IntentBuild.Gcd(Dyskrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<DamageContext>[] EukrasiaFinishGcdRules =
    [
        new("sge.gcd.eukrasian-dyskrasia-finish", static (in ctx) =>
            ctx.CanUseAoeDot
                ? CastEukrasianDyskrasia(ctx.Frame) ?? ResolverResult.NoDecision
                : ResolverResult.NoDecision),
        new("sge.gcd.eukrasian-dosis-finish", static (in ctx) =>
            !ctx.CanUseAoeDot
                ? CastEukrasianDosis(ctx.Frame, ctx.EukrasianDosisTarget(), ctx.NativeTarget) ?? ResolverResult.NoDecision
                : ResolverResult.NoDecision),
        new("sge.gcd.toxikon-eukrasia-fallback", static (in ctx) =>
            ctx.CanCastToxikonIgnoreEukrasia
                ? IntentBuild.Gcd(Toxikon.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<DamageContext>[] BurstGcdRules =
    [
        new("sge.gcd.eukrasia-dot-primary-burst", static (in ctx) =>
            ctx.ShouldRefreshPrimaryDotBeforeBurst
                ? IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("sge.gcd.eukrasia-dot-secondary-burst", static (in ctx) =>
            ctx.ShouldRefreshSecondaryDotBeforeBurst
                ? IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("sge.gcd.phlegma-burst-or-cap", static (in ctx) =>
            ctx.ShouldCastPhlegma
                ? IntentBuild.Gcd(Phlegma.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sge.gcd.pneuma-burst", static (in ctx) =>
            ctx.ShouldCastPneumaBurst
                ? IntentBuild.Gcd(Pneuma.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<DamageContext>[] DotStartGcdRules =
    [
        new("sge.gcd.eukrasia-aoe-dot", static (in ctx) =>
            ctx.CanUseAoeDot
                ? IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("sge.gcd.eukrasia-dot-primary", static (in ctx) =>
            !ctx.CanUseAoeDot && ctx.ShouldRefreshPrimaryDot
                ? IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("sge.gcd.eukrasia-dot-secondary", static (in ctx) =>
            !ctx.CanUseAoeDot && !ctx.ShouldRefreshPrimaryDot && ctx.SecondaryDotId != 0
                ? IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityRule<DamageContext>[] FillerAndMovementGcdRules =
    [
        new("sge.gcd.toxikon-aoe-or-dump", static (in ctx) =>
            ctx.ShouldCastToxikonValue
                ? IntentBuild.Gcd(Toxikon.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sge.gcd.dyskrasia-aoe", static (in ctx) =>
            ctx.ShouldCastDyskrasiaAoe
                ? IntentBuild.Gcd(Dyskrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("sge.gcd.pneuma-filler", static (in ctx) =>
            ctx.ShouldCastPneumaAny
                ? IntentBuild.Gcd(Pneuma.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sge.gcd.dosis-filler", static (in ctx) =>
            ctx.CanCastDosis
                ? IntentBuild.Gcd(Dosis.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sge.gcd.toxikon-movement", static (in ctx) =>
            ctx.CanCastToxikon
                ? IntentBuild.Gcd(Toxikon.Key, ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
        new("sge.gcd.eukrasia-movement-dot", static (in ctx) =>
            ctx.ShouldStartMovementDot
                ? IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
        new("sge.gcd.dyskrasia-movement", static (in ctx) =>
            ctx.CanCastDyskrasiaMovement
                ? IntentBuild.Gcd(Dyskrasia.Key, ActionTarget.Self)
                : ResolverResult.NoDecision),
    ];

    private static readonly PriorityPhase<DamageContext>[] GcdPhases =
    [
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => !ctx.HasTarget, NoTargetGcdRules),
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => ctx.HasTarget && ctx.Eukrasia, EukrasiaFinishGcdRules),
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => ctx.HasTarget && !ctx.Eukrasia, BurstGcdRules),
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => ctx.HasTarget && !ctx.Eukrasia && ctx.CanCastEukrasia, DotStartGcdRules),
        PriorityPhase<DamageContext>.Table(static (in DamageContext ctx) => ctx.HasTarget && !ctx.Eukrasia, FillerAndMovementGcdRules),
    ];

    private static readonly PriorityRule<OgcdContext>[] OgcdRules =
    [
        new("sge.ogcd.potion", static (in ctx) =>
            ctx.ShouldPotion
                ? IntentBuild.Potion(Potion.Key)
                : ResolverResult.NoDecision),
        new("sge.ogcd.psyche", static (in ctx) =>
            ctx.ShouldCastPsyche
                ? IntentBuild.Ogcd(Psyche.Key, target: ctx.PrimaryTarget)
                : ResolverResult.NoDecision),
    ];

    public static ResolverResult Gcd(
        ICombatFrame frame,
        byte level,
        SageGauge? gauge,
        AcrTimelineView timeline,
        in SageTrackerSnapshot tracker,
        bool dungeonSaveBurst,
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
            hasTarget = TargetQuery.TryAttackTarget(frame, out target, out nativeTarget, AttackRange);
        }
        var eukrasia = IsEukrasiaActive(frame, gauge);
        var addersting = gauge?.Addersting ?? 0;

        var ctx = new DamageContext(
            frame,
            level,
            eukrasia,
            addersting,
            timeline,
            tracker,
            dungeonSaveBurst,
            hasTarget,
            target,
            nativeTarget);

        return PriorityChain.EvaluatePhases(GcdPhases, in ctx, out ruleId);
    }

    public static ResolverResult Ogcd(
        ICombatFrame frame,
        byte level,
        AcrTimelineView timeline,
        in SageTrackerSnapshot tracker,
        bool dungeonSaveBurst,
        bool usePotion,
        out string? ruleId,
        EntitySnapshot? aimedAt = null)
    {
        if (frame.BurstDisabled)
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }

        EntitySnapshot target;
        ulong? nativeTarget;
        if (aimedAt is { } explicitTarget)
        {
            target = explicitTarget;
            nativeTarget = explicitTarget.IsHostile == true ? null : (ulong?)explicitTarget.ObjectId;
        }
        else if (!TargetQuery.TryAttackTarget(frame, out target, out nativeTarget, AttackRange))
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }

        var ctx = new OgcdContext(frame, level, timeline, tracker, dungeonSaveBurst, usePotion, target, nativeTarget);
        return PriorityChain.Evaluate(OgcdRules, in ctx, out ruleId);
    }

    private static bool ShouldCastPhlegma(
        ICombatFrame frame,
        in EntitySnapshot target,
        byte level,
        byte charges,
        byte maxCharges,
        long nextChargeMs,
        bool hasPartyBuffer,
        AcrTimelineView timeline,
        bool inBurstNow,
        long nextBurstInMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (charges == 0)
            return false;

        if (!hasPartyBuffer && !timeline.HasBurstWindows)
            return true;

        if (frame.BurstDisabled)
            return true;

        if (inBurstNow || fightRemainingMs <= FightEndDumpMs)
            return true;

        var downtimeDumpMs = Math.Max(DowntimeDumpMs, charges * 2_500L + 1_000L);
        if (nextDowntimeInMs <= downtimeDumpMs
            && (charges >= maxCharges || nextChargeMs <= 15_000 || nextBurstInMs > 42_000))
        {
            return true;
        }

        // 团辅马上就绪（如开场前 5 秒）：短暂保留双层发炎以吃满团辅，不超时溢出过多。
        if (charges >= maxCharges)
            return nextBurstInMs > PhlegmaOpenerPoolMs;

        // 团辅在 2 个 GCD 内即开启时短暂保留最后 1 层发炎以吃满团辅增伤。
        if (nextBurstInMs is > 0 and <= 5_000 && fightRemainingMs > nextBurstInMs + 5_000 && nextDowntimeInMs > nextBurstInMs + 5_000)
            return false;

        // 单层即将回满 2 层时立刻打一发防止冷却停转；或按精确充能时间（nextChargeMs + 40s <= nextBurst + 10s）确认打掉仍能在下轮 2m 团辅内回满 2 层。
        if (nextChargeMs <= PhlegmaNearCapMs)
            return true;

        var spec = SageActionTable.Resolve(Phlegma, level);
        var hits = spec is { } area ? CountHits(frame, target.PositionYalms, area.AoeRadiusYalms) : 1;
        if (hits >= 3 && nextBurstInMs > 18_000)
            return true;

        return nextBurstInMs >= nextChargeMs + 30_000;
    }

    private static long EstimateNextBurstInMs(
        AcrTimelineView timeline,
        long timelineNowMs,
        bool inTimelineBurst,
        bool waitingForCycleSupport,
        in BurstWindowSnapshot burstWindow,
        long queueLeadMs = 0)
    {
        if (waitingForCycleSupport)
            return timeline.HasBurstWindows && burstWindow.ExpectedInMs is > 0 and var settledWait
                ? settledWait
                : Math.Max(0L, OpenerBurstMs - (timelineNowMs + queueLeadMs));

        if (timeline.HasBurstWindows)
        {
            if (inTimelineBurst)
                return 0;
            if (burstWindow.ExpectedInMs is > 0 and var settledIn)
                return settledIn;
            return timeline.NextAllowedBurstInMs(timelineNowMs + queueLeadMs);
        }

        if (burstWindow.ExpectedInMs is > 0 and var partyExpected)
            return partyExpected;

        if (burstWindow.UntilNextBurstMs > 0)
            return burstWindow.UntilNextBurstMs;

        if (!burstWindow.HasOpenedBurst && timelineNowMs + queueLeadMs < OpenerBurstMs)
            return OpenerBurstMs - (timelineNowMs + queueLeadMs);

        return long.MaxValue;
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

        if (fightRemainingMs < minDotLifeMs || nextDowntimeInMs < minDotLifeMs)
            return false;

        if (dotRemaining > 0 && (fightRemainingMs <= dotRemaining || nextDowntimeInMs <= dotRemaining))
            return false;

        if (timeline.TargetDespawnMs(target.DataId, timelineNowMs) is { } despawn && despawn - timelineNowMs < minDotLifeMs)
            return false;

        if (saveDungeonTrash && !TargetQuery.IsBossOrHighEndTarget(frame, in target)
            && FrameQuery.HpPercent(in target) is <= DyingDungeonTargetHpPercent)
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
        bool requireBossOrDummyOn3T,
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
            if (requireBossOrDummyOn3T && candidate.IsBoss != true && candidate.IsDummy != true)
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

    private static int CountEnemiesNeedingStatus(
        ICombatFrame frame,
        Vector3? origin,
        float radius,
        uint statusId,
        long refreshMs,
        AcrTimelineView timeline,
        long timelineNowMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (origin is not { } center)
            return 0;

        var circle = new AoeCircle(center, radius);
        var count = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!TargetQuery.CanBeHitByAoe(entity) || !circle.Contains(entity))
                continue;
            if (!TargetQuery.IsBossOrHighEndTarget(frame, in entity) && FrameQuery.HpPercent(in entity) is <= DyingTrashHpPercent)
                continue;
            if (timeline.IsDotBlacklisted(entity.DataId))
                continue;
            if (timeline.TargetDespawnMs(entity.DataId, timelineNowMs) is { } despawn && despawn - timelineNowMs < MinDotLifeLowMs)
                continue;

            var rem = FrameQuery.OwnedStatusRemaining(frame, entity.ObjectId, statusId) ?? 0;
            if (rem <= refreshMs && fightRemainingMs > rem && nextDowntimeInMs > rem)
                count++;
        }

        return count;
    }

    private static int CountPneumaHits(ICombatFrame frame, in EntitySnapshot target, in SimulatedActionSpec spec)
    {
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } targetPos)
            return 1;

        var direction = targetPos - origin;
        var facing = direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z)
            : frame.Player.FacingRadians ?? 0f;
        var rect = new AoeRect(origin, facing, spec.AoeRadiusYalms, spec.AoeLineHalfWidthYalms);
        var count = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (TargetQuery.CanBeHitByAoe(entity) && rect.Contains(entity))
                count++;
        }
        return Math.Max(1, count);
    }

    private static int CountHits(ICombatFrame frame, Vector3? origin, float radius) =>
        TargetQuery.CountHostileInCircle(frame.Entities.Span, origin, radius);

    private static uint DotStatusIdForLevel(byte level) => level switch
    {
        >= DosisIIILevel => EukrasianDosisIIIStatus,
        >= DosisIILevel => EukrasianDosisIIStatus,
        >= EukrasiaLevel => EukrasianDosisStatus,
        _ => 0u
    };

    private static bool CanCastBase(ICombatFrame frame, ActionCatalogEntry entry, bool eukrasia) =>
        !eukrasia && CanCast(frame, entry);

    private static bool CanCastBaseOnTarget(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget, bool eukrasia) =>
        !eukrasia && CanCastOnTarget(frame, entry, nativeTarget);

    private static bool CanCastOnTarget(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget) =>
        CanCast(frame, entry) && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, entry.Key), nativeTarget);

    private readonly ref struct DamageContext
    {
        public readonly ICombatFrame Frame;
        public readonly byte Level;
        public readonly bool Eukrasia;
        public readonly byte Addersting;
        public readonly AcrTimelineView Timeline;
        public readonly SageTrackerSnapshot Tracker;
        public readonly long TimelineNowMs;
        public readonly bool DungeonSaveBurst;
        public readonly bool HasTarget;
        public readonly EntitySnapshot Target;
        public readonly ulong? NativeTarget;

        public DamageContext(
            ICombatFrame frame,
            byte level,
            bool eukrasia,
            byte addersting,
            AcrTimelineView timeline,
            in SageTrackerSnapshot tracker,
            bool dungeonSaveBurst,
            bool hasTarget,
            EntitySnapshot target,
            ulong? nativeTarget)
        {
            Frame = frame;
            Level = level;
            Eukrasia = eukrasia;
            Addersting = addersting;
            Timeline = timeline;
            Tracker = tracker;
            TimelineNowMs = tracker.TimelineNowMs(frame);
            DungeonSaveBurst = dungeonSaveBurst;
            HasTarget = hasTarget;
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);
        public long GcdMs => Frame.ExecutionWindow.GcdDurationMs is > 0 and { } duration ? duration : 2_500L;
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

        private bool SaveDungeonTrash => DungeonSaveBurst && Pack.IsDungeonTrash;
        private bool DyingPack
        {
            get
            {
                if (!DungeonSaveBurst || !HasTarget)
                    return false;

                var target = Target;
                return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, Pack, FightRemainingMs);
            }
        }

        private float DosisPotency => SageActionTable.Resolve(Dosis, Level)?.Potency ?? 0f;

        private int DyskrasiaHits
        {
            get
            {
                if (Frame.AoeDisabled || !CanCastBase(Frame, Dyskrasia, Eukrasia))
                    return 0;

                return SageActionTable.Resolve(Dyskrasia, Level) is { } dyskArea
                    ? CountHits(Frame, Frame.Player.PositionYalms, dyskArea.AoeRadiusYalms)
                    : 0;
            }
        }

        private float DyskrasiaValue
        {
            get
            {
                var spec = !Frame.AoeDisabled ? SageActionTable.Resolve(Dyskrasia, Level) : null;
                return spec is { } area && CanCastBase(Frame, Dyskrasia, Eukrasia)
                    ? area.Potency * CountHits(Frame, Frame.Player.PositionYalms, area.AoeRadiusYalms)
                    : 0f;
            }
        }

        // 均衡时基础失衡不可用，变招按自身范围判断，即使此时已丢失主目标。
        // 3 目标 Boss/假人下 3×均衡注药 III（2700p）显著高于 1×均衡失衡 + 2×失衡 II（2220p），4 目标起切均衡失衡；道中小怪保持 3 目标切群 DoT。
        private int AoeDotMinTargets => HasTarget && (Target.IsBoss == true || Target.IsDummy == true) ? 4 : 3;

        public bool CanUseAoeDot =>
            (HasTarget || Eukrasia)
            && !DyingPack
            && !Frame.AoeDisabled
            && Level >= EukrasianDyskrasiaLevel
            && FightRemainingMs >= MinDotLifeDowntimeMs
            && NextDowntimeInMs >= MinDotLifeDowntimeMs
            && SageActionTable.Resolve(EukrasianDyskrasia, Level) is { } eDyskArea
            && CountEnemiesNeedingStatus(
                Frame,
                Frame.Player.PositionYalms,
                eDyskArea.AoeRadiusYalms,
                EukrasianDyskrasiaStatus,
                DotRefreshMs + GcdLeadMs,
                Timeline,
                TimelineNowMs,
                FightRemainingMs,
                NextDowntimeInMs) >= AoeDotMinTargets;

        private long MinDotLifeMs => DyskrasiaHits >= 3
            ? Math.Max(Level >= 94 ? MinDotLife94Ms : MinDotLifeLowMs, MinDotLife3TargetMs)
            : (Level >= 94 ? MinDotLife94Ms : MinDotLifeLowMs);
        private uint DotStatusId => DotStatusIdForLevel(Level);
        private long DotRemaining => DotStatusId != 0
            ? FrameQuery.OwnedStatusRemaining(Frame, Target.ObjectId, DotStatusId) ?? 0
            : 0;

        private bool MaintainPrimaryDot
        {
            get
            {
                var dotStatusId = DotStatusId;
                if (DyingPack
                    || (Target.IsBoss != true && Target.IsDummy != true && DyskrasiaHits >= 3)
                    || DyskrasiaHits >= 4
                    || dotStatusId == 0)
                {
                    return false;
                }

                var target = Target;
                return ShouldApplyDot(
                    Frame,
                    in target,
                    DotRemaining,
                    Timeline,
                    TimelineNowMs,
                    FightRemainingMs,
                    NextDowntimeInMs,
                    MinDotLifeMs,
                    SaveDungeonTrash);
            }
        }

        public bool ShouldRefreshPrimaryDot => MaintainPrimaryDot && DotRemaining <= DotRefreshMs + GcdLeadMs;

        public bool ShouldRefreshPrimaryDotBeforeBurst =>
            CanCastEukrasia
            && !CanUseAoeDot
            && ShouldRefreshPrimaryDot
            && (HasPartyBuffer || Timeline.HasBurstWindows)
            && (ActiveRaidRemainingMs == 0 || ActiveRaidRemainingMs >= 2 * GcdMs + 1_500);

        public bool ShouldRefreshSecondaryDotBeforeBurst =>
            CanCastEukrasia
            && !CanUseAoeDot
            && !ShouldRefreshPrimaryDot
            && DyskrasiaHits >= 3
            && SecondaryDotId != 0
            && (HasPartyBuffer || Timeline.HasBurstWindows)
            && (ActiveRaidRemainingMs == 0 || ActiveRaidRemainingMs >= 3 * GcdMs + 1_500);

        public ulong SecondaryDotId
        {
            get
            {
                var dotStatusId = DotStatusId;
                if (DyingPack || ShouldRefreshPrimaryDot || CanUseAoeDot || DyskrasiaHits >= 4 || dotStatusId == 0)
                    return 0;

                var requireBossOrDummyOn3T = DyskrasiaHits >= 3;
                if (requireBossOrDummyOn3T && Target.IsBoss != true && Target.IsDummy != true)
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
                    MinDotLifeMs,
                    requireBossOrDummyOn3T,
                    SaveDungeonTrash);
            }
        }

        public ActionTarget EukrasianDosisTarget() =>
            ShouldRefreshPrimaryDot || SecondaryDotId == 0
                ? PrimaryTarget
                : ActionTarget.ForObjectId(SecondaryDotId);

        private long ActiveRaidRemainingMs => RaidBuffQuery.ActiveRemainingMs(Frame, Target.ObjectId);
        private bool HasPartySupport => ActiveRaidRemainingMs > 0;
        private bool HasPartyBuffer => RaidBuffQuery.HasPartyBuffer(Frame);

        private BurstWindowSnapshot BurstWindow => ReadBurstWindow(
            Frame,
            Target,
            Timeline,
            in Tracker,
            TimelineNowMs,
            Level,
            GcdLeadMs,
            ActiveRaidRemainingMs);

        private bool IsWaitingForCycleSupport(in BurstWindowSnapshot burstWindow) =>
            HasPartyBuffer
            && !HasPartySupport
            && burstWindow.IsWaitingForOpenerBurst(
                Timeline,
                TimelineNowMs,
                OpenerBurstMs,
                Tracker.BurstCadence.HasOwnBurst,
                leadMs: GcdLeadMs);

        private static bool IsInTimelineBurst(in BurstWindowSnapshot burstWindow, bool waitingForCycleSupport) =>
            burstWindow.IsTimelineAllowed
            && !waitingForCycleSupport
            && burstWindow.RemainingMs > 0;

        private bool InBurstNow
        {
            get
            {
                if (HasPartySupport)
                    return true;
                var burstWindow = BurstWindow;
                var waiting = IsWaitingForCycleSupport(in burstWindow);
                if (waiting)
                    return false;
                if (HasPartyBuffer && burstWindow.ExpectedInMs is > 0 and <= 5_000)
                    return false;
                return IsInTimelineBurst(in burstWindow, waiting) || burstWindow.InActiveBurst;
            }
        }

        private long NextBurstInMs
        {
            get
            {
                var burstWindow = BurstWindow;
                var waiting = IsWaitingForCycleSupport(in burstWindow);
                var inTimelineBurst = IsInTimelineBurst(in burstWindow, waiting);
                return EstimateNextBurstInMs(
                    Timeline,
                    TimelineNowMs,
                    inTimelineBurst,
                    waiting,
                    in burstWindow,
                    GcdLeadMs);
            }
        }

        // 发炎：2 层充能 40s，入团辅吃双层增伤，平时只在满层或即将满层时泄 1 层防溢出。
        public bool ShouldCastPhlegma
        {
            get
            {
                if (Eukrasia)
                    return false;

                var target = Target;
                var phlegmaWithinRange = FrameQuery.HitboxDistanceYalms(Frame.Player, target) is not { } phlegmaDist
                    || phlegmaDist <= PhlegmaRange;
                if (!TargetQuery.CanReach(Frame, Phlegma.Key, target.ObjectId, phlegmaWithinRange)
                    || !CanCastOnTarget(Frame, Phlegma, NativeTarget))
                {
                    return false;
                }

                var phlegmaState = FrameQuery.Action(Frame, Phlegma.Key);
                var phlegmaCharges = phlegmaState?.CurrentCharges ?? (byte)1;
                var phlegmaMaxCharges = phlegmaState?.MaximumCharges ?? (byte)2;
                var phlegmaNextChargeMs = phlegmaState?.NextChargeRemainingMs ?? 0;
                return SageDamage.ShouldCastPhlegma(
                    Frame,
                    in target,
                    Level,
                    phlegmaCharges,
                    phlegmaMaxCharges,
                    phlegmaNextChargeMs,
                    HasPartyBuffer,
                    Timeline,
                    InBurstNow,
                    NextBurstInMs,
                    FightRemainingMs,
                    NextDowntimeInMs);
            }
        }

        // 魂灵风息：90 级起 120s 直线，多目标高收益或对齐 2m 团辅；四人本残血小怪保留，单目标与注药III同威但带群抬。
        private int PneumaHits
        {
            get
            {
                if (Eukrasia || DyingPack || Level < PneumaLevel || !CanCastOnTarget(Frame, Pneuma, NativeTarget))
                    return 0;

                if (SageActionTable.Resolve(Pneuma, Level) is not { } pSpec)
                    return 0;

                var target = Target;
                return CountPneumaHits(Frame, in target, in pSpec);
            }
        }

        // 单体与注药 III 同威力，保留给治疗侧处理群伤。
        public bool ShouldCastPneumaBurst =>
            PneumaHits >= 2
            && (InBurstNow || FightRemainingMs <= FightEndDumpMs || NextDowntimeInMs <= DowntimeDumpMs || (!HasPartyBuffer && !Timeline.HasBurstWindows));

        public bool ShouldCastPneumaAny =>
            PneumaHits >= 2 && !ShouldCastPneumaBurst && NextBurstInMs > 55_000;

        // 箭毒：蛇刺充能瞬发，2+ 目标直接碾压注药与失衡，单目标作移动瞬发与溢层/终战倾泻；均衡激活但 MP 不足 400 时也可打出 0 蓝箭毒避免死锁。
        public bool CanCastToxikonIgnoreEukrasia =>
            Addersting > 0 && CanCastOnTarget(Frame, Toxikon, NativeTarget);

        public bool CanCastToxikon =>
            !Eukrasia && CanCastToxikonIgnoreEukrasia;

        public bool ShouldCastToxikonValue
        {
            get
            {
                if (!CanCastToxikon)
                    return false;

                var toxikonHits = SageActionTable.Resolve(Toxikon, Level) is { } tSpec
                    ? CountHits(Frame, Target.PositionYalms, tSpec.AoeRadiusYalms)
                    : 0;
                if (toxikonHits >= 2)
                {
                    // 多目标下优先将蛇刺池化进 2m 团辅；非满层且爆发临近时稍作保留。
                    if (InBurstNow || Addersting >= AdderstingCap || NextBurstInMs > 30_000 || (!HasPartyBuffer && !Timeline.HasBurstWindows))
                        return true;
                    return FightRemainingMs <= FightEndDumpMs || NextDowntimeInMs <= DowntimeDumpMs;
                }

                return FightRemainingMs <= FightEndDumpMs;
            }
        }

        public bool ShouldCastDyskrasiaAoe =>
            !Eukrasia && DyskrasiaHits >= 2 && DyskrasiaValue > DosisPotency;

        public bool ShouldCastDyskrasiaNoTargetAoe =>
            !Eukrasia && DyskrasiaHits >= 2 && DyskrasiaValue >= DosisPotency;

        public bool CanCastDosis =>
            !Eukrasia && CanCastBaseOnTarget(Frame, Dosis, NativeTarget, Eukrasia);

        public bool CanCastEukrasia =>
            Level >= EukrasiaLevel && (Frame.Player.CurrentMp ?? 10_000u) >= 400u && CanStartEukrasia(Frame, Eukrasia);

        public bool ShouldStartMovementDot =>
            CannotHardcast && CanCastEukrasia && MaintainPrimaryDot && DotRemaining <= DotMovementRefreshMs + GcdLeadMs;

        public bool CanCastDyskrasiaMovement =>
            CannotHardcast && !Eukrasia && DyskrasiaHits >= 1;
    }

    private readonly ref struct OgcdContext
    {
        public readonly ICombatFrame Frame;
        public readonly byte Level;
        public readonly AcrTimelineView Timeline;
        public readonly SageTrackerSnapshot Tracker;
        public readonly long TimelineNowMs;
        public readonly bool DungeonSaveBurst;
        public readonly bool UsePotion;
        public readonly EntitySnapshot Target;
        public readonly ulong? NativeTarget;

        public OgcdContext(
            ICombatFrame frame,
            byte level,
            AcrTimelineView timeline,
            in SageTrackerSnapshot tracker,
            bool dungeonSaveBurst,
            bool usePotion,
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
            Target = target;
            NativeTarget = nativeTarget;
        }

        public ActionTarget PrimaryTarget => ActionTarget.ForObjectId(Target.ObjectId);

        public bool ShouldPotion
        {
            get
            {
                if (!UsePotion || Frame.BurstDisabled || !Timeline.IsBurstAllowed(TimelineNowMs))
                    return false;

                var target = Target;
                if (DungeonSaveBurst
                    && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, Timeline.FightRemainingMs(Frame, TimelineNowMs)))
                    return false;

                var activeRaidRem = RaidBuffQuery.ActiveRemainingMs(Frame, target.ObjectId);
                var burstWindow = ReadBurstWindow(
                    Frame,
                    target,
                    Timeline,
                    in Tracker,
                    TimelineNowMs,
                    Level,
                    cachedRaidRemainingMs: activeRaidRem);
                var hasPartySupport = burstWindow.ActiveRaidBuffRemainingMs > 0;
                var inTwoMinutePhase = burstWindow.IsInTwoMinuteBurstPhase(Timeline, Tracker.BurstCadence.HasOwnBurst);
                if (!inTwoMinutePhase)
                    return false;

                var inTimelineBurst = burstWindow.IsTimelineAllowed && burstWindow.RemainingMs > 0;
                var psycheReadyOrSoon = Level >= PsycheLevel
                    && FrameQuery.Action(Frame, Psyche.Key) is { IsUnlocked: true } psyche
                    && (Ready(Frame, Psyche) || psyche.CooldownRemainingMs <= 5_000);
                var phlegmaReadyOrSoon = Level >= PhlegmaLevel
                    && FrameQuery.Action(Frame, Phlegma.Key) is { IsUnlocked: true } phlegma
                    && (phlegma.CurrentCharges > 0 || phlegma.NextChargeRemainingMs <= 5_000);

                if (!hasPartySupport && !inTimelineBurst && !psycheReadyOrSoon && !phlegmaReadyOrSoon)
                    return false;

                return BurstPotionGuard.CanUse(
                    Frame,
                    Potion.Key,
                    in target,
                    Timeline.FightRemainingMs(Frame, TimelineNowMs),
                    Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, target.ObjectId != 0));
            }
        }

        public bool ShouldCastPsyche
        {
            get
            {
                if (Level < PsycheLevel || !Ready(Frame, Psyche))
                    return false;

                var target = Target;
                var fightRemainingMs = Timeline.FightRemainingMs(Frame, TimelineNowMs);
                if (DungeonSaveBurst
                    && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in target, fightRemainingMs))
                    return false;
                if (!ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(Frame, Psyche.Key), NativeTarget))
                    return false;

                var nextDowntimeInMs = Timeline.EffectiveDowntimeInMs(Frame, TimelineNowMs, target.ObjectId != 0);
                if (fightRemainingMs <= 1500 || nextDowntimeInMs <= 1500)
                    return false;

                var activeRaidRem = RaidBuffQuery.ActiveRemainingMs(Frame, target.ObjectId);
                var hasPartySupport = activeRaidRem > 0;
                var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(Frame);
                var burstWindow = ReadBurstWindow(
                    Frame,
                    target,
                    Timeline,
                    in Tracker,
                    TimelineNowMs,
                    Level,
                    cachedRaidRemainingMs: activeRaidRem);
                var waitingForCycleSupport = hasPartyBuffer
                    && !hasPartySupport
                    && burstWindow.IsWaitingForOpenerBurst(
                        Timeline,
                        TimelineNowMs,
                        OpenerBurstMs,
                        Tracker.BurstCadence.HasOwnBurst);
                var inTimelineBurst = burstWindow.IsTimelineAllowed
                    && !waitingForCycleSupport
                    && burstWindow.RemainingMs > 0;
                var inBurstNow = hasPartySupport || (!waitingForCycleSupport && (inTimelineBurst || burstWindow.InActiveBurst));
                if (!inBurstNow && (hasPartyBuffer || Timeline.HasBurstWindows))
                {
                    var nextBurstInMs = EstimateNextBurstInMs(
                        Timeline,
                        TimelineNowMs,
                        inTimelineBurst,
                        waitingForCycleSupport,
                        in burstWindow);
                    var poolWindowMs = burstWindow.IsTimelineForbidden ? PsycheTimelineHoldMs : PsycheBurstPoolMs;
                    if (nextBurstInMs > 0 && nextBurstInMs <= poolWindowMs && fightRemainingMs > nextBurstInMs + 5000)
                        return false;
                }

                return true;
            }
        }
    }
}

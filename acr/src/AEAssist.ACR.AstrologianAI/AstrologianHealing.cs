using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.AstrologianAI.AstrologianPolicy;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>按血线、位置覆盖与减伤请求裁决占星术士治疗与减伤（零堆分配）。</summary>
internal static class AstrologianHealing
{
    private const int CriticalHp = 35;
    private const int EmergencyGcdHp = 35;
    private const int CriticalGroupHp = 45;
    private const int SingleGcdHp = 55;
    private const int GroupGcdHp = 65;
    private const int GroupAbilityHp = 80;
    private const int TankSupportHp = 85;
    private const int GroupSize = 3;
    private const long HoroscopeExpiringMs = 2_500;
    private const long MacrocosmosLeadMs = 6_000;
    private const long MacrocosmosMinLeadMs = 750;
    private const long MicrocosmosHoldMarginMs = 3_500;

    public static ResolverResult? Gcd(
        ICombatFrame frame,
        HealerPartySnapshot party,
        bool emergencyOnly,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0)
    {
        var lowestHeal = party.LowestWithoutLivingDead;
        if (party.WalkingDead is { } walkingDead)
            return Single(frame, walkingDead);
        if (lowestHeal is { Hp: <= EmergencyGcdHp } emergency)
            return Single(frame, emergency);
        if (emergencyOnly)
            return null;

        var self = frame.Player.ObjectId;
        var incomingParty = HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, MacrocosmosLeadMs, out var impactInMs, out var kind, out var severity);

        // 仅在团伤即将落地前预铺大宇宙以触发蓄伤返还机制（GCD 技不走宿主 Ogcd Mitigation 管线）。
        var timelineMacrocosmos = incomingParty
            && (kind is TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed || severity >= TimelineEventSeverity.High)
            && impactInMs is >= MacrocosmosMinLeadMs and <= MacrocosmosLeadMs;
        var worldHintMacrocosmos = !incomingParty
            && TryGetWorldHintRaidwideMs(frame, MacrocosmosLeadMs, out var hintImpactMs)
            && hintImpactMs >= MacrocosmosMinLeadMs;
        if ((timelineMacrocosmos || worldHintMacrocosmos)
            && Ready(frame, Macrocosmos)
            && !HasStatus(frame, self, MacrocosmosStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Macrocosmos.Key, 1_500))
        {
            return IntentBuild.Gcd(Macrocosmos.Key, ActionTarget.Self);
        }

        var hurtCount = party.HurtNearPlayer(GroupHealRadius, GroupGcdHp);
        var hasStrongHot = HasStatus(frame, self, CelestialOppositionStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, CelestialOpposition.Key, 1_500)
            || HasStatus(frame, self, WheelOfFortuneStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, CollectiveUnconscious.Key, 1_500)
            || HasStatus(frame, self, GiantDominanceStatus);
        var heavyGroupHurt = party.HurtNearPlayer(GroupHealRadius, CriticalGroupHp) >= GroupSize || lowestHeal is { Hp: <= SingleGcdHp };

        if (hurtCount >= GroupSize && (heavyGroupHurt || !hasStrongHot))
        {
            if (CanCast(frame, AspectedHelios)
                && (!HasStatus(frame, self, AspectedHeliosStatus, 2500) && !HasStatus(frame, self, HeliosConjunctionStatus, 2500)
                    || HasStatus(frame, self, HoroscopeStatus)))
            {
                return IntentBuild.Gcd(AspectedHelios.Key, ActionTarget.Self);
            }

            if (CanCast(frame, Helios))
                return IntentBuild.Gcd(Helios.Key, ActionTarget.Self);
        }

        // 已有未升级天宫图且时间轴团伤迫近时，借一次相位群奶将其升级为 30s 大天宫图。
        if (HasStatus(frame, self, HoroscopeStatus)
            && incomingParty
            && impactInMs <= 4_500
            && CanCast(frame, AspectedHelios))
        {
            return IntentBuild.Gcd(AspectedHelios.Key, ActionTarget.Self);
        }

        if (lowestHeal is { Hp: <= SingleGcdHp } single)
            return Single(frame, single);

        return null;
    }

    public static ResolverResult? Ogcd(
        ICombatFrame frame,
        HealerPartySnapshot party,
        bool heal,
        AstrologianStar star,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0,
        bool holdDungeonBurst = false)
    {
        var mitigate = frame.AutoMitigationEnabled;
        if (!heal && !mitigate)
            return null;

        var self = frame.Player.ObjectId;
        var lowestHeal = party.LowestWithoutLivingDead;
        var incomingParty = HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, 12_000, out var partyImpactMs, out var partyKind, out var partySeverity);
        // 已有大宇宙时须覆盖至团伤落地 0ms，避免在最后 650ms 读条末段提前引爆小宇宙浪费蓄伤治疗。
        var holdMicrocosmosForIncoming = (HasStatus(frame, self, MacrocosmosStatus)
                && HealerThreatQuery.HasActivePartyDamageUntilImpact(frame, timeline, timelineNowMs, MicrocosmosHoldMarginMs, out _, out _, out _))
            || TryGetWorldHintRaidwideMs(frame, MicrocosmosHoldMarginMs, out _);
        var imminentParty = incomingParty && partyImpactMs <= 4_500;
        var hurt = party.HurtNearPlayer(GroupHealRadius, GroupAbilityHp);
        var heavyHurt = party.HurtNearPlayer(GroupHealRadius, GroupGcdHp);
        var emergencyGroup = party.HurtNearPlayer(GroupHealRadius, CriticalGroupHp) >= GroupSize || lowestHeal is { Hp: <= CriticalHp };

        if (heal)
        {
            if (party.WalkingDead is { } walkingDead)
            {
                if (Ready(frame, EssentialDignity)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, EssentialDignity.Key, 1_500, walkingDead.Id))
                    return IntentBuild.Ogcd(EssentialDignity.Key, target: walkingDead.Target(frame));
                if (Ready(frame, CelestialIntersection)
                    && !HasStatus(frame, walkingDead.Id, CelestialIntersectionStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialIntersection.Key, 1_500, walkingDead.Id))
                    return IntentBuild.Ogcd(CelestialIntersection.Key, target: walkingDead.Target(frame));
            }

            if (lowestHeal is { Hp: <= CriticalHp } critical
                && Ready(frame, EssentialDignity)
                && !PendingEffectQuery.IsActionOnDebounce(frame, EssentialDignity.Key, 1_500, critical.Id))
                return IntentBuild.Ogcd(EssentialDignity.Key, target: critical.Target(frame));

            // 临近到期的大宇宙优先引爆，避免浪费蓄积治疗量。
            if (HasStatus(frame, self, MacrocosmosStatus) && Ready(frame, Microcosmos)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Microcosmos.Key, 1_500))
            {
                var macroRemaining = FrameQuery.OwnedStatusRemaining(frame, self, MacrocosmosStatus) ?? long.MaxValue;
                if (macroRemaining <= HoroscopeExpiringMs)
                    return IntentBuild.Ogcd(Microcosmos.Key, target: ActionTarget.Self);
            }
        }

        if (heal && hurt >= GroupSize)
        {
            if (IsLadyOfCrownsReady(frame))
                return IntentBuild.Ogcd(MinorArcana.Key, target: ActionTarget.Self);
            if (Ready(frame, CelestialOpposition)
                && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialOpposition.Key, 1_500))
                return IntentBuild.Ogcd(CelestialOpposition.Key, target: ActionTarget.Self);
            if (star.TryDetonate(frame) is { } detonate)
                return detonate;
            if (TryDetonateHoroscope(frame, hurt, heavyHurt > 0 || emergencyGroup) is { } detonateHoroscope)
                return detonateHoroscope;
            if (HasStatus(frame, self, MacrocosmosStatus) && Ready(frame, Microcosmos)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Microcosmos.Key, 1_500))
            {
                var criticalNeed = lowestHeal is { Hp: <= CriticalHp } || party.HurtNearPlayer(MacrocosmosRadius, CriticalGroupHp) >= GroupSize;
                var safeGroupPop = (party.HurtNearPlayer(MacrocosmosRadius, GroupGcdHp) >= GroupSize || lowestHeal is { Hp: <= SingleGcdHp })
                    && !holdMicrocosmosForIncoming;
                if (criticalNeed || safeGroupPop)
                    return IntentBuild.Ogcd(Microcosmos.Key, target: ActionTarget.Self);
            }

            var hasActiveGroupHot = HasStatus(frame, self, CelestialOppositionStatus)
                || PendingEffectQuery.IsActionOnDebounce(frame, CelestialOpposition.Key, 1_500)
                || HasStatus(frame, self, WheelOfFortuneStatus)
                || PendingEffectQuery.IsActionOnDebounce(frame, CollectiveUnconscious.Key, 1_500)
                || HasStatus(frame, self, AspectedHeliosStatus)
                || HasStatus(frame, self, HeliosConjunctionStatus)
                || HasStatus(frame, self, MacrocosmosStatus)
                || HasStarStatus(frame);
            if (heavyHurt >= GroupSize || emergencyGroup || !hasActiveGroupHot)
            {
                if (CanActivateHoroscope(frame))
                    return IntentBuild.Ogcd(Horoscope.Key, target: ActionTarget.Self);
                if (!holdDungeonBurst && !star.Linked && AstrologianStar.CanPlace(frame) && AstrologianStar.TargetPosition(frame, star.WaitOnTrash, forHealing: true) is { } starPos)
                    return IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.ForLocation(starPos));
            }
        }

        if (heal && lowestHeal is { Hp: <= SingleGcdHp } injured)
        {
            if (HasStatus(frame, self, MacrocosmosStatus) && Ready(frame, Microcosmos)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Microcosmos.Key, 1_500)
                && !holdMicrocosmosForIncoming)
            {
                return IntentBuild.Ogcd(Microcosmos.Key, target: ActionTarget.Self);
            }
            if (Ready(frame, EssentialDignity)
                && !PendingEffectQuery.IsActionOnDebounce(frame, EssentialDignity.Key, 1_500, injured.Id))
                return IntentBuild.Ogcd(EssentialDignity.Key, target: injured.Target(frame));
            if (Ready(frame, CelestialIntersection)
                && !HasStatus(frame, injured.Id, CelestialIntersectionStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialIntersection.Key, 1_500, injured.Id))
                return IntentBuild.Ogcd(CelestialIntersection.Key, target: injured.Target(frame));
        }

        // 普通模式下可为团伤预放，落点在命中目标的前提下兼顾全队治疗覆盖。
        if (heal && !holdDungeonBurst && !star.Linked && incomingParty && partyImpactMs is >= 3_500 and <= 12_000
            && AstrologianStar.CanPlace(frame) && AstrologianStar.TargetPosition(frame, star.WaitOnTrash, forHealing: true) is { } ground)
            return IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.ForLocation(ground));

        // 死刑前瞻单保：敌方读条或时间轴死刑在 4.5s 内落地时，先给目标坦克挂擢升/交错。
        if (mitigate
            && HealerThreatQuery.TryFindIncomingTankBuster(frame, timeline, timelineNowMs, 4_500, HealRange, out var tbTankId, out _, out _)
            && !HealerStatusQuery.HasLivingDead(frame, tbTankId))
        {
            var tbTarget = tbTankId == self ? ActionTarget.Self : ActionTarget.ForObjectId(tbTankId);
            if (Ready(frame, Exaltation)
                && !HasStatus(frame, tbTankId, ExaltationStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Exaltation.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(Exaltation.Key, target: tbTarget);
            if (Ready(frame, CelestialIntersection)
                && !HasStatus(frame, tbTankId, CelestialIntersectionStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialIntersection.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(CelestialIntersection.Key, target: tbTarget);
        }

        if (mitigate && (hurt >= GroupSize || (imminentParty && partySeverity >= TimelineEventSeverity.Medium)))
        {
            var hasSunSignOrPending = HasStatus(frame, self, SunSignStatus)
                || PendingEffectQuery.IsActionOnDebounce(frame, SunSign.Key, 1_500);
            var hasCuMitOrPending = HasStatus(frame, self, CollectiveUnconsciousMitStatus)
                || PendingEffectQuery.IsActionOnDebounce(frame, CollectiveUnconscious.Key, 1_500);
            if (HasStatus(frame, self, SuntouchedStatus) && Ready(frame, SunSign) && !hasSunSignOrPending && !hasCuMitOrPending)
                return IntentBuild.Ogcd(SunSign.Key, target: ActionTarget.Self);
            if ((lowestHeal is { Hp: <= GroupGcdHp } || (imminentParty && partySeverity >= TimelineEventSeverity.High))
                && !hasCuMitOrPending
                && !hasSunSignOrPending
                && CanStartCollectiveUnconscious(frame))
            {
                return IntentBuild.Ogcd(CollectiveUnconscious.Key, target: ActionTarget.Self);
            }
        }

        if (mitigate && party.LowestTank is { Hp: <= SingleGcdHp } tank)
        {
            if (Ready(frame, Exaltation)
                && !HasStatus(frame, tank.Id, ExaltationStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Exaltation.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(Exaltation.Key, target: tank.Target(frame));
            if (!HealerStatusQuery.HasLivingDead(frame, tank.Id)
                && Ready(frame, CelestialIntersection)
                && !HasStatus(frame, tank.Id, CelestialIntersectionStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialIntersection.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(CelestialIntersection.Key, target: tank.Target(frame));
        }

        return null;
    }

    /// <summary>
    /// 非紧急辅助牌（Play II / Play III）：在爆发与核心输出能力技之后填充，避免在团辅窗抢占占卜/发卡/神谕/红王冠或推迟 GCD。
    /// </summary>
    public static ResolverResult? OgcdSupportCards(
        ICombatFrame frame,
        HealerPartySnapshot party,
        bool heal)
    {
        var mitigate = frame.AutoMitigationEnabled;
        if (!heal && !mitigate)
            return null;

        if (mitigate && party.LowestTank is { Hp: <= TankSupportHp } tank
            && TryPlaySupportCard(frame, tank) is { } tankCard)
        {
            return tankCard;
        }

        if (heal && party.LowestWithoutLivingDead is { Hp: <= SingleGcdHp } hurtAlly
            && TryPlaySupportCard(frame, hurtAlly) is { } allyCard)
        {
            return allyCard;
        }

        return null;
    }

    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (IsCollectiveUnconsciousPending(frame) || !TryLevel(frame, out var level))
            return null;

        var impact = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (impact <= 0)
            return null;

        var self = frame.Player.ObjectId;
        if (HasStatus(frame, self, CollectiveUnconsciousMitStatus, impact)
            || (impact < CollectiveUnconsciousMitDurationMs && PendingEffectQuery.IsActionOnDebounce(frame, CollectiveUnconscious.Key, 1_500))
            || HasStatus(frame, self, SunSignStatus, impact)
            || (impact < SunSignDurationMs && PendingEffectQuery.IsActionOnDebounce(frame, SunSign.Key, 1_500)))
        {
            return null;
        }

        var isMultiHit = request.IsMultiHit || request.MarkerKind == DamageMarkerKind.MultiHitStack;
        var isHeavy = isMultiHit || request.Severity is TimelineEventSeverity.High or TimelineEventSeverity.Lethal;

        // 宿主 Mitigation 管线只接受 oGCD 技能；GCD 预铺（大宇宙/阳星相位）在 GCD lane 按时间轴前瞻处理。
        if (impact < 15_000 && HasStatus(frame, self, SuntouchedStatus) && Ready(frame, SunSign))
            return new(SunSign.Key, ActionTarget.Self);
        if (impact < CollectiveUnconsciousMitDurationMs && CanStartCollectiveUnconscious(frame))
            return new(CollectiveUnconscious.Key, ActionTarget.Self);
        if (!isHeavy && impact < 10_000 && Ready(frame, CelestialOpposition)
            && !HasStatus(frame, self, CelestialOppositionStatus, impact)
            && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialOpposition.Key, 1_500))
            return new(CelestialOpposition.Key, ActionTarget.Self);
        if ((isHeavy || request.Severity != TimelineEventSeverity.Low) && impact < 20_000 && Ready(frame, NeutralSect)
            && !HasStatus(frame, self, NeutralSectStatus, impact)
            && !PendingEffectQuery.IsActionOnDebounce(frame, NeutralSect.Key, 1_500))
            return new(NeutralSect.Key, ActionTarget.Self)
            {
                IsPreparation = level >= SunSignLevel && MitigationTiming.CanFollowUp(frame.ExecutionWindow, impact)
            };
        if (isHeavy && impact < 10_000 && Ready(frame, CelestialOpposition)
            && !HasStatus(frame, self, CelestialOppositionStatus, impact)
            && !PendingEffectQuery.IsActionOnDebounce(frame, CelestialOpposition.Key, 1_500))
            return new(CelestialOpposition.Key, ActionTarget.Self);

        return null;
    }

    private static bool TryGetWorldHintRaidwideMs(ICombatFrame frame, long maxMs, out long impactInMs)
    {
        if (frame.WorldHints is { IsAvailable: true, NextRaidwideInMs: > 0 and var hintMs } && hintMs <= maxMs)
        {
            impactInMs = hintMs;
            return true;
        }

        impactInMs = long.MaxValue;
        return false;
    }

    internal static bool HasStarStatus(ICombatFrame frame)
    {
        var self = frame.Player.ObjectId;
        return HasStatus(frame, self, EarthlyDominanceStatus) || HasStatus(frame, self, GiantDominanceStatus);
    }

    private static bool CanActivateHoroscope(ICombatFrame frame)
    {
        var self = frame.Player.ObjectId;
        return Ready(frame, Horoscope)
            && !HasStatus(frame, self, HoroscopeStatus)
            && !HasStatus(frame, self, HoroscopeHeliosStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Horoscope.Key, 1_500)
            && FrameQuery.Action(frame, Horoscope.Key)?.ResolvedId == Horoscope.CanonicalId;
    }

    private static ResolverResult? TryDetonateHoroscope(ICombatFrame frame, int hurtCount, bool urgent)
    {
        var self = frame.Player.ObjectId;
        var heliosRemaining = FrameQuery.OwnedStatusRemaining(frame, self, HoroscopeHeliosStatus);
        var baseRemaining = FrameQuery.OwnedStatusRemaining(frame, self, HoroscopeStatus);
        if (heliosRemaining is null && baseRemaining is null)
            return null;

        var shouldDetonate = heliosRemaining is not null
            ? hurtCount >= GroupSize || heliosRemaining <= HoroscopeExpiringMs
            : urgent && (baseRemaining <= HoroscopeExpiringMs || hurtCount >= GroupSize);
        if (!shouldDetonate)
            return null;

        if (!PendingEffectQuery.IsActionOnDebounce(frame, Horoscope.Key, 1_500)
            && ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, Horoscope.Key), Horoscope, frame.AoeDisabled, out var resolved)
            && resolved != Horoscope.CanonicalId)
        {
            return IntentBuild.Ogcd(Horoscope.Key, target: ActionTarget.Self);
        }

        return null;
    }

    private static bool IsLadyOfCrownsReady(ICombatFrame frame)
    {
        if (!Ready(frame, MinorArcana))
            return false;

        var resolvedId = FrameQuery.Action(frame, MinorArcana.Key)?.ResolvedId ?? 0u;
        if (resolvedId == LadyOfCrownsId)
            return true;

        return resolvedId != LordOfCrownsId && frame.JobGauge?.Astrologian?.CrownCard == AstrologianCard.Lady;
    }

    /// <summary>
    /// 按 7.5x 规则选择太阳神之衡（近战/坦克优先）或战争神之枪（远程/法系优先）的目标；无符合队友时回退自身。
    /// </summary>
    public static ActionTarget SelectOffensiveCardTarget(ICombatFrame frame, bool preferRanged, uint buffStatusId) =>
        AstrologianCardTargeting.SelectOffensiveCardTarget(frame, preferRanged, buffStatusId);

    private static ResolverResult? TryPlaySupportCard(ICombatFrame frame, in HealerAlly ally)
    {
        if (Ready(frame, PlayII) && !PendingEffectQuery.IsActionOnDebounce(frame, PlayII.Key, 1_500, ally.Id))
        {
            var status = frame.JobGauge?.Astrologian?.Card2 == AstrologianCard.Bole ? BoleStatus : ArrowStatus;
            if (!HasStatus(frame, ally.Id, status))
                return IntentBuild.Ogcd(PlayII.Key, target: ally.Target(frame));
        }

        if (Ready(frame, PlayIII) && !PendingEffectQuery.IsActionOnDebounce(frame, PlayIII.Key, 1_500, ally.Id))
        {
            var status = frame.JobGauge?.Astrologian?.Card3 == AstrologianCard.Ewer ? EwerStatus : SpireStatus;
            if (!HasStatus(frame, ally.Id, status))
                return IntentBuild.Ogcd(PlayIII.Key, target: ally.Target(frame));
        }

        return null;
    }

    private static ResolverResult? Single(ICombatFrame frame, in HealerAlly ally)
    {
        var target = ally.Target(frame);
        if (FrameQuery.CannotHardcast(frame)
            && !HasStatus(frame, frame.Player.ObjectId, LightspeedStatus)
            && !HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus))
        {
            if (IsLightspeedPending(frame))
                return null;
            if (CanCast(frame, AspectedBenefic) && !HasStatus(frame, ally.Id, AspectedBeneficStatus, 2500))
                return IntentBuild.Gcd(AspectedBenefic.Key, target);
            return null;
        }

        if (CanCast(frame, BeneficII))
            return IntentBuild.Gcd(BeneficII.Key, target);
        if (frame.Player.Level is < 26 && CanCast(frame, Benefic))
            return IntentBuild.Gcd(Benefic.Key, target);
        if (CanCast(frame, AspectedBenefic) && !HasStatus(frame, ally.Id, AspectedBeneficStatus, 2500))
            return IntentBuild.Gcd(AspectedBenefic.Key, target);
        return null;
    }
}

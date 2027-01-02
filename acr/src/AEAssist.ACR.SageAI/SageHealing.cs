using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.SageAI.SagePolicy;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者分级治疗、在途 HoT 阻尼、死刑前瞻、蛇胆防溢出与宿主机制减伤回调。</summary>
internal static class SageHealing
{
    private const int CriticalHp = 30;
    private const int EmergencyGcdHp = 35;
    private const int CriticalGroupHp = 45;
    private const int SingleGcdHp = 55;
    private const int TankSingleHp = 65;
    private const int GroupGcdHp = 65;
    private const int GroupAbilityHp = 80;
    private const int GroupMitigateHp = 60;
    private const int SoteriaHp = 80;
    private const int GroupSize = 3;
    private const long AddersgallNearCapMs = 5500;
    private const long ShieldBarrierGuardMs = 2_500;
    private const uint EukrasianHealMpCost = 900;

    private static bool TrySetExplicitTarget(in EntitySnapshot explicitTarget, out EntitySnapshot target, out ulong? nativeTarget)
    {
        target = explicitTarget;
        nativeTarget = explicitTarget.IsHostile == true ? null : (ulong?)explicitTarget.ObjectId;
        return true;
    }

    public static ResolverResult? Gcd(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot party,
        SageGauge? gauge,
        bool emergencyOnly,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0,
        EntitySnapshot? aimedAt = null)
    {
        var lowest = party.LowestExcludingOnlyLivingDead;
        var eukrasia = IsEukrasiaActive(frame, gauge);

        if (eukrasia)
        {
            if (party.WalkingDead is { } eukrasiaWalkingDead
                && !HealerStatusQuery.HasShieldBarrier(frame, eukrasiaWalkingDead.Id, ShieldBarrierGuardMs)
                && CastEukrasianDiagnosis(frame, eukrasiaWalkingDead.Target(frame)) is { } eWdDiag)
            {
                return eWdDiag;
            }
            if (emergencyOnly)
            {
                if (lowest is { Hp: <= EmergencyGcdHp } emergencyEukrasia
                    && !HealerStatusQuery.HasShieldBarrier(frame, emergencyEukrasia.Id, ShieldBarrierGuardMs)
                    && CastEukrasianDiagnosis(frame, emergencyEukrasia.Target(frame)) is { } eEmergencyDiag)
                {
                    return eEmergencyDiag;
                }
            }
            else
            {
                if (party.HurtNearPlayer(PrognosisRadius, GroupGcdHp) >= GroupSize
                    && !HealerStatusQuery.HasShieldBarrier(frame, frame.Player.ObjectId, ShieldBarrierGuardMs)
                    && CastEukrasianPrognosis(frame) is { } eProg)
                {
                    return eProg;
                }
                if (lowest is { Hp: <= SingleGcdHp } singleTarget
                    && !HealerStatusQuery.HasShieldBarrier(frame, singleTarget.Id, ShieldBarrierGuardMs)
                    && CastEukrasianDiagnosis(frame, singleTarget.Target(frame)) is { } eDiag)
                {
                    return eDiag;
                }
            }
        }

        if (party.WalkingDead is { } walkingDead)
            return SingleGcd(frame, level, walkingDead, eukrasia);
        if (lowest is { Hp: <= EmergencyGcdHp } emergency)
            return SingleGcd(frame, level, emergency, eukrasia);
        if (emergencyOnly)
            return null;

        var self = frame.Player.ObjectId;
        var incomingParty = HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, 4_500, out var partyImpactMs, out var partyKind, out var partySeverity);
        if (incomingParty
            && (partyKind is TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed || partySeverity >= TimelineEventSeverity.High)
            && level >= EukrasiaLevel
            && !HealerStatusQuery.HasShieldBarrier(frame, self, ShieldBarrierGuardMs)
            && !HasStatus(frame, self, EukrasianPrognosisStatus, partyImpactMs))
        {
            if (eukrasia && CastEukrasianPrognosis(frame) is { } ePrep)
                return ePrep;
            if (!eukrasia && HasMpForEukrasianHeal(frame) && CanStartEukrasia(frame, eukrasia))
                return IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self);
        }

        var hurtGroup = party.HurtNearPlayer(PrognosisRadius, GroupGcdHp);
        var heavyGroupHurt = party.HurtNearPlayer(PrognosisRadius, CriticalGroupHp) >= GroupSize || lowest is { Hp: <= SingleGcdHp };
        var hasActiveHot = HasStatus(frame, self, PhysisStatus)
            || HasStatus(frame, self, PhysisIIStatus)
            || HasStatus(frame, self, KeracholeStatus)
            || HasStatus(frame, self, PhilosophiaStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Physis.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(frame, Kerachole.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(frame, Philosophia.Key, 1_500);

        if (hurtGroup >= GroupSize && !eukrasia && level >= PneumaLevel
            && CanCast(frame, Pneuma))
        {
            var hasPneumaTarget = aimedAt is { } explicitPneuma
                ? TrySetExplicitTarget(explicitPneuma, out var pneumaTarget, out var pneumaNative)
                : TargetQuery.TryHostileTarget(frame, out pneumaTarget, out pneumaNative, PneumaRange);
            if (hasPneumaTarget
                && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, Pneuma.Key), pneumaNative))
            {
                var heal = IntentBuild.Gcd(Pneuma.Key, ActionTarget.ForObjectId(pneumaTarget.ObjectId)).Intent;
                return ResolverResult.Execute(heal with { AllowInvincibleTarget = true });
            }
        }

        if (hurtGroup >= GroupSize && (heavyGroupHurt || !hasActiveHot))
        {
            if (level >= EukrasiaLevel
                && !eukrasia
                && HasMpForEukrasianHeal(frame)
                && !HealerStatusQuery.HasShieldBarrier(frame, self, ShieldBarrierGuardMs)
                && !HasStatus(frame, self, EukrasianPrognosisStatus, 3000)
                && CanStartEukrasia(frame, eukrasia))
            {
                return IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self);
            }
            if (!IsEukrasiaPending(frame, gauge) && CanCast(frame, Prognosis))
                return IntentBuild.Gcd(Prognosis.Key, ActionTarget.Self);
        }

        if (lowest is { Hp: <= SingleGcdHp } single)
            return SingleGcd(frame, level, single, eukrasia);

        return null;
    }

    public static ResolverResult? Ogcd(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot party,
        SageGauge? gauge,
        bool heal,
        bool autoKardia,
        bool urgentOnly,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0,
        bool dungeonSaveBurst = true,
        bool includeNonUrgentAddersgall = true)
    {
        var mitigate = frame.AutoMitigationEnabled;
        var self = frame.Player.ObjectId;
        var addersgall = EffectiveAddersgall(frame, gauge);
        var addersgallTimerMs = gauge?.AddersgallRemainingMs ?? AddersgallIntervalMs;
        var hasGall = addersgall > 0;
        var hasKeracholeOrPending = HasStatus(frame, self, KeracholeStatus)
            || HasStatus(frame, self, KerakeiaStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Kerachole.Key, 1_500);
        var inWeaveWindow = !frame.ExecutionWindow.CanSubmitGcd || frame.Encounter.InCombat != true;
        var incomingParty = HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, 6_000, out var partyImpactMs, out _, out var partySeverity);

        if (heal)
        {
            if (party.WalkingDead is { } walkingDead)
            {
                var tauroPending = PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500, walkingDead.Id);
                if (mitigate && hasGall && Ready(frame, Taurochole) && !tauroPending)
                    return IntentBuild.Ogcd(Taurochole.Key, target: walkingDead.Target(frame));
                if (!tauroPending && hasGall && Ready(frame, Druochole)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Druochole.Key, 1_500, walkingDead.Id))
                    return IntentBuild.Ogcd(Druochole.Key, target: walkingDead.Target(frame));
                if (!tauroPending && Ready(frame, Krasis)
                    && !HasStatus(frame, walkingDead.Id, KrasisStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Krasis.Key, 1_500, walkingDead.Id))
                    return IntentBuild.Ogcd(Krasis.Key, target: walkingDead.Target(frame));
                if (!tauroPending && mitigate && Ready(frame, Haima)
                    && !HasStatus(frame, walkingDead.Id, HaimaStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Haima.Key, 1_500, walkingDead.Id))
                    return IntentBuild.Ogcd(Haima.Key, target: walkingDead.Target(frame));
                if (!hasGall && Ready(frame, Rhizomata) && !PendingEffectQuery.IsActionOnDebounce(frame, Rhizomata.Key, 1_500))
                    return IntentBuild.Ogcd(Rhizomata.Key, target: ActionTarget.Self);
            }

            if (party.LowestExcludingOnlyLivingDead is { Hp: <= CriticalHp } critical)
            {
                var tauroPending = PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500, critical.Id);
                if (mitigate && hasGall && Ready(frame, Taurochole) && !tauroPending)
                    return IntentBuild.Ogcd(Taurochole.Key, target: critical.Target(frame));
                if (!tauroPending && hasGall && Ready(frame, Druochole)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Druochole.Key, 1_500, critical.Id))
                    return IntentBuild.Ogcd(Druochole.Key, target: critical.Target(frame));
                if (!tauroPending && mitigate && Ready(frame, Haima)
                    && !HasStatus(frame, critical.Id, HaimaStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Haima.Key, 1_500, critical.Id))
                    return IntentBuild.Ogcd(Haima.Key, target: critical.Target(frame));
                if (!tauroPending && Ready(frame, Krasis)
                    && !HasStatus(frame, critical.Id, KrasisStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Krasis.Key, 1_500, critical.Id))
                    return IntentBuild.Ogcd(Krasis.Key, target: critical.Target(frame));
            }

            if (party.HurtNearPlayer(IxocholeRadius, GroupAbilityHp) >= GroupSize)
            {
                if (hasGall && Ready(frame, Ixochole) && !PendingEffectQuery.IsActionOnDebounce(frame, Ixochole.Key, 1_500))
                    return IntentBuild.Ogcd(Ixochole.Key, target: ActionTarget.Self);
                if (mitigate && hasGall && Ready(frame, Kerachole) && !hasKeracholeOrPending)
                    return IntentBuild.Ogcd(Kerachole.Key, target: ActionTarget.Self);

                var heavyHurt = party.HurtNearPlayer(GroupHealRadiusOrDefault(), GroupGcdHp);
                var hasActiveHot = HasStatus(frame, self, PhysisStatus)
                    || HasStatus(frame, self, PhysisIIStatus)
                    || hasKeracholeOrPending
                    || HasStatus(frame, self, PhilosophiaStatus)
                    || PendingEffectQuery.IsActionOnDebounce(frame, Physis.Key, 1_500)
                    || PendingEffectQuery.IsActionOnDebounce(frame, Philosophia.Key, 1_500);

                if (heavyHurt >= GroupSize || !hasActiveHot)
                {
                    var physisRadius = level >= 60 ? PhysisIIRadius : PhysisRadius;
                    if (party.HurtNearPlayer(physisRadius, GroupAbilityHp) >= GroupSize
                        && Ready(frame, Physis)
                        && !HasStatus(frame, self, PhysisStatus)
                        && !HasStatus(frame, self, PhysisIIStatus)
                        && !PendingEffectQuery.IsActionOnDebounce(frame, Physis.Key, 1_500))
                    {
                        return IntentBuild.Ogcd(Physis.Key, target: ActionTarget.Self);
                    }
                }

                if (heavyHurt >= GroupSize
                    && level >= PneumaLevel
                    && Ready(frame, Zoe)
                    && !HasStatus(frame, self, ZoeStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Zoe.Key, 1_500)
                    && TargetQuery.TryHostileTarget(frame, out _, out var pneumaNative, PneumaRange)
                    && Ready(frame, Pneuma)
                    && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, Pneuma.Key), pneumaNative))
                {
                    return IntentBuild.Ogcd(Zoe.Key, target: ActionTarget.Self);
                }

                if (mitigate
                    && party.HurtNearPlayer(HolosRadius, GroupMitigateHp) >= GroupSize
                    && Ready(frame, Holos)
                    && !HasStatus(frame, self, HolosStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Holos.Key, 1_500))
                {
                    return IntentBuild.Ogcd(Holos.Key, target: ActionTarget.Self);
                }

                if (mitigate
                    && party.HurtNearPlayer(PhilosophiaRadius, GroupMitigateHp) >= GroupSize
                    && Ready(frame, Philosophia)
                    && !HasStatus(frame, self, PhilosophiaStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Philosophia.Key, 1_500))
                {
                    return IntentBuild.Ogcd(Philosophia.Key, target: ActionTarget.Self);
                }
            }

            if (party.LowestExcludingOnlyLivingDead is { Hp: <= SingleGcdHp } injured)
            {
                var tauroPending = PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500, injured.Id);
                if (mitigate && hasGall && Ready(frame, Taurochole) && !hasKeracholeOrPending && !tauroPending)
                    return IntentBuild.Ogcd(Taurochole.Key, target: injured.Target(frame));
                if (!tauroPending && hasGall && Ready(frame, Druochole)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Druochole.Key, 1_500, injured.Id))
                    return IntentBuild.Ogcd(Druochole.Key, target: injured.Target(frame));
            }
        }

        // 高压团伤前瞻：即将命中前预开坚角清汁（-10% 减伤 + HoT）。
        if (mitigate && incomingParty && partyImpactMs <= 5_000 && partySeverity >= TimelineEventSeverity.Medium
            && hasGall && Ready(frame, Kerachole) && !hasKeracholeOrPending)
        {
            return IntentBuild.Ogcd(Kerachole.Key, target: ActionTarget.Self);
        }

        // 死刑前瞻单保：读条或时间轴死刑在 4.5s 内落地时预挂白牛清汁/输血/智慧之爱（行尸走肉期间暂缓）。
        if ((heal || mitigate)
            && HealerThreatQuery.TryFindIncomingTankBuster(frame, timeline, timelineNowMs, 4_500, HealRange, out var tbTankId, out _, out _)
            && (!HealerStatusQuery.HasLivingDead(frame, tbTankId) || HealerStatusQuery.HasWalkingDead(frame, tbTankId, out _)))
        {
            var tbTarget = tbTankId == self ? ActionTarget.Self : ActionTarget.ForObjectId(tbTankId);
            var tbTauroPending = PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500, tbTankId);
            if (mitigate && hasGall && Ready(frame, Taurochole)
                && !HasStatus(frame, tbTankId, TaurocholeStatus)
                && !tbTauroPending
                && !hasKeracholeOrPending)
            {
                return IntentBuild.Ogcd(Taurochole.Key, target: tbTarget);
            }
            if (!tbTauroPending && mitigate && Ready(frame, Haima)
                && !HasStatus(frame, tbTankId, HaimaStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Haima.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(Haima.Key, target: tbTarget);
            if (!tbTauroPending && Ready(frame, Krasis)
                && !HasStatus(frame, tbTankId, KrasisStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Krasis.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(Krasis.Key, target: tbTarget);
        }

        if (mitigate && party.LowestTank is { Hp: <= TankSingleHp } tank)
        {
            var tankTauroPending = PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500, tank.Id);
            if (hasGall && Ready(frame, Taurochole)
                && !HasStatus(frame, tank.Id, TaurocholeStatus)
                && !tankTauroPending
                && !hasKeracholeOrPending)
            {
                return IntentBuild.Ogcd(Taurochole.Key, target: tank.Target(frame));
            }
            if (!tankTauroPending && Ready(frame, Haima)
                && !HasStatus(frame, tank.Id, HaimaStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Haima.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(Haima.Key, target: tank.Target(frame));
            if (!tankTauroPending && Ready(frame, Krasis)
                && !HasStatus(frame, tank.Id, KrasisStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Krasis.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(Krasis.Key, target: tank.Target(frame));
        }

        if (urgentOnly)
            return null;

        // 非紧急织入窗：自动心关（避免起手抢先 GCD 造成 600ms 卡轴）。
        if (autoKardia && inWeaveWindow && Ready(frame, Kardia) && SelectKardiaTarget(frame, party) is { } kardiaAlly
            && !PendingEffectQuery.IsActionOnDebounce(frame, Kardia.Key, 1_500, kardiaAlly.Id))
            return IntentBuild.Ogcd(Kardia.Key, target: kardiaAlly.Target(frame));

        // 蛇胆防溢出与回蓝 + 拯救 + 根素充能：低蓝急救立即执行；非紧急维持在常规输出 oGCD 之后填充，避免抢占爆发药与心神风息织入窗。
        if (frame.Encounter.InCombat == true)
        {
            var currentMp = frame.Player.CurrentMp ?? 10_000u;
            var lowMpRescue = level >= AddersgallLevel && currentMp < EukrasianHealMpCost;
            if (!includeNonUrgentAddersgall && !lowMpRescue)
                return null;

            return EvaluateNonUrgentMaintenance(
                frame,
                level,
                party,
                gauge,
                heal,
                timeline,
                timelineNowMs,
                dungeonSaveBurst,
                addersgall,
                addersgallTimerMs,
                hasGall,
                hasKeracholeOrPending,
                inWeaveWindow,
                lowMpRescue);
        }

        return null;
    }

    public static ResolverResult? OgcdAddersgallMaintenance(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot party,
        SageGauge? gauge,
        bool heal,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool dungeonSaveBurst)
    {
        if (frame.Encounter.InCombat != true)
            return null;

        var self = frame.Player.ObjectId;
        var addersgall = EffectiveAddersgall(frame, gauge);
        var addersgallTimerMs = gauge?.AddersgallRemainingMs ?? AddersgallIntervalMs;
        var hasGall = addersgall > 0;
        var hasKeracholeOrPending = HasStatus(frame, self, KeracholeStatus)
            || HasStatus(frame, self, KerakeiaStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Kerachole.Key, 1_500);
        var inWeaveWindow = !frame.ExecutionWindow.CanSubmitGcd || frame.Encounter.InCombat != true;
        var lowMpRescue = level >= AddersgallLevel && (frame.Player.CurrentMp ?? 10_000u) < EukrasianHealMpCost;

        return EvaluateNonUrgentMaintenance(
            frame,
            level,
            party,
            gauge,
            heal,
            timeline,
            timelineNowMs,
            dungeonSaveBurst,
            addersgall,
            addersgallTimerMs,
            hasGall,
            hasKeracholeOrPending,
            inWeaveWindow,
            lowMpRescue);
    }

    private static ResolverResult? EvaluateNonUrgentMaintenance(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot party,
        SageGauge? gauge,
        bool heal,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool dungeonSaveBurst,
        byte addersgall,
        long addersgallTimerMs,
        bool hasGall,
        bool hasKeracholeOrPending,
        bool inWeaveWindow,
        bool lowMpRescue)
    {
        var mitigate = frame.AutoMitigationEnabled;
        var atCap = addersgall >= AddersgallCap;
        var nearCap = addersgall == AddersgallCap - 1 && addersgallTimerMs <= AddersgallNearCapMs;
        var holdForStopping = !lowMpRescue && IsStoppingOrDying(frame, timeline, timelineNowMs, dungeonSaveBurst);

        if (level >= AddersgallLevel && hasGall && !holdForStopping && (atCap || (nearCap && inWeaveWindow) || lowMpRescue))
        {
            var dumpTarget = party.LowestExcludingOnlyLivingDead is { Hp: < 100 } injuredAlly
                ? injuredAlly
                : (party.LowestTank ?? party.LowestExcludingOnlyLivingDead);
            var target = dumpTarget is { } targetAlly ? targetAlly.Target(frame) : ActionTarget.Self;

            var dumpTargetId = dumpTarget?.Id ?? frame.Player.ObjectId;
            if ((heal || lowMpRescue) && Ready(frame, Druochole) && !PendingEffectQuery.IsActionOnDebounce(frame, Druochole.Key, 1_500, dumpTargetId))
                return IntentBuild.Ogcd(Druochole.Key, target: target);
            if (mitigate && Ready(frame, Kerachole) && !hasKeracholeOrPending)
                return IntentBuild.Ogcd(Kerachole.Key, target: ActionTarget.Self);
            if (mitigate && Ready(frame, Taurochole) && !hasKeracholeOrPending && !PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500))
                return IntentBuild.Ogcd(Taurochole.Key, target: target);
            if (heal && Ready(frame, Ixochole) && !PendingEffectQuery.IsActionOnDebounce(frame, Ixochole.Key, 1_500))
                return IntentBuild.Ogcd(Ixochole.Key, target: ActionTarget.Self);
        }

        if (!lowMpRescue
            && heal
            && inWeaveWindow
            && party.LowestTank is { Hp: <= SoteriaHp } soteriaTank
            && HasOwnedStatus(frame, soteriaTank.Id, KardionStatus)
            && Ready(frame, Soteria)
            && !HasStatus(frame, frame.Player.ObjectId, SoteriaStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Soteria.Key, 1_500))
        {
            return IntentBuild.Ogcd(Soteria.Key, target: ActionTarget.Self);
        }

        var safeForRhizomata = addersgall == 0
            || (addersgall == 1 && addersgallTimerMs > 4500);
        if (level >= AddersgallLevel && (inWeaveWindow || lowMpRescue) && !holdForStopping && safeForRhizomata && Ready(frame, Rhizomata) && !PendingEffectQuery.IsActionOnDebounce(frame, Rhizomata.Key, 1_500))
            return IntentBuild.Ogcd(Rhizomata.Key, target: ActionTarget.Self);

        return null;
    }

    private static bool IsStoppingOrDying(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool dungeonSaveBurst)
    {
        var resolvedTarget = false;
        var hasAttackableTarget = false;
        EntitySnapshot target = default;
        if (timeline is not null)
        {
            if (timeline.FightRemainingMs(frame, timelineNowMs) <= 2_500)
                return true;
            if (timeline.IsUntargetableAt(timelineNowMs))
            {
                hasAttackableTarget = TargetQuery.TryHostileTarget(frame, out target, out _, AttackRange);
                resolvedTarget = true;
            }
            if (timeline.EffectiveDowntimeInMs(frame, timelineNowMs, hasAttackableTarget) <= 2_500)
                return true;
        }

        return dungeonSaveBurst
            && frame.Encounter.IsDungeon == true
            && frame.Encounter.InBossBattle != true
            && (resolvedTarget ? hasAttackableTarget : TargetQuery.TryHostileTarget(frame, out target, out _, AttackRange))
            && DungeonTrashQuery.Measure(frame, in target).IsDyingPack();
    }

    private static float GroupHealRadiusOrDefault() => IxocholeRadius;

    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out _))
            return null;

        var impact = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (impact <= 0)
            return null;

        var self = frame.Player.ObjectId;
        var gauge = frame.JobGauge?.Sage;
        var hasGall = EffectiveAddersgall(frame, gauge) > 0;
        var isMultiHit = request.IsMultiHit || request.MarkerKind == DamageMarkerKind.MultiHitStack;

        // 连续分摊优先使用泛输血或自然哲学提供持续盾/回血，已有减伤覆盖时避免叠层浪费。
        if (isMultiHit)
        {
            if (impact < 15_000 && Ready(frame, Panhaima) && !HasStatus(frame, self, PanhaimaStatus, impact)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Panhaima.Key, 1_500))
                return new(Panhaima.Key, ActionTarget.Self);
            if (impact < 20_000 && Ready(frame, Philosophia) && !HasStatus(frame, self, PhilosophiaStatus, impact)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Philosophia.Key, 1_500))
                return new(Philosophia.Key, ActionTarget.Self);
        }

        if (HasStatus(frame, self, KeracholeStatus, impact)
            || (impact < 15_000 && PendingEffectQuery.IsActionOnDebounce(frame, Kerachole.Key, 1_500))
            || HasStatus(frame, self, HolosStatus, impact)
            || (impact < 20_000 && PendingEffectQuery.IsActionOnDebounce(frame, Holos.Key, 1_500))
            || HasStatus(frame, self, PanhaimaStatus, impact)
            || (impact < 15_000 && PendingEffectQuery.IsActionOnDebounce(frame, Panhaima.Key, 1_500)))
        {
            return null;
        }

        if (impact < 15_000 && hasGall && Ready(frame, Kerachole)
            && !HasStatus(frame, self, TaurocholeStatus, impact)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Taurochole.Key, 1_500))
            return new(Kerachole.Key, ActionTarget.Self);
        if (request.Severity != TimelineEventSeverity.Low && impact < 20_000 && Ready(frame, Holos))
            return new(Holos.Key, ActionTarget.Self);
        if (request.Severity != TimelineEventSeverity.Low && impact < 15_000 && Ready(frame, Panhaima))
            return new(Panhaima.Key, ActionTarget.Self);
        if (request.Severity != TimelineEventSeverity.Low && impact < 20_000 && Ready(frame, Philosophia)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Philosophia.Key, 1_500))
            return new(Philosophia.Key, ActionTarget.Self);

        return null;
    }

    internal static HealerAlly? SelectKardiaTarget(ICombatFrame frame, HealerPartySnapshot party)
    {
        var self = party.Self;
        var hasKardia = HasOwnedStatus(frame, frame.Player.ObjectId, KardiaStatus)
            || FrameQuery.HasPlayerStatus(in frame, KardiaStatus);
        var hasOwnedKardionOnTank = false;
        var hasOwnedKardionOnLiving = self is { } s && HasOwnedStatus(frame, s.Id, KardionStatus);
        var hasOtherPartyMember = false;
        HealerAlly? kardiaTarget = null;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != 0 && member.ObjectId != frame.Player.ObjectId)
            {
                hasOtherPartyMember = true;
                if (member.IsDead == false && HasOwnedStatus(frame, member.ObjectId, KardionStatus))
                    hasOwnedKardionOnLiving = true;
            }

            if (!HealerPartySnapshot.TryRead(frame, member, out var ally, HealRange))
                continue;

            if (ally.Role == JobRole.Tank)
            {
                if (HasOwnedStatus(frame, ally.Id, KardionStatus))
                    hasOwnedKardionOnTank = true;
                else if (kardiaTarget is null)
                    kardiaTarget = ally;
            }
        }

        if (!hasOtherPartyMember && hasKardia)
            hasOwnedKardionOnLiving = true;

        // 存活可达坦克已带自身关心时不重复补心关；无存活坦克且场上无存活目标持有自身关心时改挂最低血量可达目标或自身。
        if (hasOwnedKardionOnTank)
            return null;

        return kardiaTarget is not null || hasOwnedKardionOnLiving
            ? kardiaTarget
            : party.LowestExcludingOnlyLivingDead ?? self;
    }

    private static ResolverResult? SingleGcd(ICombatFrame frame, byte level, in HealerAlly ally, bool eukrasia)
    {
        if (HealerStatusQuery.HasLivingDead(frame, ally.Id) && !HealerStatusQuery.HasWalkingDead(frame, ally.Id, out _))
            return null;

        var target = ally.Target(frame);
        var hasBarrier = HealerStatusQuery.HasShieldBarrier(frame, ally.Id, ShieldBarrierGuardMs);
        if (eukrasia)
            return !hasBarrier ? CastEukrasianDiagnosis(frame, target) : null;

        var canAffordEukrasianHeal = HasMpForEukrasianHeal(frame);
        if (FrameQuery.CannotHardcast(frame)
            && !HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus)
            && level >= EukrasiaLevel
            && canAffordEukrasianHeal
            && !hasBarrier
            && CanStartEukrasia(frame, eukrasia))
        {
            return IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self);
        }
        if (CanCast(frame, Diagnosis))
            return IntentBuild.Gcd(Diagnosis.Key, target);
        if (level >= EukrasiaLevel
            && canAffordEukrasianHeal
            && !hasBarrier
            && CanStartEukrasia(frame, eukrasia))
        {
            return IntentBuild.Gcd(Eukrasia.Key, ActionTarget.Self);
        }

        return null;
    }

    private static bool HasMpForEukrasianHeal(ICombatFrame frame) =>
        (frame.Player.CurrentMp ?? 10_000u) >= EukrasianHealMpCost;
}

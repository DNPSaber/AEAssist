using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.ScholarAI.ScholarPolicy;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者分层治疗（oGCD 妖精/以太超流 + 在途 HoT 阻尼 + 死刑前瞻 + GCD 盾奶）与团伤减伤回调。</summary>
internal static class ScholarHealing
{
    private const int EmergencyGcdHp = 35;
    private const int CriticalGroupHp = 45;
    internal const int LustrateEmergencyHp = 45;
    internal const int SingleGcdHp = 55;
    internal const int TankSustainHp = 65;
    internal const int GroupGcdHp = 68;
    internal const int GroupAbilityHp = 82;
    internal const int GroupSize = 3;
    internal const int FeyUnionDissolveHp = 95;
    internal const byte FeyUnionMinGauge = 20;
    internal const byte FeyUnionTbPreTetherGauge = 50;
    internal const byte FeyUnionHighGauge = 80;
    internal const int FeyUnionTankHp = 82;
    internal const int FeyUnionAllyHp = 75;
    internal const int FeyUnionHighGaugeTankHp = 90;
    internal const int FeyUnionHighGaugeAllyHp = 85;
    private const int FeyUnionNonTankLeadMargin = 10;
    private const long FeyUnionTbPreTetherLeadMs = 3_500;

    public static ResolverResult? Gcd(
        ICombatFrame frame,
        HealerPartySnapshot party,
        ScholarGauge? gauge,
        bool emergencyOnly,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0)
    {
        if (party.WalkingDead is { } walkingDead)
            return Single(frame, walkingDead);

        var lowest = party.LowestWithoutLivingDead;
        if (lowest is { Hp: <= EmergencyGcdHp } emergency)
            return Single(frame, emergency);
        if (emergencyOnly)
            return null;

        var self = frame.Player.ObjectId;
        var incomingParty = HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, 4_500, out var partyImpactMs, out var partyKind, out var partySeverity);
        if (incomingParty
            && (partyKind is TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed || partySeverity >= TimelineEventSeverity.High)
            && CanCast(frame, Succor)
            && !HealerStatusQuery.HasShieldBarrier(frame, self, Math.Max(2_500, partyImpactMs)))
        {
            return IntentBuild.Gcd(Succor.Key, ActionTarget.Self);
        }

        var hurt = party.HurtNearPlayer(GroupHealRadius, GroupGcdHp);
        var heavyGroupHurt = party.HurtNearPlayer(GroupHealRadius, CriticalGroupHp) >= GroupSize || lowest is { Hp: <= SingleGcdHp };
        var hasActiveHot = HasStatus(frame, self, WhisperingDawnStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, WhisperingDawn.Key, 2_500)
            || HasSacredSoil(frame, self)
            || HasStatus(frame, self, SeraphismStatus);

        if (hurt >= GroupSize && (heavyGroupHurt || !hasActiveHot) && CanCast(frame, Succor)
            && (!HealerStatusQuery.HasShieldBarrier(frame, self, 2_500)
                || HasStatus(frame, self, EmergencyTacticsStatus)))
        {
            return IntentBuild.Gcd(Succor.Key, ActionTarget.Self);
        }

        if (lowest is { Hp: <= SingleGcdHp } single)
            return Single(frame, single);

        return null;
    }

    public static ResolverResult? Ogcd(
        ICombatFrame frame,
        HealerPartySnapshot party,
        ScholarGauge? gauge,
        bool heal,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0,
        bool isSoilSettled = true)
    {
        var mitigate = frame.AutoMitigationEnabled;
        if (!heal && !mitigate)
            return null;

        var self = frame.Player.ObjectId;
        var seraphActive = gauge is { SeraphRemainingMs: > 0 };
        var hasAetherflow = EffectiveAetherflow(frame, gauge) > 0;
        var recitationPending = IsRecitationPending(frame, self);
        var canUseRecitationFreeFlow = hasAetherflow || HasUsableRecitation(frame, self);
        var incomingParty = HealerThreatQuery.HasIncomingPartyDamage(frame, timeline, timelineNowMs, 6_000, out var partyImpactMs, out _, out var partySeverity);

        if (heal && party.WalkingDead is { } walkingDead)
        {
            var wdTarget = walkingDead.Target(frame);
            var excogPending = PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500, walkingDead.Id);
            if (!HasStatus(frame, walkingDead.Id, ExcogitationStatus))
            {
                if (!recitationPending && canUseRecitationFreeFlow
                    && !excogPending
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500)
                    && Ready(frame, Excogitation))
                    return IntentBuild.Ogcd(Excogitation.Key, target: wdTarget);
                if (!excogPending && CanPairRecitation(frame, self, Excogitation))
                    return IntentBuild.Ogcd(Recitation.Key, target: ActionTarget.Self);
            }
            if (!recitationPending && !excogPending && hasAetherflow && Ready(frame, Lustrate)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Lustrate.Key, 1_500, walkingDead.Id))
                return IntentBuild.Ogcd(Lustrate.Key, target: wdTarget);
            if (mitigate && Ready(frame, Protraction)
                && !HasStatus(frame, walkingDead.Id, ProtractionStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Protraction.Key, 1_500, walkingDead.Id))
                return IntentBuild.Ogcd(Protraction.Key, target: wdTarget);
            if (CanStartAetherpact(frame, self, gauge)
                && !HasStatus(frame, walkingDead.Id, FeyUnionTargetStatus))
                return IntentBuild.Ogcd(Aetherpact.Key, target: wdTarget);
        }

        var lowest = party.LowestWithoutLivingDead;
        if (heal && lowest is { Hp: <= EmergencyGcdHp } emergency)
        {
            var excogPending = PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500, emergency.Id);
            if (!HasStatus(frame, emergency.Id, ExcogitationStatus))
            {
                if (!recitationPending && canUseRecitationFreeFlow
                    && !excogPending
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500)
                    && Ready(frame, Excogitation))
                    return IntentBuild.Ogcd(Excogitation.Key, target: emergency.Target(frame));
                if (!excogPending && CanPairRecitation(frame, self, Excogitation))
                    return IntentBuild.Ogcd(Recitation.Key, target: ActionTarget.Self);
            }
            if (!recitationPending && !excogPending && hasAetherflow && Ready(frame, Lustrate)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Lustrate.Key, 1_500, emergency.Id))
                return IntentBuild.Ogcd(Lustrate.Key, target: emergency.Target(frame));
        }

        // 高压团伤前瞻：即将命中前预下野战治疗阵（-10% 减伤 + HoT；四人本小怪需停稳）。
        if (mitigate && incomingParty && partyImpactMs <= 5_000 && partySeverity >= TimelineEventSeverity.Medium
            && hasAetherflow
            && Ready(frame, SacredSoil)
            && !HasSacredSoil(frame, self)
            && IsSoilSettled(frame, isSoilSettled))
        {
            var soilTarget = party.BestCenter(SacredSoilRadius, 100, 1)?.Position ?? frame.Player.PositionYalms;
            if (soilTarget is { } soilPos && Geometry.IsFinite(soilPos))
                return IntentBuild.Ogcd(SacredSoil.Key, target: ActionTarget.ForLocation(soilPos));
        }

        var hurt = party.HurtNearPlayer(FairyHealRadius, GroupAbilityHp);
        var heavyGroupHurt = party.HurtNearPlayer(GroupHealRadius, GroupGcdHp);
        var hasActiveHot = HasStatus(frame, self, WhisperingDawnStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, WhisperingDawn.Key, 2_500)
            || HasSacredSoil(frame, self)
            || HasStatus(frame, self, SeraphismStatus);

        if (heal && hurt >= GroupSize)
        {
            if (Ready(frame, WhisperingDawn)
                && !HasStatus(frame, self, WhisperingDawnStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, WhisperingDawn.Key, 2_500))
                return IntentBuild.Ogcd(WhisperingDawn.Key, target: ActionTarget.Self);
            if (heavyGroupHurt >= GroupSize || !hasActiveHot)
            {
                if (seraphActive && Ready(frame, Consolation)
                    && !HasStatus(frame, self, SeraphicVeilStatus)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Consolation.Key, 2_500))
                    return IntentBuild.Ogcd(Consolation.Key, target: ActionTarget.Self);
                if (Ready(frame, FeyBlessing))
                    return IntentBuild.Ogcd(FeyBlessing.Key, target: ActionTarget.Self);
            }

            if (heavyGroupHurt >= GroupSize)
            {
                if (CanPairRecitation(frame, self, Indomitability))
                    return IntentBuild.Ogcd(Recitation.Key, target: ActionTarget.Self);
                if (!recitationPending && canUseRecitationFreeFlow
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Indomitability.Key, 1_500)
                    && Ready(frame, Indomitability))
                    return IntentBuild.Ogcd(Indomitability.Key, target: ActionTarget.Self);
            }
        }

        if (mitigate && (heavyGroupHurt >= GroupSize || (hurt >= GroupSize && !hasActiveHot))
            && hasAetherflow
            && Ready(frame, SacredSoil)
            && !HasSacredSoil(frame, self)
            && IsSoilSettled(frame, isSoilSettled)
            && party.BestCenter(SacredSoilRadius, GroupAbilityHp, GroupSize) is { Position: { } groupSoilPos }
            && Geometry.IsFinite(groupSoilPos))
        {
            return IntentBuild.Ogcd(SacredSoil.Key, target: ActionTarget.ForLocation(groupSoilPos));
        }

        // 死刑前瞻单保：读条或时间轴死刑在 5s 内落地时预挂深谋远虑/生命回生法（行尸走肉期间不抢奶）。
        if ((heal || mitigate)
            && HealerThreatQuery.TryFindIncomingTankBuster(frame, timeline, timelineNowMs, 5_000, HealRange, out var tbTankId, out _, out _)
            && !HealerStatusQuery.HasLivingDead(frame, tbTankId))
        {
            var tbTarget = tbTankId == self ? ActionTarget.Self : ActionTarget.ForObjectId(tbTankId);
            if (heal && !HasStatus(frame, tbTankId, ExcogitationStatus))
            {
                if (!recitationPending && canUseRecitationFreeFlow
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500)
                    && Ready(frame, Excogitation))
                    return IntentBuild.Ogcd(Excogitation.Key, target: tbTarget);
                if (CanPairRecitation(frame, self, Excogitation))
                    return IntentBuild.Ogcd(Recitation.Key, target: ActionTarget.Self);
            }
            if (mitigate && Ready(frame, Protraction)
                && !HasStatus(frame, tbTankId, ProtractionStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Protraction.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(Protraction.Key, target: tbTarget);
        }

        if (party.LowestTank is { Hp: <= TankSustainHp } tank)
        {
            if (heal && !HasStatus(frame, tank.Id, ExcogitationStatus))
            {
                if (!recitationPending && canUseRecitationFreeFlow
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500)
                    && Ready(frame, Excogitation))
                    return IntentBuild.Ogcd(Excogitation.Key, target: tank.Target(frame));
                if (CanPairRecitation(frame, self, Excogitation))
                    return IntentBuild.Ogcd(Recitation.Key, target: ActionTarget.Self);
            }
            if (mitigate && tank.Hp <= SingleGcdHp && Ready(frame, Protraction)
                && !HasStatus(frame, tank.Id, ProtractionStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Protraction.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(Protraction.Key, target: tank.Target(frame));
        }

        if (heal && lowest is { Hp: <= LustrateEmergencyHp } injured
            && !recitationPending
            && hasAetherflow && Ready(frame, Lustrate)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Excogitation.Key, 1_500, injured.Id)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Lustrate.Key, 1_500, injured.Id))
            return IntentBuild.Ogcd(Lustrate.Key, target: injured.Target(frame));

        if (heal && party.DoomHealToFull is { } doom
            && CanStartAetherpact(frame, self, gauge)
            && !HasStatus(frame, doom.Id, FeyUnionTargetStatus))
            return IntentBuild.Ogcd(Aetherpact.Key, target: doom.Target(frame));

        return null;
    }

    /// <summary>
    /// 常规/防溢出以太契约（异想的融光）：仅在 oGCD 编织窗或空闲窗口触发，不抢占已就绪 GCD。
    /// 覆盖坦克常规维持、非坦伤员点奶、满血死宣、死刑预挂以及高异想以太防溢出阈值。
    /// </summary>
    public static ResolverResult? TryAetherpact(
        ICombatFrame frame,
        HealerPartySnapshot party,
        ScholarGauge? gauge,
        bool heal,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0)
    {
        if (!heal)
            return null;

        var self = frame.Player.ObjectId;
        if (!CanStartAetherpact(frame, self, gauge))
            return null;

        if (party.WalkingDead is { } walkingDead && !HasStatus(frame, walkingDead.Id, FeyUnionTargetStatus))
            return IntentBuild.Ogcd(Aetherpact.Key, target: walkingDead.Target(frame));

        if (party.DoomHealToFull is { } doom && !HasStatus(frame, doom.Id, FeyUnionTargetStatus))
            return IntentBuild.Ogcd(Aetherpact.Key, target: doom.Target(frame));

        var fairyGauge = gauge!.Value.FairyGauge;
        var highGauge = fairyGauge >= FeyUnionHighGauge;

        if (HealerThreatQuery.TryFindIncomingTankBuster(
                frame,
                timeline,
                timelineNowMs,
                5_000,
                HealRange,
                out var tbTankId,
                out var tbImpactMs,
                out _)
            && TryFindAllyById(party, tbTankId, out var tbAlly)
            && !HealerStatusQuery.HasLivingDead(frame, tbTankId)
            && !HasStatus(frame, tbTankId, FeyUnionTargetStatus)
            && (tbAlly.Hp <= FeyUnionHighGaugeTankHp
                || (fairyGauge >= FeyUnionTbPreTetherGauge && tbImpactMs <= FeyUnionTbPreTetherLeadMs)))
        {
            return IntentBuild.Ogcd(Aetherpact.Key, target: tbAlly.Target(frame));
        }

        var tankThreshold = highGauge ? FeyUnionHighGaugeTankHp : FeyUnionTankHp;
        var allyThreshold = highGauge ? FeyUnionHighGaugeAllyHp : FeyUnionAllyHp;
        var bestTank = FindLowestFeyUnionAlly(frame, party, tankThreshold, tanksOnly: true);
        var bestAlly = FindLowestFeyUnionAlly(frame, party, allyThreshold, tanksOnly: false);

        if (bestTank is { } tank && bestAlly is { } ally)
        {
            var chosen = ally.Id == tank.Id
                ? tank
                : ally.Hp + FeyUnionNonTankLeadMargin <= tank.Hp
                    ? ally
                    : tank;
            return IntentBuild.Ogcd(Aetherpact.Key, target: chosen.Target(frame));
        }

        if (bestTank is { } tankOnly)
            return IntentBuild.Ogcd(Aetherpact.Key, target: tankOnly.Target(frame));

        if (bestAlly is { } allyOnly)
            return IntentBuild.Ogcd(Aetherpact.Key, target: allyOnly.Target(frame));

        return null;
    }

    private static bool CanStartAetherpact(ICombatFrame frame, ulong self, ScholarGauge? gauge) =>
        self != 0
        && frame.Encounter.InCombat == true
        && gauge is { HasPet: true, FairyGauge: >= FeyUnionMinGauge }
        && !IsSeraphOrDissipationBusy(frame, self, gauge)
        && Ready(frame, Aetherpact)
        && !PendingEffectQuery.IsActionOnDebounce(frame, Aetherpact.Key, 1_500)
        && !PendingEffectQuery.IsActionOnDebounce(frame, DissolveUnion.Key, 1_500)
        && !HasActiveOwnFeyUnion(frame, self);

    private static bool IsSeraphOrDissipationBusy(ICombatFrame frame, ulong self, ScholarGauge? gauge) =>
        gauge is { SeraphRemainingMs: > 0 }
        || HasStatus(frame, self, SeraphismStatus)
        || HasStatus(frame, self, DissipationStatus)
        || PendingEffectQuery.IsActionOnDebounce(frame, SummonSeraph.Key, 1_500)
        || PendingEffectQuery.IsActionOnDebounce(frame, Seraphism.Key, 1_500)
        || PendingEffectQuery.IsActionOnDebounce(frame, Dissipation.Key, 1_500);

    private static bool TryFindAllyById(HealerPartySnapshot party, ulong targetId, out HealerAlly found)
    {
        foreach (ref readonly var ally in party.Allies)
        {
            if (ally.Id == targetId)
            {
                found = ally;
                return true;
            }
        }

        found = default;
        return false;
    }

    private static HealerAlly? FindLowestFeyUnionAlly(
        ICombatFrame frame,
        HealerPartySnapshot party,
        int maxHpPercent,
        bool tanksOnly)
    {
        HealerAlly? best = null;
        foreach (ref readonly var ally in party.Allies)
        {
            if (tanksOnly && ally.Role != JobRole.Tank)
                continue;
            if (ally.Hp > maxHpPercent)
                continue;
            if (HealerStatusQuery.HasLivingDead(frame, ally.Id))
                continue;
            if (HasStatus(frame, ally.Id, FeyUnionTargetStatus))
                continue;
            if (best is not { } current || ally.Hp < current.Hp)
                best = ally;
        }

        return best;
    }

    /// <summary>当小仙女连线目标已恢复满血（或已阵亡）且无死刑/死而不僵风险时，自动释放融光解除。</summary>
    public static ResolverResult? TryDissolveFeyUnion(
        ICombatFrame frame,
        bool heal,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0)
    {
        if (!heal)
            return null;

        var self = frame.Player.ObjectId;
        if (self == 0)
            return null;

        if (PendingEffectQuery.IsActionOnDebounce(frame, Aetherpact.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(frame, DissolveUnion.Key, 1_500)
            || !Ready(frame, DissolveUnion))
        {
            return null;
        }

        return ShouldDissolveFeyUnionTarget(frame, self, timeline, timelineNowMs)
            ? IntentBuild.Ogcd(DissolveUnion.Key, target: ActionTarget.Self)
            : null;
    }

    private static bool ShouldDissolveFeyUnionTarget(
        ICombatFrame frame,
        ulong self,
        AcrTimelineView? timeline,
        long timelineNowMs)
    {
        var hasIncomingTb = HealerThreatQuery.TryFindActiveTankBusterUntilImpact(
            frame,
            timeline,
            timelineNowMs,
            5_000,
            HealRange,
            out var tbTankId,
            out _,
            out _);

        var foundOwned = false;
        var allOwnedHealthy = true;

        if (TryHasFeyUnionTargetStatus(frame, self, self, out var selfOwned) && selfOwned)
        {
            var canDissolve = CanDissolveTarget(frame, self, frame.Player.IsDead, FrameQuery.HpPercent(frame.Player), hasIncomingTb, tbTankId);
            foundOwned = true;
            allOwnedHealthy &= canDissolve;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            var memberId = member.ObjectId;
            if (memberId == 0 || memberId == self)
                continue;
            if (!TryHasFeyUnionTargetStatus(frame, memberId, self, out var ownedBySelf))
                continue;
            if (!ownedBySelf)
                continue;

            var canDissolve = CanDissolveTarget(frame, memberId, member.IsDead, FrameQuery.HpPercent(member), hasIncomingTb, tbTankId);
            foundOwned = true;
            allOwnedHealthy &= canDissolve;
        }

        return foundOwned && allOwnedHealthy;
    }

    private static bool CanDissolveTarget(
        ICombatFrame frame,
        ulong targetId,
        bool? isDead,
        int? hpPercent,
        bool hasIncomingTb,
        ulong tbTankId) =>
        isDead == true
        || (!HealerStatusQuery.HasWalkingDead(frame, targetId, out _)
            && !HealerStatusQuery.HasHealToFullDoom(frame, targetId, out _)
            && !(hasIncomingTb && targetId == tbTankId)
            && hpPercent is >= FeyUnionDissolveHp);

    private static bool TryHasFeyUnionTargetStatus(ICombatFrame frame, ulong targetId, ulong selfId, out bool ownedBySelf)
    {
        ownedBySelf = false;
        var found = false;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetId, FeyUnionTargetStatus);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;
                ref readonly var s = ref statuses[current];
                if (!FrameQuery.IsStatusActive(in s))
                    continue;
                found = true;
                if (IsOwnedFeyUnionSource(frame, selfId, s.SourceObjectId))
                    ownedBySelf = true;
            }

            return found;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        foreach (ref readonly var s in statuses)
        {
            if (s.TargetObjectId != targetId || s.StatusId != FeyUnionTargetStatus || !FrameQuery.IsStatusActive(in s))
                continue;
            found = true;
            if (IsOwnedFeyUnionSource(frame, selfId, s.SourceObjectId))
                ownedBySelf = true;
        }

        return found;
    }

    /// <summary>是否存在正在维持或刚提交（防抖期）的自身异想的融光连线，用于阻止转化误吃小仙女。</summary>
    internal static bool IsOwnFeyUnionActiveOrPending(ICombatFrame frame, ulong self) =>
        HasActiveOwnFeyUnion(frame, self)
        || PendingEffectQuery.IsActionOnDebounce(frame, Aetherpact.Key, 1_500);

    /// <summary>是否存在由自己（或归属自己的小仙女）维持的异想的融光；不依赖学者自身持有施放侧状态。</summary>
    internal static bool HasActiveOwnFeyUnion(ICombatFrame frame, ulong self)
    {
        if (self == 0)
            return false;

        if (HasOwnedFeyUnionCasterStatus(frame, self))
            return true;

        if (TryHasFeyUnionTargetStatus(frame, self, self, out var selfOwned) && selfOwned)
            return true;

        foreach (ref readonly var member in frame.Party.Span)
        {
            var memberId = member.ObjectId;
            if (memberId == 0 || memberId == self)
                continue;
            if (TryHasFeyUnionTargetStatus(frame, memberId, self, out var ownedBySelf) && ownedBySelf)
                return true;
        }

        return false;
    }

    /// <summary>施放侧“异想的融光”可能挂在小仙女身上；检查自身或归属自己的宠物。</summary>
    private static bool HasOwnedFeyUnionCasterStatus(ICombatFrame frame, ulong self)
    {
        foreach (ref readonly var s in frame.Statuses.Span)
        {
            if (s.StatusId != FeyUnionCasterStatus || !FrameQuery.IsStatusActive(in s))
                continue;
            if (s.TargetObjectId == self)
                return true;
            if (s.TargetObjectId != 0
                && FrameQuery.TryFindEntity(frame, s.TargetObjectId, out var actor)
                && actor.OwnerObjectId == self)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 判定目标身上的“异想的融光”是否由自己这条连线施加：目标状态来源通常是自己的小仙女 ObjectId，
    /// 用帧内实体的 OwnerObjectId 认回自己；来源缺失或实体未采样时按自身处理，避免漏解除。
    /// </summary>
    private static bool IsOwnedFeyUnionSource(ICombatFrame frame, ulong self, ulong? sourceObjectId)
    {
        if (sourceObjectId is null or 0)
            return true;

        var source = sourceObjectId.Value;
        if (source == self)
            return true;

        if (!FrameQuery.TryFindEntity(frame, source, out var actor))
            return true;

        if (actor.OwnerObjectId is { } owner and not 0)
            return owner == self;

        // 归属未知的玩家角色可以确定不是自己的小仙女；非玩家实体缺少归属信息时按未知处理，避免漏解除。
        return actor.IsPlayerCharacter != true;
    }

    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out _))
            return null;

        var impact = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (impact <= 0)
            return null;

        var self = frame.Player.ObjectId;
        var gauge = frame.JobGauge?.Scholar;
        var seraphActive = gauge is { SeraphRemainingMs: > 0 };
        var hasAetherflow = EffectiveAetherflow(frame, gauge) > 0;
        var isMultiHit = request.IsMultiHit || request.MarkerKind == DamageMarkerKind.MultiHitStack;
        var allowFeyIllum = request.DamageType != TimelineDamageType.Physical;
        var holdBurstForDyingTrash = !frame.DungeonSaveBurstDisabled
            && TargetQuery.TryHostileTarget(frame, out var trashTarget, out _)
            && DungeonTrashQuery.Measure(frame, in trashTarget).IsDyingPack();

        if (isMultiHit)
        {
            if (!holdBurstForDyingTrash && impact < 18_000 && !seraphActive
                && !PendingEffectQuery.IsActionOnDebounce(frame, SummonSeraph.Key, 1_500)
                && Ready(frame, SummonSeraph))
                return PrepareSeraph(frame, impact);
            if (impact < 15_000 && seraphActive && Ready(frame, Consolation)
                && !HasStatus(frame, self, SeraphicVeilStatus, impact)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Consolation.Key, 2_500))
                return new(Consolation.Key, ActionTarget.Self);
            if (impact < 14_000 && hasAetherflow && Ready(frame, SacredSoil) && !HasSacredSoil(frame, self, impact)
                && MitigationCenter(frame, request.MarkerTargetObjectId) is { } multiSoilPos)
                return new(SacredSoil.Key, ActionTarget.ForLocation(multiSoilPos));
            if (impact < 18_000 && Ready(frame, Expedient)
                && !HasStatus(frame, self, DesperateMeasuresStatus, impact)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Expedient.Key, 1_500))
                return new(Expedient.Key, ActionTarget.Self);
            if (allowFeyIllum && impact < 18_000 && Ready(frame, FeyIllumination)
                && !HasStatus(frame, self, FeyIlluminationStatus, impact)
                && !HasStatus(frame, self, SeraphicIlluminationStatus, impact)
                && !PendingEffectQuery.IsActionOnDebounce(frame, FeyIllumination.Key, 1_500))
                return new(FeyIllumination.Key, ActionTarget.Self);
            if (!holdBurstForDyingTrash && impact < 18_000 && Ready(frame, Seraphism)
                && !HasStatus(frame, self, SeraphismStatus, impact)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Seraphism.Key, 1_500))
                return new(Seraphism.Key, ActionTarget.Self);
        }

        if (HasSacredSoil(frame, self, impact)
            || HasStatus(frame, self, DesperateMeasuresStatus, impact)
            || (impact < 20_000 && PendingEffectQuery.IsActionOnDebounce(frame, Expedient.Key, 1_500))
            || HasStatus(frame, self, FeyIlluminationStatus, impact)
            || HasStatus(frame, self, SeraphicIlluminationStatus, impact)
            || (impact < 20_000 && PendingEffectQuery.IsActionOnDebounce(frame, FeyIllumination.Key, 1_500)))
        {
            return null;
        }

        if (impact < 14_000 && hasAetherflow && Ready(frame, SacredSoil) && MitigationCenter(frame, request.MarkerTargetObjectId) is { } soilPos)
            return new(SacredSoil.Key, ActionTarget.ForLocation(soilPos));
        if (request.Severity != TimelineEventSeverity.Low && allowFeyIllum && impact < 18_000 && Ready(frame, FeyIllumination))
            return new(FeyIllumination.Key, ActionTarget.Self);
        if (request.Severity != TimelineEventSeverity.Low && impact < 18_000 && Ready(frame, Expedient))
            return new(Expedient.Key, ActionTarget.Self);
        if (!holdBurstForDyingTrash && impact < 18_000 && !seraphActive
            && !PendingEffectQuery.IsActionOnDebounce(frame, SummonSeraph.Key, 1_500)
            && Ready(frame, SummonSeraph))
            return PrepareSeraph(frame, impact);
        if (impact < 15_000 && seraphActive && Ready(frame, Consolation)
            && !HasStatus(frame, self, SeraphicVeilStatus, impact)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Consolation.Key, 2_500))
            return new(Consolation.Key, ActionTarget.Self);

        return null;
    }

    private static MitigationAction PrepareSeraph(ICombatFrame frame, long impact) =>
        new(SummonSeraph.Key, ActionTarget.Self)
        {
            IsPreparation = MitigationTiming.CanFollowUp(frame.ExecutionWindow, impact)
        };

    private static Vector3? MitigationCenter(ICombatFrame frame, ulong markedTarget)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == markedTarget && HealerPartySnapshot.InReach(frame, member, HealRange)
                && member.PositionYalms is { } markedPosition && Geometry.IsFinite(markedPosition))
            {
                return markedPosition;
            }
        }

        return frame.Player.PositionYalms is { } self && Geometry.IsFinite(self) ? self : null;
    }

    private static ResolverResult? Single(ICombatFrame frame, in HealerAlly ally)
    {
        var self = frame.Player.ObjectId;
        var target = ally.Target(frame);
        var allowOverrideShield = HasStatus(frame, self, EmergencyTacticsStatus);
        if (CanCast(frame, Adloquium) && (allowOverrideShield || !HealerStatusQuery.HasShieldBarrier(frame, ally.Id, 2_500)))
            return IntentBuild.Gcd(Adloquium.Key, target);
        if (CanCast(frame, Physick))
            return IntentBuild.Gcd(Physick.Key, target);
        return null;
    }

    private static bool IsSoilSettled(ICombatFrame frame, bool isSettled)
    {
        if (frame.Encounter.IsDungeon != true || frame.Encounter.InBossBattle == true)
            return true;

        if (TargetQuery.TryHostileTarget(frame, out var target, out _)
            && TargetQuery.IsBossOrHighEndTarget(frame, in target))
        {
            return true;
        }

        return isSettled;
    }

    private static bool HasSacredSoil(ICombatFrame frame, ulong target, long afterMs = 0) =>
        HasStatus(frame, target, SacredSoilStatus, afterMs)
        || HasStatus(frame, target, SacredSoilAuraStatus, afterMs)
        || HasStatus(frame, target, SacredSoilCasterStatus, afterMs)
        || (afterMs < 15_000 && PendingEffectQuery.IsActionOnDebounce(frame, SacredSoil.Key, 1_500));

    private static bool CanPairRecitation(ICombatFrame frame, ulong self, ActionCatalogEntry followUp) =>
        Ready(frame, Recitation)
        && !HasStatus(frame, self, RecitationStatus)
        && !IsRecitationPending(frame, self)
        && (FrameQuery.Action(frame, followUp.Key) is
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                IsOffCooldown: true
            }
            || Ready(frame, followUp));
}

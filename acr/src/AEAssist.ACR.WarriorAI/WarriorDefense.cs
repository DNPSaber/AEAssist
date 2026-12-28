using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.WarriorAI.WarriorPolicy;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>按血量使用自保，并为宿主识别的团队伤害与坦克死刑选择减伤。</summary>
internal static class WarriorDefense
{
    private const int AllyEmergencyHp = 50;
    private const long DefensiveDedupWindowMs = 1_500;

    private static readonly uint[] ShortStatuses = [RawIntuitionStatus, BloodwhettingStatus];
    private static readonly uint[] MajorStatuses = [VengeanceStatus, DamnationStatus];
    private static readonly uint[] InvulnStatuses = [HolmgangStatus];
    private static readonly uint[] PartyShieldStatuses = [ShakeStatus];

    public static ResolverResult? Personal(
        ICombatFrame frame,
        ICallbackContext? context = null,
        bool suppressAutoInvuln = false)
    {
        if (!frame.AutoMitigationEnabled || FrameQuery.HpPercent(frame.Player) is not { } hp)
            return null;

        if (hp <= 12
            && !suppressAutoInvuln
            && TankMitigationQuery.AutoInvulnEnabled(context)
            && !HasStatus(frame, HolmgangStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Holmgang.Key, DefensiveDedupWindowMs)
            && Ready(frame, Holmgang))
            return SelfOgcd(Holmgang);

        if (hp <= 45 && Ready(frame, Equilibrium))
            return SelfOgcd(Equilibrium);

        if (hp <= 70
            && (hp <= 40 || !TankMitigationQuery.ShouldHoldShortCooldownForBuster(frame))
            && !HasStatus(frame, RawIntuitionStatus)
            && !HasStatus(frame, BloodwhettingStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Intuition.Key, DefensiveDedupWindowMs)
            && Ready(frame, Intuition)
            && TankMitigationQuery.HasEnemyInReach(frame, CircleRadius))
        {
            return SelfOgcd(Intuition);
        }

        if (HasStatus(frame, HolmgangStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Holmgang.Key, DefensiveDedupWindowMs)
            || HasStatus(frame, RampartStatus)
            || HasStatus(frame, VengeanceStatus)
            || HasStatus(frame, DamnationStatus)
            || HasStatus(frame, RawIntuitionStatus)
            || HasStatus(frame, BloodwhettingStatus)
            || HasStatus(frame, ThrillStatus)
            || HasStatus(frame, ArmsLengthStatus)
            || TankMitigationQuery.RecentlyUsedAnyDefensive(frame, Intuition, Rampart, Vengeance, DefensiveDedupWindowMs)
            || FrameQuery.RecentlyUsedAction(frame, Thrill.Key, DefensiveDedupWindowMs)
            || FrameQuery.RecentlyUsedAction(frame, ArmsLength.Key, DefensiveDedupWindowMs))
        {
            return null;
        }

        if (hp <= 40 && Ready(frame, Thrill))
            return SelfOgcd(Thrill);

        if (!TankMitigationQuery.HasBossCastThreat(frame))
        {
            if (hp <= 50 && Ready(frame, Rampart)
                && !TankMitigationPlanner.HoldFallbackRampart(frame, Reprisal, ReprisalStatus))
                return SelfOgcd(Rampart);
            if (hp <= 25 && Ready(frame, Vengeance))
                return SelfOgcd(Vengeance);
        }

        return null;
    }

    public static ResolverResult? TrashMitigation(ICombatFrame frame, bool isSettled)
    {
        var set = new TankTrashMitigationSet
        {
            MajorAction = Vengeance,
            MajorStatuses = MajorStatuses,
            RampartAction = Rampart,
            RampartStatus = RampartStatus,
            ArmsLengthAction = ArmsLength,
            ArmsLengthStatus = ArmsLengthStatus,
            SecondaryAction = Thrill,
            SecondaryStatus = ThrillStatus,
            ReprisalAction = Reprisal,
            ReprisalStatus = ReprisalStatus,
            InvulnAction = Holmgang,
            InvulnStatuses = InvulnStatuses
        };
        return TankMitigationPlanner.TrashMitigation(frame, in set, isSettled);
    }

    public static ResolverResult? AllyEmergency(ICombatFrame frame, byte level)
    {
        if (!frame.AutoMitigationEnabled || ShouldReserveShortCooldownForSelfBuster(frame) || !CanUseNascentFlash(frame, level))
            return null;

        PartyMemberSnapshot? target = null;
        var lowestHp = AllyEmergencyHp;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.CurrentHp is not > 0 || FrameQuery.HpPercent(member) is not { } hp || hp > lowestHp
                || (hp == lowestHp && target is { } best && member.Slot >= best.Slot)
                || !CanProtectAlly(frame, member, 0))
                continue;
            target = member;
            lowestHp = hp;
        }
        return target is { } ally ? IntentBuild.Ogcd(NascentFlash.Key, target: ActionTarget.ForObjectId(ally.ObjectId)) : null;
    }

    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out _))
            return null;

        // 摆脱会解除这些个人减伤；有正在生效的个人减伤、刚提交尚待落地或 Boss 定向死刑即将来袭时跳过摆脱。
        var allowShake = !HasStatus(frame, RawIntuitionStatus)
            && !HasStatus(frame, BloodwhettingStatus)
            && !HasStatus(frame, VengeanceStatus)
            && !HasStatus(frame, DamnationStatus)
            && !HasStatus(frame, ThrillStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Intuition.Key, DefensiveDedupWindowMs)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Vengeance.Key, DefensiveDedupWindowMs)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Thrill.Key, DefensiveDedupWindowMs)
            && !TankMitigationQuery.HasIncomingBossTankBuster(frame);

        return TankMitigationPlanner.SelectPartyMitigation(
            frame,
            request,
            Reprisal,
            ReprisalStatus,
            Shake,
            PartyShieldStatuses,
            allowPartyShield: allowShake,
            CircleRadius);
    }

    public static MitigationAction? TankBusterMitigation(
        ICombatFrame frame,
        ICallbackContext context,
        MitigationRequest request,
        AcrTimelineView? timeline = null)
    {
        if (!TryLevel(frame, out var level))
            return null;

        var remaining = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (remaining <= 0)
            return null;

        var player = frame.Player.ObjectId;
        if (request.TargetObjectId is > 0 and var target && target != player)
        {
            if (ShouldReserveShortCooldownForSelfBuster(frame) || !CanUseNascentFlash(frame, level))
                return null;
            foreach (ref readonly var member in frame.Party.Span)
                if (member.ObjectId == target && CanProtectAlly(frame, member, remaining))
                    return new(NascentFlash.Key, ActionTarget.ForObjectId(target));
            return null;
        }

        var selfSet = new TankSelfMitigationSet
        {
            ShortAction = Intuition,
            ShortStatuses = ShortStatuses,
            RampartAction = Rampart,
            RampartStatus = RampartStatus,
            MajorAction = Vengeance,
            MajorStatuses = MajorStatuses,
            SecondaryAction = Thrill,
            SecondaryStatus = ThrillStatus,
            InvulnAction = Holmgang,
            InvulnStatuses = InvulnStatuses,
            AllowInvuln = TankMitigationQuery.AutoInvulnEnabled(context)
                && !TankMitigationQuery.TimelineControlsInvulnerability(timeline)
        };

        return TankMitigationPlanner.SelectSelfTankBuster(frame, request, in selfSet);
    }

    private static bool ShouldReserveShortCooldownForSelfBuster(ICombatFrame frame)
    {
        if (!TankMitigationQuery.TryFindIncomingBossTankBuster(
                frame,
                TankMitigationQuery.DefaultBossBusterLeadMs,
                out _,
                out var selfRemainingMs))
        {
            return false;
        }

        // 自身已有覆盖到死刑命中的短减或无敌时，不再扣留原初的勇猛。
        var playerId = frame.Player.ObjectId;
        return !TankMitigationQuery.HasAnyStatusCoveringImpact(frame, playerId, ShortStatuses, selfRemainingMs)
            && !TankMitigationQuery.HasAnyTankInvulnCovering(frame, playerId, selfRemainingMs);
    }

    private static bool CanUseNascentFlash(ICombatFrame frame, byte level) => level >= NascentFlashLevel
        && FrameQuery.ActionReadyForExplicitTarget(frame, NascentFlash.Key);

    private static bool CanProtectAlly(ICombatFrame frame, in PartyMemberSnapshot member, long untilImpact) =>
        PartyQuery.IsAllyReachable(frame, member, NascentFlashRange)
        && !PendingEffectQuery.IsActionOnDebounce(frame, NascentFlash.Key, DefensiveDedupWindowMs, member.ObjectId)
        && !TankMitigationQuery.HasStatusCoveringImpact(frame, member.ObjectId, NascentGlintStatus, untilImpact)
        && !TankMitigationQuery.HasAnyStatusCoveringImpact(frame, member.ObjectId, ShortStatuses, untilImpact)
        && !TankMitigationQuery.HasAnyTankInvulnCovering(frame, member.ObjectId, untilImpact);
}

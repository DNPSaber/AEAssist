using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.GunbreakerAI.GunbreakerPolicy;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>按血量使用绝枪战士自保与队友急救，并为宿主识别的团队伤害与坦克死刑选择减伤。</summary>
internal static class GunbreakerDefense
{
    private const int AllyEmergencyHp = 50;
    private const long AllyProtectLockMs = 1_500;
    private const long DefensiveDedupWindowMs = 1_500;

    private static readonly uint[] ShortStatuses = [HeartOfStoneStatus, HeartOfCorundumStatus, ClarityOfCorundumStatus];
    private static readonly uint[] MajorStatuses = [NebulaStatus, GreatNebulaStatus];
    private static readonly uint[] InvulnStatuses = [SuperbolideStatus];
    private static readonly uint[] PartyShieldStatuses = [HeartOfLightStatus];

    public static ResolverResult? EmergencyInvuln(ICombatFrame frame)
    {
        if (!frame.AutoMitigationEnabled || FrameQuery.HpPercent(frame.Player) is not { } hp)
            return null;

        return hp <= 15
            && !HasStatus(frame, SuperbolideStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Superbolide.Key, DefensiveDedupWindowMs)
            && Ready(frame, Superbolide)
            ? SelfOgcd(Superbolide)
            : null;
    }

    public static ResolverResult? Personal(ICombatFrame frame)
    {
        if (!frame.AutoMitigationEnabled || FrameQuery.HpPercent(frame.Player) is not { } hp)
            return null;

        if (EmergencyInvuln(frame) is { } invuln)
            return invuln;

        var hasEnemyInReach = TankMitigationQuery.HasEnemyInReach(frame, CircleRadius);
        if (hp <= 70
            && !HasStatus(frame, AuroraStatus)
            && !FrameQuery.RecentlyUsedAction(frame, Aurora.Key, 1_500)
            && hasEnemyInReach
            && Ready(frame, Aurora))
        {
            return SelfOgcd(Aurora);
        }

        if (hp <= 75
            && (hp <= 40 || !TankMitigationQuery.ShouldHoldShortCooldownForBuster(frame))
            && !HasStatus(frame, HeartOfStoneStatus)
            && !HasStatus(frame, HeartOfCorundumStatus)
            && hasEnemyInReach
            && Ready(frame, HeartOfStone))
        {
            return SelfOgcd(HeartOfStone);
        }

        if (HasStatus(frame, SuperbolideStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Superbolide.Key, DefensiveDedupWindowMs)
            || HasStatus(frame, RampartStatus)
            || HasStatus(frame, NebulaStatus)
            || HasStatus(frame, GreatNebulaStatus)
            || HasStatus(frame, CamouflageStatus)
            || HasStatus(frame, HeartOfStoneStatus)
            || HasStatus(frame, HeartOfCorundumStatus)
            || HasStatus(frame, ArmsLengthStatus)
            || TankMitigationQuery.RecentlyUsedAnyDefensive(frame, HeartOfStone, Rampart, Nebula, 1_500)
            || FrameQuery.RecentlyUsedAction(frame, Camouflage.Key, 1_500)
            || FrameQuery.RecentlyUsedAction(frame, ArmsLength.Key, 1_500))
        {
            return null;
        }

        if (TankMitigationQuery.HasBossCastThreat(frame))
            return null;

        if (hp <= 55 && Ready(frame, Camouflage))
            return SelfOgcd(Camouflage);
        if (hp <= 50 && Ready(frame, Rampart)
            && !TankMitigationPlanner.HoldFallbackRampart(frame, Reprisal, ReprisalStatus))
            return SelfOgcd(Rampart);
        if (hp <= 25 && Ready(frame, Nebula))
            return SelfOgcd(Nebula);
        return null;
    }

    public static ResolverResult? TrashMitigation(ICombatFrame frame, bool isSettled)
    {
        var set = new TankTrashMitigationSet
        {
            MajorAction = Nebula,
            MajorStatuses = MajorStatuses,
            RampartAction = Rampart,
            RampartStatus = RampartStatus,
            ArmsLengthAction = ArmsLength,
            ArmsLengthStatus = ArmsLengthStatus,
            SecondaryAction = Camouflage,
            SecondaryStatus = CamouflageStatus,
            ReprisalAction = Reprisal,
            ReprisalStatus = ReprisalStatus,
            InvulnAction = Superbolide,
            InvulnStatuses = InvulnStatuses
        };
        return TankMitigationPlanner.TrashMitigation(frame, in set, isSettled);
    }

    public static ResolverResult? AllyEmergency(ICombatFrame frame, byte level)
    {
        if (!frame.AutoMitigationEnabled)
            return null;

        var canCorundum = CanUseHeartOfStone(frame, level);
        var canAurora = level >= AuroraLevel && FrameQuery.ActionReadyForExplicitTarget(frame, Aurora.Key);
        if (!canCorundum && !canAurora)
            return null;

        PartyMemberSnapshot? target = null;
        var lowestHp = AllyEmergencyHp;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == frame.Player.ObjectId
                || member.CurrentHp is not > 0
                || FrameQuery.HpPercent(member) is not { } hp
                || hp > lowestHp
                || (hp == lowestHp && target is { } best && member.Slot >= best.Slot)
                || !PartyQuery.IsAllyReachable(frame, member, FriendlyRange)
                || HasAllyEmergencyProtection(frame, member.ObjectId))
                continue;

            target = member;
            lowestHp = hp;
        }

        if (target is not { } ally)
            return null;

        if (canCorundum)
            return IntentBuild.Ogcd(HeartOfStone.Key, target: ActionTarget.ForObjectId(ally.ObjectId));

        return canAurora
            ? IntentBuild.Ogcd(Aurora.Key, target: ActionTarget.ForObjectId(ally.ObjectId))
            : null;
    }

    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out _))
            return null;

        return TankMitigationPlanner.SelectPartyMitigation(
            frame,
            request,
            Reprisal,
            ReprisalStatus,
            HeartOfLight,
            PartyShieldStatuses,
            allowPartyShield: true,
            CircleRadius);
    }

    public static MitigationAction? TankBusterMitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out var level))
            return null;

        var remaining = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (remaining <= 0)
            return null;

        var player = frame.Player.ObjectId;
        if (request.TargetObjectId is > 0 and var target && target != player)
        {
            if (!CanUseHeartOfStone(frame, level))
                return null;

            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId == target
                    && PartyQuery.IsAllyReachable(frame, member, FriendlyRange)
                    && CanProtectAllyWithCorundum(frame, member, remaining))
                {
                    return new(HeartOfStone.Key, ActionTarget.ForObjectId(target));
                }
            }

            return null;
        }

        return TankMitigationPlanner.SelectSelfTankBuster(
            frame,
            in request,
            new TankSelfMitigationSet
            {
                ShortAction = HeartOfStone,
                ShortStatuses = ShortStatuses,
                RampartAction = Rampart,
                RampartStatus = RampartStatus,
                MajorAction = Nebula,
                MajorStatuses = MajorStatuses,
                SecondaryAction = Camouflage,
                SecondaryStatus = CamouflageStatus,
                InvulnAction = Superbolide,
                InvulnStatuses = InvulnStatuses
            });
    }

    private static bool CanUseHeartOfStone(ICombatFrame frame, byte level) =>
        level >= HeartOfStoneLevel && FrameQuery.ActionReadyForExplicitTarget(frame, HeartOfStone.Key);

    private static bool CanProtectAllyWithCorundum(ICombatFrame frame, in PartyMemberSnapshot member, long untilImpact) =>
        !TankMitigationQuery.HasAnyStatusCoveringImpact(frame, member.ObjectId, ShortStatuses, untilImpact)
        && !TankMitigationQuery.HasAnyTankInvulnCovering(frame, member.ObjectId, untilImpact);

    private static bool HasAllyEmergencyProtection(ICombatFrame frame, ulong allyObjectId) =>
        TankMitigationQuery.HasAnyTankInvulnCovering(frame, allyObjectId, 0)
        || TankMitigationQuery.HasAnyStatusCoveringImpact(frame, allyObjectId, ShortStatuses, 0)
        || TankMitigationQuery.HasStatusCoveringImpact(frame, allyObjectId, AuroraStatus, 0)
        || RecentlyProtectedAlly(frame, HeartOfStone.Key, allyObjectId, AllyProtectLockMs)
        || RecentlyProtectedAlly(frame, Aurora.Key, allyObjectId, AllyProtectLockMs);

    private static bool RecentlyProtectedAlly(ICombatFrame frame, ActionCatalogKey actionKey, ulong allyObjectId, long windowMs)
    {
        var since = frame.Header.SampledAtMs - windowMs;
        ExecutionHistoryEntry? submitted = null;
        ExecutionHistoryEntry? confirmed = null;
        foreach (ref readonly var entry in frame.ExecutionHistory.Entries.Span)
        {
            if (entry.ActionKey != actionKey || entry.OccurredAtMs < since)
                continue;
            if (entry.TargetObjectId is > 0 and var targetId && targetId != allyObjectId)
                continue;

            if (entry.State == ExecutionHistoryState.Submitted && (submitted is null || entry.Sequence > submitted.Value.Sequence))
                submitted = entry;
            if (entry.State == ExecutionHistoryState.Confirmed && (confirmed is null || entry.Sequence > confirmed.Value.Sequence))
                confirmed = entry;
        }

        return (submitted is not null && (confirmed is null || confirmed.Value.Sequence < submitted.Value.Sequence))
            || confirmed is not null;
    }
}

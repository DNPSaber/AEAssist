using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.PaladinAI.PaladinPolicy;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>按血量与 Boss 读条分层使用自保，并为宿主识别的团队伤害与坦克死刑编排减伤。</summary>
internal static class PaladinDefense
{
    private const int AllyEmergencyHp = 50;
    private const long DefensiveDedupWindowMs = 1_500;

    private static readonly uint[] ShortStatuses = [SheltronStatus, HolySheltronStatus];
    private static readonly uint[] MajorStatuses = [SentinelStatus, GuardianStatus];
    private static readonly uint[] InvulnStatuses = [HallowedGroundStatus];
    private static readonly uint[] PartyShieldStatuses = [DivineVeilStatus, PassageOfArmsStatus];
    private static readonly uint[] AllyProtectedStatuses =
        [InterventionStatus, KnightsResolveStatus, CoveredStatus, SentinelStatus, GuardianStatus];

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
            && !HasStatus(frame, HallowedGroundStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, HallowedGround.Key, DefensiveDedupWindowMs)
            && Ready(frame, HallowedGround))
            return SelfOgcd(HallowedGround);

        var oath = frame.JobGauge?.Paladin?.Oath ?? 0;
        var holdForBuster = TankMitigationQuery.ShouldHoldShortCooldownForBuster(frame);
        var sheltronActive = HasStatus(frame, SheltronStatus) || HasStatus(frame, HolySheltronStatus);
        var hallowedPending = PendingEffectQuery.IsActionOnDebounce(frame, HallowedGround.Key, DefensiveDedupWindowMs);
        if ((hp <= 70 || (oath >= 95 && !holdForBuster))
            && (hp <= 40 || !holdForBuster)
            && !sheltronActive
            && !ShouldReserveOath(frame, context)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Sheltron.Key, DefensiveDedupWindowMs)
            && !HasStatus(frame, HallowedGroundStatus)
            && !hallowedPending
            && Ready(frame, Sheltron)
            && TankMitigationQuery.HasEnemyInReach(frame, CircleRadius))
        {
            return SelfOgcd(Sheltron);
        }

        if (sheltronActive
            || HasStatus(frame, HallowedGroundStatus)
            || hallowedPending
            || HasStatus(frame, RampartStatus)
            || HasStatus(frame, SentinelStatus)
            || HasStatus(frame, GuardianStatus)
            || HasStatus(frame, BulwarkStatus)
            || HasStatus(frame, ArmsLengthStatus)
            || TankMitigationQuery.RecentlyUsedAnyDefensive(frame, Sheltron, Rampart, Sentinel, DefensiveDedupWindowMs)
            || FrameQuery.RecentlyUsedAction(frame, Bulwark.Key, DefensiveDedupWindowMs)
            || FrameQuery.RecentlyUsedAction(frame, ArmsLength.Key, DefensiveDedupWindowMs))
        {
            return null;
        }

        if (hp <= 55 && Ready(frame, Bulwark))
            return SelfOgcd(Bulwark);

        if (!TankMitigationQuery.HasBossCastThreat(frame))
        {
            if (hp <= 50 && Ready(frame, Rampart)
                && !TankMitigationPlanner.HoldFallbackRampart(frame, Reprisal, ReprisalStatus))
                return SelfOgcd(Rampart);
            if (hp <= 25 && Ready(frame, Sentinel))
                return SelfOgcd(Sentinel);
        }

        return null;
    }

    public static ResolverResult? TrashMitigation(ICombatFrame frame, bool isSettled)
    {
        var set = new TankTrashMitigationSet
        {
            MajorAction = Sentinel,
            MajorStatuses = MajorStatuses,
            RampartAction = Rampart,
            RampartStatus = RampartStatus,
            ArmsLengthAction = ArmsLength,
            ArmsLengthStatus = ArmsLengthStatus,
            SecondaryAction = Bulwark,
            SecondaryStatus = BulwarkStatus,
            ReprisalAction = Reprisal,
            ReprisalStatus = ReprisalStatus,
            InvulnAction = HallowedGround,
            InvulnStatuses = InvulnStatuses
        };
        return TankMitigationPlanner.TrashMitigation(frame, in set, isSettled);
    }

    public static ResolverResult? AllyEmergency(ICombatFrame frame, byte level)
    {
        if (!frame.AutoMitigationEnabled || !CanUseIntervention(frame, level))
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

        return target is { } ally ? IntentBuild.Ogcd(Intervention.Key, target: ActionTarget.ForObjectId(ally.ObjectId)) : null;
    }

    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request) =>
        ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.PaladinPassageOfArmsStatus, PassageOfArms.Key)
            ? null
            : TryLevel(frame, out _)
            ? TankMitigationPlanner.SelectPartyMitigation(
                frame,
                request,
                Reprisal,
                ReprisalStatus,
                DivineVeil,
                PartyShieldStatuses,
                allowPartyShield: true,
                reprisalRadiusYalms: CircleRadius)
            : null;

    public static MitigationAction? TankBusterMitigation(
        ICombatFrame frame,
        ICallbackContext context,
        MitigationRequest request,
        AcrTimelineView? timeline = null)
    {
        if (ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.PaladinPassageOfArmsStatus, PassageOfArms.Key)
            || !TryLevel(frame, out var level))
            return null;

        var remaining = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (remaining <= 0)
            return null;

        var player = frame.Player.ObjectId;
        if (request.TargetObjectId is > 0 and var target && target != player)
        {
            if (!CanUseIntervention(frame, level))
                return null;
            foreach (ref readonly var member in frame.Party.Span)
                if (member.ObjectId == target && CanProtectAlly(frame, member, remaining))
                    return new(Intervention.Key, ActionTarget.ForObjectId(target));
            return null;
        }

        var set = new TankSelfMitigationSet
        {
            ShortAction = Sheltron,
            HoldShortAction = ShouldReserveOath(frame, context),
            ShortStatuses = ShortStatuses,
            RampartAction = Rampart,
            RampartStatus = RampartStatus,
            MajorAction = Sentinel,
            MajorStatuses = MajorStatuses,
            SecondaryAction = Bulwark,
            SecondaryStatus = BulwarkStatus,
            InvulnAction = HallowedGround,
            InvulnStatuses = InvulnStatuses,
            AllowInvuln = TankMitigationQuery.AutoInvulnEnabled(context)
                && !TankMitigationQuery.TimelineControlsInvulnerability(timeline)
        };
        return TankMitigationPlanner.SelectSelfTankBuster(frame, request, in set);
    }

    // 两种盾阵共用一个动作键，盾阵自身的在途检查由常规自保与死刑规划各自处理。
    private static bool ShouldReserveOath(ICombatFrame frame, ICallbackContext? context) =>
        SettingQuery.ReadBoolOrDefault(context, PaladinSettings.ReserveOath, false)
        && ((frame.JobGauge?.Paladin?.Oath ?? 0) < 2 * OathCost
            || PendingEffectQuery.IsActionOnDebounce(frame, Intervention.Key, DefensiveDedupWindowMs)
            || PendingEffectQuery.IsActionOnDebounce(frame, Cover.Key, DefensiveDedupWindowMs));

    private static bool CanUseIntervention(ICombatFrame frame, byte level) => level >= InterventionLevel
        && FrameQuery.ActionReadyForExplicitTarget(frame, Intervention.Key)
        && !((frame.JobGauge?.Paladin?.Oath ?? 0) < OathCap
            && PendingEffectQuery.IsActionOnDebounce(frame, Sheltron.Key, DefensiveDedupWindowMs));

    private static bool CanProtectAlly(ICombatFrame frame, in PartyMemberSnapshot member, long untilImpact) =>
        PartyQuery.IsAllyReachable(frame, member, InterventionRange)
        && !PendingEffectQuery.IsActionOnDebounce(frame, Intervention.Key, DefensiveDedupWindowMs, member.ObjectId)
        && !TankMitigationQuery.HasAnyTankInvulnCovering(frame, member.ObjectId, untilImpact)
        && !TankMitigationQuery.HasAnyStatusCoveringImpact(frame, member.ObjectId, AllyProtectedStatuses, untilImpact);
}

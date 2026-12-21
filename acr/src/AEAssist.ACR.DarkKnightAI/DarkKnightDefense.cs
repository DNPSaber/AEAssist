using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DarkKnightAI.DarkKnightPolicy;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>按血量使用自保，并为宿主识别的团队伤害与坦克死刑选择减伤。</summary>
internal static class DarkKnightDefense
{
    private const int AllyEmergencyHp = 50;
    private const int EmergencyAllyTbnHp = 30;
    private const long DefensiveDedupWindowMs = 1_500;

    private static readonly uint[] ShortStatuses = [TheBlackestNightStatus];
    private static readonly uint[] MajorStatuses = [ShadowWallStatus, ShadowedVigilStatus];
    private static readonly uint[] InvulnStatuses = [LivingDeadStatus, WalkingDeadStatus, UndeadRebirthStatus];
    private static readonly uint[] PartyShieldStatuses = [DarkMissionaryStatus];

    /// <summary>常规战斗中按血量兜底自身减伤；Boss 读条窗口内暂留短减与长减给死刑规划器。</summary>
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
            && !HasInvuln(frame)
            && !PendingEffectQuery.IsActionOnDebounce(frame, LivingDead.Key, DefensiveDedupWindowMs)
            && Ready(frame, LivingDead))
            return SelfOgcd(LivingDead);

        if (hp <= 50
            && !HasStatus(frame, WalkingDeadStatus)
            && !HasStatus(frame, UndeadRebirthStatus)
            && (hp <= 35 || !TankMitigationQuery.ShouldHoldShortCooldownForBuster(frame))
            && !HasStatus(frame, TheBlackestNightStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, TheBlackestNight.Key, DefensiveDedupWindowMs, frame.Player.ObjectId)
            && Ready(frame, TheBlackestNight)
            && TankMitigationQuery.HasEnemyInReach(frame, CircleRadius))
        {
            return IntentBuild.Ogcd(TheBlackestNight.Key, target: ActionTarget.ForObjectId(frame.Player.ObjectId));
        }

        if (hp <= 55
            && !HasStatus(frame, WalkingDeadStatus)
            && !HasStatus(frame, UndeadRebirthStatus)
            && !HasStatus(frame, OblationStatus)
            && !HasStatus(frame, ArmsLengthStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Oblation.Key, DefensiveDedupWindowMs, frame.Player.ObjectId)
            && !TankMitigationQuery.RecentlyUsedAnyDefensive(frame, TheBlackestNight, Rampart, ShadowWall, DefensiveDedupWindowMs)
            && !FrameQuery.RecentlyUsedAction(frame, ArmsLength.Key, DefensiveDedupWindowMs)
            && Ready(frame, Oblation))
        {
            return IntentBuild.Ogcd(Oblation.Key, target: ActionTarget.ForObjectId(frame.Player.ObjectId));
        }

        // 弃明投暗只偏重魔法减伤，不阻止铁壁/暗影墙在通用血量兜底中开启。
        var guarded = HasInvuln(frame)
            || PendingEffectQuery.IsActionOnDebounce(frame, LivingDead.Key, DefensiveDedupWindowMs)
            || HasStatus(frame, RampartStatus)
            || TankMitigationQuery.HasAnyStatusCoveringImpact(frame, frame.Player.ObjectId, MajorStatuses, 0)
            || HasStatus(frame, TheBlackestNightStatus)
            || HasStatus(frame, ArmsLengthStatus)
            || TankMitigationQuery.RecentlyUsedAnyDefensive(frame, TheBlackestNight, Rampart, ShadowWall, DefensiveDedupWindowMs)
            || FrameQuery.RecentlyUsedAction(frame, Oblation.Key, DefensiveDedupWindowMs)
            || FrameQuery.RecentlyUsedAction(frame, ArmsLength.Key, DefensiveDedupWindowMs);
        if (guarded || TankMitigationQuery.HasBossCastThreat(frame))
            return null;

        if (hp <= 50 && Ready(frame, Rampart)
            && !TankMitigationPlanner.HoldFallbackRampart(frame, Reprisal, ReprisalStatus))
            return SelfOgcd(Rampart);
        if (hp <= 25 && Ready(frame, ShadowWall))
            return SelfOgcd(ShadowWall);

        return null;
    }

    /// <summary>4 人本小怪停稳后按 120s 大减 → 铁壁 → 亲疏自行 → 献奉 → 雪仇互斥轮转。</summary>
    public static ResolverResult? TrashMitigation(ICombatFrame frame, bool isSettled)
    {
        var set = new TankTrashMitigationSet
        {
            MajorAction = ShadowWall,
            MajorStatuses = MajorStatuses,
            RampartAction = Rampart,
            RampartStatus = RampartStatus,
            ArmsLengthAction = ArmsLength,
            ArmsLengthStatus = ArmsLengthStatus,
            SecondaryAction = Oblation,
            SecondaryStatus = OblationStatus,
            ReprisalAction = Reprisal,
            ReprisalStatus = ReprisalStatus,
            InvulnAction = LivingDead,
            InvulnStatuses = InvulnStatuses
        };
        return TankMitigationPlanner.TrashMitigation(frame, in set, isSettled);
    }

    /// <summary>为 30 码内低血量存活队友提供至黑之夜与献奉急救（开启紧急破低保且队友 HP ≤ 30% 时可破 6000 MP 保留）。</summary>
    public static ResolverResult? AllyEmergency(ICombatFrame frame, byte level, ICallbackContext? context = null)
    {
        if (!frame.AutoMitigationEnabled)
            return null;

        var tbnReady = level >= TheBlackestNightLevel
            && FrameQuery.ActionReadyForExplicitTarget(frame, TheBlackestNight.Key);
        var mp = frame.Player.CurrentMp;
        var canRegularTbn = tbnReady
            && FrameQuery.HpPercent(frame.Player) is null or > 65
            && mp is null or >= 2 * DarkArtsMpCost;
        var canEmergencyTbn = tbnReady
            && SettingQuery.ReadBoolOrDefault(context, DarkKnightSettings.EmergencyAllyTbn, false)
            && mp is >= DarkArtsMpCost;
        var canOblation = level >= OblationLevel
            && FrameQuery.ActionReadyForExplicitTarget(frame, Oblation.Key);
        if (!canRegularTbn && !canEmergencyTbn && !canOblation)
            return null;

        PartyMemberSnapshot? target = null;
        var lowestHp = AllyEmergencyHp;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == frame.Player.ObjectId
                || member.CurrentHp is not > 0 || FrameQuery.HpPercent(member) is not { } hp || hp > lowestHp
                || (hp == lowestHp && target is { } best && member.Slot >= best.Slot)
                || !PartyQuery.IsAllyReachable(frame, member, SupportRange)
                || TankMitigationQuery.HasAnyTankInvulnCovering(frame, member.ObjectId, 0))
            {
                continue;
            }

            var tbnPending = PendingEffectQuery.IsActionOnDebounce(frame, TheBlackestNight.Key, DefensiveDedupWindowMs, member.ObjectId);
            var oblationPending = PendingEffectQuery.IsActionOnDebounce(frame, Oblation.Key, DefensiveDedupWindowMs, member.ObjectId);
            var tbnAllowed = (canRegularTbn || (canEmergencyTbn && hp <= EmergencyAllyTbnHp))
                && !tbnPending
                && !TankMitigationQuery.HasStatusCoveringImpact(frame, member.ObjectId, TheBlackestNightStatus, 0);
            var oblationAllowed = canOblation
                && !oblationPending
                && !tbnPending
                && !TankMitigationQuery.HasStatusCoveringImpact(frame, member.ObjectId, OblationStatus, 0);
            if (!tbnAllowed && !oblationAllowed)
                continue;

            target = member;
            lowestHp = hp;
        }

        if (target is not { } ally)
            return null;

        var allyTbnPending = PendingEffectQuery.IsActionOnDebounce(frame, TheBlackestNight.Key, DefensiveDedupWindowMs, ally.ObjectId);
        if ((canRegularTbn || (canEmergencyTbn && lowestHp <= EmergencyAllyTbnHp))
            && !allyTbnPending
            && !TankMitigationQuery.HasStatusCoveringImpact(frame, ally.ObjectId, TheBlackestNightStatus, 0))
            return IntentBuild.Ogcd(TheBlackestNight.Key, target: ActionTarget.ForObjectId(ally.ObjectId));

        return canOblation
            && !allyTbnPending
            && !PendingEffectQuery.IsActionOnDebounce(frame, Oblation.Key, DefensiveDedupWindowMs, ally.ObjectId)
            && !TankMitigationQuery.HasStatusCoveringImpact(frame, ally.ObjectId, OblationStatus, 0)
            ? IntentBuild.Ogcd(Oblation.Key, target: ActionTarget.ForObjectId(ally.ObjectId))
            : null;
    }

    /// <summary>为团队伤害选择雪仇与暗黑布道协同减伤。</summary>
    public static MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out _))
            return null;

        return TankMitigationPlanner.SelectPartyMitigation(
            frame,
            request,
            Reprisal,
            ReprisalStatus,
            DarkMissionary,
            PartyShieldStatuses,
            allowPartyShield: true,
            CircleRadius);
    }

    /// <summary>为队友死刑提供至黑之夜/献奉保护，或为自身死刑编排长短分层减伤。</summary>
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
            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId != target || !PartyQuery.IsAllyReachable(frame, member, SupportRange)
                    || TankMitigationQuery.HasAnyTankInvulnCovering(frame, target, remaining))
                {
                    continue;
                }

                var tbnPending = PendingEffectQuery.IsActionOnDebounce(
                    frame, TheBlackestNight.Key, DefensiveDedupWindowMs, target);
                if (level >= TheBlackestNightLevel
                    && FrameQuery.ActionReadyForExplicitTarget(frame, TheBlackestNight.Key)
                    && !tbnPending
                    && !TankMitigationQuery.HasStatusCoveringImpact(frame, target, TheBlackestNightStatus, remaining))
                {
                    return new(TheBlackestNight.Key, ActionTarget.ForObjectId(target));
                }

                if (level >= OblationLevel
                    && FrameQuery.ActionReadyForExplicitTarget(frame, Oblation.Key)
                    && !tbnPending
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Oblation.Key, DefensiveDedupWindowMs, target)
                    && !TankMitigationQuery.HasStatusCoveringImpact(frame, target, OblationStatus, remaining))
                {
                    return new(Oblation.Key, ActionTarget.ForObjectId(target));
                }
            }

            return null;
        }

        return TankMitigationPlanner.SelectSelfTankBuster(
            frame,
            request,
            new TankSelfMitigationSet
            {
                ShortAction = TheBlackestNight,
                ShortStatuses = ShortStatuses,
                RampartAction = Rampart,
                RampartStatus = RampartStatus,
                MajorAction = ShadowWall,
                MajorStatuses = MajorStatuses,
                SecondaryAction = DarkMind,
                SecondaryStatus = DarkMindStatus,
                SecondaryPrefersMagic = true,
                TertiaryAction = Oblation,
                TertiaryStatus = OblationStatus,
                InvulnAction = LivingDead,
                InvulnStatuses = InvulnStatuses,
                AllowInvuln = TankMitigationQuery.AutoInvulnEnabled(context)
                    && !TankMitigationQuery.TimelineControlsInvulnerability(timeline)
            });
    }

    private static bool HasInvuln(ICombatFrame frame) =>
        TankMitigationQuery.HasAnyStatusCoveringImpact(frame, frame.Player.ObjectId, InvulnStatuses, 0);
}

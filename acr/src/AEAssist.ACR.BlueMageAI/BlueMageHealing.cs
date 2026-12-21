using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BlueMageAI.BlueMagePolicy;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>青魔法师治疗、蜕皮驱散与天使低语复活优先级。</summary>
internal static class BlueMageHealing
{
    private const int EmergencyHp = 35;
    private const int SingleHealHp = 55;
    private const int GroupHealHp = 65;
    private const int WhiteWindSelfMinHp = 55;
    private const int GroupHealCount = 2;

    public static ResolverResult? SelectCleanse(ICombatFrame frame)
    {
        if (!Ready(frame, Exuviation) || FrameQuery.CannotHardcast(frame) && !HasStatus(frame, SwiftcastStatus))
            return null;

        if (FrameQuery.HasDispellableDebuff(frame, frame.Player.ObjectId))
            return IntentBuild.Gcd(Exuviation.Key, ActionTarget.Self);

        if (frame.Player.PositionYalms is not { } origin)
            return null;
        var circle = new AoeCircle(origin, ExuviationRadius);
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != 0
                && member.ObjectId != frame.Player.ObjectId
                && member.IsDead != true
                && member.IsTargetable == true
                && circle.Contains(member)
                && FrameQuery.HasDispellableDebuff(frame, member.ObjectId))
            {
                return IntentBuild.Gcd(Exuviation.Key, ActionTarget.Self);
            }
        }

        return null;
    }

    public static ResolverResult? SelectHeal(ICombatFrame frame, HealerPartySnapshot party, bool emergencyOnly)
    {
        party.Refresh(frame);
        var lowest = party.Lowest;
        if (lowest is null)
            return null;

        var selfHp = FrameQuery.HpPercent(frame.Player) ?? 100;
        var hasHealerMimicry = HasStatus(frame, MimicryHealerStatus);
        var moving = FrameQuery.CannotHardcast(frame) && !HasStatus(frame, SwiftcastStatus);
        if (moving)
            return null;

        if (lowest.Value.Hp <= EmergencyHp)
        {
            if (hasHealerMimicry && party.HurtNearPlayer(AngelsSnackRadius, GroupHealHp) >= GroupHealCount && Ready(frame, AngelsSnack))
                return IntentBuild.Gcd(AngelsSnack.Key, ActionTarget.Self);

            if (selfHp >= WhiteWindSelfMinHp && party.HurtNearPlayer(WhiteWindRadius, GroupHealHp) >= GroupHealCount && Ready(frame, WhiteWind))
                return IntentBuild.Gcd(WhiteWind.Key, ActionTarget.Self);

            if (Ready(frame, PomCure) && CanReachAlly(frame, lowest.Value))
                return IntentBuild.Gcd(PomCure.Key, lowest.Value.Target(frame));

            if (selfHp >= 45 && Ready(frame, WhiteWind) && party.HurtNearPlayer(WhiteWindRadius, EmergencyHp) >= 1)
                return IntentBuild.Gcd(WhiteWind.Key, ActionTarget.Self);

            if (Ready(frame, Exuviation) && party.HurtNearPlayer(ExuviationRadius, EmergencyHp) >= 1)
                return IntentBuild.Gcd(Exuviation.Key, ActionTarget.Self);

            return null;
        }

        if (emergencyOnly)
            return null;

        var groupSize = frame.Party.Length <= 1 ? 1 : GroupHealCount;
        if (party.HurtNearPlayer(AngelsSnackRadius, GroupHealHp) >= groupSize)
        {
            if (hasHealerMimicry && Ready(frame, AngelsSnack) && !HasStatus(frame, AngelsSnackStatus))
                return IntentBuild.Gcd(AngelsSnack.Key, ActionTarget.Self);

            if (selfHp >= WhiteWindSelfMinHp && party.HurtNearPlayer(WhiteWindRadius, GroupHealHp) >= groupSize && Ready(frame, WhiteWind))
                return IntentBuild.Gcd(WhiteWind.Key, ActionTarget.Self);

            if (hasHealerMimicry && frame.AutoMitigationEnabled && Ready(frame, Gobskin) && !HasStatus(frame, GobskinStatus))
                return IntentBuild.Gcd(Gobskin.Key, ActionTarget.Self);
        }

        if (lowest.Value.Hp <= SingleHealHp && hasHealerMimicry && Ready(frame, PomCure) && CanReachAlly(frame, lowest.Value))
            return IntentBuild.Gcd(PomCure.Key, lowest.Value.Target(frame));

        return null;
    }

    public static ResolverResult? SelectRaiseGcd(ICombatFrame frame)
    {
        if (!Ready(frame, AngelWhisper) || !FindRaiseTarget(frame, out var targetId))
            return null;

        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !HasStatus(frame, SwiftcastStatus))
            return null;

        if (FrameQuery.CannotHardcast(frame) && !HasStatus(frame, SwiftcastStatus))
            return null;

        return IntentBuild.Gcd(AngelWhisper.Key, ActionTarget.ForObjectId(targetId));
    }

    public static bool NeedsSwiftcastForRaise(ICombatFrame frame) =>
        !HasStatus(frame, SwiftcastStatus)
        && Ready(frame, Swiftcast)
        && IsSpellAvailable(frame, AngelWhisper)
        && FrameQuery.Action(frame, AngelWhisper.Key) is { IsOffCooldown: true, IsResourceSufficient: not false }
        && FindRaiseTarget(frame, out _);

    private static bool FindRaiseTarget(ICombatFrame frame, out ulong targetId)
    {
        targetId = 0;
        var bestRank = int.MaxValue;
        var bestSlot = byte.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0
                || member.ObjectId == frame.Player.ObjectId
                || member.IsDead != true
                || member.IsTargetable != true
                || PartyQuery.IsBlocked(frame, member.ObjectId)
                || !TargetQuery.CanReach(frame, AngelWhisper.Key, member.ObjectId,
                    FrameQuery.HitboxDistanceYalms(frame.Player, member) is <= AngelWhisperRange)
                || StatusQuery.HasActiveStatus(frame, member.ObjectId, RaisePendingStatus))
            {
                continue;
            }

            var rank = member.Role switch
            {
                JobRole.Healer => 0,
                JobRole.Tank => 1,
                _ => 2
            };
            if (rank < bestRank || (rank == bestRank && member.Slot < bestSlot))
            {
                bestRank = rank;
                bestSlot = member.Slot;
                targetId = member.ObjectId;
            }
        }

        return targetId != 0;
    }

    private static bool CanReachAlly(ICombatFrame frame, in HealerAlly ally) =>
        ally.Id == frame.Player.ObjectId || TargetQuery.IsReachableOrUnknown(frame, PomCure.Key, ally.Id);
}

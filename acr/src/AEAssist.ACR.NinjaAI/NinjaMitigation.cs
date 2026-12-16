using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>响应宿主识别的团队伤害事件并按血量提供忍者自身减伤与回血。</summary>
internal static class NinjaMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!NinjaPolicy.TryLevel(frame, out var level)
            || NinjaPolicy.HasStatus(frame, MudraStatus) || NinjaPolicy.HasStatus(frame, TenChiJinStatus))
            return null;

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var feintAction))
        {
            return feintAction;
        }

        if (!RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, FeintStatus, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, frame.Player.ObjectId, ShadeShiftStatus, remaining))
            return null;

        if (level >= ShadeShiftLevel && NinjaPolicy.Ready(frame, ShadeShift))
        {
            return new(ShadeShift.Key, ActionTarget.Self);
        }

        return null;
    }

    public static ResolverResult? Personal(ICombatFrame frame, bool withinMeleeRange)
    {
        if (!frame.AutoMitigationEnabled || FrameQuery.HpPercent(frame.Player) is not { } hp)
            return null;

        if (hp <= 65 && !NinjaPolicy.HasStatus(frame, ShadeShiftStatus) && NinjaPolicy.Ready(frame, ShadeShift))
            return NinjaPolicy.SelfOgcd(ShadeShift);

        if (hp <= 55 && withinMeleeRange && !NinjaPolicy.HasStatus(frame, BloodbathStatus) && NinjaPolicy.Ready(frame, Bloodbath))
            return NinjaPolicy.SelfOgcd(Bloodbath);

        return null;
    }
}

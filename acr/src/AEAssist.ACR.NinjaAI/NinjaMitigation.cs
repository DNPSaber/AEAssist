using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>响应宿主识别的团队伤害事件并按血量提供忍者自身减伤（残影）。</summary>
internal static class NinjaMitigation
{
    private const long ShadeShiftDurationMs = 20_000;

    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!NinjaPolicy.TryLevel(frame, out var level)
            || NinjaPolicy.IsMudraOrTcjLocked(frame)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
        {
            return null;
        }

        var canShadeShift = RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && level >= ShadeShiftLevel
            && remaining <= ShadeShiftDurationMs
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, frame.Player.ObjectId, ShadeShiftStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, ShadeShift.Key, 1_500)
            && NinjaPolicy.Ready(frame, ShadeShift);

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(
                frame,
                in request,
                in Feint,
                FeintRange,
                FeintStatus,
                out var feintAction,
                isPreparation: canShadeShift))
        {
            return feintAction;
        }

        // 队友或上一波团伤残留的牵制不得阻断残影（20% 最大生命个人护盾）。
        if (canShadeShift)
            return new(ShadeShift.Key, ActionTarget.Self);

        return null;
    }

    public static ResolverResult? Personal(ICombatFrame frame)
    {
        if (!frame.AutoMitigationEnabled || FrameQuery.HpPercent(frame.Player) is not { } hp)
            return null;

        if (hp <= 65 && !NinjaPolicy.HasStatus(frame, ShadeShiftStatus) && NinjaPolicy.Ready(frame, ShadeShift))
            return NinjaPolicy.SelfOgcd(ShadeShift);

        return null;
    }
}

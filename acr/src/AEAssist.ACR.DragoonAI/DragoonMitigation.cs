using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.DragoonAI;

/// <summary>响应宿主识别的敌方读条团伤，按牵制冷却、覆盖检查与 10 米射程自动施放牵制。</summary>
internal static class DragoonMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!DragoonPolicy.TryState(frame, out var level, out _)
            || level < FeintLevel
            || PendingEffectQuery.IsActionOnDebounce(frame, Feint.Key, 1_500, request.CasterObjectId))
        {
            return null;
        }

        return MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var action)
            ? action
            : null;
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的击退读条结束后在途保活薄委托分部：
/// 核心跟踪、事件匹配、位移早停与逆像发射已下沉至纯库 <see cref="PostCastKnockbackHoldTracker"/>（零堆分配）。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private readonly PostCastKnockbackHoldTracker _postCastKnockbackHold = new();

    private void ClearKnockbackHoldState() => _postCastKnockbackHold.Reset();

    private void UpdatePostCastKnockbackHold(
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        ref int mergedCount,
        ref bool hasActiveUnexemptLocalKb)
    {
        var arena = perception.Arena;
        Span<uint> emittedActionIds = stackalloc uint[PostCastKnockbackHoldTracker.MaxKnockbacks];
        var emitted = _postCastKnockbackHold.UpdateAndEmitHazards(
            in arena,
            perception.PlayerXZ,
            perception.NowSec,
            frame.Header.TerritoryId,
            perception.InCombat,
            frame.Player.IsDead == true,
            perception.HasAntiKnockbackImmunity,
            frame.Events.Events.Span,
            _mergedHazards.AsSpan(mergedCount),
            emittedActionIds,
            out var hasPostCastHoldKb);

        for (var i = 0; i < emitted; i++)
        {
            _mergedHazards[mergedCount + i] = _mergedHazards[mergedCount + i] with
            {
                ActionId = emittedActionIds[i],
                SourceKind = HazardSourceKind.Declarative
            };
        }

        mergedCount += emitted;
        hasActiveUnexemptLocalKb |= hasPostCastHoldKb;
    }
}

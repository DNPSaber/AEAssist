using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

// 框架按职业目录识别爆发、进攻性 AoE 与脱战准备动作。
internal static class CombatActionToggleGate
{
    public static bool RequiresBurst(in ActionCatalogEntry entry) =>
        entry.StartsBurst || entry.Kind == ActionKind.Potion;

    public static ErrorCode RejectionReason<TFrame>(in TFrame frame, in ActionIntent intent,
        ActionCatalog? catalog, uint? resolvedId = null, bool preparationOnly = false, bool allowExplicitBurst = false) where TFrame : ICombatFrame
    {
        var checkBurst = frame.BurstDisabled && !allowExplicitBurst;
        if (!preparationOnly && !checkBurst && !frame.AoeDisabled)
            return ErrorCode.None;
        if (checkBurst && intent.Kind == ActionKind.Potion)
            return ErrorCode.BurstDisabled;
        if (catalog is not null && catalog.TryGetEntry(intent.ActionKey, out var entry))
        {
            if (checkBurst && RequiresBurst(entry))
                return ErrorCode.BurstDisabled;
            // 坦克迷宫自动拉怪由职业开关独立授权，不放宽爆发、AoE 或目标准入限制。
            var restrictAttack = preparationOnly && !(intent.DungeonTrash && frame.Player.Role == JobRole.Tank
                && TargetSelection.IsDungeonTrashPhase(frame.Encounter));
            var effectiveResolvedId = resolvedId
                ?? (entry.AoeReplacementId == 0 && entry.AreaDamageReplacementId == 0
                    ? null
                    : FrameQuery.Action(frame, entry.Key)?.ResolvedId);
            if (frame.AoeDisabled && entry.HasOffensiveAoe(effectiveResolvedId))
                return ErrorCode.AoeDisabled;
            if (restrictAttack && entry.HasAreaDamageAt(effectiveResolvedId))
                return ErrorCode.CapabilityDenied;
            if (restrictAttack && !IsPreparationTarget(entry.TargetCompatibility, intent.Target, frame.Player.ObjectId))
                return ErrorCode.CapabilityDenied;
            return ErrorCode.None;
        }
        // 缺失目录时无法排除伤害动作，不能当作脱战准备放行。
        return preparationOnly ? ErrorCode.CapabilityDenied : ErrorCode.None;
    }

    // 自身中心范围伤害已按实际动作形态排除。任意目标类技能只允许明确指向自己。
    private static bool IsPreparationTarget(ActionTargetCompatibility compatibility, ActionTarget target, ulong playerId) =>
        compatibility switch
        {
            ActionTargetCompatibility.Friendly or ActionTargetCompatibility.DeadPartyMember => true,
            ActionTargetCompatibility.Self or ActionTargetCompatibility.Any => target.Kind == ActionTargetKind.Self
                || target.Kind == ActionTargetKind.ObjectId && target.Value == playerId,
            _ => false
        };
}

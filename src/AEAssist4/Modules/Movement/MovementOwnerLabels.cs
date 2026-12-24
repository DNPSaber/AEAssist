using System.Numerics;
using AEAssist4.ImGuiEx.Safety;

namespace AEAssist4.Movement;

/// <summary>运动所有权枚举的本地化标签与语义颜色映射。</summary>
internal static class MovementOwnerLabels
{
    /// <summary>返回当前运动控制权的本地化显示文本。</summary>
    public static string Label(MovementOwner owner) => owner switch
    {
        MovementOwner.MacroNavex => App.Loc("movement.owner.macro_navex"), // 副本寻路
        MovementOwner.CombatPositioning => App.Loc("movement.owner.combat_pos"), // 战斗站位
        MovementOwner.MicroSolver => App.Loc("movement.owner.micro_solver"), // 机制避险
        MovementOwner.TransitLockout => App.Loc("movement.owner.transit_lock"), // 转场锁定
        MovementOwner.UserManualOverride => App.Loc("movement.owner.user_manual"), // 手动接管
        _ => App.Loc("movement.owner.none"), // 空闲
    };

    /// <summary>返回当前运动控制权对应的语义强调色。</summary>
    public static Vector4 Color(MovementOwner owner) => owner switch
    {
        MovementOwner.UserManualOverride => UiColors.Warning,
        MovementOwner.MicroSolver => UiColors.Success,
        MovementOwner.MacroNavex or MovementOwner.CombatPositioning => UiColors.Info,
        MovementOwner.TransitLockout => UiColors.Highlight,
        _ => UiColors.TextMuted(),
    };
}

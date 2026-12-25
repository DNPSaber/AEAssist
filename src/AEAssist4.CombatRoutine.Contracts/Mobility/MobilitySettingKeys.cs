namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>职业循环与宿主位移规划共用的设置键。</summary>
public static class MobilitySettingKeys
{
    /// <summary>自动突进保留最后一层，强制救命位移除外。</summary>
    public const string ReserveDash = "reserve-dash";

    /// <summary>允许在脱离近战圈后自动使用低威力远程填充战技（如贯穿尖、飞刀、普通燕飞、读条勾刃、飞蛇之牙）。</summary>
    public const string AutoRangedFiller = "auto-ranged-filler";

    /// <summary>允许自动释放带伤害的目标突进技能（受距离上限与安全判定约束）。</summary>
    public const string AutoDamageDash = "auto-damage-dash";
}

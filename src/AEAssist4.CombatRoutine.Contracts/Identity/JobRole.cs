namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 战斗职业职能（1 坦克 / 2 近战物理 / 3 远程物理 / 4 治疗 / 5 远程魔法）。
/// 由帧按职业消歧后给出（游戏 <c>ClassJob.Role</c> 把远程物理与法系都记为 3）；契约只提供数据，不内置职业映射或优先级策略。
/// </summary>
public enum JobRole : byte
{
    /// <summary>未知（游戏对非战斗职业报 0）。</summary>
    None = 0,
    /// <summary>防护职业。</summary>
    Tank = 1,
    /// <summary>近战物理输出。</summary>
    MeleeDps = 2,
    /// <summary>远程物理输出。</summary>
    RangedDps = 3,
    /// <summary>治疗职业。</summary>
    Healer = 4,
    /// <summary>远程魔法输出。</summary>
    MagicDps = 5
}

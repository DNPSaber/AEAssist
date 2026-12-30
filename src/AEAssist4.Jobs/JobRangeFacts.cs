using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>按职能划分的基础攻击射程事实（yalms）。</summary>
public static class JobRangeFacts
{
    /// <summary>近战距离（坦克、近战 DPS）。</summary>
    public const float MeleeAttackRange = 3f;

    /// <summary>远程距离（远程物理、法系、治疗）。</summary>
    public const float RangedAttackRange = 25f;

    /// <summary>判断该职能是否为远程职业（远程物理、法系、治疗，对应 25 米参考射程）。</summary>
    /// <param name="role">游戏职业职能。</param>
    public static bool IsRanged(JobRole role) => role is JobRole.RangedDps or JobRole.Healer or JobRole.MagicDps;

    /// <summary>取该职能的攻击距离（yalms）；非战斗职业返回 0。</summary>
    /// <param name="role">游戏职业职能；坦克与近战 DPS 按近战口径处理，未知或非战斗职业返回 0。</param>
    public static float AttackRange(JobRole role) => role switch
    {
        JobRole.Tank or JobRole.MeleeDps => MeleeAttackRange,
        JobRole.RangedDps or JobRole.Healer or JobRole.MagicDps => RangedAttackRange,
        _ => 0f,
    };
}

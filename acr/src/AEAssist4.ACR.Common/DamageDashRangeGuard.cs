using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>宿主下发的「带伤害目标突进」距离上限判定（null 或 0 表示不限制）。</summary>
public static class DamageDashRangeGuard
{
    /// <summary>
    /// 目标 hitbox 距离是否仍在宿主给出的带伤害突进距离上限内；上限未配置、非正数或距离未知时按放行。
    /// 「带伤害的目标突进」类规则应同时保留既有的 WorldHints 位移安全门控，二者独立。
    /// </summary>
    public static bool Allows(ICombatFrame frame, float? hitboxDistanceYalms)
    {
        var maxRange = frame.DamageDashMaxRangeYalms;
        if (maxRange is not { } limit || limit <= 0f)
            return true;
        return hitboxDistanceYalms is not { } distance || distance <= limit;
    }
}

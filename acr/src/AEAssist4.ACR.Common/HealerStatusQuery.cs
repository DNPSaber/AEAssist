using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 治疗职业共用的零分配目标状态查询：识别暗骑行尸走肉/死而不僵、战士死斗以及学者/贤者既有 GCD 护盾（防抢奶与防顶盾）。
/// </summary>
public static class HealerStatusQuery
{
    /// <summary>复活后短暂的无敌状态，执行动作后消失。</summary>
    public const uint TranscendentStatus = 418u;

    /// <summary>暗黑骑士「行尸走肉」（待触发期间不浪费高价值单奶/天赐）。</summary>
    public const uint DarkKnightLivingDeadStatus = 810u;

    /// <summary>暗黑骑士「死而不僵」（必须紧急奶满的最高优先级状态）。</summary>
    public const uint DarkKnightWalkingDeadStatus = 811u;

    /// <summary>战士「死斗」（按实际血量曲线常规救治即可）。</summary>
    public const uint WarriorHolmgangStatus = 409u;

    /// <summary>学者「鼓舞激励之策/士气高扬之策/意气轩昂之策」共用护盾状态。</summary>
    public const uint ScholarGalvanizeStatus = 297u;

    /// <summary>贤者「均衡诊断」单体护盾状态。</summary>
    public const uint SageEukrasianDiagnosisStatus = 2607u;

    /// <summary>贤者「均衡预后」群体护盾状态。</summary>
    public const uint SageEukrasianPrognosisStatus = 2609u;

    /// <summary>检查目标是否处于暗骑「行尸走肉」待触发期。</summary>
    public static bool HasLivingDead(ICombatFrame frame, ulong targetObjectId) =>
        StatusQuery.HasActiveStatus(frame, targetObjectId, DarkKnightLivingDeadStatus);

    /// <summary>检查目标是否处于暗骑「死而不僵」急需奶满期，并输出剩余时间（毫秒）。</summary>
    public static bool HasWalkingDead(ICombatFrame frame, ulong targetObjectId, out long remainingMs) =>
        StatusQuery.HasActiveStatus(frame, targetObjectId, DarkKnightWalkingDeadStatus, out remainingMs);

    /// <summary>检查目标是否处于战士「死斗」状态。</summary>
    public static bool HasHolmgang(ICombatFrame frame, ulong targetObjectId) =>
        StatusQuery.HasActiveStatus(frame, targetObjectId, WarriorHolmgangStatus);

    /// <summary>检查目标是否已有学者鼓舞盾或贤者均衡盾覆盖且剩余时间不短于 <paramref name="minRemainingMs"/>（用于学贤防互顶 GCD 盾）。</summary>
    public static bool HasShieldBarrier(ICombatFrame frame, ulong targetObjectId, long minRemainingMs = 0)
    {
        if (targetObjectId == 0)
            return false;

        var afterMs = minRemainingMs > 0 ? minRemainingMs - 1 : 0;
        return StatusQuery.HasActiveStatus(frame, targetObjectId, ScholarGalvanizeStatus, afterMs)
            || StatusQuery.HasActiveStatus(frame, targetObjectId, SageEukrasianDiagnosisStatus, afterMs)
            || StatusQuery.HasActiveStatus(frame, targetObjectId, SageEukrasianPrognosisStatus, afterMs);
    }
}

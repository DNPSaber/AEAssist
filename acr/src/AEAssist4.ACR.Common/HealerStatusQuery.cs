using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 治疗职业共用的零分配目标状态查询：识别暗骑行尸走肉/死而不僵、战士死斗以及学者/贤者既有 GCD 护盾（防抢奶与防顶盾）。
/// </summary>
public static class HealerStatusQuery
{
    /// <summary>复活后短暂的无敌状态，执行动作后消失。</summary>
    public const uint TranscendentStatus = 418u;

    /// <summary>康复（Esuna）原生动作 ID（用于搭档治疗在途去重）。</summary>
    public const uint EsunaActionId = 7568u;

    /// <summary>需抬至满血方能解除的「宣告死亡」（Doom，1769）。</summary>
    public const uint DoomHealToFullStatus = 1769u;

    /// <summary>骑士「神圣领域」（82，BMR NoHealStatus）。</summary>
    public const uint PaladinHallowedGroundStatus = 82u;

    /// <summary>绝枪战士「超火流星」（1836，BMR NoHealStatus）。</summary>
    public const uint GunbreakerSuperbolideStatus = 1836u;

    /// <summary>学者「深谋远虑之策」（1220，BMR NoHealStatus）。</summary>
    public const uint ScholarExcogitationStatus = 1220u;

    /// <summary>战士「原初的血气」长效回血盾（2678，BMR NoHealStatus）。</summary>
    public const uint WarriorBloodwhettingDefenseLongStatus = 2678u;

    /// <summary>绝枪战士「刚玉之清」（2685，BMR NoHealStatus）。</summary>
    public const uint GunbreakerCatharsisOfCorundumStatus = 2685u;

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

    /// <summary>BMR 收录的免治疗状态总数（无敌、深谋、刚玉、血气、戮罪等）。</summary>
    public const int NoHealStatusCount = 14;

    /// <summary>判断状态 ID 是否属于 BossModReborn <c>TrackPartyHealth.IsNoHealStatus</c>（14 个免抢奶状态）。</summary>
    public static bool IsNoHealStatus(uint statusId) => statusId is
        82u       // Hallowed Ground
        or 409u   // Holmgang
        or 810u   // Living Dead
        or 811u   // Walking Dead
        or 1220u  // Excogitation
        or 1836u  // Superbolide
        or 2685u  // Catharsis of Corundum
        or 2678u  // WAR BloodwhettingDefenseLong
        or 3902u  // Primeval Impulse / Damnation proc
        or 2852u  // BMR NoHealStatus
        or 2977u  // BMR NoHealStatus
        or 2978u  // BMR NoHealStatus
        or 3967u  // BMR NoHealStatus
        or 1604u; // BMR NoHealStatus

    /// <summary>检查目标是否持有任意免抢奶状态，并输出最长剩余毫秒数（永久状态输出 <see cref="long.MaxValue"/>）。</summary>
    public static bool HasNoHealStatus(ICombatFrame frame, ulong targetObjectId, out long maxRemainingMs)
    {
        maxRemainingMs = 0;
        if (targetObjectId == 0)
            return false;

        var found = false;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != targetObjectId
                || !IsNoHealStatus(status.StatusId)
                || !FrameQuery.IsStatusActive(in status))
            {
                continue;
            }

            found = true;
            var remaining = (status.IsPermanent || status.RemainingMs is null) ? long.MaxValue : status.RemainingMs.Value;
            if (remaining > maxRemainingMs)
                maxRemainingMs = remaining;
        }

        return found;
    }

    /// <summary>检查目标是否持有需抬至满血解除的「宣告死亡」（1769），并输出最长剩余毫秒数。</summary>
    public static bool HasHealToFullDoom(ICombatFrame frame, ulong targetObjectId, out long remainingMs) =>
        StatusQuery.HasActiveStatus(frame, targetObjectId, DoomHealToFullStatus, out remainingMs);

    /// <summary>检查小队内搭档治疗（非本地玩家自身）是否正在对 <paramref name="targetObjectId"/> 咏唱康复（Esuna，7568）。</summary>
    public static bool IsCoHealerCastingEsunaOn(ICombatFrame frame, ulong targetObjectId)
    {
        if (targetObjectId == 0)
            return false;

        var selfId = frame.Player.ObjectId;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0
                || entity.ObjectId == selfId
                || entity.IsDead == true
                || entity.IsCasting != true
                || entity.CastActionId != EsunaActionId
                || entity.CastTargetObjectId != targetObjectId)
            {
                continue;
            }

            if (IsPartyMember(frame, entity.ObjectId))
                return true;
        }

        return false;
    }

    /// <summary>判断目标是否存在可驱散负面状态（剩余时间不短于 <paramref name="minRemainingMs"/>）且无搭档治疗正在对其咏唱康复。</summary>
    public static bool NeedsEsunaWithDedup(ICombatFrame frame, ulong targetObjectId, long minRemainingMs = 0)
    {
        if (targetObjectId == 0 || frame.HasAnyDispellableStatus == false)
            return false;

        var hasDispellable = false;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != targetObjectId
                || status.CanDispel != true
                || !FrameQuery.IsStatusActive(in status))
            {
                continue;
            }

            if (status.IsPermanent || status.RemainingMs is null || status.RemainingMs.Value >= minRemainingMs)
            {
                hasDispellable = true;
                break;
            }
        }

        return hasDispellable && !IsCoHealerCastingEsunaOn(frame, targetObjectId);
    }

    private static bool IsPartyMember(ICombatFrame frame, ulong objectId)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == objectId)
                return true;
        }

        return false;
    }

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

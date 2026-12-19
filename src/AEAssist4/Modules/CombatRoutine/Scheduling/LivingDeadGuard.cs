using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 宿主总控的暗骑无敌保护：普通 PvE 战斗中，待触发「行尸走肉」（810）期间不把四奶的自动单体直接治疗
/// 落到暗骑身上，并在传给 ACR 的队伍血量估算中预留 20% 空档；「死而不僵」（811）不受影响。
/// </summary>
internal static class LivingDeadGuard
{
    /// <summary>暗黑骑士「行尸走肉」：无敌已开、尚未被打到 1 血的待触发阶段。</summary>
    public const uint LivingDeadStatusId = 810u;

    /// <summary>暗黑骑士「死而不僵」：被打到 1 血后必须在 10 秒内奶满的阶段。</summary>
    public const uint WalkingDeadStatusId = 811u;

    /// <summary>估算时为待触发暗骑预留的血量空档（最大体力的百分比）。</summary>
    public const int HealHeadroomPercent = 20;

    // 四奶的自动单体直接治疗：直接治疗、带治疗的护盾/减伤、延迟治疗/HoT。
    // 不含自身中心群疗（医疗/医济/士气/阳星/预后等）、纯减伤/纯护盾，也不含驱散、复活、卡片，
    // 也不含贤者心关、占星星位合图等技能附带治疗，以及非治疗职业技能。
    public static bool IsDirectHealAction(uint actionId) => actionId switch
    {
        // 白魔法师：治疗、救疗、愈疗、再生、安慰之心、天赐祝福、神名
        120 or 135 or 131 or 137 or 16531 or 140 or 3570 => true,
        // 学者：医术、鼓舞激励之策、生命活性法、深谋远虑之策、以太契约、显灵之章、生命回生法
        190 or 185 or 189 or 7434 or 7437 or 37015 or 25867 => true,
        // 占星术士：吉星、福星、吉星相位、先天禀赋、天星交错、擢升（结束回复）
        3594 or 3610 or 3595 or 3614 or 16556 or 25873 => true,
        // 贤者：诊断、均衡诊断、灵橡清汁、白牛清汁
        24284 or 24291 or 24296 or 24303 => true,
        _ => false,
    };

    /// <summary>玩家是否治疗职业（Role 读不到时按 JobId 兜底）。</summary>
    public static bool IsHealerPlayer(PlayerSnapshot player) =>
        player.Role == JobRole.Healer
        || player.JobId is JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage;

    public static bool IsPendingLivingDead(in CombatFrame frame, ulong targetObjectId) =>
        IsPendingLivingDead(frame.Statuses.Span, targetObjectId);

    public static bool IsPendingLivingDead(ReadOnlySpan<StatusSnapshot> statuses, ulong targetObjectId)
    {
        if (targetObjectId == 0)
            return false;

        var hasLivingDead = false;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != targetObjectId || !FrameQuery.IsStatusActive(in status))
                continue;
            if (status.StatusId == LivingDeadStatusId)
                hasLivingDead = true;
            else if (status.StatusId == WalkingDeadStatusId)
                return false;
        }
        return hasLivingDead;
    }

    /// <summary>普通 PvE 战斗中，四奶的自动单体直接治疗是否应被宿主拦截（810 且尚未进入 811，目标是队友而非自身）。</summary>
    public static bool ShouldBlockDirectHeal(in CombatFrame frame, uint actionId, ulong targetObjectId) =>
        frame.Encounter.IsPvp != true
        && frame.Encounter.InCombat == true
        && IsHealerPlayer(frame.Player)
        && targetObjectId != frame.Player.ObjectId
        && IsDirectHealAction(actionId)
        && IsPendingLivingDead(in frame, targetObjectId);

    /// <summary>
    /// 把队伍快照及对应 PartyMember 实体中处于待触发「行尸走肉」的成员血量上浮 20%（封顶最大体力），
    /// 使 ACR 的范围治疗估算预留 20% 空档。只修改发布帧的缓冲数组，不改游戏读数，
    /// 同时保持 `Party` 与 `Entities` 两个分区对同一队员的血量一致。
    /// </summary>
    public static void ApplyHealHeadroom(
        Span<PartyMemberSnapshot> party,
        Span<EntitySnapshot> entities,
        ReadOnlySpan<StatusSnapshot> statuses,
        ulong playerObjectId)
    {
        if (!HasAnyLivingDeadStatus(statuses))
            return;

        for (var i = 0; i < party.Length; i++)
        {
            ref var member = ref party[i];
            if (member.ObjectId == playerObjectId
                || member.CurrentHp is not { } currentHp
                || member.MaxHp is not { } maxHp
                || member.IsDead == true
                || currentHp == 0
                || currentHp >= maxHp
                || !IsPendingLivingDead(statuses, member.ObjectId))
                continue;

            member = member with { CurrentHp = WithHeadroom(currentHp, maxHp) };
        }

        for (var i = 0; i < entities.Length; i++)
        {
            ref var entity = ref entities[i];
            if (entity.ObjectId == playerObjectId
                || entity.Category != CombatEntityCategory.PartyMember
                || !IsInParty(party, entity.ObjectId)
                || entity.CurrentHp is not { } currentHp
                || entity.MaxHp is not { } maxHp
                || entity.IsDead == true
                || currentHp == 0
                || currentHp >= maxHp
                || !IsPendingLivingDead(statuses, entity.ObjectId))
                continue;

            entity = entity with { CurrentHp = WithHeadroom(currentHp, maxHp) };
        }
    }

    private static uint WithHeadroom(uint currentHp, uint maxHp)
    {
        var headroom = (ulong)maxHp * HealHeadroomPercent / 100;
        return (uint)Math.Min(maxHp, (ulong)currentHp + headroom);
    }

    private static bool IsInParty(ReadOnlySpan<PartyMemberSnapshot> party, ulong objectId)
    {
        for (var i = 0; i < party.Length; i++)
            if (party[i].ObjectId == objectId)
                return true;
        return false;
    }

    private static bool HasAnyLivingDeadStatus(ReadOnlySpan<StatusSnapshot> statuses)
    {
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId != 0
                && status.StatusId == LivingDeadStatusId
                && FrameQuery.IsStatusActive(in status))
                return true;
        }
        return false;
    }
}

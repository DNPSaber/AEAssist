using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>FFXIV 团辅状态 ID、敌方易伤状态 ID 与团辅职业的统一查询表。</summary>
public static class RaidBuffQuery
{
    /// <summary>标准团辅周期（120 秒，毫秒）。</summary>
    public const long CycleMs = 120_000;

    /// <summary>判断状态 ID 是否为施加在玩家身上的团队增伤状态。</summary>
    public static bool IsPlayerRaidBuff(uint statusId) => statusId is
        141     // 战斗之声 (BRD)
        or 786  // 战斗连祷 (DRG)
        or 1185 // 义结金兰 (MNK)
        or 1239 // 鼓励自身 (RDM)
        or 1297 // 鼓励队友 (RDM)
        or 1822 // 技巧舞步结束 (DNC)
        or 1825 // 进攻之探戈 (DNC)
        or 1878 // 占卜 (AST)
        or 2599 // 神秘环 (RPR)
        or 2703 // 灼热之光 (SMN)
        or 2964 // 光明神的最终乐章 (BRD)
        or 3685; // 星空构想 (PCT)

    /// <summary>判断状态 ID 是否为施加在敌对目标身上的团队易伤状态。</summary>
    public static bool IsTargetRaidDebuff(uint statusId) => statusId is
        638      // 夺取易伤 (NIN, Lv15–65)
        or 1221  // 连环计 (SCH)
        or 3849; // 介毒之术易伤 (NIN, Lv66+)

    /// <summary>判断职业是否具备团队增伤或易伤能力。</summary>
    public static bool IsRaidBufferJob(JobId? jobId) => jobId is
        JobId.Bard
        or JobId.Dancer
        or JobId.Dragoon
        or JobId.Monk
        or JobId.Ninja
        or JobId.Reaper
        or JobId.Astrologian
        or JobId.Scholar
        or JobId.RedMage
        or JobId.Summoner
        or JobId.Pictomancer;

    /// <summary>判断小队中是否存在存活的团辅职业队友。</summary>
    public static bool HasPartyBuffer(ICombatFrame frame)
    {
        var selfId = frame.Player.ObjectId;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != selfId && member.IsDead == false && IsRaidBufferJob(member.JobId))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 读取当前生效中的最长团辅剩余毫秒数（无生效团辅时返回 0）。
    /// <paramref name="excludePlayerSource"/> 为 true 时忽略本地玩家自身施加的团辅状态，只计入队友团辅。
    /// </summary>
    public static long ActiveRemainingMs(ICombatFrame frame, ulong? targetObjectId, bool excludePlayerSource = false)
    {
        long remaining = 0;
        var playerId = frame.Player.ObjectId;
        var targetId = targetObjectId is > 0 ? targetObjectId.Value : 0UL;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.RemainingMs is not { } duration || duration <= 0)
                continue;
            if (excludePlayerSource && status.SourceObjectId == playerId)
                continue;

            var matched = (status.TargetObjectId == playerId && IsPlayerRaidBuff(status.StatusId))
                || (targetId != 0 && status.TargetObjectId == targetId && IsTargetRaidDebuff(status.StatusId));
            if (matched && duration > remaining)
                remaining = duration;
        }

        return remaining;
    }

    /// <summary>读取宿主发布的下一次小队团辅预计就绪倒计时（毫秒）；未知或不可用时返回 null。</summary>
    public static long? NextPartyRaidBuffInMs(ICombatFrame frame) => frame.NextPartyRaidBuffInMs;
}

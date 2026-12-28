using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>非阻塞疾跑预约的优先级分级。</summary>
public enum SprintSchedulePriority : byte
{
    /// <summary>输出/走位效率优化：遵守时间轴 63s 预留与软窗职业护栏，不强断读条。</summary>
    UptimeOptimization = 0,

    /// <summary>容错/应急安全：软窗遵守职业护栏，不强断读条。</summary>
    ContingencySafety = 1,

    /// <summary>必死级硬性疾跑：允许破除时间轴预留；进入 Hard PONR 窗后无视职业护栏并强断读条抢交。</summary>
    MandatoryHard = 2,
}

/// <summary>
/// 非阻塞疾跑预约请求纯值：声明最早触发时刻、不可逆点（PONR）、截止时刻与优先级；
/// 调度器仅在自然 oGCD 窗口或 Hard PONR 抢救窗触发，绝不阻塞下游减伤/防击退/GCD。
/// </summary>
public readonly record struct SprintScheduleRequest(
    long EarliestMs,
    long PonrMs,
    long DeadlineMs,
    SprintSchedulePriority Priority = SprintSchedulePriority.ContingencySafety,
    string Source = "sprint-scheduled")
{
    /// <summary>Hard PONR 抢救窗提前量（毫秒）：<c>nowMs &gt;= PonrMs - 350</c> 且 <see cref="SprintSchedulePriority.MandatoryHard"/> 时触发强断条抢交。</summary>
    public const long HardPonrLeadMs = 350;

    /// <summary>判断给定时刻是否落入 Hard PONR 抢救窗。</summary>
    public bool IsInHardPonrWindow(long nowMs)
    {
        var hardPonrStart = PonrMs <= long.MinValue + HardPonrLeadMs ? long.MinValue : PonrMs - HardPonrLeadMs;
        return Priority == SprintSchedulePriority.MandatoryHard
               && nowMs >= EarliestMs
               && nowMs <= DeadlineMs
               && nowMs >= hardPonrStart;
    }
}

/// <summary>疾跑软窗职业破坏态护栏：识别在软窗按疾跑会吞掉连咏、断印或打断引导技的本地玩家状态。</summary>
internal static class SprintJobGuardrails
{
    /// <summary>赤魔法师“连续咏唱”状态 ID（按疾跑会消耗连咏）。</summary>
    public const uint RedMageDualcastStatusId = 1249;

    /// <summary>忍者“结印”状态 ID（按疾跑会中断结印出兔头）。</summary>
    public const uint NinjaMudraStatusId = 496;

    /// <summary>忍者“天地人”状态 ID（移动或按疾跑都会中断天地人）。</summary>
    public const uint NinjaTenChiJinStatusId = 1186;

    /// <summary>武士“默想”引导状态 ID（移动或按疾跑都会中断默想）。</summary>
    public const uint SamuraiMeditateStatusId = 1231;

    /// <summary>占星术士“命运之轮”引导状态 ID。</summary>
    public const uint AstrologianCollectiveUnconsciousStatusId = 848;

    /// <summary>机工士“火焰喷射器”引导状态 ID。</summary>
    public const uint MachinistFlamethrowerStatusId = 1205;

    /// <summary>舞者“即兴表演”引导状态 ID。</summary>
    public const uint DancerImprovisationStatusId = 1827;

    /// <summary>骑士“武装戍卫”引导状态 ID。</summary>
    public const uint PaladinPassageOfArmsStatusId = 1175;

    /// <summary>忍者“天地人”动作 ID。</summary>
    public const uint NinjaTenChiJinActionId = 7403;

    /// <summary>武士“默想”动作 ID。</summary>
    public const uint SamuraiMeditateActionId = 7497;

    /// <summary>占星术士“命运之轮”动作 ID。</summary>
    public const uint AstrologianCollectiveUnconsciousActionId = 3613;

    /// <summary>机工士“火焰喷射器”动作 ID。</summary>
    public const uint MachinistFlamethrowerActionId = 7418;

    /// <summary>舞者“即兴表演”动作 ID。</summary>
    public const uint DancerImprovisationActionId = 16014;

    /// <summary>骑士“武装戍卫”动作 ID。</summary>
    public const uint PaladinPassageOfArmsActionId = 7385;

    /// <summary>移动打断类引导/定身技能提交后的同帧/回包宽限期（毫秒），避免状态落地前被非紧急走位打断。</summary>
    public const long MovementCancellingChannelSubmitGraceMs = 800;

    /// <summary>判断指定状态 ID 是否属于一旦移动即会被立即打断的引导/定身状态（如天地人/默想/命运之轮/火焰喷射器/即兴表演/武装戍卫）。</summary>
    public static bool IsMovementCancellingChannelStatusId(uint statusId) => statusId switch
    {
        NinjaTenChiJinStatusId
            or SamuraiMeditateStatusId
            or AstrologianCollectiveUnconsciousStatusId
            or MachinistFlamethrowerStatusId
            or DancerImprovisationStatusId
            or PaladinPassageOfArmsStatusId => true,
        _ => false,
    };

    /// <summary>判断指定动作 ID 是否会施加移动即打断的引导/定身状态。</summary>
    public static bool IsMovementCancellingChannelActionId(uint actionId) => actionId switch
    {
        NinjaTenChiJinActionId
            or SamuraiMeditateActionId
            or AstrologianCollectiveUnconsciousActionId
            or MachinistFlamethrowerActionId
            or DancerImprovisationActionId
            or PaladinPassageOfArmsActionId => true,
        _ => false,
    };

    /// <summary>判断指定状态 ID 是否属于软窗疾跑破坏态。</summary>
    public static bool IsDisruptiveStatusId(uint statusId) => statusId switch
    {
        RedMageDualcastStatusId
            or NinjaMudraStatusId => true,
        _ => IsMovementCancellingChannelStatusId(statusId),
    };

    /// <summary>零分配检查本地玩家当前是否携带任一移动即打断的引导/定身状态。</summary>
    public static bool HasMovementCancellingChannelStatus(in CombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0)
            return false;

        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId
                && IsMovementCancellingChannelStatusId(status.StatusId)
                && FrameQuery.IsStatusActive(in status))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>零分配检查本地玩家近期是否刚提交了移动即打断的引导/定身技能（覆盖状态回包前的同帧与过渡帧）。</summary>
    public static bool HasRecentMovementCancellingChannelSubmission(
        in CombatFrame frame,
        long graceMs = MovementCancellingChannelSubmitGraceMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return false;

        var nowMs = frame.Header.SampledAtMs;
        var sinceMs = nowMs - Math.Max(0L, graceMs);
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs || entry.OccurredAtMs > nowMs)
                continue;
            if (IsMovementCancellingChannelActionId(entry.ActualId)
                && entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>判断本地玩家当前是否处于移动即打断的引导/定身态（状态已生效或刚提交尚未回包）。</summary>
    public static bool HasActiveMovementCancellingChannel(
        in CombatFrame frame,
        long graceMs = MovementCancellingChannelSubmitGraceMs)
        => HasMovementCancellingChannelStatus(in frame)
            || HasRecentMovementCancellingChannelSubmission(in frame, graceMs);

    /// <summary>零分配检查本地玩家当前是否携带任一软窗破坏态状态。</summary>
    public static bool HasDisruptiveStatus(in CombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0)
            return false;

        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId && IsDisruptiveStatusId(status.StatusId))
                return true;
        }

        return false;
    }

    /// <summary>判断本地玩家当前是否处于任一软窗破坏态（破坏态 Buff 或活跃读条）。</summary>
    public static bool HasDisruptiveState(in CombatFrame frame, bool isCasting)
        => isCasting || frame.Player.IsCasting == true || HasDisruptiveStatus(in frame);
}

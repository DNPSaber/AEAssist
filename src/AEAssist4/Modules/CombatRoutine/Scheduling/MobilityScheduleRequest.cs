using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 机制避险规划器提交的主动离散位移非阻塞预约请求（纯值类型、零堆分配）：
/// 支持职业破坏态护栏、在途防重复施放锁、<see cref="MobilityExecutionPolicy"/> 策略门控与 <see cref="IsSurvivalMandatory"/> 救命越权。
/// </summary>
public readonly record struct MobilityScheduleRequest(
    uint ActionId,
    MobilityTier Tier,
    MobilityUsageFlags Usage,
    MobilityExecutionPolicy Policy,
    long EarliestMs,
    long PonrMs,
    long DeadlineMs,
    ulong TargetObjectId = 0UL,
    bool IsTargetArea = false,
    Vector3 TargetLocation = default,
    bool IsSurvivalMandatory = false,
    bool HasActiveLease = false,
    byte MaxChargesToConsume = 1,
    byte MinChargesToReserve = 0,
    bool AllowLastCharge = false,
    int AnimationLockMs = 600,
    string Source = MobilityScheduleRequest.DefaultMechanicsSource)
{
    internal bool RequiresFreeWeave { get; init; }

    /// <summary>机制避险主动离散位移调度的默认来源标识。</summary>
    public const string DefaultMechanicsSource = "mechanics.mobility";

    /// <summary>救命危局 Hard PONR 抢交提前量（毫秒）。</summary>
    public const long HardPonrLeadMs = SprintScheduleRequest.HardPonrLeadMs;

    /// <summary>判断给定时刻是否落入救命强制抢交窗（仅 <see cref="IsSurvivalMandatory"/> 为 true 时生效）。</summary>
    public bool IsInHardPonrWindow(long nowMs)
    {
        if (!IsSurvivalMandatory || nowMs < EarliestMs || nowMs > DeadlineMs)
            return false;

        var hardPonrStart = PonrMs <= long.MinValue + HardPonrLeadMs ? long.MinValue : PonrMs - HardPonrLeadMs;
        return nowMs >= hardPonrStart;
    }

    /// <summary>核对当前策略、分级与租约是否允许调度器接纳本请求。</summary>
    public bool IsAuthorizedByPolicy()
    {
        if (Policy == MobilityExecutionPolicy.Disabled)
            return false;

        if (Policy == MobilityExecutionPolicy.Conservative
            && Tier == MobilityTier.Tier2Damaging
            && !HasActiveLease
            && !IsSurvivalMandatory)
        {
            return false;
        }

        return true;
    }
}

/// <summary>供 <see cref="CombatScheduler"/> 在零循环依赖下消费机制侧挂起离散位移预约与回执确认的内部契约。</summary>
internal interface IMobilityScheduleSource
{
    /// <summary>当前挂起的机制离散位移预约请求（无挂起时为 null）。</summary>
    MobilityScheduleRequest? PendingMobilityRequest { get; }

    /// <summary>本帧是否要求撤销调度器中旧的机制离散位移预约。</summary>
    bool ShouldCancelPendingMobility { get; }

    /// <summary>当调度器成功提交离散位移技能时同帧回调，用于联动机制侧在途防重复施放锁与位移归属预期。</summary>
    void ConfirmMobilityActionSubmitted(uint actionId, long nowMs, AttemptId attempt);

    // A job action can move the player without consuming the scheduled mechanics request.
    void ConfirmUnscheduledMovement(in ActionAttempt attempt, long session, Vector2 origin, Vector2 landing, bool isBlink);

    // A confirmation acknowledges the action, never its landing.
    void NotifyMobilityAttemptTerminal(AttemptId attempt, ActionAttemptState state, long nowMs) { }
}

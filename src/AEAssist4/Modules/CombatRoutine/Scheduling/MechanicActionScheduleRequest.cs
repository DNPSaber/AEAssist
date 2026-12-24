using System.Numerics;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 机制驱动的副本特殊技能（Duty Action）非阻塞预约请求纯值：
/// 泛化自 <see cref="SprintScheduleRequest"/>，统一支持瞬发 oGCD、GCD、带咏唱特殊技能（自动前移 PONR 并请求停步/暂停普通读条）
/// 与地面目标区域技能（<see cref="IsTargetArea"/>）。
/// </summary>
public readonly record struct MechanicActionScheduleRequest(
    uint ActionId,
    byte DutyActionSlot,
    long EarliestMs,
    long PonrMs,
    long DeadlineMs,
    bool IsGcd = false,
    float CastTimeMs = 0f,
    bool IsTargetArea = false,
    Vector3 TargetLocation = default,
    ulong TargetObjectId = 0UL,
    SprintSchedulePriority Priority = SprintSchedulePriority.MandatoryHard,
    string Source = "mechanic-duty-action")
{
    /// <summary>瞬发特殊技能进入 Hard PONR 抢救窗的提前量（毫秒）。</summary>
    public const long InstantHardPonrLeadMs = SprintScheduleRequest.HardPonrLeadMs;

    /// <summary>带咏唱特殊技能计算 Hard PONR 时的额外安全缓冲（毫秒）。</summary>
    public const long CastHardPonrBufferMs = 250;

    /// <summary>是否为带咏唱时间的副本特殊技能。</summary>
    public bool HasCastTime => CastTimeMs > 0f && float.IsFinite(CastTimeMs);

    /// <summary>计算 Hard PONR 抢救窗开始时刻（带咏唱技能会提前 <c>castTimeMs + gcdWaitMs + 250ms</c>）。</summary>
    public long ComputeHardPonrStartMs(float gcdRemainingMs = 0f)
    {
        long totalLead;
        if (HasCastTime)
        {
            var castLeadMs = (long)MathF.Ceiling(CastTimeMs);
            var gcdLeadMs = float.IsFinite(gcdRemainingMs) && gcdRemainingMs > 0f
                ? (long)MathF.Ceiling(gcdRemainingMs)
                : 0L;
            totalLead = castLeadMs > long.MaxValue - gcdLeadMs ? long.MaxValue : castLeadMs + gcdLeadMs;
            totalLead = totalLead > long.MaxValue - CastHardPonrBufferMs ? long.MaxValue : totalLead + CastHardPonrBufferMs;
        }
        else
        {
            totalLead = InstantHardPonrLeadMs;
        }

        return PonrMs <= long.MinValue + totalLead ? long.MinValue : PonrMs - totalLead;
    }

    /// <summary>判断给定时刻是否落入 Hard PONR 抢救窗（允许强断普通读条并立即在下一无锁帧抢交）。</summary>
    public bool IsInHardPonrWindow(long nowMs, float gcdRemainingMs = 0f)
        => Priority == SprintSchedulePriority.MandatoryHard
           && nowMs >= EarliestMs
           && nowMs <= DeadlineMs
           && nowMs >= ComputeHardPonrStartMs(gcdRemainingMs);

    /// <summary>判断带咏唱副本特殊技能当前是否需要提前停步并暂停普通技能读条以准备咏唱。</summary>
    public bool RequiresCastPreparation(long nowMs, float gcdRemainingMs = 0f)
        => HasCastTime
           && nowMs >= EarliestMs
           && nowMs <= DeadlineMs
           && nowMs >= ComputeHardPonrStartMs(gcdRemainingMs);
}

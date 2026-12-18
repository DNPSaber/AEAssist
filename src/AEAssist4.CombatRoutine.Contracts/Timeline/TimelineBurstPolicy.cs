namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>实时时间轴当前的爆发政策。</summary>
public enum TimelineBurstPolicy : byte
{
    /// <summary>时间轴未声明爆发约束，由 ACR 按自主节拍运行。</summary>
    Unspecified = 0,

    /// <summary>当前处于时间轴允许爆发窗口内。</summary>
    Allowed = 1,

    /// <summary>当前处于时间轴禁止爆发窗、动态暂缓期或允许窗外等待期。</summary>
    Forbidden = 2,
}

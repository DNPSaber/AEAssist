namespace AEAssist4.Jobs;

/// <summary>施加状态的挂载目标侧（区别于动作本身对谁施放，如武器技能的 proc buff 挂在自身）。</summary>
public enum SimulatedStatusSide : byte
{
    /// <summary>动作解析出来的目标（DoT 与目标 debuff 的默认值）。</summary>
    Target,
    /// <summary>玩家自身（proc 与自身增益 buff）。</summary>
    Self,
}

/// <summary>脚本化 proc 路由类别；无脚本时按 <c>ProcPermille</c> 概率采样。</summary>
public enum SimulatedProcKind : byte
{
    /// <summary>非脚本化 proc。</summary>
    None = 0,

    /// <summary>鹰眼 proc 通道。</summary>
    HawksEye = 1
}

/// <summary>动作成功提交后施加的状态声明；<paramref name="Condition"/> 为 null 表示无条件施加。</summary>
public readonly record struct SimulatedAppliedStatus(
    // 状态 id。
    uint StatusId,
    // 持续时间毫秒。
    long DurationMs,
    // 层数。
    byte Stacks = 1,
    // 是否可驱散。
    bool CanDispel = false,
    // 施加条件；null 表示无条件。
    SimulatedActionCondition? Condition = null,
    // DoT 每跳威力（0 表示纯 buff/debuff）；施加时刻锁面板快照。
    float Potency = 0,
    // DoT 跳伤害间隔毫秒（仅 Potency > 0 时生效）。
    long TickIntervalMs = SimulatedActionTiming.DefaultDotTickMs,
    // proc 采样千分比（0 表示不采样，1000 必挂）；按该动作自身的提交序号采样，不混用全局计数。
    int ProcPermille = 0,
    // 挂载目标侧；自身 buff 需显式设为 Self。
    SimulatedStatusSide Side = SimulatedStatusSide.Target,
    // 从动作结算前的量谱字段读取层数（None 时使用 Stacks）。
    SimulatedGaugeField StacksFromGauge = default,
    // 为 true 时仅刷新目标身上已存在的该状态（如 Iron Jaws），不存在则跳过。
    bool RefreshOnly = false,
    // 所属脚本化 proc 类别；None 表示不参与脚本与采样。
    SimulatedProcKind Proc = SimulatedProcKind.None)
{
    /// <summary>表示无倒计时常驻状态（真机上报 <c>RemainingMs = 0</c> 且不按时间到期）的持续时间哨兵。</summary>
    public const long PermanentDurationMs = int.MaxValue;

    /// <summary>判断给定持续时间是否表示无倒计时的常驻状态。</summary>
    public static bool IsPermanentDuration(long durationMs) => durationMs >= PermanentDurationMs;

    /// <summary>在全局周期上恢复自身 MP 的固定值。</summary>
    public uint MpPerTick { get; init; }

    /// <summary>非零时将本次时长加至已有状态的剩余时长，并按此上限截断。</summary>
    public long MaximumExtendedDurationMs { get; init; }

    /// <summary>为 true 时在模拟帧快照中按真机口径上报 <c>RemainingMs = 0</c>（用于黑魔纹“魔纹加持”等有场域时限但状态条无倒计时的光环）。</summary>
    public bool ReportsZeroRemainingMs { get; init; }
}

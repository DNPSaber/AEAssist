using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 未来 GCD 计划中的单步偏好。所有时间均为相对当前采样时刻的毫秒偏移；未知字段保持默认，
/// 不得把未知读条/射程解释为 0ms 瞬发或自动放行。
/// </summary>
public readonly record struct PlannedGcdStep
{
    /// <summary>动作声明键。</summary>
    public ActionCatalogKey ActionKey { get; init; }

    /// <summary>目标（可为当前目标/指定对象/位置）。</summary>
    public ActionTarget Target { get; init; }

    /// <summary>相对起手时刻毫秒；未知时为 0 且需结合读条/位置锁字段理解。</summary>
    public int StartOffsetMs { get; init; }

    /// <summary>相对效果（命中/生效）时刻毫秒。</summary>
    public int EffectOffsetMs { get; init; }

    /// <summary>预计读条时长毫秒（0 表示瞬发；未知不得伪造为 0）。</summary>
    public int CastTimeMs { get; init; }

    /// <summary>预计位置锁/定身时长毫秒。</summary>
    public int PositionLockMs { get; init; }

    /// <summary>预计需要的最远射程（yalms）；未知时保持默认。</summary>
    public float RangeYalms { get; init; }

    /// <summary>期望身位（0=无，1=背，2=侧，3=正）。</summary>
    public byte DesiredPositional { get; init; }

    /// <summary>备选身位（0=无，1=背，2=侧，3=正）。</summary>
    public byte AlternatePositional { get; init; }

    /// <summary>未能满足身位时的预计威力损失。</summary>
    public ushort LostPotency { get; init; }

    /// <summary>重排本步的预计代价。</summary>
    public ushort ReorderCost { get; init; }

    /// <summary>本步是否可推迟到下个 GCD 周期。</summary>
    public bool CanDeferGcd { get; init; }

    /// <summary>本步是否属于爆发窗口。</summary>
    public bool InBurstWindow { get; init; }

    /// <summary>本步之前的插入槽是否拥挤。</summary>
    public bool WeaveCongested { get; init; }
}

/// <summary>固定容量为 8 的未来 GCD 步骤内联数组缓冲区（零堆分配；含托管字符串引用，不可 stackalloc）。</summary>
[InlineArray(PlannedGcdPlan.MaxSteps)]
[StructLayout(LayoutKind.Sequential)]
public struct PlannedGcdStepBuffer8 : IEquatable<PlannedGcdStepBuffer8>
{
    private PlannedGcdStep _element0;

    /// <summary>按元素比较两个缓冲区（零堆分配）。</summary>
    public readonly bool Equals(PlannedGcdStepBuffer8 other)
    {
        for (var index = 0; index < PlannedGcdPlan.MaxSteps; index++)
        {
            if (this[index] != other[index])
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    public readonly override bool Equals(object? obj) => obj is PlannedGcdStepBuffer8 other && Equals(other);

    /// <inheritdoc />
    public readonly override int GetHashCode()
    {
        var hash = new HashCode();
        for (var index = 0; index < PlannedGcdPlan.MaxSteps; index++)
            hash.Add(this[index]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(PlannedGcdStepBuffer8 left, PlannedGcdStepBuffer8 right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(PlannedGcdStepBuffer8 left, PlannedGcdStepBuffer8 right) => !left.Equals(right);
}

/// <summary>
/// 可信 GCD 前缀计划（最多 8 步，纯值、无借用集合）。职业只报告可证明的前缀，不得把搜索容量填满。
/// 宿主不得把偏好当作执行授权。
/// </summary>
public readonly struct PlannedGcdPlan : IEquatable<PlannedGcdPlan>
{
    /// <summary>GCD 计划最多 8 步。</summary>
    public const int MaxSteps = 8;

    /// <summary>有效步骤数量（0..8）。</summary>
    public byte Count { get; init; }

    /// <summary>内联步骤缓冲区。</summary>
    public PlannedGcdStepBuffer8 Steps { get; init; }

    /// <summary>是否没有任何步骤。</summary>
    public bool IsEmpty => Count == 0;

    /// <summary>按索引读取步骤；越界抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public PlannedGcdStep GetStep(int index)
    {
        if (!TryGetStep(index, out var step))
            throw new ArgumentOutOfRangeException(nameof(index));
        return step;
    }

    /// <summary>按索引读取步骤；越界或超出 Count 返回 false。</summary>
    public bool TryGetStep(int index, out PlannedGcdStep step)
    {
        if ((uint)index < (uint)Count && index < MaxSteps)
        {
            step = Steps[index];
            return true;
        }

        step = default;
        return false;
    }

    /// <summary>用至多 8 步构造计划；超出部分截断，只保留可信前缀。</summary>
    public static PlannedGcdPlan Create(ReadOnlySpan<PlannedGcdStep> steps)
    {
        var count = Math.Min(steps.Length, MaxSteps);
        PlannedGcdStepBuffer8 buffer = default;
        for (var index = 0; index < count; index++)
            buffer[index] = steps[index];
        return new PlannedGcdPlan { Count = (byte)count, Steps = buffer };
    }

    /// <summary>按 Count 与有效步骤逐项比较。</summary>
    public bool Equals(PlannedGcdPlan other)
    {
        if (Count != other.Count)
            return false;
        var count = Math.Min((int)Count, MaxSteps);
        for (var index = 0; index < count; index++)
        {
            if (Steps[index] != other.Steps[index])
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is PlannedGcdPlan other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Count);
        var count = Math.Min((int)Count, MaxSteps);
        for (var index = 0; index < count; index++)
            hash.Add(Steps[index]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(PlannedGcdPlan left, PlannedGcdPlan right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(PlannedGcdPlan left, PlannedGcdPlan right) => !left.Equals(right);
}

/// <summary>可选驻留偏好（软目标）：只影响软目标，不阻止逃生、不解除旧租约/安全掩码/真北/姿态反馈。</summary>
public readonly record struct StationPreference
{
    /// <summary>是否声明了驻留偏好。</summary>
    public bool IsAvailable { get; init; }

    /// <summary>驻留锚点坐标。</summary>
    public Vector3 Anchor { get; init; }

    /// <summary>允许停留半径（yalms）。</summary>
    public float RadiusYalms { get; init; }

    /// <summary>偏好失效的绝对时刻（宿主帧时间轴毫秒）。</summary>
    public long ExpiresAtMs { get; init; }

    /// <summary>离开锚点的预计代价（威力/代价标量，用于软比较）。</summary>
    public int LeaveCostPotency { get; init; }
}

/// <summary>
/// v3 纯前瞻输出：只包含未来偏好（可信 GCD 前缀 + 可选驻留偏好），不产生动作、不写状态、不回写已完成求解。
/// 首版有效视界最长 <see cref="MaxHorizonMs"/> 毫秒；缺少匹配目标/阶段/资源或已过期的计划不得被消费。
/// </summary>
public readonly record struct OutlookPlan
{
    /// <summary>首版纯前瞻有效视界上限（500ms），不是预测视野。</summary>
    public const int MaxHorizonMs = 500;

    /// <summary>本计划的有效视界毫秒；有效计划须在 (0, <see cref="MaxHorizonMs"/>] 内。</summary>
    public int HorizonMs { get; init; }

    /// <summary>未来 GCD 前缀计划；Count 为 0 表示无。</summary>
    public PlannedGcdPlan Gcd { get; init; }

    /// <summary>可选驻留偏好。</summary>
    public StationPreference Station { get; init; }

    /// <summary>是否为空计划（无视界、无步骤且无驻留偏好）。</summary>
    public bool IsEmpty => HorizonMs <= 0 && Gcd.Count == 0 && !Station.IsAvailable;
}

/// <summary>v3 纯前瞻回调：每次有效决策至多调用一次，返回只读未来计划/偏好；不产生动作。</summary>
public delegate OutlookPlan OutlookCallback(ICombatFrame frame, in DecisionView view);

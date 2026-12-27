using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>近战单步身位计划的语义标志位掩码。</summary>
[Flags]
public enum MeleePositionalStepFlags : byte
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>该步已进入不可逆连击或锁定窗口，无法轻易重排顺序。</summary>
    Committed = 1 << 0,
    /// <summary>该步属于爆发关键窗口，不可为了省真北而延后。</summary>
    BurstCritical = 1 << 1,
    /// <summary>该步落点之前包含读条前置（如居合术/奥义斩浪后接身位），需兼顾读条与滑步预算。</summary>
    CastBeforeGcd = 1 << 2,
    /// <summary>该步允许使用真北覆盖身位判定。</summary>
    AllowsTrueNorth = 1 << 3,
    /// <summary>该步之前的能力技插槽拥挤，建议在锁窗确定时提前穿插真北。</summary>
    WeaveCongested = 1 << 4,
    /// <summary>该步本身是需要咏唱的读条战技（如居合术/奥义斩浪/团契），读条落地前禁止平静帧身位微调或抢跑预站位。</summary>
    IsCastGcd = 1 << 5,
}

/// <summary>
/// 近战前瞻身位计划中的单个 GCD 步骤（12 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MeleePositionalStep
{
    /// <summary>构造一个近战前瞻身位步骤。</summary>
    /// <param name="etaMs">距该步战技落点的预计相对毫秒。</param>
    /// <param name="requiredSide">首选要求身位（0=无, 1=背, 2=侧, 3=正）。</param>
    /// <param name="missedPotency">未命中主身位时的威力损失。</param>
    /// <param name="alternateSide">可重排备选身位（0=无, 1=背, 2=侧, 3=正）。</param>
    /// <param name="alternatePenaltyPotency">切换至备选身位分支时的净威力代价（0 表示无损重排）。</param>
    /// <param name="flags">单步语义标志位掩码（默认允许真北覆盖）。</param>
    public MeleePositionalStep(
        int etaMs,
        byte requiredSide,
        ushort missedPotency,
        byte alternateSide = 0,
        ushort alternatePenaltyPotency = 0,
        MeleePositionalStepFlags flags = MeleePositionalStepFlags.AllowsTrueNorth)
    {
        EtaMs = etaMs;
        MissedPotency = missedPotency;
        AlternatePenaltyPotency = alternatePenaltyPotency;
        RequiredSide = requiredSide;
        AlternateSide = alternateSide;
        Flags = flags;
        Reserved = 0;
    }

    // Offset 0..3 (4 B)
    /// <summary>距该步战技落点的预计相对毫秒（&gt;= 0）。</summary>
    public int EtaMs { get; init; }

    // Offset 4..5 (2 B)
    /// <summary>未命中主身位时的威力损失。</summary>
    public ushort MissedPotency { get; init; }

    // Offset 6..7 (2 B)
    /// <summary>切换至备选身位分支时的净威力代价（0 表示无损重排）。</summary>
    public ushort AlternatePenaltyPotency { get; init; }

    // Offset 8 (1 B)
    /// <summary>首选要求身位（0=无, 1=背, 2=侧, 3=正）。</summary>
    public byte RequiredSide { get; init; }

    // Offset 9 (1 B)
    /// <summary>可重排备选身位（0=无, 1=背, 2=侧, 3=正；0 表示不可重排）。</summary>
    public byte AlternateSide { get; init; }

    // Offset 10 (1 B)
    /// <summary>单步语义标志位掩码。</summary>
    public MeleePositionalStepFlags Flags { get; init; }

    // Offset 11 (1 B)
    /// <summary>显式对齐保留字节，确保单步结构体严格 12 字节且无隐式填充。</summary>
    public byte Reserved { get; init; }

    /// <summary>该步是否要求背或侧身位。</summary>
    public bool HasPositional => RequiredSide is 1 or 2;

    /// <summary>该步是否声明了与主身位不同的有效备选身位。</summary>
    public bool HasAlternate => AlternateSide is 1 or 2 && AlternateSide != RequiredSide;

    /// <summary>该步是否已进入不可逆连击或锁定窗口。</summary>
    public bool IsCommitted => (Flags & MeleePositionalStepFlags.Committed) != 0;

    /// <summary>该步是否属于爆发关键窗口。</summary>
    public bool IsBurstCritical => (Flags & MeleePositionalStepFlags.BurstCritical) != 0;

    /// <summary>该步落点前是否存在读条前置。</summary>
    public bool HasCastBeforeGcd => (Flags & MeleePositionalStepFlags.CastBeforeGcd) != 0;

    /// <summary>该步是否允许使用真北覆盖。</summary>
    public bool AllowsTrueNorth => (Flags & MeleePositionalStepFlags.AllowsTrueNorth) != 0;

    /// <summary>该步之前插槽是否拥挤。</summary>
    public bool IsWeaveCongested => (Flags & MeleePositionalStepFlags.WeaveCongested) != 0;

    /// <summary>该步本身是否为需要咏唱的读条战技。</summary>
    public bool IsCastGcd => (Flags & MeleePositionalStepFlags.IsCastGcd) != 0;
}

/// <summary>
/// 固定容量为 8 的近战身位步骤内联数组缓冲区（96 字节，零堆分配）。
/// </summary>
[InlineArray(MeleePositionalPlan.MaxSteps)]
[StructLayout(LayoutKind.Sequential)]
public struct MeleePositionalStepBuffer8 : IEquatable<MeleePositionalStepBuffer8>
{
    private MeleePositionalStep _element0;

    /// <summary>按元素比较两个缓冲区（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public readonly bool Equals(MeleePositionalStepBuffer8 other)
    {
        for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
        {
            if (this[i] != other[i])
                return false;
        }
        return true;
    }

    /// <inheritdoc />
    public readonly override bool Equals(object? obj) => obj is MeleePositionalStepBuffer8 other && Equals(other);

    /// <inheritdoc />
    public readonly override int GetHashCode()
    {
        var hash = new HashCode();
        for (var i = 0; i < MeleePositionalPlan.MaxSteps; i++)
            hash.Add(this[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(MeleePositionalStepBuffer8 left, MeleePositionalStepBuffer8 right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(MeleePositionalStepBuffer8 left, MeleePositionalStepBuffer8 right) => !left.Equals(right);
}

/// <summary>近战身位前瞻计划整体语义标志位掩码。</summary>
[Flags]
public enum MeleePositionalPlanFlags : byte
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>玩家当前已持有真北状态。</summary>
    TrueNorthBuffActive = 1 << 0,
    /// <summary>当前连段包含可安全重排的备选身位分支。</summary>
    HasReorderableCombo = 1 << 1,
    /// <summary>当前爆发期能力技插槽拥挤，需要考虑提前穿插真北。</summary>
    BurstWeaveCongested = 1 << 2,
    /// <summary>计划由忽略近战 3 码距离约束的前瞻模拟生成（远离目标躲避机制时不置空）。</summary>
    RangeUnconstrainedForecast = 1 << 3,
}

/// <summary>
/// 近战职业 ACR 向宿主发布的最多 8 步前瞻身位计划（严格 112 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct MeleePositionalPlan : IEquatable<MeleePositionalPlan>
{
    /// <summary>内联前瞻身位步骤最大容量（覆盖完整 10s 真北窗口与多波循环）。</summary>
    public const int MaxSteps = 8;

    // Offset 0..7 (8 B)
    /// <summary>身位计划绑定的目标实体 ObjectId（0 表示无目标或全局降级）。</summary>
    public ulong TargetObjectId { get; init; }

    // Offset 8..11 (4 B)
    /// <summary>发布该计划时的帧单调时间戳截断值（毫秒，供新鲜度比对）。</summary>
    public int PublishedAtMs { get; init; }

    // Offset 12 (1 B)
    /// <summary>有效身位步骤数量（0..8）。</summary>
    public byte Count { get; init; }

    // Offset 13 (1 B)
    /// <summary>计划整体语义标志位掩码。</summary>
    public MeleePositionalPlanFlags Flags { get; init; }

    // Offset 14..15 (2 B)
    /// <summary>显式对齐保留字段，确保内联数组起始于 16 字节对齐边界且总长严格 112 字节。</summary>
    public ushort Reserved { get; init; }

    // Offset 16..111 (96 B)
    /// <summary>内联身位前瞻步骤缓冲区（最多 8 步，每步 12 字节）。</summary>
    public MeleePositionalStepBuffer8 Steps { get; init; }

    /// <summary>空计划默认值（无目标、零步骤）。</summary>
    public static MeleePositionalPlan None => default;

    /// <summary>当前最迫近的首个前瞻步骤；无步骤时返回默认值。</summary>
    public MeleePositionalStep Primary => Count > 0 ? Steps[0] : default;

    /// <summary>计划是否包含至少一个步骤。</summary>
    public bool HasSteps => Count > 0;

    /// <summary>有效步骤中是否存在至少一个要求背或侧身位的步骤。</summary>
    public bool HasAnyPositional
    {
        get
        {
            var count = Math.Min((int)Count, MaxSteps);
            for (var i = 0; i < count; i++)
            {
                if (Steps[i].HasPositional)
                    return true;
            }
            return false;
        }
    }

    /// <summary>玩家当前是否已持有真北状态。</summary>
    public bool TrueNorthBuffActive => (Flags & MeleePositionalPlanFlags.TrueNorthBuffActive) != 0;

    /// <summary>当前连段是否具备可重排备选身位分支。</summary>
    public bool HasReorderableCombo => (Flags & MeleePositionalPlanFlags.HasReorderableCombo) != 0;

    /// <summary>当前是否处于爆发插槽拥挤窗口。</summary>
    public bool BurstWeaveCongested => (Flags & MeleePositionalPlanFlags.BurstWeaveCongested) != 0;

    /// <summary>计划是否来自忽略近战射程约束的前瞻模拟。</summary>
    public bool RangeUnconstrainedForecast => (Flags & MeleePositionalPlanFlags.RangeUnconstrainedForecast) != 0;

    /// <summary>按索引读取身位步骤（0..7，越界抛异常，零堆分配）。</summary>
    public MeleePositionalStep GetStep(int index)
    {
        if ((uint)index >= MaxSteps)
            throw new ArgumentOutOfRangeException(nameof(index));
        return Steps[index];
    }

    /// <summary>尝试按有效索引读取身位步骤；越界或超出 <see cref="Count"/> 返回 false。</summary>
    public bool TryGetStep(int index, out MeleePositionalStep step)
    {
        var count = Math.Min((int)Count, MaxSteps);
        if ((uint)index >= (uint)count)
        {
            step = default;
            return false;
        }

        step = Steps[index];
        return true;
    }

    /// <summary>使用最多 8 个前瞻步骤构造 <see cref="MeleePositionalPlan"/>（零堆分配）。</summary>
    public static MeleePositionalPlan Create(
        ulong targetObjectId,
        int publishedAtMs,
        MeleePositionalPlanFlags flags,
        ReadOnlySpan<MeleePositionalStep> steps)
    {
        var count = Math.Min(steps.Length, MaxSteps);
        MeleePositionalStepBuffer8 buffer = default;
        for (var i = 0; i < count; i++)
            buffer[i] = steps[i];

        return new MeleePositionalPlan
        {
            TargetObjectId = targetObjectId,
            PublishedAtMs = publishedAtMs,
            Count = (byte)count,
            Flags = flags,
            Reserved = 0,
            Steps = buffer,
        };
    }

    /// <summary>由单一目标身位快速适配构造 1 步（或无身位时 0 步）<see cref="MeleePositionalPlan"/>（零堆分配）。</summary>
    public static MeleePositionalPlan FromSingleSide(
        ulong targetObjectId,
        byte requiredSide,
        int etaMs = 0,
        ushort missedPotency = 0,
        int publishedAtMs = 0,
        MeleePositionalPlanFlags flags = MeleePositionalPlanFlags.None,
        MeleePositionalStepFlags stepFlags = MeleePositionalStepFlags.AllowsTrueNorth)
    {
        if (requiredSide is not (1 or 2))
        {
            return new MeleePositionalPlan
            {
                TargetObjectId = targetObjectId,
                PublishedAtMs = publishedAtMs,
                Count = 0,
                Flags = flags,
                Reserved = 0,
            };
        }

        MeleePositionalStepBuffer8 buffer = default;
        buffer[0] = new MeleePositionalStep(etaMs, requiredSide, missedPotency, 0, 0, stepFlags);
        return new MeleePositionalPlan
        {
            TargetObjectId = targetObjectId,
            PublishedAtMs = publishedAtMs,
            Count = 1,
            Flags = flags,
            Reserved = 0,
            Steps = buffer,
        };
    }

    /// <summary>按字段及有效步骤比较两个身位计划（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public bool Equals(MeleePositionalPlan other)
    {
        if (TargetObjectId != other.TargetObjectId
            || PublishedAtMs != other.PublishedAtMs
            || Count != other.Count
            || Flags != other.Flags
            || Reserved != other.Reserved)
        {
            return false;
        }

        var count = Math.Min((int)Count, MaxSteps);
        for (var i = 0; i < count; i++)
        {
            if (Steps[i] != other.Steps[i])
                return false;
        }
        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is MeleePositionalPlan other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TargetObjectId);
        hash.Add(PublishedAtMs);
        hash.Add(Count);
        hash.Add(Flags);
        hash.Add(Reserved);
        var count = Math.Min((int)Count, MaxSteps);
        for (var i = 0; i < count; i++)
            hash.Add(Steps[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(MeleePositionalPlan left, MeleePositionalPlan right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(MeleePositionalPlan left, MeleePositionalPlan right) => !left.Equals(right);
}

/// <summary>
/// 近战职业 ACR 向宿主发布前瞻身位计划的零分配单线程叶节点通道。
/// 宿主在战斗重置、切换职业或卸载包时清空。
/// </summary>
public interface IMeleePositionalPlanChannel
{
    /// <summary>当前缓存的最新近战身位前瞻计划；未发布或已清空时为 <see cref="MeleePositionalPlan.None"/>。</summary>
    MeleePositionalPlan Current { get; }

    /// <summary>发布最新近战身位前瞻计划。</summary>
    void Publish(in MeleePositionalPlan plan);

    /// <summary>清空当前缓存的近战身位前瞻计划。</summary>
    void Clear();
}

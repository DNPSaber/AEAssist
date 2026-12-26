namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 副本时间轴机制事件上附加的可选身位锁定元数据纯值（零堆分配）。
/// 用于在 <c>.encounter.json</c> 的单条事件上标记该机制导致的近战身位锁定持续时长与充能需求。
/// </summary>
public readonly record struct TimelineEventPositionalLock
{
    /// <summary>构造一条事件级身位锁定元数据。</summary>
    /// <param name="durationMs">锁窗持续毫秒（必须大于 0）。</param>
    /// <param name="mode">身位锁定范围模式。</param>
    /// <param name="requiredCharges">期望覆盖该锁窗所需的真北充能层数。</param>
    /// <param name="potencyWeight">该锁窗对应的威力优先级权重。</param>
    public TimelineEventPositionalLock(
        long durationMs,
        PositionalLockMode mode = PositionalLockMode.AnyLocked,
        byte requiredCharges = 1,
        ushort potencyWeight = 100)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationMs);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Invalid positional lock mode.");

        DurationMs = durationMs;
        Mode = mode;
        RequiredCharges = requiredCharges;
        PotencyWeight = potencyWeight;
    }

    /// <summary>锁窗持续毫秒（大于 0）。</summary>
    public long DurationMs { get; }

    /// <summary>身位锁定范围模式。</summary>
    public PositionalLockMode Mode { get; }

    /// <summary>期望覆盖该锁窗所需的真北充能层数。</summary>
    public byte RequiredCharges { get; }

    /// <summary>该锁窗对应的威力优先级权重。</summary>
    public ushort PotencyWeight { get; }

    /// <summary>结合事件起始阶段偏移转换为运行时 <see cref="TimelinePositionalLockWindow"/>。</summary>
    public TimelinePositionalLockWindow ToWindow(long startPhaseOffsetMs, bool phaseBound = true) =>
        new(startPhaseOffsetMs, DurationMs, Mode, RequiredCharges, PotencyWeight, phaseBound);
}

/// <summary>
/// 副本时间轴（<c>.encounter.json</c>）中声明的独立近战身位锁定窗口纯值：
/// 记录相对阶段/战斗起点偏移、持续时长、锁定模式、期望真北充能层数、威力权重、所属阶段与可选说明。
/// </summary>
public sealed record TimelinePositionalLock
{
    /// <summary>构造一条副本轴近战身位锁定窗口。</summary>
    /// <param name="offsetMs">相对所属阶段（或战斗起点）的偏移毫秒（&gt;= 0）。</param>
    /// <param name="durationMs">锁窗持续毫秒（&gt; 0）。</param>
    /// <param name="mode">身位锁定范围模式。</param>
    /// <param name="requiredCharges">期望覆盖该锁窗所需的真北充能层数。</param>
    /// <param name="potencyWeight">该锁窗对应的威力优先级权重。</param>
    /// <param name="phaseId">所属阶段 ID；null 表示位于顶层全局轴。</param>
    /// <param name="reason">可选人读说明（仅用于展示与诊断，不参与内容指纹哈希）。</param>
    public TimelinePositionalLock(
        long offsetMs,
        long durationMs,
        PositionalLockMode mode = PositionalLockMode.AnyLocked,
        byte requiredCharges = 1,
        ushort potencyWeight = 100,
        string? phaseId = null,
        string? reason = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offsetMs);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationMs);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Invalid positional lock mode.");

        OffsetMs = offsetMs;
        DurationMs = durationMs;
        Mode = mode;
        RequiredCharges = requiredCharges;
        PotencyWeight = potencyWeight;
        PhaseId = string.IsNullOrWhiteSpace(phaseId) ? null : phaseId;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason;
    }

    /// <summary>相对所属阶段（或战斗起点）的锁窗起始偏移毫秒。</summary>
    public long OffsetMs { get; }

    /// <summary>锁窗持续毫秒。</summary>
    public long DurationMs { get; }

    /// <summary>锁窗结束偏移毫秒（防溢出夹紧）。</summary>
    public long EndMs => OffsetMs + Math.Min(long.MaxValue - OffsetMs, DurationMs);

    /// <summary>身位锁定范围模式。</summary>
    public PositionalLockMode Mode { get; }

    /// <summary>期望覆盖该锁窗所需的真北充能层数。</summary>
    public byte RequiredCharges { get; }

    /// <summary>该锁窗对应的威力优先级权重。</summary>
    public ushort PotencyWeight { get; }

    /// <summary>所属阶段 ID；null 表示位于顶层全局轴。</summary>
    public string? PhaseId { get; }

    /// <summary>可选人读说明（不参与内容指纹哈希）。</summary>
    public string? Reason { get; }

    /// <summary>转换为运行时零分配 <see cref="TimelinePositionalLockWindow"/>。</summary>
    public TimelinePositionalLockWindow ToWindow(bool phaseBound = true) =>
        new(OffsetMs, DurationMs, Mode, RequiredCharges, PotencyWeight, phaseBound);
}

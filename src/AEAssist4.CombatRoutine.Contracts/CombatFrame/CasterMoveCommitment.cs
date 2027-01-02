using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>读条职业向宿主提交的移动承诺标志位掩码。</summary>
[Flags]
public enum CasterMoveCommitmentFlags : ushort
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>本帧承诺数据有效。</summary>
    IsValid = 1 << 0,
    /// <summary>请求在当前/后续读条末尾执行滑步推进。</summary>
    RequestSlidecastAdvance = 1 << 1,
    /// <summary>下一次有读条 GCD 之前必须刹停站稳。</summary>
    NeedStopBeforeNextCast = 1 << 2,
    /// <summary>当前窗口允许穿插传送类位移 oGCD（如以太步/魔纹步）。</summary>
    CanWeaveTeleport = 1 << 3,
    /// <summary>自身锚点（如黑魔纹）返场已就绪。</summary>
    SelfAnchorReturnReady = 1 << 4,
    /// <summary>向队友突进位移（如以太步）已就绪。</summary>
    DashToAllyReady = 1 << 5,
    /// <summary>本帧承诺由滞回驻留窗口维持（未发生实质状态迁移）。</summary>
    HysteresisHeld = 1 << 6,
}

/// <summary>
/// 读条职业 ACR 向宿主发布的短期移动与刹停承诺（20 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CasterMoveCommitment
{
    // Offset 0..3 (4 B)
    /// <summary>计划中下一次 GCD 的读条时间毫秒（0 表示瞬发或未知）。</summary>
    public int PlannedNextCastMs { get; init; }

    // Offset 4..7 (4 B)
    /// <summary>下一次读条前建议预留的刹停缓冲毫秒（建议 35..100ms）。</summary>
    public int StopFlushMarginMs { get; init; }

    // Offset 8..11 (4 B)
    /// <summary>自身锚点（如黑魔纹）剩余持续毫秒（0 表示无活跃锚点）。</summary>
    public int SelfAnchorRemainingMs { get; init; }

    // Offset 12 (1 B)
    /// <summary>当前可立即支出的瞬发 GCD 总数。</summary>
    public byte AvailableInstantGcds { get; init; }

    // Offset 13 (1 B)
    /// <summary>瞬发 GCD 组成摘要编码（由职业 ACR 定义语义）。</summary>
    public byte InstantGcdBreakdown { get; init; }

    // Offset 14..15 (2 B)
    /// <summary>承诺语义标志位掩码。</summary>
    public CasterMoveCommitmentFlags Flags { get; init; }

    // Offset 16..19 (4 B)
    /// <summary>移动承诺计划代次号；仅在实质提交切换时递增，同代次更新代表稳定延续。</summary>
    public int PlanEpoch { get; init; }

    /// <summary>本承诺是否有效。</summary>
    public bool IsValid => (Flags & CasterMoveCommitmentFlags.IsValid) != 0;

    /// <summary>是否请求滑步推进。</summary>
    public bool RequestSlidecastAdvance => (Flags & CasterMoveCommitmentFlags.RequestSlidecastAdvance) != 0;

    /// <summary>下一次读条前是否需要刹停。</summary>
    public bool NeedStopBeforeNextCast => (Flags & CasterMoveCommitmentFlags.NeedStopBeforeNextCast) != 0;

    /// <summary>当前是否允许穿插传送类位移。</summary>
    public bool CanWeaveTeleport => (Flags & CasterMoveCommitmentFlags.CanWeaveTeleport) != 0;

    /// <summary>自身锚点返场是否就绪。</summary>
    public bool SelfAnchorReturnReady => (Flags & CasterMoveCommitmentFlags.SelfAnchorReturnReady) != 0;

    /// <summary>向队友突进位移是否就绪。</summary>
    public bool DashToAllyReady => (Flags & CasterMoveCommitmentFlags.DashToAllyReady) != 0;

    /// <summary>本帧承诺是否由滞回驻留窗口维持。</summary>
    public bool HysteresisHeld => (Flags & CasterMoveCommitmentFlags.HysteresisHeld) != 0;
}

/// <summary>
/// 读条职业 ACR 向宿主发布移动承诺的零分配单线程通道。
/// 宿主按采样时间戳判断新鲜度并在战斗重置或切换职业时清空。
/// </summary>
public interface ICasterMoveCommitmentChannel
{
    /// <summary>发布最新移动承诺及采样时间戳（毫秒）。</summary>
    void Publish(in CasterMoveCommitment commitment, long sampledAtMs);

    /// <summary>读取未过期的最新移动承诺；无数据或已过期时返回 false。</summary>
    bool TryGetLatest(long nowMs, out CasterMoveCommitment commitment);

    /// <summary>清空当前缓存的移动承诺。</summary>
    void Clear();
}

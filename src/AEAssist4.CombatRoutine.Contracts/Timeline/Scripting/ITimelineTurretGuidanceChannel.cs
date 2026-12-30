using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>时间轴下发的炮台预站位锚点引导（零堆分配只读值类型）。</summary>
/// <param name="Active">锚点引导是否处于激活状态。</param>
/// <param name="AnchorYalms">目标世界坐标（yalms）。</param>
/// <param name="ToleranceYalms">到达容差半径（yalms）。</param>
/// <param name="MaxDetourYalms">允许的最大绕行距离（yalms；0 表示不限制）。</param>
/// <param name="PhaseBound">是否绑定当前阶段边界（切阶段自动清除）。</param>
/// <param name="ExpiresAtMs">过期时间戳（毫秒）。</param>
/// <param name="EntryTransitionCount">写入时的阶段切换计数快照。</param>
public readonly record struct TurretPrePositionHint(
    bool Active,
    Vector3 AnchorYalms,
    float ToleranceYalms,
    float MaxDetourYalms,
    bool PhaseBound,
    long ExpiresAtMs,
    long EntryTransitionCount);

/// <summary>时间轴下发的炮台站桩/移动软策略引导（零堆分配只读值类型）。</summary>
/// <param name="Mode">期望的炮台站桩模式。</param>
/// <param name="PhaseBound">是否绑定当前阶段边界（切阶段自动清除）。</param>
/// <param name="ExpiresAtMs">过期时间戳（毫秒）。</param>
/// <param name="EntryTransitionCount">写入时的阶段切换计数快照。</param>
public readonly record struct TurretHoldPolicyHint(
    TimelineTurretHoldMode Mode,
    bool PhaseBound,
    long ExpiresAtMs,
    long EntryTransitionCount);

/// <summary>时间轴下发的以太步推荐队友偏好引导（零堆分配只读值类型）。</summary>
/// <param name="PreferredMask">优先考虑的小队位置掩码。</param>
/// <param name="PreferClosestInMask">在匹配掩码的队友中是否优先选择最近目标。</param>
/// <param name="PhaseBound">是否绑定当前阶段边界（切阶段自动清除）。</param>
/// <param name="ExpiresAtMs">过期时间戳（毫秒）。</param>
/// <param name="EntryTransitionCount">写入时的阶段切换计数快照。</param>
public readonly record struct PreferredAmAlliesHint(
    PartyPositionMask PreferredMask,
    bool PreferClosestInMask,
    bool PhaseBound,
    long ExpiresAtMs,
    long EntryTransitionCount);

/// <summary>
/// 时间轴与机制求解器之间的零分配炮台引导叶节点通道（避免宿主 DI 循环依赖）。
/// </summary>
public interface ITimelineTurretGuidanceChannel
{
    /// <summary>最近一次清空是否由熔断器触发。</summary>
    bool ClearedByCircuitBreaker { get; }

    /// <summary>最近一次写入引导的时间戳（毫秒）。</summary>
    long LastWrittenAtMs { get; }

    /// <summary>当前引导对应的运行代次。</summary>
    long RunGeneration { get; }

    /// <summary>写入炮台预站位锚点引导。</summary>
    void SetPrePosition(in TurretPrePositionHint hint, long nowMs, long runGeneration);

    /// <summary>清除当前炮台预站位锚点引导。</summary>
    void ClearPrePosition();

    /// <summary>写入炮台站桩/移动软策略引导。</summary>
    void SetHoldPolicy(in TurretHoldPolicyHint hint, long nowMs, long runGeneration);

    /// <summary>写入以太步推荐队友偏好引导。</summary>
    void SetPreferredAmAllies(in PreferredAmAlliesHint hint, long nowMs, long runGeneration);

    /// <summary>读取未过期的炮台预站位锚点引导。</summary>
    bool TryGetPrePosition(long nowMs, out TurretPrePositionHint hint);

    /// <summary>读取未过期的炮台站桩/移动软策略引导。</summary>
    bool TryGetHoldPolicy(long nowMs, out TurretHoldPolicyHint hint);

    /// <summary>读取未过期的以太步推荐队友偏好引导。</summary>
    bool TryGetPreferredAmAllies(long nowMs, out PreferredAmAlliesHint hint);

    /// <summary>清除全部绑定当前阶段边界的引导项。</summary>
    void ClearPhaseBound();

    /// <summary>清除全部引导项（可选标记是否由熔断器触发）。</summary>
    void ClearAll(bool clearedByCircuitBreaker = false);
}

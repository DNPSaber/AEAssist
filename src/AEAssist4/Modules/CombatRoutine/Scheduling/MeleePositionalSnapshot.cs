namespace AEAssist4.CombatRoutine;

/// <summary>本帧近战身位评估的轻量只读快照（零堆分配），供机制空间规划等模块直接复用。</summary>
public readonly record struct MeleePositionalSnapshot(
    byte DesiredPositional,
    ulong TargetObjectId,
    uint ResolvedGcdActionId,
    bool HasTrueNorth,
    bool IsValid,
    long SampledAtMs)
{
    /// <summary>无有效身位需求的空快照。</summary>
    public static MeleePositionalSnapshot Empty => default;
}

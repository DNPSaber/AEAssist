using System.Numerics;

namespace AEAssist4.Simulation;

/// <summary>单次成功出手的完整目标诊断记录（兼容地面指向技能坐标）。</summary>
public readonly record struct SimulatedActionUseRecord(
    long AtMs,
    uint ActionId,
    ulong TargetObjectId,
    bool HasTargetLocation,
    Vector3 TargetLocation);

using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程所需的当帧标量状态，全部取自同一份战斗帧。</summary>
public readonly record struct DutyFlowWorldState(
    uint TerritoryId,
    bool InDuty,
    bool IsDutyStarted,
    bool IsDutyOver,
    bool InCombat,
    bool IsDead,
    bool IsCasting,
    ulong PlayerId,
    byte PlayerLevel,
    DutyFlowRoleCategory PlayerRole,
    Vector3 PlayerPosition,
    // 进食增益剩余秒数；没有该增益时为 null。
    float? FoodRemainingSec,
    bool EncounterInBossBattle = false,
    ulong CurrentTargetObjectId = 0UL);

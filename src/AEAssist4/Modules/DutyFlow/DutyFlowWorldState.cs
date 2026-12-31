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
    ulong CurrentTargetObjectId = 0UL,
    // 主角是否处于被外部控制、不可自主移动、过场/剧情占用或过图传送态（正常副本 BoundByDuty 不置位）。
    bool IsPlayerControlSuspended = false,
    // 主角是否处于跨区读图态（BetweenAreas / BetweenAreas51），用于区分真实过图转场与普通被控。
    bool IsBetweenAreas = false,
    // 主角是否处于会替换常规技能栏的变身/角色扮演状态（与眩晕/定身等 CC 控制解耦）。
    bool IsActionReplacingTransformed = false,
    bool HasSpiritbondBuff = false,
    bool HasCompanyExpBuff = false,
    byte PlayerJobId = 0);

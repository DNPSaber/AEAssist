using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
// ─────────────────────────── 遭遇状态 ───────────────────────────

/// <summary>副本战斗模式覆盖：自动识别、强制日常或强制高难。</summary>
public enum CombatDutyMode : byte
{
    /// <summary>自动识别。</summary>
    Auto = 0,
    /// <summary>强制日常。</summary>
    Casual = 1,
    /// <summary>强制高难。</summary>
    HighEnd = 2,
}

/// <summary>副本/任务状态。</summary>
public enum DutyState : byte
{
    /// <summary>未知。</summary>
    None,
    /// <summary>进行中。</summary>
    InProgress,
    /// <summary>已完成/结算。</summary>
    Complete
}

/// <summary>
/// 当前遭遇快照。新增事实加在下面的体属性里（具名 <c>init</c>），不要动主构造器。
/// </summary>
public readonly record struct EncounterSnapshot(
    // 是否进入战斗。
    bool? InCombat,
    // 本场战斗已持续毫秒：宿主按"进入战斗"的上升沿记账算出的单调毫秒；不在战斗中或还没进过战斗时为 null。
    long? CombatElapsedMs,
    // 开怪倒计时剩余毫秒；无倒计时时为 null。
    long? CountdownRemainingMs,
    // 区域 TerritoryId。
    uint? TerritoryId,
    // 内容 ContentId。
    uint? ContentId,
    // 副本状态。
    DutyState? DutyState,
    // 天气 id。
    byte? WeatherId,
    // 是否 PvP 区域。
    bool? IsPvp,
    // 是否高难副本。
    bool? IsHighEndDuty,
    // 客户端当前是否应用了等级同步；读不到玩家状态时为 null。
    bool? IsLevelSynced,
    // 同步后等级；不与 IsLevelSynced 同时有意义，未同步或读不到时为 null。
    byte? SyncedLevel)
{
    // 是否处于 Boss 战中。
    public bool? InBossBattle { get; init; }
    // 是否处于副本任务中。
    public bool? InMission { get; init; }
    // 是否在深层迷宫里。
    public bool? InDeepDungeon { get; init; }
    // 是否在读图/过场过渡中。宿主自己用它 gate 整条执行链，作者据此解释"这帧为什么没动作"。
    public bool? IsBetweenAreas { get; init; }
    // 客户端是否已确认当前副本开始。副本外或未采样时为 null。
    public bool? IsDutyStarted { get; init; }
    // 是否为任务搜索器的迷宫挑战；未识别副本类型时为 null。
    public bool? IsDungeon { get; init; }
    // 玩家当前所在的进行中 FATE。未进入、活动已结束或来源未提供时为 null。
    public ushort? ActiveFateId { get; init; }
    // 副本战斗模式覆盖（自动/日常/高难）。
    public CombatDutyMode DutyMode { get; init; }
}

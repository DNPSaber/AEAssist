namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 宿主每帧基于时间轴、相位图、世界提示与在场存活可攻击实体一次性计算的时序投影（零堆分配），
/// 作为全部职业 ACR 消费停手、终战与爆发约束的单一真值源。
/// </summary>
public readonly record struct EncounterTimingProjection(
    bool IsProjected,
    long EffectiveDowntimeInMs,
    long GlobalActionLockInMs,
    long PrimaryTargetUntargetableInMs,
    long FightRemainingMs,
    bool IsPhaseGraphActive,
    bool HasAttackableTarget,
    bool IsGlobalDowntime)
{
    /// <summary>未由宿主填充时的默认空投影。</summary>
    public static EncounterTimingProjection None => new(
        IsProjected: false,
        EffectiveDowntimeInMs: long.MaxValue,
        GlobalActionLockInMs: long.MaxValue,
        PrimaryTargetUntargetableInMs: long.MaxValue,
        FightRemainingMs: long.MaxValue,
        IsPhaseGraphActive: false,
        HasAttackableTarget: false,
        IsGlobalDowntime: false);
}

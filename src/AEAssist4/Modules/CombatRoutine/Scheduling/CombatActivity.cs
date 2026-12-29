using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>实时决策提示的来源分类。</summary>
public enum CombatActivitySource : byte
{
    Host,
    Acr,
}

/// <summary>实时决策提示的视觉语义档位。</summary>
public enum CombatActivityTone : byte
{
    Info,
    Warning,
    Accent,
}

/// <summary>实时决策提示的事件类型。</summary>
public enum CombatActivityKind : byte
{
    None,

    // 宿主持续约束与预警
    HostNoCastingHold,
    HostRaiseInvulnHold,
    HostMechanicSuppressActions,
    HostExternalNoCasting,
    HostMechanicHoldCasts,
    HostMechanicSuppressFacing,
    HostMechanicDashUnsafe,
    HostMechanicKnockbackWarn,
    HostMechanicRaidwideWarn,
    HostMechanicTankBusterWarn,

    // 宿主控制介入
    HostCastCancel,
    HostTimelinePhase,
    HostTimelineHoldBurst,
    HostTimelineHoldAoe,
    HostTimelineHoldInterrupt,
    HostTimelineCommand,
    HostTargetSwitch,
    HostAntiKnockback,
    HostInterrupt,
    HostRaise,
    HostCleanse,
    HostTrueNorth,
    HostTankStance,
    HostFrameworkUtility,
    HostDutyAction,
    HostUtilityAction,
    HostManualQueue,
    HostHotkeyQueue,

    // ACR 关键决策
    AcrMitigation,
    AcrTankBusterMitigation,
    AcrPlanStep,
    AcrPotion,
    AcrPullPrep,
}

/// <summary>单条实时决策提示记录（不含任何推理耗时字段）。</summary>
public readonly record struct CombatActivityEntry(
    long Sequence,
    CombatActivitySource Source,
    CombatActivityTone Tone,
    CombatActivityKind Kind,
    string? Detail,
    long CreatedAtMs,
    long ExpiresAtMs,
    long? CountdownUntilMs,
    bool Continuous);

/// <summary>供 UI 零堆分配读取的实时决策提示快照。</summary>
public readonly record struct CombatActivitySnapshot(
    bool HasActive,
    CombatActivityEntry Primary,
    int ActiveCount,
    long NowMs);

/// <summary>调度器向宿主上报的已提交关键动作通知。</summary>
internal readonly record struct CommittedActionNotice(
    CombatActivitySource Source,
    CombatActivityTone Tone,
    CombatActivityKind Kind,
    uint ActualActionId,
    ActionCatalogKey ActionKey,
    long NowMs,
    long? CountdownUntilMs);

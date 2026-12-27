using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>供 UI 与诊断面板读取的 BossModReborn 实时联动状态快照。</summary>
public readonly record struct BossModStatusSnapshot(
    bool IntegrationEnabled,
    bool PluginLoaded,
    bool HasActiveModule,
    string? ActiveModuleName,
    string? ActiveModuleType,
    bool HoldCasts,
    bool ForceCancelCast,
    bool SuppressActions,
    bool SuppressTargetFacingActions,
    long? MaxCastTimeMs,
    WorldSpecialMode SpecialMode,
    bool ForbiddenDirectionsActive,
    long? ForbiddenDirectionsNextInMs,
    bool ShouldCleansePlayers,
    bool? IsPositionSafe,
    bool? IsDashSafe,
    bool? IsFixedDashSafe,
    bool? IsBackdashSafe,
    long? RaidwideInMs,
    long? TankBusterInMs,
    long? KnockbackInMs,
    long? NextDowntimeInMs,
    long? NextVulnerableInMs,
    long? NextVulnerableEndInMs,
    bool? AiEnabled = null,
    bool? AiMovementPaused = null,
    string? ActivePresetName = null,
    bool UsesConfigPositionalBridge = false);

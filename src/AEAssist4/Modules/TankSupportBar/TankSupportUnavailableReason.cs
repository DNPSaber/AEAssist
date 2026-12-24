namespace AEAssist4.TankSupportBar;

/// <summary>按派发检查顺序返回的首个不可用原因，冷却单独展示。</summary>
public enum TankSupportUnavailableReason : byte
{
    None,
    PlayerDead,
    EmptySlot,
    Dead,
    Untargetable,
    OutOfRange,
    NotUnlocked,
    LevelTooLow,
    NotEnoughResource,
    NoSession,
    HostNotRunning,
    NotTank,
}

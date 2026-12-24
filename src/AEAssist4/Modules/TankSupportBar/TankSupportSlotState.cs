namespace AEAssist4.TankSupportBar;

/// <summary>单个支援槽位的目标、技能冷却和派发条件。</summary>
public readonly record struct TankSupportSlotState(
    byte Slot, bool Exists, bool Dead, bool OutOfRange, bool Unlocked, bool LevelEnough,
    bool ResourceSufficient, uint BaseActionId, uint ActionId, TankSupportMode Mode,
    float CooldownMs, float NextChargeMs, uint Charges, int MaxCharges,
    float DisplayCooldownMs, bool CoolingDown, bool CanActivate, TankSupportUnavailableReason Reason,
    bool Targetable, bool PlayerDead)
{
    /// <summary>忽略会话与宿主运行状态，仅按目标与技能自身判断是否应该以可用样式显示。</summary>
    public bool TargetReady => Exists && Targetable && !Dead && !PlayerDead && !OutOfRange
        && Unlocked && LevelEnough && ResourceSufficient;
}

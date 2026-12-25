namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>单次位移技能授权仲裁的只读结果值类型（零堆分配）。</summary>
public readonly record struct MobilityAuthorizationResult(
    bool IsAllowed,
    MobilityAuthorizationReason Reason,
    byte PermittedChargesToSpend = 0,
    bool UsedLease = false,
    bool IsEmergencyOverride = false)
{
    /// <summary>构造拒绝结果。</summary>
    public static MobilityAuthorizationResult Deny(MobilityAuthorizationReason reason) =>
        new(false, reason, PermittedChargesToSpend: 0, UsedLease: false, IsEmergencyOverride: false);

    /// <summary>构造放行结果。</summary>
    public static MobilityAuthorizationResult Allow(
        MobilityAuthorizationReason reason,
        byte permittedChargesToSpend,
        bool usedLease = false,
        bool isEmergencyOverride = false) =>
        new(true, reason, permittedChargesToSpend, usedLease, isEmergencyOverride);
}

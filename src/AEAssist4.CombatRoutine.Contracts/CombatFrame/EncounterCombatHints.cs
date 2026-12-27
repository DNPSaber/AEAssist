namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 面向 ACR 的遭遇战协作提示只读视图：统一暴露驱散、死刑点名、打断、驱散敌方增益与换仇倒计时（零堆分配）。
/// </summary>
public readonly record struct EncounterCombatHints(
    ulong CleansePartyMask,
    ulong TankBusterPlayersMask,
    long? NextInterruptInMs,
    long? NextDispelInMs,
    long? NextTankSwapInMs)
{
    /// <summary>是否存在待驱散的小队成员。</summary>
    public bool HasCleanseTarget => CleansePartyMask != 0UL;

    /// <summary>是否存在即将承受死刑的小队成员。</summary>
    public bool HasTankBusterTarget => TankBusterPlayersMask != 0UL;

    /// <summary>判断指定 0 基小队槽位是否需要驱散负面状态。</summary>
    public bool NeedsCleanse(int partySlot) => (uint)partySlot < 64 && (CleansePartyMask & (1UL << partySlot)) != 0UL;

    /// <summary>判断指定 0 基小队槽位是否即将承受死刑。</summary>
    public bool IsTankBusterTarget(int partySlot) => (uint)partySlot < 64 && (TankBusterPlayersMask & (1UL << partySlot)) != 0UL;

    /// <summary>从 <see cref="WorldHints"/> 提取遭遇战协作提示视图。</summary>
    public static EncounterCombatHints From(in WorldHints hints) => new(
        hints.CleansePartyMask,
        hints.TankBusterPlayersMask,
        hints.NextInterruptInMs,
        hints.NextDispelInMs,
        hints.NextTankSwapInMs);

    /// <summary>从帧快照提取遭遇战协作提示视图。</summary>
    public static EncounterCombatHints From(ICombatFrame frame) => From(frame.WorldHints);
}

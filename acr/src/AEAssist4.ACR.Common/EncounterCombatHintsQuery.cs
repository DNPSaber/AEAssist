using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>面向各职业 ACR 的遭遇战协作提示查询（团辅、打断、驱散、敌方增益驱散与换仇，零堆分配）。</summary>
public static class EncounterCombatHintsQuery
{
    /// <summary>读取当前帧的遭遇战协作提示只读视图。</summary>
    public static EncounterCombatHints Read(ICombatFrame frame) => EncounterCombatHints.From(frame);

    /// <summary>读取待驱散负面状态的小队槽位位掩码。</summary>
    public static ulong CleansePartyMask(ICombatFrame frame) => frame.WorldHints.CleansePartyMask;

    /// <summary>读取即将承受死刑的小队槽位位掩码。</summary>
    public static ulong TankBusterPlayersMask(ICombatFrame frame) => frame.WorldHints.TankBusterPlayersMask;

    /// <summary>判断指定 0 基小队槽位是否需要驱散。</summary>
    public static bool NeedsCleanse(ICombatFrame frame, int partySlot) =>
        EncounterCombatHints.From(frame).NeedsCleanse(partySlot);

    /// <summary>判断指定 0 基小队槽位是否即将承受死刑。</summary>
    public static bool IsTankBusterTarget(ICombatFrame frame, int partySlot) =>
        EncounterCombatHints.From(frame).IsTankBusterTarget(partySlot);

    /// <summary>读取距离下次打断提示的剩余毫秒。</summary>
    public static long? NextInterruptInMs(ICombatFrame frame) => frame.WorldHints.NextInterruptInMs;

    /// <summary>读取距离下次敌方增益驱散提示的剩余毫秒。</summary>
    public static long? NextDispelInMs(ICombatFrame frame) => frame.WorldHints.NextDispelInMs;

    /// <summary>读取距离下次坦克换仇提示的剩余毫秒。</summary>
    public static long? NextTankSwapInMs(ICombatFrame frame) => frame.WorldHints.NextTankSwapInMs;

    /// <summary>读取距离下次小队团辅预计就绪的剩余毫秒。</summary>
    public static long? NextPartyRaidBuffInMs(ICombatFrame frame) => frame.NextPartyRaidBuffInMs;

    /// <summary>判断小队内是否存在打断技能已就绪的存活成员。</summary>
    public static bool AnyPartyInterruptReady(ICombatFrame frame) => frame.AnyPartyInterruptReady;
}

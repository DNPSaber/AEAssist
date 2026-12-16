namespace AEAssist4.Jobs.Machinist;

// 机工的动作规格表：世界按 `ActionId` 查行。这里就是 `MachinistActionSpecs.ForLevel(100)` 的满级表，
// 世界侧只读这一份。
public static class MachinistActionTable
{
    /// <summary>满级（100）动作表。</summary>
    public static IReadOnlyList<SimulatedActionSpec> Actions { get; } = MachinistActionSpecs.ForLevel(100);

    /// <summary>100 级爆发药（4 级巧力之宝药 HQ）。</summary>
    public static SimulatedActionSpec? Potion => SimulatedPotions.Dexterity;
}

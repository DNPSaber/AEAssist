namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>框架提供的自动打断控制，可作为 mutation 绑定目标或时间轴设置动作。</summary>
public static class FrameworkInterrupt
{
    public const string Enable = "interrupt.on";
    public const string Disable = "interrupt.off";

    /// <summary>全部自动打断控制变更键的稳定只读列表。</summary>
    public static IReadOnlyList<string> All { get; } = [Enable, Disable];

    public static bool IsMutation(string key) => key is Enable or Disable;
}

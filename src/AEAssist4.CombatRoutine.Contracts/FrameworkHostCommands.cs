namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>框架提供的宿主共通命名命令（如冲刺、爆发药），供时间轴脚本、能力清单与 L3 校验共享白名单。</summary>
public static class FrameworkHostCommands
{
    /// <summary>触发宿主共通冲刺动作（带冷却校验）。</summary>
    public const string Sprint = "host.sprint";

    /// <summary>触发宿主共通爆发药动作（按玩家配置解析药水，带持有与冷却校验）。</summary>
    public const string Potion = "host.potion";

    /// <summary>全部框架共通命名命令的稳定只读列表。</summary>
    public static IReadOnlyList<string> All { get; } = [Sprint, Potion];

    /// <summary>判断给定命令名是否属于框架共通命名命令。</summary>
    public static bool IsCommand(string name) => name is Sprint or Potion;

    /// <summary>返回指定框架共通命名命令的契约规格；未知命令返回 null。</summary>
    public static CommandSpec? TryGetSpec(string name) => name switch
    {
        Sprint => new CommandSpec(
            Summary: "Trigger host Sprint action when off cooldown.",
            Category: "host"),
        Potion => new CommandSpec(
            Summary: "Trigger host configured Potion action when owned and off cooldown.",
            Category: "host"),
        _ => null,
    };
}

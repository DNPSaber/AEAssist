namespace AEAssist4.Config;

// 通用选敌优先级；数值随插件配置持久化。
public enum TargetSelectorPriority
{
    Nearest = 0,
    HighestMaxHp = 1,
    LowestMaxHp = 2,
    HighestCurrentHp = 3,
    LowestCurrentHp = 4
}

// 通用选敌优先级的本地化键映射辅助。
internal static class TargetSelectorPriorityExtensions
{
    internal static string ToLocalizationKey(this TargetSelectorPriority priority) => priority switch
    {
        TargetSelectorPriority.HighestMaxHp => "target_selector.highest_max_hp",
        TargetSelectorPriority.LowestMaxHp => "target_selector.lowest_max_hp",
        TargetSelectorPriority.HighestCurrentHp => "target_selector.highest_current_hp",
        TargetSelectorPriority.LowestCurrentHp => "target_selector.lowest_current_hp",
        _ => "target_selector.nearest",
    };
}

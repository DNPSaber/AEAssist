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

// 通用选敌优先级的本地化键映射、归一化与文本解析辅助。
internal static class TargetSelectorPriorityExtensions
{
    internal static TargetSelectorPriority Normalize(this TargetSelectorPriority priority)
        => Enum.IsDefined(priority) ? priority : TargetSelectorPriority.Nearest;

    internal static bool TryParse(string? token, out TargetSelectorPriority priority)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            priority = default;
            return false;
        }

        var normalized = token.Trim()
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        switch (normalized)
        {
            case "nearest":
            case "near":
                priority = TargetSelectorPriority.Nearest;
                return true;
            case "highestmaxhp":
                priority = TargetSelectorPriority.HighestMaxHp;
                return true;
            case "lowestmaxhp":
                priority = TargetSelectorPriority.LowestMaxHp;
                return true;
            case "highestcurrenthp":
                priority = TargetSelectorPriority.HighestCurrentHp;
                return true;
            case "lowestcurrenthp":
                priority = TargetSelectorPriority.LowestCurrentHp;
                return true;
            default:
                priority = default;
                return false;
        }
    }

    internal static string ToLocalizationKey(this TargetSelectorPriority priority) => priority switch
    {
        TargetSelectorPriority.HighestMaxHp => "target_selector.highest_max_hp",
        TargetSelectorPriority.LowestMaxHp => "target_selector.lowest_max_hp",
        TargetSelectorPriority.HighestCurrentHp => "target_selector.highest_current_hp",
        TargetSelectorPriority.LowestCurrentHp => "target_selector.lowest_current_hp",
        _ => "target_selector.nearest",
    };
}

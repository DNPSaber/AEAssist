namespace AEAssist4.TargetSelector;

// 副本特殊选敌规则的展示元数据，供目标选择器界面列出已单独适配的副本。
internal readonly record struct DutyTargetRuleInfo(
    string Id,
    string NameKey,
    string CategoryKey,
    string ScopeKey,
    string RuleSummaryKey,
    string? DetailKey = null,
    int DisplayOrder = 0);

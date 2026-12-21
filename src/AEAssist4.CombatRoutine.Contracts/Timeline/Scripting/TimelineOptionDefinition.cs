namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>职业时间轴声明的受控用户可配策略参数定义（供设置 UI 渲染、配置持久化与脚本只读查询）。</summary>
public sealed record TimelineOptionDefinition
{
    /// <summary>单份时间轴允许声明的策略参数数量上限。</summary>
    public const int MaxOptionsPerPlan = 32;

    /// <summary>单个策略参数允许声明的可选值数量上限。</summary>
    public const int MaxAllowedValues = 16;

    /// <summary>构造一份受控用户策略参数定义。</summary>
    public TimelineOptionDefinition(
        string key,
        string label,
        string defaultValue,
        IReadOnlyList<string> allowedValues,
        string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultValue);
        ArgumentNullException.ThrowIfNull(allowedValues);

        Key = key;
        Label = label;
        DefaultValue = defaultValue;
        AllowedValues = allowedValues.ToArray();
        Description = string.IsNullOrWhiteSpace(description) ? null : description;
    }

    /// <summary>参数唯一键（如 <c>"barrage_route"</c>）。</summary>
    public string Key { get; }

    /// <summary>参数展示标签（用于 UI 展示）。</summary>
    public string Label { get; }

    /// <summary>默认选项值（必须包含在 <see cref="AllowedValues"/> 中）。</summary>
    public string DefaultValue { get; }

    /// <summary>允许的可选值有序列表（非空、无空白、无重复）。</summary>
    public IReadOnlyList<string> AllowedValues { get; }

    /// <summary>可选参数说明文本。</summary>
    public string? Description { get; }
}

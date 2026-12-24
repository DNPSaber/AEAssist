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

        var copy = allowedValues.ToArray();
        if (copy.Length == 0)
            throw new ArgumentException("AllowedValues must not be empty.", nameof(allowedValues));
        if (copy.Length > MaxAllowedValues)
            throw new ArgumentException($"AllowedValues cannot exceed {MaxAllowedValues} entries.", nameof(allowedValues));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var containsDefault = false;
        for (var i = 0; i < copy.Length; i++)
        {
            var value = copy[i];
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException($"AllowedValues entry at index {i} must not be blank.", nameof(allowedValues));
            if (!seen.Add(value))
                throw new ArgumentException($"AllowedValues contains duplicate value '{value}'.", nameof(allowedValues));
            if (string.Equals(value, defaultValue, StringComparison.Ordinal))
                containsDefault = true;
        }

        if (!containsDefault)
            throw new ArgumentException($"DefaultValue '{defaultValue}' must be contained in AllowedValues.", nameof(defaultValue));

        Key = key;
        Label = label;
        DefaultValue = defaultValue;
        AllowedValues = Array.AsReadOnly(copy);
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

    /// <summary>按值比较策略参数定义及可选值列表。</summary>
    public bool Equals(TimelineOptionDefinition? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;

        if (!string.Equals(Key, other.Key, StringComparison.Ordinal)
            || !string.Equals(Label, other.Label, StringComparison.Ordinal)
            || !string.Equals(DefaultValue, other.DefaultValue, StringComparison.Ordinal)
            || !string.Equals(Description, other.Description, StringComparison.Ordinal)
            || AllowedValues.Count != other.AllowedValues.Count)
        {
            return false;
        }

        for (var i = 0; i < AllowedValues.Count; i++)
        {
            if (!string.Equals(AllowedValues[i], other.AllowedValues[i], StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    /// <summary>计算策略参数定义及可选值列表的值哈希。</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Key, StringComparer.Ordinal);
        hash.Add(Label, StringComparer.Ordinal);
        hash.Add(DefaultValue, StringComparer.Ordinal);
        hash.Add(Description, StringComparer.Ordinal);
        hash.Add(AllowedValues.Count);
        for (var i = 0; i < AllowedValues.Count; i++)
            hash.Add(AllowedValues[i], StringComparer.Ordinal);
        return hash.ToHashCode();
    }
}

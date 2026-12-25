namespace AEAssist4.CombatRoutine.Contracts;

// ─────────────────────────── 设置读写 ───────────────────────────

/// <summary>运行时设置所属的 rotation。</summary>
public readonly record struct SettingsOwner(
    // 所属 rotation 身份。
    RotationIdentity Rotation);

/// <summary>宿主已实现的 Standard 控件类型。</summary>
public enum UiControlKind : byte
{
    /// <summary>按钮（立即分发绑定的 flow）。</summary>
    Button,
    /// <summary>开关（Bool 设置）。</summary>
    Toggle,
    /// <summary>下拉选择（OptionKey 设置）。</summary>
    Select,
    /// <summary>滑块（FiniteDouble 设置）。</summary>
    Slider,
    /// <summary>单行文本输入（Text 设置）。</summary>
    Text,
    /// <summary>整数输入（Int64 设置）。</summary>
    Integer,
    /// <summary>有序去重列表（OrderedUniqueList 设置）。</summary>
    OrderedUniqueList,
    /// <summary>结构化条目列表（CustomOpenerSteps 设置）。</summary>
    StructuredList
}

/// <summary>设置值的封闭类型。</summary>
public enum SettingValueKind : byte
{
    /// <summary>布尔。</summary>
    Bool,
    /// <summary>选项键（对应 Select 的一个 Option）。</summary>
    OptionKey,
    /// <summary>有限双精度浮点。</summary>
    FiniteDouble,
    /// <summary>自由文本。</summary>
    Text,
    /// <summary>64 位整数。</summary>
    Int64,
    /// <summary>有序去重字符串列表。</summary>
    OrderedUniqueList,
    /// <summary>自定义起手步骤列表。</summary>
    CustomOpenerSteps
}

/// <summary>控件和设置使用的封闭纯值（不可变）。</summary>
public readonly struct SettingValue : IEquatable<SettingValue>
{
    // 私有构造：所有字段一次写入，类型由 Kind 决定。
    private SettingValue(
        SettingValueKind kind,
        bool boolValue = false,
        string? textValue = null,
        double numberValue = 0,
        long integerValue = 0,
        IReadOnlyList<string>? items = null,
        IReadOnlyList<CustomOpenerStep>? steps = null)
    {
        Kind = kind;
        Bool = boolValue;
        Text = textValue;
        Number = numberValue;
        Integer = integerValue;
        Items = items;
        OpenerSteps = steps;
    }

    /// <summary>值类型。</summary>
    public SettingValueKind Kind { get; }

    /// <summary>Bool 值（Kind=Bool 时有效）。</summary>
    public bool Bool { get; }

    /// <summary>Text/OptionKey 值（对应类型时有效）。</summary>
    public string? Text { get; }

    /// <summary>FiniteDouble 值（Kind=FiniteDouble 时有效）。</summary>
    public double Number { get; }

    /// <summary>Int64 值（Kind=Int64 时有效）。</summary>
    public long Integer { get; }

    /// <summary>OrderedUniqueList 内容（对应类型时有效）。</summary>
    public IReadOnlyList<string>? Items { get; }

    /// <summary>CustomOpenerSteps 内容（对应类型时有效）。</summary>
    public IReadOnlyList<CustomOpenerStep>? OpenerSteps { get; }

    /// <summary>从布尔构造。</summary>
    public static SettingValue FromBool(bool value) => new(SettingValueKind.Bool, boolValue: value);

    /// <summary>从选项键构造；空白键抛异常。</summary>
    public static SettingValue FromOptionKey(string value) => !string.IsNullOrWhiteSpace(value) ? new(SettingValueKind.OptionKey, textValue: value) : throw new ArgumentException("Option key is required.", nameof(value));

    /// <summary>从有限双精度构造；非有限值抛异常。</summary>
    public static SettingValue FromFiniteDouble(double value) => double.IsFinite(value) ? new(SettingValueKind.FiniteDouble, numberValue: value) : throw new ArgumentOutOfRangeException(nameof(value));

    /// <summary>从文本构造。</summary>
    public static SettingValue FromText(string value) => new(SettingValueKind.Text, textValue: value ?? throw new ArgumentNullException(nameof(value)));

    /// <summary>从 64 位整数构造。</summary>
    public static SettingValue FromInt64(long value) => new(SettingValueKind.Int64, integerValue: value);

    /// <summary>从有序去重列表构造；含空白或重复项抛异常。</summary>
    public static SettingValue FromOrderedUniqueList(IEnumerable<string> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var copy = value.ToArray();
        if (copy.Any(string.IsNullOrWhiteSpace) || copy.Distinct(StringComparer.Ordinal).Count() != copy.Length) throw new ArgumentException("Items must be non-empty and unique.", nameof(value));
        return new(SettingValueKind.OrderedUniqueList, items: Array.AsReadOnly(copy));
    }

    /// <summary>从自定义起手步骤构造；步骤键重复或字段非法抛异常。</summary>
    public static SettingValue FromCustomOpenerSteps(IEnumerable<CustomOpenerStep> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var copy = value.ToArray();
        if (copy.Any(x => string.IsNullOrWhiteSpace(x.StepKey) || string.IsNullOrWhiteSpace(x.ActionKey) || x.CountdownOffsetMs is < 0 || !Enum.IsDefined(x.Weave)) || copy.Select(x => x.StepKey).Distinct(StringComparer.Ordinal).Count() != copy.Length) throw new ArgumentException("Invalid opener steps.", nameof(value));
        return new(SettingValueKind.CustomOpenerSteps, steps: Array.AsReadOnly(copy));
    }

    /// <summary>按值比较两个设置值（列表按元素序列比较，浮点遵循 IEEE 值语义）。</summary>
    public bool Equals(SettingValue other)
    {
        if (Kind != other.Kind)
            return false;

        return Kind switch
        {
            SettingValueKind.Bool => Bool == other.Bool,
            SettingValueKind.OptionKey or SettingValueKind.Text => string.Equals(Text, other.Text, StringComparison.Ordinal),
            SettingValueKind.FiniteDouble => Number.Equals(other.Number),
            SettingValueKind.Int64 => Integer == other.Integer,
            SettingValueKind.OrderedUniqueList => StringListEquals(Items, other.Items),
            SettingValueKind.CustomOpenerSteps => StepListEquals(OpenerSteps, other.OpenerSteps),
            _ => true,
        };
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is SettingValue other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        switch (Kind)
        {
            case SettingValueKind.Bool:
                hash.Add(Bool);
                break;
            case SettingValueKind.OptionKey:
            case SettingValueKind.Text:
                hash.Add(Text, StringComparer.Ordinal);
                break;
            case SettingValueKind.FiniteDouble:
                // 使 -0.0 与 +0.0 哈希一致。
                hash.Add(Number == 0.0 ? 0.0 : Number);
                break;
            case SettingValueKind.Int64:
                hash.Add(Integer);
                break;
            case SettingValueKind.OrderedUniqueList:
                if (Items is not null)
                {
                    hash.Add(Items.Count);
                    for (var i = 0; i < Items.Count; i++)
                        hash.Add(Items[i], StringComparer.Ordinal);
                }
                break;
            case SettingValueKind.CustomOpenerSteps:
                if (OpenerSteps is not null)
                {
                    hash.Add(OpenerSteps.Count);
                    for (var i = 0; i < OpenerSteps.Count; i++)
                        hash.Add(OpenerSteps[i]);
                }
                break;
        }
        return hash.ToHashCode();
    }

    /// <summary>相等运算符。</summary>
    public static bool operator ==(SettingValue left, SettingValue right) => left.Equals(right);

    /// <summary>不等运算符。</summary>
    public static bool operator !=(SettingValue left, SettingValue right) => !left.Equals(right);

    private static bool StringListEquals(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null || left.Count != right.Count)
            return false;
        for (var i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i], right[i], StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static bool StepListEquals(IReadOnlyList<CustomOpenerStep>? left, IReadOnlyList<CustomOpenerStep>? right)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (left is null || right is null || left.Count != right.Count)
            return false;
        for (var i = 0; i < left.Count; i++)
        {
            if (left[i] != right[i])
                return false;
        }
        return true;
    }
}

/// <summary>自定义起手的有界结构化步骤，不包含 callback 或任意数据。</summary>
public readonly record struct CustomOpenerStep(
    // 步骤键（列表内唯一）。
    string StepKey,
    // 要执行的动作声明键。
    string ActionKey,
    // 相对倒计时的偏移毫秒；null 表示按序执行。
    long? CountdownOffsetMs = null,
    // 插槽时机。
    WeaveTiming Weave = WeaveTiming.Asap);

// ─────────────────────────── 按钮 / 热键绑定 ───────────────────────────

/// <summary>按钮或热键绑定的已登记 flow 类型；每一档的含义是"谁做决定"。</summary>
public enum BindingKind : byte
{
    /// <summary>命名命令：代码做决定。handler 拿到帧，可提交动作意图、请求自己的 plan，或什么都不做。</summary>
    Command,
    /// <summary>命名设置变更：声明式偏好。派发即写入固定值，由 ACR 读设置后自行决定下一步。</summary>
    Mutation,
    /// <summary>优先级请求模板：声明式动作。目标与策略都是纯值，宿主在接受时解析。</summary>
    PriorityRequest,
    /// <summary>具名预设：派发即写入一组固定值（预设引用的 mutation 逐个应用）。</summary>
    Preset
}

/// <summary>按钮或热键要分发的 flow。</summary>
public readonly record struct Binding(
    // flow 类型。
    BindingKind Kind,
    // flow 名称（命令名 / mutation 键 / 模板 SourceKey）。
    string Name);

/// <summary>Select 控件可选项。</summary>
public sealed record UiOption(
    // 选项键（存储值）。
    string Key,
    // 选项显示文本的 i18n key。
    string LabelKey);

/// <summary>控件依赖的运算符。</summary>
public enum UiDependencyOperator : byte
{
    /// <summary>等于。</summary>
    Equals,
    /// <summary>不等于。</summary>
    NotEquals
}

/// <summary>控件对另一个 typed setting 的稳定依赖；依赖不清除已保存值。</summary>
public sealed record UiDependency(
    // 被依赖设置的键。
    string SettingKey,
    // 比较运算符。
    UiDependencyOperator Operator,
    // 比较的目标值。
    SettingValue Value);

/// <summary>named mutation 原子替换一个完整 typed value。</summary>
public sealed record NamedSettingMutation(
    // mutation 键（触发用）。
    string Key,
    // 要替换的设置键。
    string SettingKey,
    // 替换后的值。
    SettingValue Value)
{
    /// <summary>可选设置变更用途说明（用于 API 文档生成）；未声明时为 null。</summary>
    public string? Summary { get; init; }
}

/// <summary>具名预设：一次派发写多个设置。引用已声明的 <see cref="NamedSettingMutation"/> 键，不新造赋值。</summary>
public sealed record NamedSettingPreset(
    // 预设键（页内唯一；按钮/热键的绑定名）。
    string Key,
    // 要依次应用的 mutation 键。
    IReadOnlyList<string> MutationKeys)
{
    /// <summary>要依次应用的 mutation 键（null 归一化为空列表）。</summary>
    public IReadOnlyList<string> MutationKeys { get; init; } = MutationKeys ?? [];
}

/// <summary>宿主渲染并校验的 Standard 控件声明。</summary>
public sealed record UiControl(
    // 控件键（设置存储键；同页内唯一）。
    string Key,
    // 控件标题的 i18n key。
    string LabelKey,
    // 控件类型。
    UiControlKind Kind,
    // 默认值。
    SettingValue DefaultValue = default,
    // Select/StructuredList 的候选项。
    IReadOnlyList<UiOption>? Options = null,
    // Slider 最小值。
    double Minimum = 0,
    // Slider 最大值。
    double Maximum = 0,
    // Slider 步长。
    double Step = 0,
    // Button 控件绑定的 flow。
    Binding? Binding = null,
    // 显示条件依赖。
    IReadOnlyList<UiDependency>? Dependencies = null,
    // 列表容量上限（OrderedUniqueList/StructuredList）。
    int Capacity = 0)
{
    /// <summary>候选项（null 归一化为空列表）。</summary>
    public IReadOnlyList<UiOption> Options { get; } = Options ?? [];

    /// <summary>显示条件（null 归一化为空列表）。</summary>
    public IReadOnlyList<UiDependency> Dependencies { get; } = Dependencies ?? [];

    /// <summary>控件悬停说明的 i18n key；null 或空串表示没有说明。</summary>
    public string? DescriptionKey { get; init; }

    /// <summary>控件所属分段的标题 i18n key；null 或空串表示不属于任何段。</summary>
    public string? SectionKey { get; init; }

    /// <summary>读取已保存的有序列表时丢弃已移除的选项，保留仍有效的项及其顺序。</summary>
    public bool DiscardUnknownListOptionsOnLoad { get; init; }

    /// <summary>浮层紧凑模式使用的短标题 i18n key；null 表示回退使用 <see cref="LabelKey"/>。</summary>
    public string? ShortLabelKey { get; init; }
}

/// <summary>宿主偏好设置的键。</summary>
public enum HostPreferenceKey : byte
{
    /// <summary>插槽安全余量毫秒。</summary>
    WeaveSafetyMarginMs,
    /// <summary>目标切换延迟毫秒。</summary>
    TargetSwitchDelayMs,
    /// <summary>是否允许移动中动作。</summary>
    AllowMovementActions
}

/// <summary>宿主偏好读取结果状态。</summary>
public enum HostPreferenceReadKind : byte
{
    /// <summary>找到。</summary>
    Found,
    /// <summary>偏好不存在。</summary>
    UnknownPreference,
    /// <summary>类型不符。</summary>
    WrongKind
}

/// <summary>宿主偏好读取结果。</summary>
public readonly record struct HostPreferenceRead(
    // 读取状态。
    HostPreferenceReadKind Kind,
    // 读取到的值。
    SettingValue Value);

/// <summary>热键按下时的消费策略。</summary>
public enum HotkeyConsumePolicy : byte
{
    /// <summary>分发成功即消费（不再传递）。</summary>
    ConsumeOnDispatch,
    /// <summary>宿主接受并执行后消费。</summary>
    ConsumeOnAccepted
}

/// <summary>热键的默认物理按键组合。</summary>
public readonly record struct HotkeyChord(
    // 主键虚拟键码。
    int KeyCode,
    // 是否要求 Ctrl。
    bool Control = false,
    // 是否要求 Shift。
    bool Shift = false,
    // 是否要求 Alt。
    bool Alt = false);

/// <summary>Rotation 声明的热键；宿主只分发已登记的 binding。</summary>
public sealed record RotationHotkey(
    // 热键键（页内唯一）。
    string Key,
    // 显示标题的 i18n key。
    string LabelKey,
    // 默认按键组合。
    HotkeyChord DefaultChord,
    // 分发目标 flow。
    Binding Binding,
    // 默认是否启用。
    bool DefaultEnabled = true,
    // 同按键冲突时的优先级（数值大优先）。
    int Priority = 0,
    // 消费策略。
    HotkeyConsumePolicy ConsumePolicy = HotkeyConsumePolicy.ConsumeOnAccepted,
    // 长按重复：首次分发后的延迟毫秒。
    int RepeatDelayMs = 0,
    // 长按重复：后续间隔毫秒；0 表示不重复。
    int RepeatIntervalMs = 0,
    // 启用条件依赖。
    IReadOnlyList<UiDependency>? Conditions = null,
    // 图标标识（游戏图标 id）；0 表示"由 binding 指向的动作推"。只是展示层标识，取不到不构成失败。
    uint IconId = 0,
    // 是否仅战斗中可派发；false 的热键在战斗外也可触发，此时 binding 只能是 Command 或 Mutation。
    bool CombatOnly = true)
{
    /// <summary>启用条件（null 归一化为空列表）。</summary>
    public IReadOnlyList<UiDependency> Conditions { get; } = Conditions ?? [];

    /// <summary>
    /// 自定义图标相对路径（相对宿主 <c>Resources/</c>，如 <c>Spells/Potion.png</c>）；
    /// 仅作展示标识（禁止绝对路径、URI 或 <c>..</c>），解析失败不影响派发；使用 <c>init</c> 保持主构造签名兼容。
    /// </summary>
    public string? IconFile { get; init; }

    /// <summary>
    /// 图标来源动作 ID（0 表示未指定；优先级低于 <see cref="IconId"/>、高于绑定反查），仅作展示标识；
    /// 浮层热键图标按该动作（或绑定反查动作）的当前可用性决定是否压暗；使用 <c>init</c> 保持主构造签名兼容。
    /// </summary>
    public uint IconActionId { get; init; }
}

// ─────────────────────────── 浮层窗格 ───────────────────────────

/// <summary>浮层窗格装的是哪一类项：它表达"键从哪个列表取"，不表达"怎么画"。</summary>
public enum OverlayPaneKind
{
    /// <summary>控件：<see cref="OverlayPane.ItemKeys"/> 引用 <see cref="RotationUi.Controls"/> 的键。</summary>
    Controls = 0,
    /// <summary>热键：<see cref="OverlayPane.ItemKeys"/> 引用 <see cref="RotationUi.Hotkeys"/> 的键。</summary>
    Hotkeys = 1
}

/// <summary>浮层窗格配置：指定窗格装入控件或热键及其每行数量，尺寸由渲染器自适应内容。</summary>
public sealed record OverlayPane(
    // 窗格键（同一份 <see cref="RotationUi"/> 内唯一；浮层的布局存档与窗口 ID 都用它）。
    string Key,
    // 窗格标题的 i18n key；空串表示"这一格不显示标题文字"，由渲染器决定把手显示什么（宿主侧不替换它）。
    string TitleKey,
    // 本格装的是控件还是热键；决定 ItemKeys 里的键该去哪个列表查。
    OverlayPaneKind Kind,
    // 引用 Controls[i].Key 或 Hotkeys[i].Key；宿主在 CreateSession 校验存在性、类别与去重。
    IReadOnlyList<string> ItemKeys,
    // 每行几个项（布局存档里仍可由用户改）。
    int DefaultPerRow = 4)
{
    /// <summary>本格要装的项键（null 归一化为空列表）。</summary>
    public IReadOnlyList<string> ItemKeys { get; } = ItemKeys ?? [];

    private readonly IReadOnlyList<string> _defaultHiddenKeys = [];

    /// <summary>本格首次创建或新增项时默认隐藏的项键（用户仍可在面板管理中点亮显示；null 归一化为空列表）。</summary>
    public IReadOnlyList<string> DefaultHiddenKeys
    {
        get => _defaultHiddenKeys;
        init => _defaultHiddenKeys = value ?? [];
    }
}

/// <summary>循环更新日志的单条版本记录。</summary>
public sealed record RotationChangelogEntry(
    // 版本号（非空白）。
    string Version,
    // 发布日期（非空白，如 "2026-12-01"）。
    string Date,
    // 标题 i18n key（非空白）。
    string TitleKey,
    // 更新条目 i18n key 列表（null 归一化为空列表）。
    IReadOnlyList<string> ItemKeys)
{
    /// <summary>更新条目 i18n key 列表（null 归一化为空列表）。</summary>
    public IReadOnlyList<string> ItemKeys { get; } = ItemKeys ?? [];
}

/// <summary>Standard 控制面板、私有设置和热键的完整纯值声明。</summary>
public sealed record RotationUi(
    // 公开控制面板控件。
    IReadOnlyList<UiControl> Controls,
    // 私有设置控件（不出现在控制面板）。
    IReadOnlyList<UiControl> Settings,
    // 热键声明。
    IReadOnlyList<RotationHotkey> Hotkeys,
    // 命名 mutation 列表。
    IReadOnlyList<NamedSettingMutation>? Mutations = null,
    // 优先级请求模板声明。
    IReadOnlyList<PriorityRequestTemplate>? PriorityRequests = null,
    // UI 结构版本。
    int SchemaVersion = 1)
{
    /// <summary>命名 mutation（null 归一化为空列表）。</summary>
    public IReadOnlyList<NamedSettingMutation> Mutations { get; } = Mutations ?? [];

    /// <summary>优先级请求模板（null 归一化为空列表）。</summary>
    public IReadOnlyList<PriorityRequestTemplate> PriorityRequests { get; } = PriorityRequests ?? [];

    /// <summary>浮层窗格声明；为空时由宿主按默认策略合成窗格（使用 <c>init</c> 保持主构造签名兼容）。</summary>
    public IReadOnlyList<OverlayPane> Panes { get; init; } = [];

    /// <summary>具名预设（null 归一化为空列表）。</summary>
    public IReadOnlyList<NamedSettingPreset> Presets { get; init; } = [];

    /// <summary>循环更新日志（默认为空列表）。</summary>
    public IReadOnlyList<RotationChangelogEntry> Changelog { get; init; } = [];

    /// <summary>空 UI（无控件/设置/热键）。</summary>
    public static RotationUi Empty { get; } = new([], [], []);
}

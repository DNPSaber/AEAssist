namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// v3 动作限制只读标量视图；默认值表示宿主尚未启用/发布协作约束，不伪造限制，也不放宽旧限制。
/// 仅在当前回调内有效，不得跨帧保留。
/// </summary>
public readonly record struct ActionConstraintView
{
    /// <summary>本帧是否由宿主填充了可用的协作约束。</summary>
    public bool IsAvailable { get; init; }

    /// <summary>当前允许的最长读条毫秒；null 表示未知或无限制。</summary>
    public long? MaxCastTimeMs { get; init; }

    /// <summary>当前允许的最长纯驻留毫秒；null 表示未知或无限制。</summary>
    public long? MaxStationaryMs { get; init; }

    /// <summary>当前是否禁止发起新读条（与物理移动解耦）。</summary>
    public bool HoldCasts { get; init; }

    /// <summary>当前是否处于全局动作锁/禁止行动状态。</summary>
    public bool ActionLocked { get; init; }
}

/// <summary>预报分区的覆盖状态；未覆盖或截断的区间不得给出肯定许可。</summary>
public enum ForecastCoverage : byte
{
    /// <summary>未启用或该分区没有有效覆盖；任何肯定回答都不可用。</summary>
    Unknown = 0,
    /// <summary>该分区在声明视界内完整覆盖。</summary>
    Known = 1,
    /// <summary>该分区因容量截断而不完整；未投影区间按未知处理。</summary>
    Truncated = 2
}

/// <summary>预报分区种类。</summary>
public enum ForecastPartition : byte
{
    /// <summary>未来强制移动/位移需求。</summary>
    Movement = 0,
    /// <summary>允许驻留/站桩区间。</summary>
    Station = 1,
    /// <summary>硬危险与现场限制。</summary>
    Hazard = 2,
    /// <summary>目标可选中性。</summary>
    Targetable = 3
}

/// <summary>预报查询答复；未知不得单独导致普通循环停摆，也不得用来放宽安全条件。</summary>
public enum ForecastAnswer : byte
{
    /// <summary>未知：视界不足、缺少覆盖、已过期或因容量截断。</summary>
    Unknown = 0,
    /// <summary>已知允许。</summary>
    Allowed = 1,
    /// <summary>已知受限。</summary>
    Blocked = 2
}

/// <summary>
/// v3 决策回调内的强类型只读设置读取面。未声明 key 或类型不符时抛 <see cref="SettingAccessException"/>，
/// 与 <see cref="ICallbackContext"/> 的设置读取口径一致，由宿主按 SettingFault 处理。
/// </summary>
public readonly struct DecisionSettingsRead
{
    private readonly IReadOnlyDictionary<string, SettingValue>? _values;

    /// <summary>用可选设置快照构造读取面；宿主传入当前会话设置，作者单测可自行构造。</summary>
    public DecisionSettingsRead(IReadOnlyDictionary<string, SettingValue>? values) => _values = values;

    /// <summary>是否挂载了设置快照。</summary>
    public bool IsAvailable => _values is not null;

    /// <summary>按 key 取当前设置值；该 key 未声明时返回 false。</summary>
    public bool TryGetSetting(string key, out SettingValue value)
    {
        if (_values is not null && _values.TryGetValue(key, out value))
            return true;
        value = default;
        return false;
    }

    /// <summary>读 Bool 设置（Toggle 控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public bool ReadBool(string key) => Require(key, SettingValueKind.Bool).Bool;

    /// <summary>读 Int64 设置（Integer 控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public long ReadInt(string key) => Require(key, SettingValueKind.Int64).Integer;

    /// <summary>读 FiniteDouble 设置（Slider 控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public double ReadFloat(string key) => Require(key, SettingValueKind.FiniteDouble).Number;

    /// <summary>读 Text 设置（文本输入控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public string ReadString(string key) => Require(key, SettingValueKind.Text).Text!;

    /// <summary>读 OptionKey 设置（Select 控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public string ReadOption(string key) => Require(key, SettingValueKind.OptionKey).Text!;

    /// <summary>读 OrderedUniqueList 设置（有序去重列表控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public IReadOnlyList<string> ReadStringList(string key) => Require(key, SettingValueKind.OrderedUniqueList).Items!;

    /// <summary>读 CustomOpenerSteps 设置（结构化列表控件）；缺失或类型不符抛 <see cref="SettingAccessException"/>。</summary>
    public IReadOnlyList<CustomOpenerStep> ReadSteps(string key) => Require(key, SettingValueKind.CustomOpenerSteps).OpenerSteps!;

    private SettingValue Require(string key, SettingValueKind kind)
    {
        if (!TryGetSetting(key, out var value))
            throw new SettingAccessException(key, kind, null);
        if (value.Kind != kind)
            throw new SettingAccessException(key, kind, value.Kind);
        return value;
    }
}

/// <summary>
/// v3 候选构建与纯前瞻共用的只读决策视图；由宿主在回调栈上构造，仅在当前回调内有效。
/// 只暴露只读事实与设置读取面，不提供切目标、提交动作、发布租约或写命名事实的入口。
/// </summary>
public readonly record struct DecisionView
{
    /// <summary>副本预报只读视图（B04 默认未知/未启用）。</summary>
    public EncounterForecastView Forecast { get; init; }

    /// <summary>动作限制只读标量（B04 默认未启用）。</summary>
    public ActionConstraintView Constraints { get; init; }

    /// <summary>当前回调的调用身份；候选构建使用 <see cref="InvocationKind.CandidateBuild"/>，纯前瞻使用 <see cref="InvocationKind.Outlook"/>。</summary>
    public InvocationIdentity InvocationKey { get; init; }

    /// <summary>当前决策 epoch；与旧回调的 ExecutionEpoch 同源。</summary>
    public long ExecutionEpoch { get; init; }

    /// <summary>强类型只读设置读取面。</summary>
    public DecisionSettingsRead SettingsRead { get; init; }
}

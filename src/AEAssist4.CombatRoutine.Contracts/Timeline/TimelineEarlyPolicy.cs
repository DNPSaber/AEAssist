namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 早期阶段策略可读取的输入种类：仅阶段、阶段时间窗、队内槽位与当前帧感知对象。
/// 其余值表示装载期必须拒绝的引用（选后目标、职业事实、命令、热键、设置写入与任意运行期回调）。
/// </summary>
public enum TimelineEarlyPolicyInputKind : byte
{
    /// <summary>当前阶段 ID（与声明阶段比较）。</summary>
    Phase = 0,

    /// <summary>阶段相对时间窗 <c>[offsetMs, offsetMs + windowMs)</c>。</summary>
    PhaseTimeWindow = 1,

    /// <summary>本地玩家当前生效的队内位置槽位。</summary>
    PartySlot = 2,

    /// <summary>当前帧感知到的敌对对象（数据 ID / 名称 ID / 对象 ID / 可选 / Boss 过滤）。</summary>
    PerceivedObject = 3,

    /// <summary>禁用引用：本次选敌之后才确定的目标。</summary>
    SelectedTarget = 10,

    /// <summary>禁用引用：职业事实（量谱/职业状态/命名事实之外的职业判断）。</summary>
    JobFact = 11,

    /// <summary>禁用引用：命名命令调用。</summary>
    Command = 12,

    /// <summary>禁用引用：热键触发。</summary>
    Hotkey = 13,

    /// <summary>禁用引用：设置写入/变更。</summary>
    SettingWrite = 14,

    /// <summary>禁用引用：任意运行期回调（<c>Run</c>/<c>Poll</c> 或等价代码执行）。</summary>
    RuntimeCallback = 15,

    /// <summary>无法识别的输入种类（装载期拒绝并保留原始引用名）。</summary>
    Unknown = 255,
}

/// <summary>
/// 早期阶段策略可声明的输出种类：仅目标偏好、禁止自动选敌与可撤销预站位。
/// 其余值表示装载期必须拒绝的副作用（命令、热键、设置写入与任意运行期回调）。
/// </summary>
public enum TimelineEarlyPolicyEffectKind : byte
{
    /// <summary>按声明口径影响本次选敌排序的目标偏好。</summary>
    TargetPreference = 0,

    /// <summary>暂缓/恢复自动选敌（条件成立时暂缓，撤销时恢复）。</summary>
    SuppressAutoTarget = 1,

    /// <summary>向炮台引导通道写入可撤销（TTL/阶段绑定/条件解除）的预站位锚点。</summary>
    PrePosition = 2,

    /// <summary>禁用副作用：命名命令调用。</summary>
    Command = 10,

    /// <summary>禁用副作用：热键触发。</summary>
    Hotkey = 11,

    /// <summary>禁用副作用：设置写入/变更。</summary>
    SettingWrite = 12,

    /// <summary>禁用副作用：任意运行期回调。</summary>
    RuntimeCallback = 13,

    /// <summary>无法识别的输出种类（装载期拒绝并保留原始引用名）。</summary>
    Unknown = 255,
}

/// <summary>早期阶段策略的目标偏好排序口径（与宿主自动选敌优先级同义）。</summary>
public enum TimelineEarlyPolicyTargetPreference : byte
{
    /// <summary>未声明偏好（默认值；该效果必须同时给出有效偏好）。</summary>
    None = 0,

    /// <summary>优先最近敌对目标。</summary>
    Nearest = 1,

    /// <summary>优先最大血量最高目标。</summary>
    HighestMaxHp = 2,

    /// <summary>优先最大血量最低目标。</summary>
    LowestMaxHp = 3,

    /// <summary>优先当前血量最高目标。</summary>
    HighestCurrentHp = 4,

    /// <summary>优先当前血量最低目标。</summary>
    LowestCurrentHp = 5,
}

/// <summary>早期阶段策略的一条输入条件；多个条件同时成立时策略才生效。</summary>
public sealed record TimelineEarlyPolicyCondition
{
    /// <summary>输入种类。</summary>
    public TimelineEarlyPolicyInputKind Kind { get; init; }

    /// <summary>条件引用/比较的阶段 ID（阶段输入与时间窗输入使用）。</summary>
    public string? PhaseId { get; init; }

    /// <summary>阶段相对时间窗起点（毫秒，含）。</summary>
    public long OffsetMs { get; init; }

    /// <summary>阶段相对时间窗宽度（毫秒，左闭右开；缺省 1ms）。</summary>
    public long WindowMs { get; init; } = 1;

    /// <summary>允许的队内位置掩码（槽位输入使用）。</summary>
    public PartyPositionMask Slots { get; init; } = PartyPositionMask.All;

    /// <summary>感知对象的数据 ID 过滤（为空时不限）。</summary>
    public uint? EntityDataId { get; init; }

    /// <summary>感知对象的 BattleNpc 名称 ID 过滤（为空时不限）。</summary>
    public uint? BattleNpcNameId { get; init; }

    /// <summary>感知对象/模板的对象 ID 过滤（为空时不限；一般用于指名感知对象）。</summary>
    public ulong? EntityObjectId { get; init; }

    /// <summary>感知对象是否要求可选（缺省要求可选；<c>false</c> 表示要求不可选）。</summary>
    public bool? Targetable { get; init; } = true;

    /// <summary>感知对象是否要求为 Boss（为空时不限）。</summary>
    public bool? IsBoss { get; init; }

    /// <summary>作者写入的原始引用标识（禁用引用时用于装载期诊断）。</summary>
    public string? Reference { get; init; }

    /// <summary>解析阶段记录的结构错误（非空时由装载期拒绝并原样报告）。</summary>
    public string? ParseError { get; init; }
}

/// <summary>早期阶段策略的一条输出效果。</summary>
public sealed record TimelineEarlyPolicyEffect
{
    /// <summary>输出种类。</summary>
    public TimelineEarlyPolicyEffectKind Kind { get; init; }

    /// <summary>目标偏好口径（仅 <see cref="TimelineEarlyPolicyEffectKind.TargetPreference"/> 使用）。</summary>
    public TimelineEarlyPolicyTargetPreference Preference { get; init; }

    /// <summary>是否暂缓自动选敌（仅 <see cref="TimelineEarlyPolicyEffectKind.SuppressAutoTarget"/> 使用）。</summary>
    public bool SuppressAutoTarget { get; init; } = true;

    /// <summary>预站位锚点 X（yalms；<see cref="AnchorAtPerceivedObject"/> 为真时相对感知对象位置）。</summary>
    public float AnchorX { get; init; }

    /// <summary>预站位锚点 Z（yalms）。</summary>
    public float AnchorZ { get; init; }

    /// <summary>是否以条件命中的感知对象位置作为锚点（而不是固定坐标）。</summary>
    public bool AnchorAtPerceivedObject { get; init; }

    /// <summary>预站位容差（yalms）。</summary>
    public float ToleranceYalms { get; init; } = 1.5f;

    /// <summary>预站位最大绕行距离（yalms；0 表示不限制）。</summary>
    public float MaxDetourYalms { get; init; }

    /// <summary>预站位 TTL（毫秒）；到期或条件解除即撤销。</summary>
    public long TtlMs { get; init; } = 10_000;

    /// <summary>是否绑定当前阶段边界（进入新阶段即撤销）。</summary>
    public bool PhaseBound { get; init; } = true;

    /// <summary>作者写入的原始引用标识（禁用副作用时用于装载期诊断）。</summary>
    public string? Reference { get; init; }

    /// <summary>解析阶段记录的结构错误（非空时由装载期拒绝并原样报告）。</summary>
    public string? ParseError { get; init; }
}

/// <summary>
/// 一条可选的静态阶段策略声明：输入仅限阶段、阶段时间窗、队内槽位与感知对象；
/// 输出仅限目标偏好、禁止自动选敌与可撤销预站位；不携带任何脚本回调。
/// </summary>
public sealed record TimelineEarlyPolicyDeclaration(
    string Id,
    string PhaseId,
    IReadOnlyList<TimelineEarlyPolicyCondition> Conditions,
    IReadOnlyList<TimelineEarlyPolicyEffect> Effects)
{
    /// <summary>解析阶段记录的结构错误（非空时由装载期拒绝并原样报告）。</summary>
    public string? ParseError { get; init; }
}

/// <summary>早期阶段策略在装载期或运行期的拒绝原因。</summary>
public enum TimelineEarlyPolicyRejectionReason : byte
{
    /// <summary>无拒绝，策略已启用。</summary>
    None = 0,

    /// <summary>声明结构无法解析。</summary>
    ParseError = 1,

    /// <summary>缺少策略 ID。</summary>
    MissingId = 2,

    /// <summary>策略 ID 重复。</summary>
    DuplicateId = 3,

    /// <summary>缺少阶段 ID。</summary>
    MissingPhase = 4,

    /// <summary>声明阶段未在阶段图中出现。</summary>
    PhaseNotDeclared = 5,

    /// <summary>输入种类不在允许集合。</summary>
    UnsupportedInput = 6,

    /// <summary>输入引用了选后目标、职业事实、命令、热键、设置写入或运行期回调。</summary>
    ForbiddenInput = 7,

    /// <summary>输出种类不在允许集合。</summary>
    UnsupportedOutput = 8,

    /// <summary>输出引用了命令、热键、设置写入或运行期回调。</summary>
    ForbiddenOutput = 9,

    /// <summary>条件参数非法（时间窗、槽位、感知对象过滤或数量）。</summary>
    InvalidCondition = 10,

    /// <summary>效果参数非法（偏好缺失、预站位坐标/TTL/容差或数量）。</summary>
    InvalidEffect = 11,

    /// <summary>早期策略声明数量超限。</summary>
    TooManyPolicies = 12,

    /// <summary>单条策略条件数量超限。</summary>
    TooManyConditions = 13,

    /// <summary>单条策略效果数量超限。</summary>
    TooManyEffects = 14,

    /// <summary>策略没有任何有效输出。</summary>
    EmptyPolicy = 15,

    /// <summary>运行期求值/应用失败，该策略已被停用。</summary>
    RuntimeFailure = 16,
}

/// <summary>一条早期阶段策略的装载期/运行期诊断：Reason 为 None 表示启用，其余表示被拒绝或停用。</summary>
public sealed record TimelineEarlyPolicyDiagnostic(
    string PolicyId,
    TimelineEarlyPolicyRejectionReason Reason,
    string Message,
    string? Reference = null)
{
    /// <summary>该策略是否处于启用状态。</summary>
    public bool IsEnabled => Reason == TimelineEarlyPolicyRejectionReason.None;
}

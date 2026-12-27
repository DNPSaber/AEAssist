namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>稳定包标识。</summary>
public readonly record struct PackageId(
    // 包标识字符串。
    string Value);
/// <summary>稳定循环标识。</summary>
public readonly record struct RotationId(
    // 循环标识字符串。
    string Value);
/// <summary>循环的稳定纯值身份。</summary>
public readonly record struct RotationIdentity(
    // 所属包标识。
    PackageId PackageId,
    // 循环标识。
    RotationId RotationId)
{
    /// <summary>格式化为 "包::循环" 文本。</summary>
    public override string ToString() => $"{PackageId.Value}::{RotationId.Value}";
}
/// <summary>回调触发来源种类（用于 InvocationIdentity 区分同键不同来源）。</summary>
public enum InvocationKind : byte
{
    /// <summary>常规 resolver 解析。</summary>
    Resolver,
    /// <summary>命名命令触发。</summary>
    NamedCommand,
    /// <summary>plan 流程。</summary>
    Plan,
    /// <summary>plan 单步回调。</summary>
    PlanStep,
    /// <summary>优先级请求来源。</summary>
    PriorityRequestSource,
    /// <summary>热键触发。</summary>
    Hotkey,
    /// <summary>外部 timeline 触发。</summary>
    Timeline,
    /// <summary>生命周期回调（进入/退出等）。</summary>
    Lifecycle,
    /// <summary>每帧更新回调（无论是否战斗）。</summary>
    Update,
    /// <summary>执行事件回调。</summary>
    ExecutionEvent,
    /// <summary>v3 候选构建回调（附加到普通 Gcd/Ogcd resolver 键）。</summary>
    CandidateBuild,
    /// <summary>v3 纯前瞻回调（每次有效决策至多一次）。</summary>
    Outlook
}

/// <summary>回调的唯一身份：rotation + 来源种类 + 稳定键。</summary>
public readonly record struct InvocationIdentity(
    // 所属 rotation。
    RotationIdentity Rotation,
    // 触发来源种类。
    InvocationKind Kind,
    // 稳定键（resolver 诊断键 / 命令名等）。
    string Key);

/// <summary>plan 激活的唯一 id（宿主签发）。</summary>
public readonly record struct ActivationId(
    // 激活序号。
    long Value);

/// <summary>优先级请求的唯一 id（宿主签发）。</summary>
public readonly record struct RequestId(
    // 请求序号。
    long Value);

/// <summary>ACR 契约 ABI 版本常量：用于宿主加载包时的显式版本握手。</summary>
public static class CombatRoutineContractVersion
{
    /// <summary>当前契约 ABI 版本。</summary>
    public const int Current = 3;

    /// <summary>宿主支持的最低契约 ABI 版本。</summary>
    public const int MinSupported = 1;
}

/// <summary>包入口构造前可读取的程序集级声明：声明 package id 与契约 ABI 版本。</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class CombatRoutinePackageAttribute(string packageId) : Attribute
{
    public string PackageId { get; } = packageId;

    /// <summary>
    /// 包编译所针对的契约 ABI 版本。属性初值为 <see cref="CombatRoutineContractVersion.Current"/>，
    /// 但宿主加载时按程序集自定义特性的命名参数解析：未显式写 <c>ContractVersion = ...</c> 的旧包按版本 1 校验，
    /// 不会因宿主提升 <see cref="CombatRoutineContractVersion.Current"/> 自动获得新能力。
    /// </summary>
    public int ContractVersion { get; init; } = CombatRoutineContractVersion.Current;
}

/// <summary>不包含实现类型的循环目录项。</summary>
public sealed record RotationInfo(
    // 循环稳定标识。
    RotationId RotationId,
    // 显示名称。
    string Name,
    // 作者名。
    string Author,
    // 支持的职业列表（值 = ClassJob RowId，见 <see cref="JobId"/>）。
    IReadOnlyList<JobId> SupportedJobs,
    // 最低等级。
    int MinLevel = 1,
    // 最高等级。
    int MaxLevel = 100,
    // 类型标签（如 "Combat"）。
    string Kind = "Combat")
{
    /// <summary>适用内容类型；默认 Both（日常与高难通用），旧包不声明时行为不变。</summary>
    public RotationContentKind ContentKind { get; init; } = RotationContentKind.Both;
}

/// <summary>每个 ACR DLL 唯一的入口。</summary>
public interface IRoutinePackage
{
    PackageId PackageId { get; }
    IReadOnlyList<RotationInfo> GetRotations();
    Rotation CreateRotation(RotationId rotationId);
}

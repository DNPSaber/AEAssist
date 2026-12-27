using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine;

// 标记"哪一次加载"。只给宿主自己用，Contracts 里看不到这个类型，ACR 作者也拿不到。
//
// Generation 是整个类型的重点：同一个目录重载两次，两个 key 必须永不相等。CombatScheduler 的
// publication 校验、CombatRoutineService 的 timeline owner 校验、PriorityRequestQueue 和
// BindingDispatcher 的陈旧请求拒绝，全都靠它——同目录重载时目录名是一样的，只有序号能区分。
// 把 Generation 当成冗余去掉，这几处防线就一起没了。
//
// FolderName 只给诊断输出和 ALC 命名用，不参与身份判断。
public readonly record struct PackageSessionKey
{
    private static long _sequence;
    private PackageSessionKey(string folderName, long generation) { FolderName = folderName; Generation = generation; }
    public string FolderName { get; }
    public long Generation { get; }
    public static PackageSessionKey Create(string folderName) => new(folderName, Interlocked.Increment(ref _sequence));
    public override string ToString() => $"{FolderName}#{Generation}";
}

// 包加载/回调失败的原因类别（宿主内部，非 ABI）。
public enum PackageResultReason : byte
{
    /// <summary>无错误。</summary>
    None,
    /// <summary>包入口无效。</summary>
    InvalidEntry,
    /// <summary>包定义无效。</summary>
    InvalidDefinition,
    /// <summary>准备阶段失败。</summary>
    PrepareFailed,
    /// <summary>回调被业务拒绝。</summary>
    CallbackRejected,
    /// <summary>回调执行失败。</summary>
    CallbackFailed,
    /// <summary>宿主正在关闭。</summary>
    Closing,
    /// <summary>作者读设置出错（key 没声明过，或 reader 与控件类型对不上）。</summary>
    SettingFault,
    /// <summary>包声明的契约 ABI 版本不在宿主支持范围内。</summary>
    IncompatibleContractVersion
}

// ACR 加载结果的类别。
public enum RotationLoadState
{
    /// <summary>加载成功。</summary>
    Loaded,
    /// <summary>加载失败。</summary>
    Failed
}

// 单个 ACR 文件夹的加载记录（文件夹、路径、状态、消息与原因）。
public sealed class RotationLoadRecord
{
    public RotationLoadRecord(string folderName, string folderPath, string? assemblyPath, RotationLoadState state, string message, PackageSessionKey sessionKey = default, PackageResultReason reason = PackageResultReason.None)
    {
        FolderName = folderName;
        FolderPath = folderPath;
        AssemblyPath = assemblyPath;
        State = state;
        Message = message;
        SessionKey = sessionKey;
        Reason = reason;
    }

    public string FolderName { get; }
    public string FolderPath { get; }
    public string? AssemblyPath { get; }
    public RotationLoadState State { get; }
    public string Message { get; }
    public PackageSessionKey SessionKey { get; }
    public PackageResultReason Reason { get; }
}

// 已加载的 rotation 会话：元数据 + 回调宿主 + 作者 UI + 稳定身份。
public sealed class LoadedRotation
{
    public LoadedRotation(string folderName, string assemblyPath, IRotationCallbackHost rotation, IRotationUiSession ui, RotationIdentity identity, PackageSessionKey sessionKey, bool isBundled = false)
    {
        FolderName = folderName;
        AssemblyPath = assemblyPath;
        Rotation = rotation;
        Ui = ui;
        Identity = identity;
        SessionKey = sessionKey;
        IsBundled = isBundled;
    }

    public string FolderName { get; }
    public string AssemblyPath { get; }
    public IRotationCallbackHost Rotation { get; }
    public IRotationUiSession Ui { get; }
    public RotationIdentity Identity { get; }
    public PackageSessionKey SessionKey { get; }
    /// <summary>是否从插件内置只读 ACR 目录加载。</summary>
    public bool IsBundled { get; }
    public string Key => Identity.ToString();
    public IReadOnlyList<JobId> SupportedJobs => Rotation.SupportedJobs;
    public int MinLevel => Rotation.MinLevel;
    public int MaxLevel => Rotation.MaxLevel;
    public string Kind => Rotation.Kind;
    public RotationContentKind ContentKind => Rotation.ContentKind;
    /// <summary>包显式声明的契约 ABI 版本（未标版本/测试兼容无特性按 1）。</summary>
    public int ContractVersion => Rotation.ContractVersion;
    // 内置 ACR 仅显示名称，第三方 ACR 保留作者以便区分同名循环。
    public string DisplayName => string.IsNullOrWhiteSpace(Rotation.Author) || Rotation.Author == "AEAssist4"
        ? Rotation.Name
        : $"{Rotation.Name} ({Rotation.Author})";
}

// RotationManager 的不可变状态快照（供 UI 渲染）。
public sealed class RotationManagerSnapshot
{
    public required string AcrRootDirectory { get; init; }
    /// <summary>只读内置 ACR 根目录（与 <see cref="AcrRootDirectory"/> 相同时为 null）。</summary>
    public string? BundledAcrRootDirectory { get; init; }
    public required int LoadedFolderCount { get; init; }
    public required int LoadedRotationCount { get; init; }
    public required LoadedRotation? CurrentRotation { get; init; }
    public string? CurrentRotationKey => CurrentRotation?.Key;
    public required IReadOnlyList<LoadedRotation> LoadedRotations { get; init; }
    public required IReadOnlyList<RotationLoadRecord> Records { get; init; }
}

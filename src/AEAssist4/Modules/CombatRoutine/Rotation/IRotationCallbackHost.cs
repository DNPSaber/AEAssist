using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Modules;

namespace AEAssist4.CombatRoutine;

// 生命周期通知（Enter/Exit）的调用结果：携带失败详情，供 selection 失败判定与日志输出。
public readonly record struct LifecycleNoticeResult(
    // 回调是否成功执行；作者没声明这个时机、或 rotation 已被设置故障停用时也为 true（见 FaultDetail 的说明）。
    bool Succeeded,
    // 失败详情（"异常类型: 原文"）；成功时为 null。
    string? FaultDetail)
{
    /// <summary>成功。也用于"没有作者代码要跑"的两种短路：作者没声明该时机、rotation 已被设置故障停用。</summary>
    public static LifecycleNoticeResult Success => new(true, null);
    /// <summary>失败，附作者异常的详情（异常类型 + 原文）。</summary>
    public static LifecycleNoticeResult Faulted(string detail) => new(false, detail);
}

// 调度器消费的宿主侧 rotation 回调门面（internal 供 Core 与测试使用；生产实现为 PackageRotationProxy）。
// OnEnter/OnExit 异常已在边界隔离为 LifecycleNoticeResult，调用方无需再包 try/catch。
public interface IRotationCallbackHost : IDisposable, IAoeTargetingProvider
{
    AoeTargetingDecision IAoeTargetingProvider.SelectAoeTarget(in CombatFrame frame, AoeTargetingContext targets, long epoch) => default;
    bool SupportsMitigation => false;
    MitigationAction? ResolveMitigation(ICombatFrame frame, MitigationRequest request, long epoch) => null;
    bool SupportsTankBusterMitigation => false;
    bool IncludePartyTankBusterTargets => false;
    bool ManagesAutoTrueNorth => false;
    MitigationAction? ResolveTankBusterMitigation(ICombatFrame frame, MitigationRequest request, long epoch) => null;
    string Name { get; }
    string Author { get; }
    IReadOnlyList<JobId> SupportedJobs => [];
    int MinLevel => 1;
    int MaxLevel => 100;
    string Kind => "Combat";
    RotationContentKind ContentKind => RotationContentKind.Both;
    IReadOnlyList<ResolverRegistration> ResolverRegistrations => [];
    IReadOnlyList<PlanDefinition> Plans => [];
    IReadOnlyList<Command> NamedCommands => [];
    PackageSessionKey SessionKey => default;
    ActionCatalog ActionCatalog => ActionCatalog.Empty;
    IReadOnlyList<ICustomUiTab> CustomUiTabs => [];
    /// <summary>本 rotation 声明的自定义 UI 页签名称键（按声明顺序；只存纯字符串，不持有包对象引用）。</summary>
    IReadOnlyList<string> CustomUiTabKeys => [];
    /// <summary>在租约与异常限流保护下绘制指定的自定义 UI 页签。</summary>
    void DrawCustomUiTab(string tabNameKey, ICustomUiTabContext context) { }
    /// <summary>本 rotation 声明的独立工具面板元数据（只存纯值与字符串，不持有包对象引用）。</summary>
    IReadOnlyList<StandalonePanelDescriptor> StandalonePanels => [];
    /// <summary>在租约与异常限流保护下绘制指定的独立工具面板。</summary>
    void DrawStandalonePanel(string panelKey, IAcrPanelContext context) { }
    /// <summary>本 rotation 声明的命名事实；时间轴条件按名字读它们。</summary>
    IReadOnlyList<RotationFactDeclaration> FactDeclarations => [];
    /// <summary>本 rotation 当前的命名事实值；时间轴 Tick 时读它。</summary>
    ITimelineFactSource? FactSource => null;
    IReadOnlyDictionary<string, SettingValue>? SettingsValues { get => null; set { } }
    /// <summary>设置读取出错（读了没声明的 key 或类型不符）后置位；置位后宿主不再给这个 rotation 派发回调，重载才能恢复。</summary>
    bool Faulted => false;
    /// <summary>故障详情，供 UI 显示。</summary>
    string? FaultDetail => null;
    ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch);
    PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation) => PlanStepResult.Wait;
    NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch) => NamedCommandResult.Rejected;
    /// <summary>调用命名命令并传入可选时间轴参数。</summary>
    NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch, IReadOnlyDictionary<string, TimelineValue>? arguments)
        => InvokeNamedCommand(frame, commandName, epoch);
    /// <summary>"进入"通知：rotation 被选中时调用一次。失败时返回 <see cref="LifecycleNoticeResult.Faulted"/>，不抛。</summary>
    LifecycleNoticeResult OnEnter() => LifecycleNoticeResult.Success;
    /// <summary>"退出"通知：停手、切职、被替换或会话关闭前调用一次。失败时返回 <see cref="LifecycleNoticeResult.Faulted"/>，不抛。</summary>
    LifecycleNoticeResult OnExit() => LifecycleNoticeResult.Success;
    /// <summary>
    /// Enter 失败后用于补偿清理的 Exit 调用：穿透 faulted 短路（如 Enter 抛 SettingAccessException 置位后仍须尝试一次 Exit）。
    /// 子类应重写 <see cref="OnExit"/>，勿改动本转发签名。
    /// </summary>
    LifecycleNoticeResult OnExitForFailedSelection()
        => OnExit();
    void OnUpdate(ICombatFrame frame, long epoch) { }
    /// <summary>本 rotation 是否声明了指定键的设置项（用于框架共通技能让位判定）。</summary>
    bool HasDeclaredSetting(string key) => false;
    /// <summary>从当前 rotation 命名事实读取主动预报的近战身位（0=无, 1=背, 2=侧, 3=正）；未上报或无效时返回 null。</summary>
    byte? TryReadDesiredPositional() => null;
    /// <summary>
    /// 提交前被宿主拒绝（如 ValidateLive / 请求门 / 冻结失败）的只读通知，用于弥补 resolver 来源无执行事件的观测盲区。
    /// </summary>
    /// <param name="actionKey">被拒的动作声明键。</param>
    /// <param name="errorCode">宿主给出的拒绝码（`ValidateLive` / 请求门 / 冻结失败等）。</param>
    /// <param name="frame">当帧；只在本次回调内有效。</param>
    void OnSubmissionFailed(ActionCatalogKey actionKey, AEAssist4.CombatRoutine.Contracts.ErrorCode errorCode, ICombatFrame frame) { }
    void OnExecutionEvent(ExecutionEvent executionEvent, ICombatFrame frame) { }

    // ── v3 协作能力（仅声明契约版本 3 且显式注册的包启用；旧包默认实现保持不支持）──

    /// <summary>包显式声明的契约 ABI 版本（未标版本按 1）；仅版本 3 可启用协作回调。</summary>
    int ContractVersion => CombatRoutineContractVersion.MinSupported;
    /// <summary>指定 resolver 键是否启用了 v3 候选路径（声明 v3 且候选构建/受理回调均已注册）。</summary>
    bool SupportsCandidates(string resolverKey) => false;
    /// <summary>是否声明并启用了 v3 纯前瞻回调。</summary>
    bool SupportsOutlook => false;
    /// <summary>
    /// 调用候选构建回调（供 B09 调度候选路径）：只读帧/视图并写入预分配槽，不切目标、不提交动作、不写资源。
    /// 非候选键返回 <see cref="CandidateBuildOutcome.Unsupported"/>；旧键继续走 <see cref="Resolve"/>。
    /// </summary>
    CandidateBuildResult BuildCandidates(ICombatFrame frame, string resolverKey, long epoch) => CandidateBuildResult.Unsupported;
    /// <summary>
    /// 通知某 resolver 键的获选候选已受理（请求受理且记账后由调度器调用一次）；返回回调是否成功执行。
    /// 失败不撤销已发请求，也不得重发或重复通知。
    /// </summary>
    bool NotifyCandidateAccepted(string resolverKey, in AcceptedCandidate accepted) => false;
    /// <summary>调用纯前瞻回调（有效决策时至多一次）；只读帧/视图并返回纯计划，不产生动作。</summary>
    OutlookInvocationResult InvokeOutlook(ICombatFrame frame, long epoch) => OutlookInvocationResult.Unsupported;
}

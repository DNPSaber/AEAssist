using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>副本自动刷本入口模式。</summary>
public enum DutyEntryMode : byte
{
    /// <summary>亲信战友。</summary>
    Trust = 0,

    /// <summary>剧情辅助器。</summary>
    DutySupport = 1,

    /// <summary>常规任务搜索器。</summary>
    DutyFinder = 2
}

/// <summary>亲信战友编队策略。</summary>
public enum DutyRosterStrategy : byte
{
    /// <summary>均衡练级。</summary>
    BalancedLeveling = 0,

    /// <summary>最低等级优先。</summary>
    LowestLevelFirst = 1,

    /// <summary>固定编队。</summary>
    FixedRoster = 2,

    /// <summary>沿用游戏默认编队（不覆盖 NPC 选择）。</summary>
    GameDefault = 3
}

/// <summary>副本目标选择方式。</summary>
public enum DutySelectionMode : byte
{
    /// <summary>自动升级模式：自动匹配当前可进的最高等级副本并持续升级至目标等级（默认 100 级）；配置自定义候选池时按候选池择优。</summary>
    AutoByLevel = 0,

    /// <summary>自由模式：显式指定单个目标副本并按设定次数重复运行。</summary>
    SpecificDuty = 1,

    /// <summary>兼容旧版配置值：等同于 <see cref="AutoByLevel"/>，规范化时自动合并迁移。</summary>
    AutoLevelCandidates = 2
}

/// <summary>热重载后的节点续接模式。</summary>
public enum DutyFlowResumeMode : byte
{
    /// <summary>按原节点 ID 精确续接。</summary>
    ByOriginalNodeId = 0,

    /// <summary>按玩家当前 3D 位置与已击败首领自动匹配最近有效节点。</summary>
    NearestValidNode = 1,

    /// <summary>按调试面板手动指定的节点下标恢复。</summary>
    ManualNodeIndex = 2
}

/// <summary>战利品自动掷骰规则。</summary>
public enum DutyLootRule : byte
{
    /// <summary>可需求则需求，否则贪婪。</summary>
    NeedThenGreed = 0,

    /// <summary>全部贪婪。</summary>
    GreedOnly = 1,

    /// <summary>全部放弃。</summary>
    PassAll = 2,

    /// <summary>忽略战利品。</summary>
    Ignore = 3
}

/// <summary>单件战利品掷骰动作。</summary>
public enum DutyLootAction : byte
{
    /// <summary>需求。</summary>
    Need = 0,

    /// <summary>贪婪。</summary>
    Greed = 1,

    /// <summary>放弃。</summary>
    Pass = 2
}

/// <summary>排本队列状态。</summary>
public enum DutyQueueState : byte
{
    /// <summary>未排队。</summary>
    Idle = 0,

    /// <summary>排队匹配中。</summary>
    Queued = 1,

    /// <summary>进本确认窗已弹出。</summary>
    ConfirmOpen = 2,

    /// <summary>正在切入副本。</summary>
    Entering = 3
}

/// <summary>待掷骰战利品快照。</summary>
public readonly record struct DutyPendingLootItem(
    int SlotIndex,
    bool CanNeed,
    bool CanGreed,
    bool CanPass,
    bool AlreadyRolled);

/// <summary>亲信战友候选队员信息。</summary>
public readonly record struct DutyTrustMember(byte MemberId, byte Level);

/// <summary>按等级段选择副本的规则项。</summary>
public sealed class DutyLevelBandRule
{
    /// <summary>最低适用等级（含）。</summary>
    public int MinLevel { get; set; } = 1;

    /// <summary>最高适用等级（含）。</summary>
    public int MaxLevel { get; set; } = 100;

    /// <summary>目标 TerritoryId。</summary>
    public uint TerritoryId { get; set; }

    /// <summary>目标 ContentFinderConditionId（0 时取流程文档默认值）。</summary>
    public uint ContentFinderConditionId { get; set; }

    /// <summary>可选目标 DutyKey。</summary>
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>判断等级是否命中本规则。</summary>
    public bool MatchesLevel(int level) => level >= MinLevel && level <= MaxLevel;
}

/// <summary>任务搜索器排本选项。</summary>
public readonly struct DutyQueueOptions
{
    /// <summary>是否解除人数限制。</summary>
    public bool Unsynced { get; init; }

    /// <summary>是否最低品级同步。</summary>
    public bool MinimumItemLevel { get; init; }

    /// <summary>是否关闭超越之力。</summary>
    public bool NoEcho { get; init; }

    /// <summary>是否等级同步。</summary>
    public bool LevelSync { get; init; }
}

/// <summary>外层自动进退本循环方案。</summary>
public sealed class DutyCyclePlan
{
    /// <summary>自动升级模式默认满级上限（FFXIV 7.x 当前满级 100 级）。</summary>
    public const int DefaultMaxLevel = 100;

    /// <summary>入口模式。</summary>
    public DutyEntryMode EntryMode { get; set; } = DutyEntryMode.DutySupport;

    /// <summary>目标刷本次数（0 表示无限循环）。</summary>
    public int TargetRunCount { get; set; } = 1;

    /// <summary>通关后退本延迟秒数。</summary>
    public float ExitDutyDelaySec { get; set; } = 3f;

    private float? _cooldownOverride;

    /// <summary>轮间阶段启用时的额外等待。默认读取阶段设置，兼容直接指定秒数的运行方案。</summary>
    public float CooldownBetweenRunsSec
    {
        get => LoopOptions.Enabled(DutyLoopPhase.Between) ? _cooldownOverride ?? LoopOptions.BetweenDelaySec : 0f;
        set => _cooldownOverride = value;
    }

    /// <summary>排本重试间隔秒数。</summary>
    public float QueueRetryIntervalSec { get; set; } = 5f;

    /// <summary>目标选本模式（默认按等级自动匹配）。</summary>
    public DutySelectionMode SelectionMode { get; set; } = DutySelectionMode.AutoByLevel;

    /// <summary>指定副本模式的 TerritoryId（0 表示未指定）。</summary>
    public uint TargetTerritoryId { get; set; }

    /// <summary>指定副本模式的 ContentFinderConditionId（0 表示取文档默认值）。</summary>
    public uint TargetConditionId { get; set; }

    /// <summary>指定副本模式的 DutyKey。</summary>
    public string TargetDutyKey { get; set; } = string.Empty;

    /// <summary>指定副本模式的配置来源标识（空串表示沿用默认分层覆盖优先级）。</summary>
    public string TargetSourceId { get; set; } = string.Empty;

    /// <summary>自动升级模式的目标等级上限（0 或未设时按默认满级 100 级处理；1..100 达到后自动结束循环）。</summary>
    public int AutoLevelTargetLevel { get; set; } = DefaultMaxLevel;

    /// <summary>本次启动时的职业顺序，null 表示只练当前职业。</summary>
    public DutyLevelJob[]? LevelJobs { get; set; }

    /// <summary>队列中明确不可用的职业默认跳过，关闭时遇到异常立即停止。</summary>
    public bool SkipUnavailableLevelJobs { get; set; } = true;

    internal DutyCyclePlan ForLevelJob(int target)
    {
        var copy = (DutyCyclePlan)MemberwiseClone();
        copy.AutoLevelTargetLevel = target;
        return copy;
    }

    /// <summary>自动升级模式的用户自选候选副本列表。</summary>
    public List<DutyFlowCandidateSpec> AutoLevelCandidates { get; set; } = [];

    /// <summary>亲信战友编队策略。</summary>
    public DutyRosterStrategy RosterStrategy { get; set; } = DutyRosterStrategy.GameDefault;

    /// <summary>固定编队队员 ID 列表。</summary>
    public List<byte> FixedTrustMemberIds { get; set; } = [];

    /// <summary>开启首领场地中的宝箱，包括通关后出现的宝箱。</summary>
    public bool OpenBossChests { get; set; } = true;

    /// <summary>开启首领场地外的沿途宝箱。</summary>
    public bool OpenNonBossChests { get; set; } = true;

    /// <summary>战利品掷骰规则。</summary>
    public DutyLootRule LootRule { get; set; } = DutyLootRule.NeedThenGreed;

    /// <summary>任务搜索器选项。</summary>
    public DutyQueueOptions QueueOptions { get; set; }

    /// <summary>等级段选本规则（自上而下首条命中）。</summary>
    public List<DutyLevelBandRule> LevelBandRules { get; set; } = [];

    /// <summary>进本前战备维护配置。</summary>
    public DutyPrepOptions PrepOptions { get; set; } = new();

    /// <summary>副本外的循环维护选项。</summary>
    public DutyLoopOptions LoopOptions { get; set; } = new();
}

/// <summary>外层自动进退本循环状态。</summary>
public enum DutyCycleState : byte
{
    /// <summary>已停止。</summary>
    Stopped = 0,

    /// <summary>从 <see cref="DutyFlowCatalog"/> 选择目标副本。</summary>
    SelectingDuty = 1,

    /// <summary>执行战备检查与维护（推荐装备/修理/精炼/消耗品）。</summary>
    Preparing = 2,

    /// <summary>请求打开对应入口面板。</summary>
    OpeningPanel = 3,

    /// <summary>发起排本请求。</summary>
    Queueing = 4,

    /// <summary>等待匹配或确认窗。</summary>
    WaitingForMatch = 5,

    /// <summary>已确认进本，等待切入副本。</summary>
    EnteringDuty = 6,

    /// <summary>已在副本内，驱动 <see cref="DutyFlowEngine"/>。</summary>
    RunningDuty = 7,

    /// <summary>通关后掷骰战利品。</summary>
    PostDutyLooting = 8,

    /// <summary>等待退本延迟。</summary>
    WaitingExitDelay = 9,

    /// <summary>发起退本并等待离开副本。</summary>
    LeavingDuty = 10,

    /// <summary>两轮之间的冷却等待。</summary>
    CooldownBetweenRuns = 11,

    /// <summary>达到目标刷本次数正常结束。</summary>
    Finished = 12,

    /// <summary>不可恢复错误或未找到匹配副本。</summary>
    Error = 13,

    /// <summary>副本外等待背包检查、交装或军票兑换。</summary>
    LoopMaintenance = 14,

    /// <summary>在副本外等待切职确认。</summary>
    SwitchingJob = 15
}

/// <summary>进退本外层循环宿主端口契约。</summary>
public interface IDutyCyclePort
{
    /// <summary>读取未同步的实际职业等级。未解锁返回 0，不可读返回 null。</summary>
    int? ReadJobLevel(byte jobId) => null;

    /// <summary>只读检查已保存的职业套装，不提交换装请求。</summary>
    DutyLevelJobIssue CheckLevelJobGearset(byte jobId) => DutyLevelJobIssue.None;

    /// <summary>只提交切换请求，成功后仍须通过新帧确认。</summary>
    DutyFlowPortResult EquipLevelJob(byte jobId) => DutyFlowPortResult.Failed("Gearsets unavailable");
    /// <summary>仅当确认是练级随机中的迷宫时返回 true。</summary>
    bool IsLevelingDungeon(uint contentFinderConditionId) => false;

    /// <summary>打开指定入口模式的副本面板。</summary>
    DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode);

    /// <summary>发起排本请求。</summary>
    DutyFlowPortResult QueueDuty(
        DutyEntryMode entryMode,
        uint contentFinderConditionId,
        ReadOnlySpan<byte> trustMemberIds,
        in DutyQueueOptions options);

    /// <summary>查询当前排本队列状态。</summary>
    DutyQueueState GetQueueState();

    /// <summary>取消当前排本。</summary>
    void CancelQueue();

    /// <summary>确认进本弹窗。</summary>
    DutyFlowPortResult ConfirmDutyEntry();

    /// <summary>发起退本。</summary>
    DutyFlowPortResult LeaveDuty(bool forced);

    /// <summary>拷贝当前待掷骰战利品列表。</summary>
    int CopyPendingLoot(Span<DutyPendingLootItem> destination);

    /// <summary>对指定战利品槽位执行掷骰。</summary>
    DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action);
}

/// <summary>外层自动进退本循环单帧输入上下文。</summary>
public readonly struct DutyCycleContext
{
    /// <summary>与等级来自同一帧的当前职业。</summary>
    public byte PlayerJobId { get; init; }

    /// <summary>玩家当前等级。</summary>
    public byte PlayerLevel { get; init; }

    /// <summary>玩家当前平均装等；0 表示未知（不做装等过滤）。</summary>
    public int PlayerItemLevel { get; init; }

    /// <summary>按 ContentFinderConditionId 查询副本需求装等；null 或返回 0 表示无需求/未知。</summary>
    public Func<uint, int>? DutyItemLevelRequired { get; init; }

    /// <summary>按 ContentFinderConditionId 查询副本是否已解锁；null 表示不做解锁过滤。</summary>
    public Func<uint, bool>? IsDutyUnlocked { get; init; }

    /// <summary>按候选条目（含精确 SourceId）解析流程文档；null 时回退到目录按 TerritoryId/DutyKey 查找。</summary>
    public Func<DutyFlowCandidateSpec, DutyFlowDocument?>? ResolveCandidateFlow { get; init; }

    /// <summary>对应排本面板当前是否已打开。</summary>
    public bool IsDutyPanelOpen { get; init; }

    /// <summary>可选亲信候选队员表。</summary>
    public ReadOnlyMemory<DutyTrustMember> TrustCandidates { get; init; }

    /// <summary>当前消耗品增益快照。</summary>
    public DutyConsumableSnapshot Consumables { get; init; }

    /// <summary>单局副本流程上下文。</summary>
    public DutyFlowContext FlowContext { get; init; }
}

/// <summary>外层进退本循环单帧输出快照。</summary>
public readonly record struct DutyCycleStepResult(
    DutyCycleState State,
    uint SelectedTerritoryId,
    uint SelectedConditionId,
    int CompletedRuns,
    int TargetRuns,
    string ErrorDetail,
    DutyPrepStatus PrepStatus,
    DutyFlowStepResult FlowResult)
{
    /// <summary>当帧唯一有效的移动请求：战备阶段来自战备，副本推进与通关后开箱来自流程，其余阶段为空。</summary>
    public DutyFlowMoveRequest MoveRequest => State switch
    {
        DutyCycleState.Preparing => PrepStatus.MoveRequest,
        DutyCycleState.RunningDuty or DutyCycleState.PostDutyLooting or DutyCycleState.WaitingExitDelay => FlowResult.MoveRequest,
        _ => DutyFlowMoveRequest.None
    };
}

/// <summary>外层自动进退本循环只读调试快照。</summary>
public readonly record struct DutyCycleDebugSnapshot(
    DutyCycleState State,
    bool IsPaused,
    DutyEntryMode EntryMode,
    DutySelectionMode SelectionMode,
    uint SelectedTerritoryId,
    uint SelectedConditionId,
    string SelectedDutyKey,
    string SelectedDisplayName,
    int CompletedRuns,
    int TargetRuns,
    int ConsecutiveAbortedRuns,
    int QueueAttemptsWithoutQueue,
    float StateElapsedSec,
    DutyFoodIssue FoodIssue,
    bool IsNpcRepairWindowInUse,
    string ErrorDetail,
    DutyPrepStatus LastPrepStatus,
    DutyFlowDebugSnapshot FlowSnapshot);

/// <summary>
/// 亲信/剧情辅助器/常规排本通用外层进退本状态机。
/// 仅从目录驱动的 <see cref="DutyFlowCatalog"/> 选本，无任何硬编码副本目录。
/// </summary>
public sealed partial class DutyCycleOrchestrator
{
    private const float EnterDutyTimeoutSec = 60f;
    private const float EnterDutyIdleGraceSec = 5f;
    private const float ConfirmDutyRetryIntervalSec = 0.5f;
    private const float CompletionConfirmTimeoutSec = 60f;
    private const float LootTimeoutSec = 30f;
    private const float LeaveDutyTimeoutSec = 60f;
    private const int MaxConsecutiveAbortedRuns = 3;
    // 按默认 5 秒重试间隔约一分钟。
    private const int MaxQueueAttemptsWithoutQueue = 12;

    private readonly DutyFlowCatalog _catalog;
    private readonly IDutyCyclePort _port;
    private readonly PrepAndRecoveryPlanner _prepPlanner;
    private readonly DutyLoopMaintenance _loop;
    private DutyPrepOptions _phasePrep = new();
    private int _maintenanceIndex;
    private bool _awaitingAfterLanding;
    private DutyMaintenanceStep? _maintenanceStep;
    private bool _checkedGoalsAfterExit;
    private int? _itemLevelBeforeGear;
    private readonly DutyFlowEngine _flowEngine;

    private readonly DutyPendingLootItem[] _lootScratch = new DutyPendingLootItem[16];
    private readonly byte[] _rosterScratch = new byte[3];

    private DutyCyclePlan _plan = new();
    private DutyCycleState _state = DutyCycleState.Stopped;
    private DutyFlowDocument? _selectedDocument;
    private uint _selectedConditionId;
    private string _selectedSourceId = string.Empty;
    private int _completedRuns;
    private bool _abortedCurrentRun;
    private int _consecutiveAbortedRuns;
    private float _flowCompletedSec = float.NegativeInfinity;
    private float _lastFlowCompletedTickSec = float.NegativeInfinity;
    private float _postDutyLootRollStartSec = float.NegativeInfinity;
    private string _errorDetail = string.Empty;
    private float _stateEnteredSec;
    private float _remainingLootSec;
    private float _lastLootTick;
    private bool _lootSuspended;
    private float _lastQueueAttemptSec = float.NegativeInfinity;
    private (float Until, bool Blocked) _collectionWait;
    private float _lastConfirmAttemptSec = float.NegativeInfinity;
    private float _enteringIdleSinceSec = float.NegativeInfinity;
    private int _queueAttemptsWithoutQueue;
    private DutyPrepStatus _lastPrepStatus;
    private bool _isPaused;
    private float _pausedAtSec = float.NegativeInfinity;

    /// <summary>构造外层进退本编排器。</summary>
    public DutyCycleOrchestrator(
        DutyFlowCatalog catalog,
        IDutyCyclePort port,
        PrepAndRecoveryPlanner prepPlanner,
        DutyFlowEngine flowEngine,
        IDutyLoopPort? loopPort = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _prepPlanner = prepPlanner ?? throw new ArgumentNullException(nameof(prepPlanner));
        _flowEngine = flowEngine ?? throw new ArgumentNullException(nameof(flowEngine));
        _loop = new DutyLoopMaintenance(loopPort);
    }

    /// <summary>当前循环状态。</summary>
    public DutyCycleState State => _state;

    /// <summary>本次只执行指定阶段。完成或失败后保留此标记，直到停止或启动新任务。</summary>
    public bool MaintenanceOnly { get; private set; }

    private bool Active => _state is not (DutyCycleState.Stopped or DutyCycleState.Finished or DutyCycleState.Error);

    /// <summary>当前执行的循环维护阶段。</summary>
    public DutyLoopPhase LoopPhase => _loop.Phase;

    /// <summary>当前排定的步骤。维护中为空表示最终背包空格检查。</summary>
    public DutyMaintenanceStep? MaintenanceStep => LoopPhase == DutyLoopPhase.None ? null : _maintenanceStep;

    /// <summary>当前维护动作或等待原因。</summary>
    public string LoopStatus => _loop.Status;

    /// <summary>当前选中的副本键（无选中时为空串）。</summary>
    public string SelectedDutyKey => _selectedDocument?.DutyKey ?? string.Empty;

    /// <summary>当前是否处于原地暂停状态。</summary>
    public bool IsPaused => _isPaused;

    /// <summary>当前选中的 ContentFinderConditionId。</summary>
    public uint SelectedConditionId => _selectedConditionId;

    /// <summary>当前选中的配置来源标识（空串表示默认分层来源）。</summary>
    public string SelectedSourceId => _selectedSourceId;

    /// <summary>当前生效的循环方案。</summary>
    public DutyCyclePlan Plan => _plan;

    /// <summary>已完成刷本次数。</summary>
    public int CompletedRuns => _completedRuns;

    /// <summary>本轮排本前没有吃上食物的原因。</summary>
    public DutyFoodIssue FoodIssue => _prepPlanner.FoodIssue;

    /// <summary>NPC 修理窗口是否可能仍打开。</summary>
    public bool IsNpcRepairWindowInUse => _prepPlanner.IsNpcRepairWindowInUse;

    /// <summary>当前选中的流程文档。</summary>
    public DutyFlowDocument? SelectedDocument => _selectedDocument;

    /// <summary>最近一次错误详情。</summary>
    public string ErrorDetail => _errorDetail;

    /// <summary>启动外层进退本循环。</summary>
    public void Start(DutyCyclePlan plan, float nowSec)
    {
        if (_loop.DispatchingCommand || MaintenanceOnly && Active) return;
        ResetForStart(plan, maintenanceOnly: false);
        TransitionTo(DutyCycleState.SelectingDuty, nowSec);
    }

    /// <summary>副本外单独执行一个已启用的维护阶段。忙碌或参数无效时拒绝启动，保留原任务。</summary>
    public bool StartMaintenanceOnly(DutyCyclePlan plan, DutyLoopPhase phase, float nowSec)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Active || _loop.DispatchingCommand || !float.IsFinite(nowSec) ||
            phase is not (DutyLoopPhase.Before or DutyLoopPhase.Between or DutyLoopPhase.After) ||
            !plan.LoopOptions.Enabled(phase))
            return false;

        ResetForStart(plan, maintenanceOnly: true);
        BeginMaintenance(phase, nowSec);
        return true;
    }

    private void ResetForStart(DutyCyclePlan plan, bool maintenanceOnly)
    {
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        MaintenanceOnly = maintenanceOnly;
        ResetLevelJobs(plan, maintenanceOnly);
        _loop.Reset();
        _completedRuns = 0;
        _consecutiveAbortedRuns = 0;
        _itemLevelBeforeGear = null;
        _selectedDocument = null;
        _selectedConditionId = 0u;
        _selectedSourceId = string.Empty;
        _abortedCurrentRun = false;
        _flowCompletedSec = float.NegativeInfinity;
        _lastFlowCompletedTickSec = float.NegativeInfinity;
        _postDutyLootRollStartSec = float.NegativeInfinity;
        _errorDetail = string.Empty;
        _lastQueueAttemptSec = float.NegativeInfinity;
        _lastConfirmAttemptSec = float.NegativeInfinity;
        _enteringIdleSinceSec = float.NegativeInfinity;
        _queueAttemptsWithoutQueue = 0;
        _lastPrepStatus = default;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _prepPlanner.Reset();
        _flowEngine.Stop();
    }

    /// <summary>原地更新运行方案参数，保留已完成次数与当前副本进度。</summary>
    public void UpdatePlan(DutyCyclePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Active && (_levelJobs != null || plan.LevelJobs != null) && !MaintenanceOnly &&
            (plan.SelectionMode != _plan.SelectionMode || !SameLevelJobs(plan)))
        {
            EnterError("Leveling queue changed. Restart the duty cycle.");
            return;
        }
        _plan = Active && CurrentLevelJob is { } job ? plan.ForLevelJob(job.TargetLevel) : plan;
        _checkedGoalsAfterExit = false;
        if (!_loop.Restrict(plan.LoopOptions, _maintenanceStep))
            EnterError("Duty loop settings changed during an operation. Its result was not confirmed.");
        if (_state == DutyCycleState.Preparing)
        {
            // 不重置已经使用过的食物或修理请求。进行中的修理、换装改变策略时停止。
            var updated = plan.PrepOptions.ForPhase(LoopPhase, plan.LoopOptions.Resolve(LoopPhase), _maintenanceStep == DutyMaintenanceStep.Supplies);
            if (updated.AutoEquipRecommendedGear != _phasePrep.AutoEquipRecommendedGear ||
                updated.EquipFromBags != _phasePrep.EquipFromBags ||
                updated.RepairMode != _phasePrep.RepairMode ||
                updated.RepairThresholdPercent != _phasePrep.RepairThresholdPercent ||
                updated.RepairNpcSearchRangeYalms != _phasePrep.RepairNpcSearchRangeYalms ||
                updated.SpiritbondPotionItemId != _phasePrep.SpiritbondPotionItemId ||
                updated.CompanyExpScrollItemId != _phasePrep.CompanyExpScrollItemId ||
                updated.FoodItemId != _phasePrep.FoodItemId)
                EnterError("Preparation settings changed during preparation. Restart after checking equipment and food.");
            else
                _phasePrep = updated;
        }
    }

    /// <summary>原地暂停外层循环并冻结节点推进与计时；不退本、不清空当前副本文档。</summary>
    public void Pause(float nowSec)
    {
        if (_isPaused || _state is DutyCycleState.Stopped or DutyCycleState.Finished or DutyCycleState.Error)
            return;

        if (_loop.CancelOnPause)
        {
            EnterError("External maintenance interrupted. Check inventory and plugin status before restarting.");
            return;
        }
        _isPaused = true;
        _pausedAtSec = float.IsFinite(nowSec) ? nowSec : 0f;
        _lastPrepStatus = ClearPrepMoveRequest(in _lastPrepStatus);
        if (_state is DutyCycleState.RunningDuty or DutyCycleState.PostDutyLooting or DutyCycleState.WaitingExitDelay)
            _flowEngine.Pause(_pausedAtSec);
        else if (_state == DutyCycleState.Preparing)
            _prepPlanner.Pause(_pausedAtSec);
    }

    /// <summary>从原地暂停恢复，平移相对时间戳并恢复内层流程引擎或战备状态机。</summary>
    public void Resume(in DutyFlowContext flowCtx)
    {
        if (!_isPaused)
            return;
        if (MaintenanceOnly && flowCtx.InDuty)
        {
            EnterError("Entered a duty during standalone maintenance.");
            return;
        }

        var safeNow = float.IsFinite(flowCtx.NowSec) ? flowCtx.NowSec : 0f;
        var delta = float.IsFinite(_pausedAtSec) ? MathF.Max(0f, safeNow - _pausedAtSec) : 0f;
        if (delta > 0f)
        {
            _stateEnteredSec += delta;
            if (!float.IsNegativeInfinity(_confirmJobSince))
                _confirmJobSince += delta;
            if (!float.IsNegativeInfinity(_unknownJobSince))
                _unknownJobSince += delta;
            if (!float.IsNegativeInfinity(_flowCompletedSec))
                _flowCompletedSec += delta;
            if (!float.IsNegativeInfinity(_lastFlowCompletedTickSec))
                _lastFlowCompletedTickSec += delta;
            if (!float.IsNegativeInfinity(_postDutyLootRollStartSec))
                _postDutyLootRollStartSec += delta;
            if (!float.IsNegativeInfinity(_lastQueueAttemptSec))
                _lastQueueAttemptSec += delta;
            if (!float.IsNegativeInfinity(_lastConfirmAttemptSec))
                _lastConfirmAttemptSec += delta;
            if (!float.IsNegativeInfinity(_enteringIdleSinceSec))
                _enteringIdleSinceSec += delta;
        }

        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        if (_state is DutyCycleState.RunningDuty or DutyCycleState.PostDutyLooting or DutyCycleState.WaitingExitDelay)
        {
            _flowEngine.Resume(flowCtx.PlayerPosition, safeNow);
            _flowEngine.ShiftChestTimers(delta);
            _lastLootTick += delta;
        }
        else if (_state == DutyCycleState.Preparing)
            _prepPlanner.Resume(safeNow);
    }

    /// <summary>在副本运行期间热切换新流程文档并从指定节点继续。</summary>
    public DutyFlowValidationResult ResumeAtNode(
        DutyFlowDocument document,
        int nodeIndex,
        in DutyFlowContext flowCtx,
        IReadOnlyCollection<uint>? defeatedBossIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (_loop.DispatchingCommand || MaintenanceOnly && Active)
            return new([new(DutyFlowValidationSeverity.Error, "MaintenanceActive", "", "Maintenance is still active.")]);
        var validation = _flowEngine.ResumeWithDocument(document, flowCtx.PlayerRole, nodeIndex, in flowCtx, defeatedBossIds);
        if (!validation.IsValid)
            return validation;

        _loop.Reset();
        ClearJobWait();
        MaintenanceOnly = false;
        _selectedDocument = document;
        _selectedConditionId = document.ContentFinderConditionId;
        _flowCompletedSec = float.NegativeInfinity;
        _lastFlowCompletedTickSec = float.NegativeInfinity;
        _abortedCurrentRun = false;
        _errorDetail = string.Empty;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        TransitionTo(DutyCycleState.RunningDuty, flowCtx.NowSec);
        return validation;
    }

    /// <summary>在副本内从已停止或错误态原地接管运行指定节点，无需退本重排。</summary>
    public DutyFlowValidationResult StartInDutyAtNode(
        DutyFlowDocument document,
        int nodeIndex,
        in DutyFlowContext flowCtx,
        DutyCyclePlan? plan = null,
        IReadOnlyCollection<uint>? defeatedBossIds = null)
    {
        var validation = ResumeAtNode(document, nodeIndex, in flowCtx, defeatedBossIds);
        if (validation.IsValid && plan is not null)
        {
            _plan = plan;
            ResetLevelJobs(plan, maintenanceOnly: false);
        }

        return validation;
    }

    /// <summary>生成当前帧只读调试快照（零墙钟依赖）。</summary>
    public DutyCycleDebugSnapshot GetDebugSnapshot(Vector3 playerPos, float nowSec)
    {
        var evalNow = _isPaused && float.IsFinite(_pausedAtSec) ? _pausedAtSec : nowSec;
        var elapsed = _state == DutyCycleState.Stopped ? 0f : MathF.Max(0f, evalNow - _stateEnteredSec);
        return new DutyCycleDebugSnapshot(
            _state,
            _isPaused,
            _plan.EntryMode,
            _plan.SelectionMode,
            _selectedDocument?.TerritoryId ?? 0u,
            _selectedConditionId,
            _selectedDocument?.DutyKey ?? string.Empty,
            _selectedDocument?.DisplayName ?? string.Empty,
            _completedRuns,
            _plan.TargetRunCount,
            _consecutiveAbortedRuns,
            _queueAttemptsWithoutQueue,
            elapsed,
            _prepPlanner.FoodIssue,
            _prepPlanner.IsNpcRepairWindowInUse,
            _errorDetail,
            _lastPrepStatus,
            _flowEngine.GetDebugSnapshot(playerPos, evalNow));
    }

    /// <summary>停止循环，取消由本循环发起的排本，并彻底释放单局流程与战备状态引用。</summary>
    public void Stop()
    {
        CancelOwnQueue();
        _loop.Reset();
        _flowEngine.Stop();
        _prepPlanner.Reset();
        _selectedDocument = null;
        _selectedConditionId = 0u;
        _selectedSourceId = string.Empty;
        _completedRuns = 0;
        _consecutiveAbortedRuns = 0;
        _itemLevelBeforeGear = null;
        _abortedCurrentRun = false;
        _flowCompletedSec = float.NegativeInfinity;
        _lastFlowCompletedTickSec = float.NegativeInfinity;
        _postDutyLootRollStartSec = float.NegativeInfinity;
        _lastQueueAttemptSec = float.NegativeInfinity;
        _lastConfirmAttemptSec = float.NegativeInfinity;
        _enteringIdleSinceSec = float.NegativeInfinity;
        _queueAttemptsWithoutQueue = 0;
        _lastPrepStatus = default;
        _errorDetail = string.Empty;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _state = DutyCycleState.Stopped;
        _collectionWait = default;
        ClearLevelJobs();
        MaintenanceOnly = false;
    }

    /// <summary>按等级段规则或显式指定副本与 <see cref="DutyFlowCatalog"/> 解析目标副本。</summary>
    public bool TrySelectDutyForLevel(
        DutyCyclePlan plan,
        byte playerLevel,
        out DutyFlowDocument document,
        out uint conditionId) =>
        TrySelectDutyForLevel(plan, playerLevel, 0, null, out document, out conditionId, out _);

    /// <summary>自动按等级匹配时同时过滤装等：等级够但装等不够的副本跳过，选能进的最高等。</summary>
    public bool TrySelectDutyForLevel(
        DutyCyclePlan plan,
        byte playerLevel,
        int playerItemLevel,
        Func<uint, int>? dutyItemLevelRequired,
        out DutyFlowDocument document,
        out uint conditionId) =>
        TrySelectDutyForLevel(plan, playerLevel, playerItemLevel, dutyItemLevelRequired, out document, out conditionId, out _);

    /// <summary>按等级段规则、候选列表或显式指定副本解析目标副本，并强制校验入口模式支持性。</summary>
    public bool TrySelectDutyForLevel(
        DutyCyclePlan plan,
        byte playerLevel,
        int playerItemLevel,
        Func<uint, int>? dutyItemLevelRequired,
        out DutyFlowDocument document,
        out uint conditionId,
        out string errorDetail) =>
        TrySelectDutyForLevel(
            plan,
            playerLevel,
            playerItemLevel,
            dutyItemLevelRequired,
            isDutyUnlocked: null,
            resolveCandidateFlow: null,
            out document,
            out conditionId,
            out _,
            out errorDetail);

    /// <summary>按等级段规则、候选列表或显式指定副本解析目标副本（支持多来源精确解析与解锁检查）。</summary>
    public bool TrySelectDutyForLevel(
        DutyCyclePlan plan,
        byte playerLevel,
        int playerItemLevel,
        Func<uint, int>? dutyItemLevelRequired,
        Func<uint, bool>? isDutyUnlocked,
        Func<DutyFlowCandidateSpec, DutyFlowDocument?>? resolveCandidateFlow,
        out DutyFlowDocument document,
        out uint conditionId,
        out string selectedSourceId,
        out string errorDetail)
    {
        ArgumentNullException.ThrowIfNull(plan);
        errorDetail = string.Empty;
        selectedSourceId = string.Empty;

        DutyFlowDocument? ResolveFromCatalogOrDelegate(DutyFlowCandidateSpec spec)
        {
            if (resolveCandidateFlow is not null)
            {
                var fromDelegate = resolveCandidateFlow(spec);
                if (fromDelegate is not null)
                    return fromDelegate;
                if (!string.IsNullOrWhiteSpace(spec.SourceId))
                    return null;
            }

            if (spec.TerritoryId != 0u && _catalog.TryGetByTerritory(spec.TerritoryId, out var byTerr))
                return byTerr;
            if (!string.IsNullOrWhiteSpace(spec.DutyKey) && _catalog.TryGetByDutyKey(spec.DutyKey, out var byKey))
                return byKey;
            if (spec.ContentFinderConditionId != 0u && _catalog.TryGetByConditionId(spec.ContentFinderConditionId, out var byCfc))
                return byCfc;
            return null;
        }

        if (plan.SelectionMode == DutySelectionMode.SpecificDuty)
        {
            var specificSpec = new DutyFlowCandidateSpec(
                plan.TargetSourceId ?? string.Empty,
                plan.TargetTerritoryId,
                plan.TargetConditionId,
                plan.TargetDutyKey ?? string.Empty);
            var specific = ResolveFromCatalogOrDelegate(specificSpec);

            if (specific is null)
            {
                document = null!;
                conditionId = 0u;
                errorDetail = $"Selected duty (source='{specificSpec.SourceId}', territory={plan.TargetTerritoryId}, cfc={plan.TargetConditionId}, key='{plan.TargetDutyKey}') was not found in catalog.";
                return false;
            }

            if (!SupportsEntryMode(specific, plan.EntryMode))
            {
                document = null!;
                conditionId = 0u;
                errorDetail = $"Duty '{specific.DutyKey}' (territory={specific.TerritoryId}) does not support entry mode '{plan.EntryMode}'.";
                return false;
            }

            var resolvedCfc = plan.TargetConditionId != 0u ? plan.TargetConditionId : specific.ContentFinderConditionId;
            if (resolvedCfc == 0u)
            {
                document = null!;
                conditionId = 0u;
                errorDetail = $"Duty '{specific.DutyKey}' has no valid ContentFinderConditionId.";
                return false;
            }

            document = specific;
            conditionId = resolvedCfc;
            selectedSourceId = specificSpec.SourceId;
            return true;
        }

        var effectiveTargetLevel = ResolveEffectiveAutoLevelCap(plan.AutoLevelTargetLevel);
        if (ReachedLevelCap(plan, playerLevel))
        {
            document = null!;
            conditionId = 0u;
            errorDetail = $"Automatic leveling reached target level {effectiveTargetLevel} (player level {playerLevel}).";
            return false;
        }

        if (plan.AutoLevelCandidates.Count > 0)
        {
            if (DutyFlowCandidateEvaluator.SelectBestCandidate(
                    plan.AutoLevelCandidates,
                    ResolveFromCatalogOrDelegate,
                    plan.EntryMode,
                    playerLevel,
                    playerItemLevel,
                    effectiveTargetLevel,
                    _flowEngine.HostCapabilities,
                    dutyItemLevelRequired,
                    isDutyUnlocked,
                    out var bestCandidate)
                && bestCandidate.Document is not null
                && bestCandidate.ResolvedConditionId != 0u)
            {
                document = bestCandidate.Document;
                conditionId = bestCandidate.ResolvedConditionId;
                selectedSourceId = bestCandidate.Spec.SourceId;
                return true;
            }

            document = null!;
            conditionId = 0u;
            errorDetail = $"No eligible candidate in auto-leveling list for level {playerLevel}, average item level {playerItemLevel} and entry mode '{plan.EntryMode}'.";
            return false;
        }

        for (var i = 0; i < plan.LevelBandRules.Count; i++)
        {
            var rule = plan.LevelBandRules[i];
            if (!rule.MatchesLevel(playerLevel))
                continue;

            DutyFlowDocument? matched = null;
            if (rule.TerritoryId != 0u && _catalog.TryGetByTerritory(rule.TerritoryId, out var byTerr))
                matched = byTerr;
            else if (!string.IsNullOrWhiteSpace(rule.DutyKey) && _catalog.TryGetByDutyKey(rule.DutyKey, out var byKey))
                matched = byKey;

            if (matched is null)
                continue;

            var ruleConditionId = rule.ContentFinderConditionId != 0u
                ? rule.ContentFinderConditionId
                : matched.ContentFinderConditionId;
            if (playerLevel < matched.MinLevel || !IsLevelingDuty(matched, ruleConditionId))
                continue;

            if (!SupportsEntryMode(matched, plan.EntryMode))
            {
                document = null!;
                conditionId = 0u;
                errorDetail = $"Level-band rule matched duty '{matched.DutyKey}', which does not support entry mode '{plan.EntryMode}'.";
                return false;
            }

            if (ruleConditionId != 0u && playerItemLevel > 0 && dutyItemLevelRequired is not null
                && dutyItemLevelRequired(ruleConditionId) > playerItemLevel)
                continue;
            conditionId = ruleConditionId;
            if (conditionId == 0u)
            {
                document = null!;
                errorDetail = $"Duty '{matched.DutyKey}' has no valid ContentFinderConditionId.";
                return false;
            }

            document = matched;
            return true;
        }

        DutyFlowDocument? best = null;
        var all = _catalog.Documents;
        var canDirectTeleport = _flowEngine.HostCapabilities.HasFlag(DutyFlowCapabilities.DirectTeleport);
        for (var i = 0; i < all.Count; i++)
        {
            var doc = all[i];
            if (playerLevel < doc.MinLevel || !SupportsEntryMode(doc, plan.EntryMode)
                || !IsLevelingDuty(doc, doc.ContentFinderConditionId))
                continue;
            if (doc.RequiresDirectTeleport && !canDirectTeleport)
                continue;
            // 装等不够进不去的副本跳过，避免自动匹配选到最高等却卡在入口。
            if (playerItemLevel > 0 && dutyItemLevelRequired is not null
                && dutyItemLevelRequired(doc.ContentFinderConditionId) > playerItemLevel)
                continue;
            if (best is null
                || doc.MinLevel > best.MinLevel
                || (doc.MinLevel == best.MinLevel && doc.TerritoryId > best.TerritoryId)
                || (doc.MinLevel == best.MinLevel && doc.TerritoryId == best.TerritoryId && doc.ContentFinderConditionId > best.ContentFinderConditionId))
                best = doc;
        }

        if (best is not null && best.ContentFinderConditionId != 0u)
        {
            document = best;
            conditionId = best.ContentFinderConditionId;
            return true;
        }

        document = null!;
        conditionId = 0u;
        errorDetail = $"No matching DutyFlowDocument found in catalog for level {playerLevel}, average item level {playerItemLevel} and entry mode '{plan.EntryMode}'.";
        return false;
    }

    /// <summary>按亲信编队策略解析最多 3 名队员 ID。</summary>
    public int ResolveTrustRoster(
        DutyCyclePlan plan,
        ReadOnlySpan<DutyTrustMember> candidates,
        Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (destination.IsEmpty || plan.RosterStrategy == DutyRosterStrategy.GameDefault)
            return 0;

        if (plan.RosterStrategy == DutyRosterStrategy.FixedRoster)
        {
            var count = Math.Min(plan.FixedTrustMemberIds.Count, destination.Length);
            for (var i = 0; i < count; i++)
                destination[i] = plan.FixedTrustMemberIds[i];
            return count;
        }

        if (candidates.IsEmpty)
            return 0;

        var take = Math.Min(candidates.Length, Math.Min(destination.Length, 64));
        Span<DutyTrustMember> best = stackalloc DutyTrustMember[take];
        var filled = 0;
        for (var i = 0; i < candidates.Length; i++)
        {
            var candidate = candidates[i];
            if (filled == take && CompareCandidate(candidate, best[take - 1], plan.RosterStrategy) >= 0)
                continue;

            if (filled < take)
                filled++;

            var j = filled - 1;
            while (j > 0 && CompareCandidate(best[j - 1], candidate, plan.RosterStrategy) > 0)
            {
                best[j] = best[j - 1];
                j--;
            }

            best[j] = candidate;
        }

        for (var i = 0; i < filled; i++)
            destination[i] = best[i].MemberId;
        return filled;
    }

    /// <summary>按帧被动推进外层进退本状态机。</summary>
    public DutyCycleStepResult Tick(in DutyCycleContext ctx)
    {
        var flowCtx = ctx.FlowContext;
        var nowSec = flowCtx.NowSec;
        var inDuty = flowCtx.InDuty;

        if (_loop.DispatchingCommand || !Active)
            return BuildResult(default);
        if (MaintenanceOnly && inDuty)
            return EnterError("Entered a duty during standalone maintenance.");
        if (_isPaused || !float.IsFinite(nowSec))
            return BuildResult(default);

        // 切图时可能连续缺失世界快照，首个落地帧才收到切图标记。
        if (_state == DutyCycleState.CooldownBetweenRuns && flowCtx.SawBetweenAreas)
            _stateEnteredSec = nowSec;

        // 仅在副本外的安全边界判断目标，不中断当前副本或已提交的动作。
        if (!inDuty && (_state is DutyCycleState.SelectingDuty or DutyCycleState.OpeningPanel or DutyCycleState.Queueing ||
                        _state == DutyCycleState.CooldownBetweenRuns && !_checkedGoalsAfterExit))
        {
            if (flowCtx.IsBetweenAreas || flowCtx.IsCutscene)
            {
                _stateEnteredSec = nowSec;
                return BuildResult(default);
            }
            if (CheckStopConditions(in ctx)) return BuildResult(default);
            if (_state == DutyCycleState.CooldownBetweenRuns) _checkedGoalsAfterExit = true;
        }

        if (_levelJobs != null && TickLevelJobs(in ctx))
            return BuildResult(default);

        // 满级后不再发起新一轮，已进本的流程仍正常通关、拾取和退出。
        if (_levelJobs == null && !MaintenanceOnly && !inDuty && LoopPhase != DutyLoopPhase.After && ReachedLevelCap(_plan, ctx.PlayerLevel)
            && _state is DutyCycleState.SelectingDuty or DutyCycleState.Preparing or DutyCycleState.LoopMaintenance
                or DutyCycleState.OpeningPanel or DutyCycleState.Queueing)
        {
            _loop.Reset();
            TransitionTo(DutyCycleState.Finished, nowSec);
            return BuildResult(default);
        }

        switch (_state)
        {
            case DutyCycleState.SelectingDuty:
            {
                if (_plan.TargetRunCount > 0 && _completedRuns >= _plan.TargetRunCount)
                {
                    TransitionTo(DutyCycleState.Finished, nowSec);
                    return BuildResult(default);
                }

                if (inDuty)
                {
                    EnterRunningDuty(in flowCtx, startedAlreadyInDuty: true);
                    return BuildResult(default);
                }
                // 中止重排不重复执行首轮或轮间的交装与消费。
                var phase = _consecutiveAbortedRuns > 0 ? DutyLoopPhase.None
                    : _completedRuns == 0 ? DutyLoopPhase.Before : DutyLoopPhase.Between;
                var checkGear = (_plan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates) &&
                    _plan.LoopOptions.Enabled(phase) && _plan.PrepOptions.AutoEquipRecommendedGear &&
                    (_plan.LoopOptions.EquipPhases & phase) != 0;
                // 旧装备没有可进副本时，先检查推荐装备。换装后在修理、补食前按实际装等重新筛选。
                var previousCondition = StopConditionId;
                if (!TryPrepareSelection(in ctx, checkGear, out var selectError))
                    return EnterError(selectError);
                // 自动选本只有在目录匹配后才知道图鉴应检查哪个副本。
                if (_plan.LoopOptions is { StopEnabled: true, StopCollectionComplete: true })
                {
                    if (_selectedConditionId == 0) return EnterError("Missing duty ID for collection check.");
                    if (_selectedConditionId != previousCondition && CheckStopConditions(in ctx)) return BuildResult(default);
                }
                _itemLevelBeforeGear = checkGear ? ctx.PlayerItemLevel : null;
                _abortedCurrentRun = false;
                BeginMaintenance(phase, nowSec, ctx.IsDutyPanelOpen);
                return BuildResult(default);
            }

            case DutyCycleState.Preparing:
            {
                if (inDuty)
                {
                    _lastPrepStatus = ClearPrepMoveRequest(in _lastPrepStatus);
                    EnterRunningDuty(in flowCtx);
                    return BuildResult(default);
                }

                if (flowCtx.IsBetweenAreas || flowCtx.IsCutscene)
                {
                    if (!_prepPlanner.IsPaused)
                        _prepPlanner.Pause(nowSec);
                    _lastPrepStatus = ClearPrepMoveRequest(in _lastPrepStatus);
                    return BuildResult(default);
                }

                if (_prepPlanner.IsPaused)
                    _prepPlanner.Resume(nowSec);

                if (_maintenanceStep == DutyMaintenanceStep.Equipment &&
                    _itemLevelBeforeGear is { } previous && _prepPlanner.State == DutyPrepState.CheckingDurability)
                {
                    if (previous > 0 && ctx.PlayerItemLevel <= 0)
                        return EnterError("Could not read item level after gear check.");
                    if (!TryPrepareSelection(in ctx, false, out var selectError))
                        return EnterError(selectError);
                    _itemLevelBeforeGear = null;
                }

                var consumables = ctx.Consumables;
                _lastPrepStatus = _prepPlanner.Tick(in flowCtx, _phasePrep, in consumables);
                if (_lastPrepStatus.State == DutyPrepState.Completed)
                {
                    AdvanceMaintenance(nowSec, ctx.IsDutyPanelOpen);
                }
                else if (_lastPrepStatus.State == DutyPrepState.Failed)
                {
                    return EnterError($"{LoopPhase} prep failed ({_lastPrepStatus.FailureReason}): {_lastPrepStatus.FailureDetail}");
                }

                return BuildResult(default);
            }

            case DutyCycleState.LoopMaintenance:
            {
                if (inDuty)
                {
                    EnterRunningDuty(in flowCtx, startedAlreadyInDuty: true);
                    return BuildResult(default);
                }
                if (flowCtx.IsBetweenAreas || flowCtx.IsCutscene)
                    return BuildResult(default);

                // 最后一轮可在退本读图前直接进入维护。首步从落地开始计时，后续传送仍计入超时。
                if (_awaitingAfterLanding)
                {
                    _stateEnteredSec = nowSec;
                    _awaitingAfterLanding = false;
                }
                var result = _loop.Tick(nowSec - _stateEnteredSec, _maintenanceStep);
                if (result.IsFailed)
                    return EnterError($"{LoopPhase} maintenance failed: {result.Reason}");
                if (result.IsSucceeded)
                    AdvanceMaintenance(nowSec, ctx.IsDutyPanelOpen);
                return BuildResult(default);
            }

            case DutyCycleState.OpeningPanel:
            {
                if (inDuty)
                {
                    EnterRunningDuty(in flowCtx);
                    return BuildResult(default);
                }

                if (ctx.IsDutyPanelOpen)
                {
                    TransitionTo(DutyCycleState.Queueing, nowSec);
                    return BuildResult(default);
                }

                var res = _port.OpenDutyPanel(_plan.EntryMode);
                if (res.IsSucceeded)
                    TransitionTo(DutyCycleState.Queueing, nowSec);
                else if (res.IsFailed)
                    return EnterError($"OpenDutyPanel failed: {res.Reason}");

                return BuildResult(default);
            }

            case DutyCycleState.Queueing:
            {
                if (inDuty)
                {
                    EnterRunningDuty(in flowCtx);
                    return BuildResult(default);
                }

                var qState = _port.GetQueueState();
                if (qState != DutyQueueState.Idle)
                    _queueAttemptsWithoutQueue = 0;
                if (qState == DutyQueueState.ConfirmOpen)
                {
                    var confirm = TryConfirmDutyEntryThrottled(nowSec);
                    if (confirm.IsSucceeded)
                        TransitionTo(DutyCycleState.EnteringDuty, nowSec);
                    return BuildResult(default);
                }

                if (QueueAttemptDue(nowSec))
                {
                    // 未解锁、职业不符或队伍不满足要求时，游戏不会给出可读取的原因，只表现为一直排不进去。
                    if (_queueAttemptsWithoutQueue >= MaxQueueAttemptsWithoutQueue)
                        return EnterError($"Could not queue for duty {_selectedConditionId}; check that it is unlocked and available to the current job and party.");

                    _queueAttemptsWithoutQueue++;
                    _lastQueueAttemptSec = nowSec;
                    var rosterCount = _plan.EntryMode == DutyEntryMode.Trust
                        ? ResolveTrustRoster(_plan, ctx.TrustCandidates.Span, _rosterScratch)
                        : 0;
                    var queueOptions = _plan.QueueOptions;
                    var queueRes = _port.QueueDuty(
                        _plan.EntryMode,
                        _selectedConditionId,
                        _rosterScratch.AsSpan(0, rosterCount),
                        in queueOptions);

                    if (queueRes.IsSucceeded)
                        TransitionTo(DutyCycleState.WaitingForMatch, nowSec);
                    else if (queueRes.IsFailed)
                        return EnterError($"QueueDuty failed: {queueRes.Reason}");
                }

                return BuildResult(default);
            }

            case DutyCycleState.WaitingForMatch:
            {
                if (inDuty)
                {
                    EnterRunningDuty(in flowCtx);
                    return BuildResult(default);
                }

                var qState = _port.GetQueueState();
                if (qState != DutyQueueState.Idle)
                    _queueAttemptsWithoutQueue = 0;
                if (qState == DutyQueueState.ConfirmOpen)
                {
                    var confirm = TryConfirmDutyEntryThrottled(nowSec);
                    if (confirm.IsSucceeded)
                        TransitionTo(DutyCycleState.EnteringDuty, nowSec);
                }
                else if (qState == DutyQueueState.Entering)
                {
                    TransitionTo(DutyCycleState.EnteringDuty, nowSec);
                }
                else if (qState == DutyQueueState.Idle && (nowSec - _stateEnteredSec) >= MathF.Max(1f, _plan.QueueRetryIntervalSec))
                {
                    TransitionTo(DutyCycleState.Queueing, nowSec);
                }

                return BuildResult(default);
            }

            case DutyCycleState.EnteringDuty:
            {
                if (inDuty)
                {
                    EnterRunningDuty(in flowCtx);
                    return BuildResult(default);
                }

                var qState = _port.GetQueueState();
                if (qState == DutyQueueState.ConfirmOpen)
                {
                    _enteringIdleSinceSec = float.NegativeInfinity;
                    TryConfirmDutyEntryThrottled(nowSec);
                }
                else if (qState == DutyQueueState.Queued)
                {
                    // 他人取消确认导致重新回到排队中，立即切回等待匹配。
                    TransitionTo(DutyCycleState.WaitingForMatch, nowSec);
                }
                else if (qState == DutyQueueState.Idle && !flowCtx.IsBetweenAreas)
                {
                    if (float.IsNegativeInfinity(_enteringIdleSinceSec))
                        _enteringIdleSinceSec = nowSec;

                    // 队列已落空且未切图：短宽限后立刻重新排本，不必干等 60 秒。
                    if ((nowSec - _enteringIdleSinceSec) >= EnterDutyIdleGraceSec)
                        TransitionTo(DutyCycleState.Queueing, nowSec);
                }
                else
                {
                    _enteringIdleSinceSec = float.NegativeInfinity;
                    if (!flowCtx.IsBetweenAreas && (nowSec - _stateEnteredSec) >= EnterDutyTimeoutSec)
                        TransitionTo(DutyCycleState.Queueing, nowSec);
                }

                return BuildResult(default);
            }

            case DutyCycleState.RunningDuty:
            {
                SuspendLoot(in flowCtx);
                if (!inDuty)
                {
                    if (flowCtx.IsBetweenAreas)
                        return BuildResult(default);

                    // 未通关就离开多半是玩家主动退出或副本被解散，不应自动重新排本。
                    return EnterError("Left the duty before it was completed.");
                }

                RollPendingLoot(nowSec);

                _flowEngine.ConfigureChests(_plan.OpenBossChests, _plan.OpenNonBossChests);
                var flowOut = _flowEngine.Tick(in flowCtx);
                if (flowCtx.IsDutyOver)
                {
                    _abortedCurrentRun = false;
                    if (_plan.OpenBossChests) _flowEngine.BeginPostDutyChestLoot(flowCtx.NowSec);
                    TransitionTo(DutyCycleState.PostDutyLooting, nowSec);
                    return BuildResult(flowOut);
                }

                if (flowOut.State == DutyFlowState.Completed)
                {
                    // 节点走完不等于通关：等副本自身报告完成，过场动画或切图期间暂停计时。
                    if (float.IsNegativeInfinity(_flowCompletedSec))
                    {
                        _flowCompletedSec = nowSec;
                        _lastFlowCompletedTickSec = nowSec;
                    }
                    else if (flowCtx.IsCutscene || flowCtx.IsBetweenAreas)
                    {
                        if (!float.IsNegativeInfinity(_lastFlowCompletedTickSec) && float.IsFinite(nowSec))
                            _flowCompletedSec += MathF.Max(0f, nowSec - _lastFlowCompletedTickSec);
                        _lastFlowCompletedTickSec = nowSec;
                        return BuildResult(flowOut);
                    }
                    else
                    {
                        _lastFlowCompletedTickSec = nowSec;
                    }

                    if ((nowSec - _flowCompletedSec) >= CompletionConfirmTimeoutSec)
                        return EnterError("All flow nodes finished but the duty was not completed.", flowOut);
                    return BuildResult(flowOut);
                }

                if (flowOut.State == DutyFlowState.Failed && flowOut.ShouldAbortDuty)
                {
                    _abortedCurrentRun = true;
                    _flowEngine.Stop();
                    TransitionTo(DutyCycleState.LeavingDuty, nowSec);
                    return BuildResult(flowOut);
                }

                if (flowOut.State == DutyFlowState.Failed)
                    return EnterError($"Duty flow failed ({flowOut.FailureReason}): {flowOut.FailureDetail}", flowOut);

                return BuildResult(flowOut);
            }

            case DutyCycleState.PostDutyLooting:
            {
                if (SuspendLoot(in flowCtx)) return BuildResult(default);
                if (!inDuty)
                {
                    _flowEngine.CancelPostDutyChestLoot();
                    OnDutyExited(nowSec, ctx.PlayerLevel);
                    return BuildResult(default);
                }

                var hasPending = RollPendingLoot(nowSec);
                if (_plan.OpenBossChests && _flowEngine.TickPostDutyChestLoot(in flowCtx, out var chestFlowOut))
                    return BuildResult(chestFlowOut);

                if (float.IsNegativeInfinity(_postDutyLootRollStartSec))
                    _postDutyLootRollStartSec = nowSec;

                if (!hasPending || (nowSec - _postDutyLootRollStartSec) >= LootTimeoutSec)
                {
                    _remainingLootSec = MathF.Max(0f, LootTimeoutSec - (nowSec - _postDutyLootRollStartSec));
                    TransitionTo(DutyCycleState.WaitingExitDelay, nowSec);
                }

                return BuildResult(default);
            }

            case DutyCycleState.WaitingExitDelay:
            {
                if (SuspendLoot(in flowCtx)) return BuildResult(default);
                if (!inDuty)
                {
                    OnDutyExited(nowSec, ctx.PlayerLevel);
                    return BuildResult(default);
                }

                // 退本倒计时内仍会刷新宝箱或战利品。沿用原截止时间，不为每个箱子重启退本倒计时。
                var pending = RollPendingLoot(nowSec);
                var elapsed = nowSec - _stateEnteredSec;
                var exitDelay = MathF.Max(0f, _plan.ExitDutyDelaySec);
                if (_remainingLootSec > 0 && elapsed < exitDelay + _remainingLootSec)
                {
                    if (_plan.OpenBossChests && _flowEngine.TickPostDutyChestLoot(in flowCtx, out var lateChest))
                        return BuildResult(lateChest);
                    if (pending) return BuildResult(default);
                }
                if (elapsed >= exitDelay)
                    TransitionTo(DutyCycleState.LeavingDuty, nowSec);

                return BuildResult(default);
            }

            case DutyCycleState.LeavingDuty:
            {
                if (!inDuty)
                {
                    OnDutyExited(nowSec, ctx.PlayerLevel);
                    return BuildResult(default);
                }

                if ((nowSec - _stateEnteredSec) >= LeaveDutyTimeoutSec)
                    return EnterError("Could not leave the duty.");

                if (_prepPlanner.TryConsumeJitterSlot(nowSec, _plan.PrepOptions.MinJitterSec, _plan.PrepOptions.MaxJitterSec))
                {
                    var leaveRes = _port.LeaveDuty(forced: _abortedCurrentRun);
                    if (leaveRes.IsFailed)
                        return EnterError($"LeaveDuty failed: {leaveRes.Reason}");
                }

                return BuildResult(default);
            }

            case DutyCycleState.CooldownBetweenRuns:
            {
                if (flowCtx.IsBetweenAreas || inDuty)
                {
                    // 切图等待始终保留，落地后才计算可选的额外间隔。
                    _stateEnteredSec = nowSec;
                    return BuildResult(default);
                }

                // 退本切图时等级可能尚不可读，落地后再判定是否应执行末轮维护。
                if (TryFinishAfterExit(nowSec, ctx.PlayerLevel))
                    return BuildResult(default);

                if ((nowSec - _stateEnteredSec) >= MathF.Max(0f, _plan.CooldownBetweenRunsSec))
                    TransitionTo(DutyCycleState.SelectingDuty, nowSec);

                return BuildResult(default);
            }

            default:
                return BuildResult(default);
        }
    }

    private void EnterRunningDuty(in DutyFlowContext flowCtx, bool startedAlreadyInDuty = false)
    {
        // 切图期间副本绑定标志可能先于区域更新，等落地后再按真实区域选流程。
        if (flowCtx.IsBetweenAreas || flowCtx.TerritoryId == 0u)
            return;

        if (_selectedDocument?.TerritoryId != flowCtx.TerritoryId)
        {
            if (!_catalog.TryGetByTerritory(flowCtx.TerritoryId, out var actual))
            {
                EnterError($"Entered territory {flowCtx.TerritoryId}, which has no duty flow.");
                return;
            }

            _selectedDocument = actual;
            _selectedConditionId = actual.ContentFinderConditionId;
        }

        if (string.IsNullOrWhiteSpace(_selectedSourceId))
        {
            if (_plan.SelectionMode == DutySelectionMode.SpecificDuty
                && !string.IsNullOrWhiteSpace(_plan.TargetSourceId)
                && (_plan.TargetTerritoryId == 0u || _plan.TargetTerritoryId == flowCtx.TerritoryId))
            {
                _selectedSourceId = _plan.TargetSourceId.Trim();
            }
            else if (_plan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates
                && _plan.AutoLevelCandidates.Count > 0)
            {
                for (var i = 0; i < _plan.AutoLevelCandidates.Count; i++)
                {
                    var cand = _plan.AutoLevelCandidates[i];
                    if (cand.TerritoryId == flowCtx.TerritoryId && !string.IsNullOrWhiteSpace(cand.SourceId))
                    {
                        _selectedSourceId = cand.SourceId.Trim();
                        break;
                    }
                }
            }
        }

        StartRunningDuty(_selectedDocument, in flowCtx, startedAlreadyInDuty);
    }

    private void StartRunningDuty(DutyFlowDocument doc, in DutyFlowContext flowCtx, bool startedAlreadyInDuty)
    {
        DutyFlowValidationResult validation;
        var smartStartIdx = startedAlreadyInDuty && flowCtx.IsDutyStarted && doc.Nodes.Count > 1
            ? FindMidDutyStartNodeIndex(doc, flowCtx.PlayerPosition)
            : 0;

        if (smartStartIdx > 0)
            validation = _flowEngine.ResumeWithDocument(doc, flowCtx.PlayerRole, smartStartIdx, in flowCtx);
        else
            validation = _flowEngine.Start(doc, flowCtx.PlayerRole, flowCtx.PlayerPosition, flowCtx.NowSec);

        if (!validation.IsValid)
        {
            EnterError($"Duty flow '{doc.DutyKey}' cannot run: {FirstError(validation)}");
            return;
        }

        _loop.Reset();
        _prepPlanner.Reset();
        _lastPrepStatus = default;
        _flowCompletedSec = float.NegativeInfinity;
        _lastFlowCompletedTickSec = float.NegativeInfinity;
        _queueAttemptsWithoutQueue = 0;

        TransitionTo(DutyCycleState.RunningDuty, flowCtx.NowSec);
    }

    private static DutyPrepStatus ClearPrepMoveRequest(in DutyPrepStatus status) =>
        status.MoveRequest.IsActive
            ? status with { MoveRequest = DutyFlowMoveRequest.None }
            : status;

    private static int FindMidDutyStartNodeIndex(DutyFlowDocument doc, Vector3 playerPos)
    {
        var node0Pos = doc.Nodes[0].Position.ToVector3();
        var dy0 = MathF.Abs(playerPos.Y - node0Pos.Y);
        var dx0 = playerPos.X - node0Pos.X;
        var dz0 = playerPos.Z - node0Pos.Z;
        if (dy0 <= 5f && (dx0 * dx0) + (dz0 * dz0) <= 60f * 60f)
            return 0;

        var bestIdx = 0;
        var bestDistSq = float.MaxValue;
        for (var i = 0; i < doc.Nodes.Count; i++)
        {
            var pos = doc.Nodes[i].Position.ToVector3();
            if (MathF.Abs(playerPos.Y - pos.Y) > 5f)
                continue;

            var dSq = Vector3.DistanceSquared(playerPos, pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    /// <summary>解析自动升级模式的有效目标等级上限（0 或未配置时回退至默认满级 100）。</summary>
    public static int ResolveEffectiveAutoLevelCap(int configuredTargetLevel) =>
        configuredTargetLevel > 0
            ? Math.Clamp(configuredTargetLevel, 1, DutyCyclePlan.DefaultMaxLevel)
            : DutyCyclePlan.DefaultMaxLevel;

    private static bool ReachedLevelCap(DutyCyclePlan plan, byte playerLevel) => plan.SelectionMode switch
    {
        DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates
            => playerLevel >= ResolveEffectiveAutoLevelCap(plan.AutoLevelTargetLevel),
        _ => false
    };

    private bool TryPrepareSelection(in DutyCycleContext ctx, bool allowPreview, out string error)
    {
        // 换装预选只放宽装等要求，仍需按来源解析脚本并检查副本解锁状态。
        if (!TrySelectDutyForLevel(_plan, ctx.PlayerLevel, ctx.PlayerItemLevel, ctx.DutyItemLevelRequired,
                ctx.IsDutyUnlocked, ctx.ResolveCandidateFlow, out var selected, out var conditionId, out var sourceId, out error) &&
            !(allowPreview && ctx.PlayerItemLevel > 0 && TrySelectDutyForLevel(_plan, ctx.PlayerLevel,
                ctx.PlayerItemLevel, null, ctx.IsDutyUnlocked, ctx.ResolveCandidateFlow,
                out selected, out conditionId, out sourceId, out error)))
            return false;
        var runnable = _flowEngine.CheckRunnable(selected);
        if (!runnable.IsValid)
        {
            error = $"Duty flow '{selected.DutyKey}' cannot run: {FirstError(runnable)}";
            return false;
        }
        _selectedDocument = selected;
        _selectedConditionId = conditionId;
        _selectedSourceId = sourceId;
        return true;
    }

    private uint StopConditionId => _selectedConditionId != 0 ? _selectedConditionId :
        _plan.SelectionMode == DutySelectionMode.SpecificDuty ? _plan.TargetConditionId : 0;

    private bool QueueAttemptDue(float nowSec) =>
        nowSec - _lastQueueAttemptSec >= MathF.Max(1f, _plan.QueueRetryIntervalSec);

    private bool CheckStopConditions(in DutyCycleContext ctx)
    {
        var nowSec = ctx.FlowContext.NowSec;
        var options = _plan.LoopOptions;
        var conditionId = StopConditionId;
        var goal = options.StopEnabled && options.StopCollectionComplete && conditionId != 0
            ? options.CollectionGoal : null;
        // 同一等待阶段内限制整本明细查询。数据未知时继续阻止排本，每次实际提交前必须重新检查。
        if (goal != null && nowSec < _collectionWait.Until &&
            (_collectionWait.Blocked || _state == DutyCycleState.OpeningPanel ||
             _state == DutyCycleState.Queueing && !QueueAttemptDue(nowSec)))
            return _collectionWait.Blocked;

        var reached = _loop.ReachedGoal(options, in ctx, conditionId);
        _collectionWait = goal == null ? default : (nowSec + 0.5f, reached == null);
        if (reached == false) return false;
        if (reached == null)
        {
            if (goal != null && !goal.IsValidFor(conditionId))
                EnterError("Invalid collection goal. Select a job group or equipment for this duty.");
            else if (nowSec - _stateEnteredSec > 15f)
                EnterError("Could not verify duty stop conditions.");
            return true;
        }
        if (_completedRuns > 0 && _consecutiveAbortedRuns == 0)
            BeginMaintenance(DutyLoopPhase.After, nowSec);
        else
            TransitionTo(DutyCycleState.Finished, nowSec);
        return true;
    }

    private void BeginMaintenance(DutyLoopPhase phase, float nowSec, bool panelOpen = false)
    {
        if (phase == DutyLoopPhase.After) _itemLevelBeforeGear = null;
        _loop.Begin(phase, _plan.LoopOptions);
        _maintenanceIndex = 0;
        AdvanceMaintenance(nowSec, panelOpen);
        _awaitingAfterLanding = phase == DutyLoopPhase.After && !MaintenanceOnly && _state == DutyCycleState.LoopMaintenance;
    }

    private void AdvanceMaintenance(float nowSec, bool panelOpen)
    {
        var options = _loop.Options;
        var order = options.Order(LoopPhase);
        while (_loop.Enabled && _maintenanceIndex < order.Length)
        {
            var step = order[_maintenanceIndex++];
            _maintenanceStep = step;
            if (step is DutyMaintenanceStep.Equipment or DutyMaintenanceStep.Supplies)
            {
                var supplies = step == DutyMaintenanceStep.Supplies;
                _phasePrep = _plan.PrepOptions.ForPhase(LoopPhase, options, supplies);
                if (supplies
                    ? _phasePrep.FoodItemId == 0 && _phasePrep.SpiritbondPotionItemId == 0 && _phasePrep.CompanyExpScrollItemId == 0
                    : (MaintenanceOnly || LoopPhase == DutyLoopPhase.After) && !_phasePrep.AutoEquipRecommendedGear && _phasePrep.RepairMode == DutyRepairMode.Disabled)
                    continue;
                _prepPlanner.BeginPrep(_phasePrep);
                TransitionTo(DutyCycleState.Preparing, nowSec);
                return;
            }
            if ((options.PhasesFor(step) & LoopPhase) == 0) continue;
            TransitionTo(DutyCycleState.LoopMaintenance, nowSec);
            return;
        }

        _maintenanceStep = null;
        if (_loop.Enabled && _maintenanceIndex == order.Length && (options.InventoryPhases & LoopPhase) != 0)
        {
            _maintenanceIndex++;
            TransitionTo(DutyCycleState.LoopMaintenance, nowSec);
            return;
        }
        var finished = MaintenanceOnly || LoopPhase == DutyLoopPhase.After;
        _loop.Reset();
        TransitionTo(finished ? DutyCycleState.Finished :
            panelOpen ? DutyCycleState.Queueing : DutyCycleState.OpeningPanel, nowSec);
    }

    private void OnDutyExited(float nowSec, byte playerLevel)
    {
        _flowEngine.Stop();
        if (_abortedCurrentRun)
        {
            _consecutiveAbortedRuns++;
        }
        else
        {
            _completedRuns++;
            _consecutiveAbortedRuns = 0;
        }

        _abortedCurrentRun = false;
        if (_consecutiveAbortedRuns >= MaxConsecutiveAbortedRuns)
        {
            EnterError($"Stopped after {_consecutiveAbortedRuns} aborted runs in a row.");
            return;
        }

        _checkedGoalsAfterExit = false;
        if (!TryFinishAfterExit(nowSec, playerLevel))
            TransitionTo(DutyCycleState.CooldownBetweenRuns, nowSec);
    }

    private bool TryFinishAfterExit(float nowSec, byte playerLevel)
    {
        // 队列退本后等落地再读职业与等级，全部达标后才执行一次结束维护。
        if (_levelJobs != null) return false;
        if (!ReachedLevelCap(_plan, playerLevel) && (_plan.TargetRunCount <= 0 || _completedRuns < _plan.TargetRunCount))
            return false;

        if (_consecutiveAbortedRuns == 0)
            BeginMaintenance(DutyLoopPhase.After, nowSec);
        else
            TransitionTo(DutyCycleState.Finished, nowSec);
        return true;
    }

    private bool SuspendLoot(in DutyFlowContext ctx)
    {
        // 沿途开箱被战斗接管时冻结靠近与交互计时，仍由节点引擎正常处理战斗。
        var blocked = ctx.IsBetweenAreas || ctx.IsCutscene ||
                      (_state == DutyCycleState.RunningDuty && ctx.InCombat);
        if (blocked || _lootSuspended || ctx.SawBetweenAreas)
        {
            var delta = MathF.Max(0, ctx.NowSec - _lastLootTick);
            if (_state != DutyCycleState.RunningDuty)
            {
                _stateEnteredSec += delta;
                if (!float.IsNegativeInfinity(_postDutyLootRollStartSec)) _postDutyLootRollStartSec += delta;
                _flowEngine.ShiftPostDutyChestTimers(delta);
            }
            _flowEngine.ShiftChestTimers(delta);
        }
        _lastLootTick = ctx.NowSec;
        _lootSuspended = blocked;
        // 过图时 InDuty 可能短暂清空。已读到副本外的有效地图时，照常进入结束维护。
        return blocked && (ctx.InDuty || ctx.TerritoryId == 0 || ctx.TerritoryId == _selectedDocument?.TerritoryId);
    }

    private bool RollPendingLoot(float nowSec)
    {
        if (_plan.LootRule == DutyLootRule.Ignore)
            return false;

        var count = Math.Clamp(_port.CopyPendingLoot(_lootScratch), 0, _lootScratch.Length);
        var hasUnrolled = false;
        for (var i = 0; i < count; i++)
        {
            ref readonly var item = ref _lootScratch[i];
            if (item.AlreadyRolled)
                continue;

            DutyLootAction? action = _plan.LootRule switch
            {
                DutyLootRule.NeedThenGreed => item.CanNeed ? DutyLootAction.Need : item.CanGreed ? DutyLootAction.Greed : null,
                DutyLootRule.GreedOnly => item.CanGreed ? DutyLootAction.Greed : null,
                DutyLootRule.PassAll => item.CanPass ? DutyLootAction.Pass : null,
                _ => null
            };

            if (action is null)
                continue;

            hasUnrolled = true;
            if (_prepPlanner.TryConsumeJitterSlot(nowSec, _plan.PrepOptions.MinJitterSec, _plan.PrepOptions.MaxJitterSec))
                _ = _port.RollLoot(item.SlotIndex, action.Value);
            break;
        }

        return hasUnrolled;
    }

    private void CancelOwnQueue()
    {
        if (_state is (DutyCycleState.Queueing or DutyCycleState.WaitingForMatch or DutyCycleState.EnteringDuty)
            && _port.GetQueueState() is (DutyQueueState.Queued or DutyQueueState.ConfirmOpen))
        {
            _port.CancelQueue();
        }
    }

    private static string FirstError(DutyFlowValidationResult result)
    {
        foreach (var issue in result.Issues)
        {
            if (issue.Severity == DutyFlowValidationSeverity.Error)
                return issue.Message;
        }

        return "unknown validation error";
    }

    private DutyCycleStepResult EnterError(string detail, in DutyFlowStepResult flowOut = default)
    {
        CancelOwnQueue();
        _loop.Reset();
        _flowEngine.Stop();
        _errorDetail = detail;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _state = DutyCycleState.Error;
        return BuildResult(flowOut);
    }

    private DutyFlowPortResult TryConfirmDutyEntryThrottled(float nowSec)
    {
        if (!float.IsNegativeInfinity(_lastConfirmAttemptSec)
            && float.IsFinite(nowSec)
            && (nowSec - _lastConfirmAttemptSec) < ConfirmDutyRetryIntervalSec)
        {
            return DutyFlowPortResult.Waiting("ConfirmThrottle");
        }

        _lastConfirmAttemptSec = nowSec;
        return _port.ConfirmDutyEntry();
    }

    private void TransitionTo(DutyCycleState next, float nowSec)
    {
        _collectionWait = default;
        _state = next;
        _stateEnteredSec = nowSec;
        if (next == DutyCycleState.RunningDuty)
        {
            _lastLootTick = nowSec;
            _lootSuspended = false;
        }
        _enteringIdleSinceSec = float.NegativeInfinity;
        _postDutyLootRollStartSec = float.NegativeInfinity;
        if (next is not (DutyCycleState.Queueing or DutyCycleState.WaitingForMatch or DutyCycleState.EnteringDuty))
            _lastConfirmAttemptSec = float.NegativeInfinity;
    }

    private DutyCycleStepResult BuildResult(in DutyFlowStepResult flowOut) =>
        new(
            _state,
            _selectedDocument?.TerritoryId ?? 0u,
            _selectedConditionId,
            _completedRuns,
            _plan.TargetRunCount,
            _errorDetail,
            _lastPrepStatus,
            flowOut);

    private bool IsLevelingDuty(DutyFlowDocument doc, uint conditionId)
    {
        // 究极神兵破坏作战是练级保留的 50 级四人讨伐战。
        if (doc.TerritoryId == 1048u && conditionId == 830u)
            return true;
        return doc.MinLevel is not (>= 50 and < 67) && _port.IsLevelingDungeon(conditionId);
    }

    private static bool SupportsEntryMode(DutyFlowDocument doc, DutyEntryMode mode) => mode switch
    {
        DutyEntryMode.Trust => doc.SupportsTrust,
        DutyEntryMode.DutySupport => doc.SupportsDutySupport,
        DutyEntryMode.DutyFinder => doc.SupportsDutyFinder,
        _ => true
    };

    private static int CompareCandidate(DutyTrustMember a, DutyTrustMember b, DutyRosterStrategy strategy)
    {
        var lvlCmp = a.Level.CompareTo(b.Level);
        if (lvlCmp != 0)
            return lvlCmp;

        return strategy == DutyRosterStrategy.BalancedLeveling
            ? a.MemberId.CompareTo(b.MemberId)
            : b.MemberId.CompareTo(a.MemberId);
    }
}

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
    /// <summary>按等级段规则或当前等级自动匹配。</summary>
    AutoByLevel = 0,

    /// <summary>显式指定单个目标副本。</summary>
    SpecificDuty = 1,

    /// <summary>自动升级模式：从用户自选候选列表中按等级、装等与准入条件自动择优。</summary>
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
    /// <summary>入口模式。</summary>
    public DutyEntryMode EntryMode { get; set; } = DutyEntryMode.DutySupport;

    /// <summary>目标刷本次数（0 表示无限循环）。</summary>
    public int TargetRunCount { get; set; } = 1;

    /// <summary>通关后退本延迟秒数。</summary>
    public float ExitDutyDelaySec { get; set; } = 3f;

    /// <summary>两轮之间的冷却秒数。</summary>
    public float CooldownBetweenRunsSec { get; set; } = 3f;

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

    /// <summary>自动升级模式的目标等级上限（0 表示不设上限，1..100 表示达到该等级后自动结束循环）。</summary>
    public int AutoLevelTargetLevel { get; set; }

    /// <summary>自动升级模式的用户自选候选副本列表。</summary>
    public List<DutyFlowCandidateSpec> AutoLevelCandidates { get; set; } = [];

    /// <summary>亲信战友编队策略。</summary>
    public DutyRosterStrategy RosterStrategy { get; set; } = DutyRosterStrategy.GameDefault;

    /// <summary>固定编队队员 ID 列表。</summary>
    public List<byte> FixedTrustMemberIds { get; set; } = [];

    /// <summary>战利品掷骰规则。</summary>
    public DutyLootRule LootRule { get; set; } = DutyLootRule.NeedThenGreed;

    /// <summary>任务搜索器选项。</summary>
    public DutyQueueOptions QueueOptions { get; set; }

    /// <summary>等级段选本规则（自上而下首条命中）。</summary>
    public List<DutyLevelBandRule> LevelBandRules { get; set; } = [];

    /// <summary>进本前战备维护配置。</summary>
    public DutyPrepOptions PrepOptions { get; set; } = new();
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
    Error = 13
}

/// <summary>进退本外层循环宿主端口契约。</summary>
public interface IDutyCyclePort
{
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
    /// <summary>当帧唯一有效的移动请求：战备阶段来自战备，副本内来自流程，其余阶段为空。</summary>
    public DutyFlowMoveRequest MoveRequest => State switch
    {
        DutyCycleState.Preparing => PrepStatus.MoveRequest,
        DutyCycleState.RunningDuty => FlowResult.MoveRequest,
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
public sealed class DutyCycleOrchestrator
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
    private string _errorDetail = string.Empty;
    private float _stateEnteredSec;
    private float _lastQueueAttemptSec = float.NegativeInfinity;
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
        DutyFlowEngine flowEngine)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _prepPlanner = prepPlanner ?? throw new ArgumentNullException(nameof(prepPlanner));
        _flowEngine = flowEngine ?? throw new ArgumentNullException(nameof(flowEngine));
    }

    /// <summary>当前循环状态。</summary>
    public DutyCycleState State => _state;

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
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _completedRuns = 0;
        _consecutiveAbortedRuns = 0;
        _selectedDocument = null;
        _selectedConditionId = 0u;
        _selectedSourceId = string.Empty;
        _abortedCurrentRun = false;
        _flowCompletedSec = float.NegativeInfinity;
        _lastFlowCompletedTickSec = float.NegativeInfinity;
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
        TransitionTo(DutyCycleState.SelectingDuty, nowSec);
    }

    /// <summary>原地更新运行方案参数，保留已完成次数与当前副本进度。</summary>
    public void UpdatePlan(DutyCyclePlan plan) =>
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));

    /// <summary>原地暂停外层循环并冻结节点推进与计时；不退本、不清空当前副本文档。</summary>
    public void Pause(float nowSec)
    {
        if (_isPaused || _state is DutyCycleState.Stopped or DutyCycleState.Finished or DutyCycleState.Error)
            return;

        _isPaused = true;
        _pausedAtSec = float.IsFinite(nowSec) ? nowSec : 0f;
        _lastPrepStatus = ClearPrepMoveRequest(in _lastPrepStatus);
        if (_state == DutyCycleState.RunningDuty)
            _flowEngine.Pause(_pausedAtSec);
        else if (_state == DutyCycleState.Preparing)
            _prepPlanner.Pause(_pausedAtSec);
    }

    /// <summary>从原地暂停恢复，平移相对时间戳并恢复内层流程引擎或战备状态机。</summary>
    public void Resume(in DutyFlowContext flowCtx)
    {
        if (!_isPaused)
            return;

        var safeNow = float.IsFinite(flowCtx.NowSec) ? flowCtx.NowSec : 0f;
        var delta = float.IsFinite(_pausedAtSec) ? MathF.Max(0f, safeNow - _pausedAtSec) : 0f;
        if (delta > 0f)
        {
            _stateEnteredSec += delta;
            if (!float.IsNegativeInfinity(_flowCompletedSec))
                _flowCompletedSec += delta;
            if (!float.IsNegativeInfinity(_lastFlowCompletedTickSec))
                _lastFlowCompletedTickSec += delta;
            if (!float.IsNegativeInfinity(_lastQueueAttemptSec))
                _lastQueueAttemptSec += delta;
            if (!float.IsNegativeInfinity(_lastConfirmAttemptSec))
                _lastConfirmAttemptSec += delta;
            if (!float.IsNegativeInfinity(_enteringIdleSinceSec))
                _enteringIdleSinceSec += delta;
        }

        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        if (_state == DutyCycleState.RunningDuty)
            _flowEngine.Resume(flowCtx.PlayerPosition, safeNow);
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
        var validation = _flowEngine.ResumeWithDocument(document, flowCtx.PlayerRole, nodeIndex, in flowCtx, defeatedBossIds);
        if (!validation.IsValid)
            return validation;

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
        if (plan is not null)
            _plan = plan;

        return ResumeAtNode(document, nodeIndex, in flowCtx, defeatedBossIds);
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
        _flowEngine.Stop();
        _prepPlanner.Reset();
        _selectedDocument = null;
        _selectedConditionId = 0u;
        _selectedSourceId = string.Empty;
        _completedRuns = 0;
        _consecutiveAbortedRuns = 0;
        _abortedCurrentRun = false;
        _flowCompletedSec = float.NegativeInfinity;
        _lastFlowCompletedTickSec = float.NegativeInfinity;
        _lastQueueAttemptSec = float.NegativeInfinity;
        _lastConfirmAttemptSec = float.NegativeInfinity;
        _enteringIdleSinceSec = float.NegativeInfinity;
        _queueAttemptsWithoutQueue = 0;
        _lastPrepStatus = default;
        _errorDetail = string.Empty;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _state = DutyCycleState.Stopped;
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

        if (plan.SelectionMode == DutySelectionMode.AutoLevelCandidates)
        {
            if (ReachedLevelCap(plan, playerLevel))
            {
                document = null!;
                conditionId = 0u;
                errorDetail = $"Automatic leveling reached target level {plan.AutoLevelTargetLevel} (player level {playerLevel}).";
                return false;
            }

            if (plan.AutoLevelCandidates.Count == 0)
            {
                document = null!;
                conditionId = 0u;
                errorDetail = "No auto-leveling candidates configured.";
                return false;
            }

            if (DutyFlowCandidateEvaluator.SelectBestCandidate(
                    plan.AutoLevelCandidates,
                    ResolveFromCatalogOrDelegate,
                    plan.EntryMode,
                    playerLevel,
                    playerItemLevel,
                    plan.AutoLevelTargetLevel,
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

        if (ReachedLevelCap(plan, playerLevel))
        {
            document = null!;
            conditionId = 0u;
            errorDetail = $"Automatic leveling stops at the level cap (player level {playerLevel}).";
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
        for (var i = 0; i < all.Count; i++)
        {
            var doc = all[i];
            if (playerLevel < doc.MinLevel || !SupportsEntryMode(doc, plan.EntryMode)
                || !IsLevelingDuty(doc, doc.ContentFinderConditionId))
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

        if (_isPaused || !float.IsFinite(nowSec) || _state is DutyCycleState.Stopped or DutyCycleState.Finished or DutyCycleState.Error)
            return BuildResult(default);

        // 满级后不再发起新一轮，已进本的流程仍正常通关、拾取和退出。
        if (!inDuty && ReachedLevelCap(_plan, ctx.PlayerLevel)
            && _state is DutyCycleState.SelectingDuty or DutyCycleState.Preparing
                or DutyCycleState.OpeningPanel or DutyCycleState.Queueing or DutyCycleState.CooldownBetweenRuns)
        {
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

                if (!TrySelectDutyForLevel(
                        _plan,
                        ctx.PlayerLevel,
                        ctx.PlayerItemLevel,
                        ctx.DutyItemLevelRequired,
                        ctx.IsDutyUnlocked,
                        ctx.ResolveCandidateFlow,
                        out var selected,
                        out var conditionId,
                        out var selectedSourceId,
                        out var selectError))
                    return EnterError(selectError);

                var runnable = _flowEngine.CheckRunnable(selected);
                if (!runnable.IsValid)
                    return EnterError($"Duty flow '{selected.DutyKey}' cannot run: {FirstError(runnable)}");

                _selectedDocument = selected;
                _selectedConditionId = conditionId;
                _selectedSourceId = selectedSourceId;
                _abortedCurrentRun = false;
                _prepPlanner.BeginPrep(_plan.PrepOptions);
                TransitionTo(DutyCycleState.Preparing, nowSec);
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

                var consumables = ctx.Consumables;
                _lastPrepStatus = _prepPlanner.Tick(in flowCtx, _plan.PrepOptions, in consumables);
                if (_lastPrepStatus.State == DutyPrepState.Completed)
                {
                    TransitionTo(ctx.IsDutyPanelOpen ? DutyCycleState.Queueing : DutyCycleState.OpeningPanel, nowSec);
                }
                else if (_lastPrepStatus.State == DutyPrepState.Failed)
                {
                    return EnterError($"Pre-duty prep failed ({_lastPrepStatus.FailureReason}): {_lastPrepStatus.FailureDetail}");
                }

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

                if ((nowSec - _lastQueueAttemptSec) >= MathF.Max(1f, _plan.QueueRetryIntervalSec))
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
                if (!inDuty)
                {
                    if (flowCtx.IsBetweenAreas)
                        return BuildResult(default);

                    // 未通关就离开多半是玩家主动退出或副本被解散，不应自动重新排本。
                    return EnterError("Left the duty before it was completed.");
                }

                RollPendingLoot(nowSec);

                var flowOut = _flowEngine.Tick(in flowCtx);
                if (flowCtx.IsDutyOver)
                {
                    _abortedCurrentRun = false;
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
                if (!inDuty)
                {
                    OnDutyExited(nowSec, ctx.PlayerLevel);
                    return BuildResult(default);
                }

                var hasPending = RollPendingLoot(nowSec);
                if (!hasPending || (nowSec - _stateEnteredSec) >= LootTimeoutSec)
                    TransitionTo(DutyCycleState.WaitingExitDelay, nowSec);

                return BuildResult(default);
            }

            case DutyCycleState.WaitingExitDelay:
            {
                if (!inDuty)
                {
                    OnDutyExited(nowSec, ctx.PlayerLevel);
                    return BuildResult(default);
                }

                RollPendingLoot(nowSec);

                if ((nowSec - _stateEnteredSec) >= MathF.Max(0f, _plan.ExitDutyDelaySec))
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
                    // 离开副本切图读条结束后才开始计算冷却，给城市 NPC 与背包留出加载窗口。
                    _stateEnteredSec = nowSec;
                    return BuildResult(default);
                }

                if (_plan.TargetRunCount > 0 && _completedRuns >= _plan.TargetRunCount)
                {
                    TransitionTo(DutyCycleState.Finished, nowSec);
                    return BuildResult(default);
                }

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
            else if (_plan.SelectionMode == DutySelectionMode.AutoLevelCandidates)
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

    private static bool ReachedLevelCap(DutyCyclePlan plan, byte playerLevel) => plan.SelectionMode switch
    {
        DutySelectionMode.AutoByLevel => playerLevel >= (plan.AutoLevelTargetLevel > 0 ? plan.AutoLevelTargetLevel : 100),
        DutySelectionMode.AutoLevelCandidates => plan.AutoLevelTargetLevel > 0 && playerLevel >= plan.AutoLevelTargetLevel,
        _ => false
    };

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

        if (ReachedLevelCap(_plan, playerLevel) || (_plan.TargetRunCount > 0 && _completedRuns >= _plan.TargetRunCount))
            TransitionTo(DutyCycleState.Finished, nowSec);
        else
            TransitionTo(DutyCycleState.CooldownBetweenRuns, nowSec);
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
        _state = next;
        _stateEnteredSec = nowSec;
        _enteringIdleSinceSec = float.NegativeInfinity;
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

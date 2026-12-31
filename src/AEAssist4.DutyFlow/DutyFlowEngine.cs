using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程引擎当前的细分等待阶段。</summary>
public enum DutyFlowWaitPhase : byte
{
    /// <summary>无等待计时。</summary>
    None = 0,

    /// <summary>等待治疗回蓝或靠近。</summary>
    HealerWait = 1,

    /// <summary>等待波次敌人进入战斗。</summary>
    PullEngage = 2,

    /// <summary>等待目标交互物件进入视野或出现。</summary>
    InteractTarget = 3,

    /// <summary>等待交互结果生效（物件消失或不可再交互）。</summary>
    InteractCompletion = 4,

    /// <summary>等待确认弹窗关闭。</summary>
    YesNoConfirm = 5,

    /// <summary>Boss 战前等待小队集合。</summary>
    BossGather = 6,

    /// <summary>等待 Boss 进入战斗。</summary>
    BossEngage = 7,

    /// <summary>确认 Boss 持续不存活。</summary>
    BossGoneConfirm = 8,

    /// <summary>等待捷径或转场触发。</summary>
    TransitionStart = 9,

    /// <summary>等待捷径/转场/返回落地。</summary>
    TransitionPoll = 10,

    /// <summary>等待条件节点满足。</summary>
    WaitNode = 11,

    /// <summary>死亡复活与回跑中。</summary>
    DeathRecovery = 12,

    /// <summary>自定义脚本步骤执行中。</summary>
    ScriptExecution = 13,

    /// <summary>SetPos 传送高空拉取亲信 NPC 等待中。</summary>
    SetPosPullNpc = 14
}

/// <summary>单局副本流程只读调试快照（零墙钟依赖）。</summary>
public readonly record struct DutyFlowDebugSnapshot(
    DutyFlowState State,
    bool IsPaused,
    int NodeIndex,
    int TotalNodes,
    string NodeId,
    string NodeLabel,
    DutyFlowNodeKind NodeKind,
    string NextNodeId,
    int WaypointIndex,
    int TotalWaypoints,
    Vector3 TargetPosition,
    float Distance3DYalms,
    float HorizontalDistanceYalms,
    float HeightDeltaYalms,
    float ToleranceYalms,
    DutyFlowWaitCondition WaitCondition,
    DutyFlowWaitPhase WaitPhase,
    float WaitElapsedSec,
    float WaitTimeoutSec,
    float WaitRemainingSec,
    ulong ActiveInteractGameObjectId,
    uint ActiveInteractDataId,
    bool InteractSubmitted,
    bool AwaitingYesNoConfirm,
    bool BossEngaged,
    bool RecoveringFromDeath,
    bool LastCombatActive,
    bool LastSuspendAutoTarget,
    DutyFlowFailureReason FailureReason,
    string FailureDetail,
    StuckWatchdogSnapshot StuckSnapshot);

/// <summary>
/// 单一纯 JSON 数据驱动副本流程状态机：
/// <c>Idle -> RunningNode -> CombatHold -> Interacting -> WaitingTransition -> Completed / Failed</c>。
/// 通过 <see cref="IDutyFlowPort"/> 与宿主完全解耦，零后台线程、零全局静态状态、零假成功回退。
/// </summary>
public sealed partial class DutyFlowEngine
{
    private const float SprintRequestDistanceYalms = 18f;
    private const float DeathReturnArrivalYalms = 2.5f;
    private const float DefaultInteractRetryIntervalSec = 0.5f;
    private const float SubmittedInteractRetryIntervalSec = 3f;
    private const float DialogStepIntervalSec = 0.3f;
    private const float BossGoneConfirmSec = 3f;
    private const float BossEngageTimeoutSec = 120f;
    private const float DefaultArenaRadiusYalms = 20f;
    private const float PullEngageTimeoutSec = 30f;
    private const float HealerWaitTimeoutSec = 30f;
    // 治疗等待超时后跨相邻拉怪节点保留的冷却秒数，防止节点推进后立刻再次进入 30s 停等。
    private const float HealerWaitTimeoutCooldownSec = 20f;
    // 停止距离略小于判定半径，避免恰好停在边界外而永远不算到达。
    private const float StopDistanceFactor = 0.8f;
    // 高度差超过该值视为不同楼层：多层副本里上下层坐标会水平重叠。
    private const float MaxArrivalHeightDeltaYalms = 5f;
    // 无 DataId 步行踩点转场时的紧贴到达容差，避免停在触发圈外导致转场超时。
    private const float WalkThroughTransitionToleranceYalms = 0.5f;
    // 无 DataId 步行踩点转场在到位后若持续未切图，延迟该秒数后重新移动并微步轻推。
    private const float WalkThroughTransitionNudgeDelaySec = 3f;
    private const float WalkThroughTransitionNudgeOffsetYalms = 1.2f;
    private const float WalkThroughTransitionNudgeFlipIntervalSec = 3.5f;
    // 垂直升降梯落地判定使用更严格的高度容差，防止悬空 5y 提前判落地。
    private const float LiftDestinationHeightToleranceYalms = 1.2f;
    // 交互完成等待期间连续 IsPlayerBusy 的上限保护，防止被非 YesNo 弹窗或占用态永久死挂。
    private const float InteractBusyTimeoutMinSec = 15f;
    // 交互无效果时的递进贴近重试下限、首档上限、最小有效收紧量、单次贴近移动上限与碰撞受阻回退余量。
    private const float InteractStepInMinDistanceYalms = 1.2f;
    private const float InteractStepInFirstTierMaxYalms = 2.4f;
    private const float InteractStepInMinDeltaYalms = 0.05f;
    private const float InteractStepInMaxMoveSec = 2.0f;
    private const float InteractStepInBlockedMarginYalms = 0.15f;
    // 移动阶段连续 IsPlayerBusy 冻结看门狗的上限保护。
    private const float MoveBusyFreezeLimitSec = 15f;
    // 拉怪节点退出 CombatHold 时的短防抖窗口，吸收亲信队友慢半拍脱战抖动。
    private const float CombatHoldExitDebounceSec = 0.6f;
    // Boss 场地进场内缩安全边距，避免在紫线边缘提前停步被关门外。
    private const float BossArenaEntryInsetYalms = 2.5f;
    // 非坦克在有 NPC 坦克领跑时的 Boss 房候战内缩边距（比进场安全边距多 1.5y，留足 1.5y 停步容差后仍保证跨过紫线）。
    private const float BossArenaStagingInsetYalms = BossArenaEntryInsetYalms + 1.5f;
    // 无边界 Boss 场地非坦克候战的最大距中心距离，避免停在 Boss 房外。
    private const float MaxUnboundedBossStagingDistanceYalms = 18f;
    // 非坦克在候战点等待 NPC 坦克开怪的超时秒数；超时后回退常规进场，避免因 NPC AI 等玩家靠近而死等 120s。
    private const float NpcTankEngageWaitTimeoutSec = 15f;
    // 无边界 Boss 节点的安全进场半径，避免回退 20y 伸出 Boss 房走廊提前停步。
    private const float UnboundedBossSafeEntryRadiusYalms = 6f;
    // 跳过已越过路点的最大距当前路点距离与横向走廊偏离上限（防发卡弯隔薄墙误跳）。
    private const float MaxSkipWaypointDistanceYalms = 25f;
    private const float MaxSkipWaypointLateralOffsetYalms = 6f;
    // 单帧连续路点/节点推进的最大步数护栏，防止零容差或异常图构成死循环。
    private const int MaxSameTickAdvances = 4;
    // 跨楼层或远距离瞬移判定高度阈值。
    private const float CrossFloorDeltaYalms = 15f;
    // 死亡复活后同区直接回跑的最大水平距离；超出则按同层最近节点/捷径重锚。
    private const float DeathSameSectionMaxDistanceYalms = 60f;
    // 复活点附近实景捷径探测与交互参数（排除副本通关出口 2000139）。
    private const float RecoveryShortcutSearchRadiusYalms = 25f;
    // 少数副本起点与入口捷径 2000700 相距较远或隔阶梯（如 978 45.2y、1267 29.1y 且 ΔY=12y），仅作为同层 25y 无命中时的入口捷径兜底。
    private const float EntranceShortcutRecoverySearchRadiusYalms = 55f;
    private const float EntranceShortcutRecoveryMaxHeightDeltaYalms = 15f;
    private const float RecoveryShortcutInteractDistYalms = 3.5f;
    private const float RecoveryShortcutTimeoutSec = 15f;
    private const float RecoveryShortcutApproachTimeoutSec = 30f;
    private const uint DungeonExitPointDataId = 2000139u;
    private const uint DungeonEntranceShortcutDataId = 2000700u;
    // 缺失或已开启宝箱在到点后等待刷出的最大秒数，超时自动跳过不中止副本。
    private const float MissingChestSkipTimeoutSec = 5f;
    // 小队/NPC 开怪感知半径。
    private const float PartyCombatSenseRadiusYalms = 35f;
    // 斜坡自动直走路径点判定阈值（NavigationMode=Auto 时，避免 Navex 在斜坡网格断裂或偏高时反复失败重算）。
    private const float SlopeDirectWalkMinDeltaYalms = 1.5f;
    private const float SlopeDirectWalkMaxDeltaYalms = 15.0f;
    private const float SlopeDirectWalkMinHorizDistYalms = 1.0f;
    private const float SlopeDirectWalkMaxHorizDistYalms = 30.0f;
    private const float SlopeDirectWalkMinGrade = 0.12f;

    private readonly IDutyFlowPort _port;
    private readonly StuckWatchdog _watchdog;
    private readonly IDutyFlowScriptResolver? _scriptResolver;
    private readonly Dictionary<string, IDutyFlowScript> _activeScripts = new(StringComparer.OrdinalIgnoreCase);

    private DutyFlowDocument? _document;
    private Dictionary<string, int>? _nodeIndexById;
    private DutyFlowRoleProfile? _roleProfile;
    private DutyFlowState _state = DutyFlowState.Idle;
    private DutyFlowFailureReason _failureReason;
    private string _failureDetail = string.Empty;

    private int _nodeIndex;
    private int _waypointIndex;
    private bool _arrivedAtNode;
    private bool _arrivedAtStaging;
    private bool _bossEngaged;
    private uint _observedBossDataId;
    private float _bossGoneSinceSec = float.NegativeInfinity;
    private float _engageWaitStartSec = float.NegativeInfinity;
    private float _npcTankWaitStartSec = float.NegativeInfinity;
    private bool _npcTankWaitTimedOut;
    private float _healerWaitStartSec = float.NegativeInfinity;
    private float _healerWaitCooldownUntilSec = float.NegativeInfinity;
    private bool _isWaitingForHealer;
    private bool _wasPullCombatActive;
    private float _combatClearSinceSec = float.NegativeInfinity;
    private float _moveBusyStartSec = float.NegativeInfinity;
    private float _approachStartSec = float.NegativeInfinity;
    private float _lastApproachTickSec = float.NegativeInfinity;
    private bool _recoveringFromDeath;
    private Vector3? _lastReachedAnchorPos;

    private bool _usingRecoveryShortcut;
    private ulong _recoveryShortcutObjectId;
    private Vector3 _recoveryShortcutStartPos;
    private float _recoveryShortcutStartSec = float.NegativeInfinity;
    private float _recoveryShortcutBusyStartSec = float.NegativeInfinity;
    private float _recoveryShortcutLastTickSec = float.NegativeInfinity;
    private bool _recoveryShortcutSubmitted;
    private bool _recoveryShortcutApproached;
    private bool _recoveryShortcutSettled;
    private float _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
    private float _recoveryShortcutLastInteractSec = float.NegativeInfinity;
    private bool _recoveryShortcutSawBetweenAreas;

    private const float InteractStopSettleSec = 0.25f;

    private ulong _activeInteractGameObjectId;
    private uint _activeInteractDataId;
    private bool _interactSubmitted;
    private bool _interactApproached;
    private bool _interactSettled;
    private float _interactSettleUntilSec = float.NegativeInfinity;
    private bool _awaitingYesNoConfirm;
    private float _nextDialogStepSec = float.NegativeInfinity;
    private float _interactStartSec = float.NegativeInfinity;
    private float _interactBusyStartSec = float.NegativeInfinity;
    private float _lastInteractAttemptSec = float.NegativeInfinity;
    private float _interactTightenedApproachDistYalms = float.NaN;
    private float _interactStepInStartSec = float.NegativeInfinity;
    private bool _interactStepInBlocked;

    private bool _transitionSubmitted;
    private bool _walkInsteadOfReturn;
    private float _transitionStartSec = float.NegativeInfinity;
    private float _lastTransitionTickSec = float.NegativeInfinity;
    private uint _transitionStartTerritoryId;
    private Vector3 _transitionStartPos;
    private bool _hasPreTransitionOrigin;
    private Vector3 _preTransitionOriginPos;
    private uint _preTransitionOriginTerritoryId;

    private bool _hasNodeEntryPos;
    private Vector3 _nodeEntryPos;
    private uint _nodeEntryTerritoryId;
    private bool _hasDirectMoveApproachOrigin;
    private Vector3 _directMoveApproachOriginPos;
    private bool _hasLastNodePlayerPos;
    private Vector3 _lastNodePlayerPos;
    private bool _sawBetweenAreasOnNode;
    private bool _hasLatchedSlopeBypass;
    private Vector3 _latchedSlopeBypassTarget;
    private bool _hasSuppressedAutoSlopeBypass;
    private Vector3 _suppressedAutoSlopeTarget;
    private bool _wasAutoSlopeBypassLastTick;
    private bool _emittedMoveRequestLastTick;

    private float _waitStartSec = float.NegativeInfinity;
    private uint _waitStartTerritoryId;

    private float _scriptStartSec = float.NegativeInfinity;
    private float _scriptCombatHoldSinceSec = float.NegativeInfinity;
    private uint _scriptLastCompletedInteractDataId;
    private int _scriptCompletedInteractCount;
    private uint _scriptActiveTargetDataId;
    private ulong _scriptActiveTargetGameObjectId;
    private int _scriptSkipCount;
    private float _lastPauseTickSec = float.NegativeInfinity;
    private float _nextReviveAttemptSec = float.NegativeInfinity;

    private bool _lastCombatActive;
    private bool _lastSuspendAutoTarget;
    private bool _isPaused;
    private float _pausedAtSec = float.NegativeInfinity;
    private int _lastNotifiedNodeIndex = -1;
    private DutyFlowState _lastNotifiedState = DutyFlowState.Idle;
    private readonly HashSet<uint> _defeatedBossDataIds = [];
    private readonly HashSet<string> _completedNodeIds = new(StringComparer.Ordinal);

    /// <summary>构造副本流程状态机。</summary>
    /// <param name="port">宿主解耦端口。</param>
    /// <param name="watchdog">可选防卡死看门狗。</param>
    /// <param name="scriptResolver">可选自定义脚本解析器。</param>
    public DutyFlowEngine(
        IDutyFlowPort port,
        StuckWatchdog? watchdog = null,
        IDutyFlowScriptResolver? scriptResolver = null)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _watchdog = watchdog ?? new StuckWatchdog();
        _scriptResolver = scriptResolver;
    }

    /// <summary>当前装载的流程文档（停止或重置后必为 <c>null</c>）。</summary>
    public DutyFlowDocument? ActiveDocument => _document;

    /// <summary>当前宿主端口声明的可选能力集合。</summary>
    public DutyFlowCapabilities HostCapabilities => _port.Capabilities;

    /// <summary>当前生效的职能行为配置（停止或重置后必为 <c>null</c>）。</summary>
    public DutyFlowRoleProfile? ActiveRoleProfile => _roleProfile;

    /// <summary>当前状态。</summary>
    public DutyFlowState State => _state;

    /// <summary>当前是否处于原地暂停状态（保留文档、节点与相对超时进度）。</summary>
    public bool IsPaused => _isPaused;

    /// <summary>当前运行期间观测到的已击败主首领 DataId 集合。</summary>
    public IReadOnlyCollection<uint> DefeatedBossDataIds => _defeatedBossDataIds;

    /// <summary>当前节点下标（0 基）。</summary>
    public int CurrentNodeIndex => _nodeIndex;

    /// <summary>节点总数。</summary>
    public int TotalNodes => _document?.Nodes.Count ?? 0;

    /// <summary>当前失败原因。</summary>
    public DutyFlowFailureReason FailureReason => _failureReason;

    /// <summary>当前失败详情文本。</summary>
    public string FailureDetail => _failureDetail;

    /// <summary>当前防卡死看门狗真实所处阶段（外部占用或暂停冻结期间保留冻结前阶段，不回退为 Normal）。</summary>
    public StuckRecoveryStage WatchdogStage => _watchdog.Stage;

    /// <summary>当前节点 ID（无活跃文档时为空串）。</summary>
    public string CurrentNodeId =>
        _document is not null && (uint)_nodeIndex < (uint)_document.Nodes.Count
            ? _document.Nodes[_nodeIndex].Id
            : string.Empty;

    /// <summary>当前生效的 Boss 场地边界（非 Boss 节点为无边界）。</summary>
    public DutyFlowArenaBounds ActiveArenaBounds
    {
        get
        {
            if (_document is null || (uint)_nodeIndex >= (uint)_document.Nodes.Count)
                return DutyFlowArenaBounds.Unbounded;

            var node = _document.Nodes[_nodeIndex];
            return node.Kind == DutyFlowNodeKind.BossArena && node.ArenaBounds is not null
                ? node.ArenaBounds
                : DutyFlowArenaBounds.Unbounded;
        }
    }

    /// <summary>
    /// 校验文档本身，并确认其中每个节点需要的宿主能力都已提供；排本前调用，避免进本后才在某个节点失败。
    /// </summary>
    public DutyFlowValidationResult CheckRunnable(DutyFlowDocument document) => CheckRunnable(document, null);

    private DutyFlowValidationResult CheckRunnable(DutyFlowDocument document, HashSet<string>? staleScripts)
    {
        ArgumentNullException.ThrowIfNull(document);

        var validation = DutyFlowValidator.Validate(document);
        if (!validation.IsValid)
            return validation;

        List<DutyFlowValidationIssue>? missing = null;
        var capabilities = _port.Capabilities;
        if (document.RequiresDirectTeleport && !capabilities.HasFlag(DutyFlowCapabilities.DirectTeleport))
        {
            (missing ??= []).Add(new DutyFlowValidationIssue(
                DutyFlowValidationSeverity.Error, "DF_CAPABILITY_DIRECT_TELEPORT", string.Empty,
                "Document requires Direct Teleport (SetPos) movement mode, which is not enabled."));
        }
        if (_scriptResolver is not null)
        {
            List<string>? prewarmKeys = null;
            foreach (var node in document.Nodes)
            {
                if (node.Kind == DutyFlowNodeKind.Script && !string.IsNullOrWhiteSpace(node.ScriptKey))
                {
                    prewarmKeys ??= [];
                    if (!prewarmKeys.Contains(node.ScriptKey!, StringComparer.OrdinalIgnoreCase))
                        prewarmKeys.Add(node.ScriptKey!);
                }
            }

            if (prewarmKeys is { Count: > 0 })
                _scriptResolver.Prewarm(prewarmKeys, document.DutyKey, document.TerritoryId);
        }

        foreach (var node in document.Nodes)
        {
            if (node.RequiresYesNo && !capabilities.HasFlag(DutyFlowCapabilities.ConfirmYesNo))
            {
                (missing ??= []).Add(new DutyFlowValidationIssue(
                    DutyFlowValidationSeverity.Error, "DF_CAPABILITY_YESNO", node.Id,
                    $"Node '{node.Id}' needs dialog confirmation, which this host does not support."));
            }

            // 有落点坐标时可以步行代替返回。
            if (node.UseReturnSpell && node.ExpectedDestination is null
                && !capabilities.HasFlag(DutyFlowCapabilities.UseReturn))
            {
                (missing ??= []).Add(new DutyFlowValidationIssue(
                    DutyFlowValidationSeverity.Error, "DF_CAPABILITY_RETURN", node.Id,
                    $"Node '{node.Id}' needs the Return action, which this host does not support."));
            }

            if (node.Kind == DutyFlowNodeKind.Script)
            {
                if (!capabilities.HasFlag(DutyFlowCapabilities.RunScripts))
                {
                    (missing ??= []).Add(new DutyFlowValidationIssue(
                        DutyFlowValidationSeverity.Error, "DF_CAPABILITY_SCRIPT", node.Id,
                        $"Node '{node.Id}' needs script execution, which this host does not support."));
                }

                if (_scriptResolver is null)
                {
                    (missing ??= []).Add(new DutyFlowValidationIssue(
                        DutyFlowValidationSeverity.Error, "DF_SCRIPT_LOAD_FAILED", node.Id,
                        $"Node '{node.Id}' requires script '{node.ScriptKey}', but no script resolver is configured."));
                }
                else
                {
                    var status = _scriptResolver.TryResolveNonBlocking(
                        node.ScriptKey!,
                        document.DutyKey,
                        document.TerritoryId,
                        out var resolved,
                        out var err);
                    if (status == DutyFlowScriptResolveStatus.Ready && resolved is not null)
                    {
                        if (staleScripts is not null && _activeScripts.TryGetValue(node.ScriptKey!, out var active)
                            && ReferenceEquals(active, resolved))
                        {
                            staleScripts.Remove(node.ScriptKey!);
                        }
                    }
                    else if (status != DutyFlowScriptResolveStatus.Pending)
                    {
                        var detail = string.IsNullOrWhiteSpace(err)
                            ? $"Script '{node.ScriptKey}' failed to load."
                            : err;
                        (missing ??= []).Add(new DutyFlowValidationIssue(
                            DutyFlowValidationSeverity.Error, "DF_SCRIPT_LOAD_FAILED", node.Id, detail));
                    }
                }
            }
        }

        return missing is null ? validation : new DutyFlowValidationResult(missing);
    }

    /// <summary>校验并启动指定流程文档。</summary>
    public DutyFlowValidationResult Start(
        DutyFlowDocument document,
        DutyFlowRoleCategory playerRole,
        Vector3 initialPlayerPos,
        float nowSec)
    {
        ArgumentNullException.ThrowIfNull(document);

        var validation = CheckRunnable(document);
        if (!validation.IsValid)
        {
            ClearAllState();
            _state = DutyFlowState.Failed;
            _failureReason = DutyFlowFailureReason.ValidationFailed;
            _failureDetail = validation.Issues.Count > 0 ? validation.Issues[0].Message : "Validation failed.";
            return validation;
        }

        ClearAllState();
        _document = document;
        _documentHasManualSkyWait = ComputeDocumentHasManualSkyWait(document);
        _nodeIndexById = new Dictionary<string, int>(document.Nodes.Count, StringComparer.Ordinal);
        for (var i = 0; i < document.Nodes.Count; i++)
            _nodeIndexById[document.Nodes[i].Id] = i;

        _roleProfile = document.ResolveRoleProfile(playerRole);
        _lastReachedAnchorPos = initialPlayerPos;
        _nodeIndex = 0;
        _watchdog.Reset(initialPlayerPos, nowSec);
        SetState(DutyFlowState.RunningNode);
        return validation;
    }

    /// <summary>停止流程并彻底清空全部活跃文档、节点、交互与回调状态引用（零滞留）。</summary>
    public void Stop()
    {
        ClearAllState();
        ApplyCombatState(active: false, suspendAutoTarget: false);
    }

    /// <summary>重置流程引擎至 <see cref="DutyFlowState.Idle"/> 并释放全部引用。</summary>
    public void Reset() => Stop();

    /// <summary>跳转至指定节点下标并重置本节点执行状态。</summary>
    public bool JumpToNode(int nodeIndex, Vector3 currentPlayerPos, float nowSec)
    {
        if (_document is null || (uint)nodeIndex >= (uint)_document.Nodes.Count)
        {
            _failureReason = DutyFlowFailureReason.InvalidNodeIndex;
            _failureDetail = $"Node index {nodeIndex} is out of range.";
            return false;
        }

        ResetActiveScripts();
        ResetPerNodeState();
        _emittedMoveRequestLastTick = false;
        _nodeIndex = nodeIndex;
        _failureReason = DutyFlowFailureReason.None;
        _failureDetail = string.Empty;
        _watchdog.Reset(currentPlayerPos, nowSec);
        SetState(DutyFlowState.RunningNode);
        return true;
    }

    /// <summary>原地暂停当前流程并冻结超时计时；不清空文档与节点进度。</summary>
    public void Pause(float nowSec)
    {
        if (_isPaused || (!_postDutyChestActive && _state is DutyFlowState.Idle or DutyFlowState.Completed or DutyFlowState.Failed))
            return;

        _isPaused = true;
        _pausedAtSec = float.IsFinite(nowSec) ? nowSec : 0f;
        _emittedMoveRequestLastTick = false;
        ApplyCombatState(active: false, suspendAutoTarget: false);
    }

    /// <summary>恢复原地暂停的流程，将全部相对起始时间戳平移暂停时长并重置卡死看门狗。</summary>
    public void Resume(Vector3 currentPlayerPos, float nowSec)
    {
        if (!_isPaused)
            return;

        var safeNow = float.IsFinite(nowSec) ? nowSec : 0f;
        var delta = float.IsFinite(_pausedAtSec) ? MathF.Max(0f, safeNow - _pausedAtSec) : 0f;
        ShiftTimers(delta);
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _emittedMoveRequestLastTick = false;
        _watchdog.Reset(currentPlayerPos, safeNow);
    }

    /// <summary>
    /// 在保留运行期语境的前提下热切换流程文档并从指定节点恢复，按当前战斗/交互/死亡/弹窗态应用安全边界。
    /// </summary>
    public DutyFlowValidationResult ResumeWithDocument(
        DutyFlowDocument document,
        DutyFlowRoleCategory playerRole,
        int nodeIndex,
        in DutyFlowContext ctx,
        IReadOnlyCollection<uint>? externalDefeatedBossIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        // 重载时只保留同一脚本实例的状态。
        var staleScripts = _activeScripts.Count == 0 ? null : new HashSet<string>(_activeScripts.Keys, _activeScripts.Comparer);
        var validation = CheckRunnable(document, staleScripts);
        if (!validation.IsValid)
        {
            _failureReason = DutyFlowFailureReason.ValidationFailed;
            _failureDetail = validation.Issues.Count > 0 ? validation.Issues[0].Message : "Validation failed.";
            return validation;
        }

        if ((uint)nodeIndex >= (uint)document.Nodes.Count)
        {
            _failureReason = DutyFlowFailureReason.InvalidNodeIndex;
            _failureDetail = $"Node index {nodeIndex} is out of range.";
            return new DutyFlowValidationResult([
                new DutyFlowValidationIssue(
                    DutyFlowValidationSeverity.Error,
                    "DF_NODE_INDEX",
                    string.Empty,
                    _failureDetail)
            ]);
        }

        var isTerritoryChange = _document is not null && _document.TerritoryId != document.TerritoryId;
        var mergedDefeated = new HashSet<uint>();
        if (!isTerritoryChange)
        {
            foreach (var id in _defeatedBossDataIds)
                mergedDefeated.Add(id);
        }
        if (externalDefeatedBossIds is not null)
        {
            foreach (var id in externalDefeatedBossIds)
            {
                if (id != 0u)
                    mergedDefeated.Add(id);
            }
        }

        ResumeChestSearch(document, nodeIndex, in ctx, isTerritoryChange);
        if (isTerritoryChange)
        {
            _completedNodeIds.Clear();
            ClearActiveScripts();
            _scriptSkipCount = 0;
            _healerWaitCooldownUntilSec = float.NegativeInfinity;
        }
        else if (staleScripts is not null)
        {
            foreach (var key in staleScripts)
                _activeScripts.Remove(key);
        }

        _document = document;
        _documentHasManualSkyWait = ComputeDocumentHasManualSkyWait(document);
        _nodeIndexById = new Dictionary<string, int>(document.Nodes.Count, StringComparer.Ordinal);
        for (var i = 0; i < document.Nodes.Count; i++)
            _nodeIndexById[document.Nodes[i].Id] = i;

        _defeatedBossDataIds.Clear();
        foreach (var id in mergedDefeated)
            _defeatedBossDataIds.Add(id);

        _roleProfile = document.ResolveRoleProfile(playerRole);
        _failureReason = DutyFlowFailureReason.None;
        _failureDetail = string.Empty;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _recoveringFromDeath = false;
        ResetPostDutyChestState();
        ResetRecoveryShortcutState();
        _lastReachedAnchorPos = ctx.PlayerPosition;
        _emittedMoveRequestLastTick = false;
        ResetPerNodeState();
        _nodeIndex = nodeIndex;
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        var node = document.Nodes[nodeIndex];
        if (ctx.IsDead || ctx.IsRevivePromptOpen)
        {
            _recoveringFromDeath = true;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
        }
        else if (ctx.IsYesNoOpen)
        {
            _awaitingYesNoConfirm = node.RequiresYesNo;
            CapturePreInteractTransitionOrigin(in ctx);
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
        }
        else if (ctx.InCombat)
        {
            if (node.Kind == DutyFlowNodeKind.BossArena)
            {
                _arrivedAtNode = IsPlayerSafelyInsideBossArena(node, ctx.PlayerPosition);
                InspectBossArenaActors(in ctx, node, node.PrimaryBossDataId, out var bossAlive, out var bossInCombat, out var aliveBossDataId, out _, out _);
                if ((node.PrimaryBossDataId != 0u && bossAlive)
                    || (bossAlive && (bossInCombat || ctx.EncounterInBossBattle))
                    || (_arrivedAtNode && ctx.EncounterInBossBattle))
                {
                    _bossEngaged = true;
                    if (node.PrimaryBossDataId == 0u && aliveBossDataId != 0u)
                        _observedBossDataId = aliveBossDataId;
                }
            }

            ApplyCombatState(active: true, suspendAutoTarget: false);
            SetState(DutyFlowState.CombatHold);
        }
        else
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            SetState(DutyFlowState.RunningNode);
        }

        return validation;
    }

    /// <summary>生成当前帧零墙钟只读调试快照。</summary>
    public DutyFlowDebugSnapshot GetDebugSnapshot(Vector3 playerPos, float nowSec)
    {
        var nodeId = string.Empty;
        var nodeLabel = string.Empty;
        var kind = DutyFlowNodeKind.PullAnchor;
        var nextNodeId = string.Empty;
        var total = 0;
        var totalWaypoints = 0;
        var targetPos = playerPos;
        var tolerance = 0f;
        var waitCond = DutyFlowWaitCondition.None;

        if (_document is not null)
        {
            total = _document.Nodes.Count;
            if ((uint)_nodeIndex < (uint)total)
            {
                var node = _document.Nodes[_nodeIndex];
                nodeId = node.Id;
                nodeLabel = node.Label ?? string.Empty;
                kind = node.Kind;
                nextNodeId = node.NextNodeId ?? string.Empty;
                totalWaypoints = node.Waypoints.Count;
                tolerance = node.ToleranceYalms;
                waitCond = node.WaitCondition;
                targetPos = kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition && _waypointIndex < totalWaypoints
                    ? node.Waypoints[_waypointIndex].ToVector3()
                    : node.Position.ToVector3();
            }
        }

        var dx = playerPos.X - targetPos.X;
        var dy = playerPos.Y - targetPos.Y;
        var dz = playerPos.Z - targetPos.Z;
        var horizDist = MathF.Sqrt((dx * dx) + (dz * dz));
        var dist3D = MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        var evalNow = _isPaused && float.IsFinite(_pausedAtSec) ? _pausedAtSec : nowSec;
        var (waitPhase, waitElapsed, waitTimeout) = ResolveWaitTelemetry(evalNow);
        var waitRemaining = waitTimeout > 0f ? MathF.Max(0f, waitTimeout - waitElapsed) : 0f;

        return new DutyFlowDebugSnapshot(
            _state,
            _isPaused,
            _nodeIndex,
            total,
            nodeId,
            nodeLabel,
            kind,
            nextNodeId,
            _waypointIndex,
            totalWaypoints,
            targetPos,
            dist3D,
            horizDist,
            dy,
            tolerance,
            waitCond,
            waitPhase,
            waitElapsed,
            waitTimeout,
            waitRemaining,
            _activeInteractGameObjectId,
            _activeInteractDataId,
            _interactSubmitted,
            _awaitingYesNoConfirm,
            _bossEngaged,
            _recoveringFromDeath,
            _lastCombatActive,
            _lastSuspendAutoTarget,
            _failureReason,
            _failureDetail,
            _watchdog.GetSnapshot(evalNow));
    }

    /// <summary>按帧被动推进单一状态机。</summary>
    public DutyFlowStepResult Tick(in DutyFlowContext ctx)
    {
        if (_isPaused || !float.IsFinite(ctx.NowSec))
        {
            _emittedMoveRequestLastTick = false;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (_state is DutyFlowState.Idle or DutyFlowState.Completed or DutyFlowState.Failed)
        {
            _emittedMoveRequestLastTick = false;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: _state == DutyFlowState.Failed && _failureReason is DutyFlowFailureReason.StuckAbort or DutyFlowFailureReason.ForcedAbort);
        }

        if (_document is null)
        {
            _emittedMoveRequestLastTick = false;
            return Fail(DutyFlowFailureReason.NoActiveDocument, "No active DutyFlowDocument loaded.", abortDuty: false);
        }

        if (ctx.ForceAbort)
        {
            _emittedMoveRequestLastTick = false;
            return Fail(DutyFlowFailureReason.ForcedAbort, "Flow aborted by caller.", abortDuty: true);
        }

        if (ctx.IsDutyOver)
        {
            _emittedMoveRequestLastTick = false;
            ApplyCombatState(active: false, suspendAutoTarget: false);
            ResetPerNodeState();
            SetState(DutyFlowState.Completed);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 开场屏障尚未解除，或团灭后等待重新开始：保留当前节点，清空战斗进度与脚本状态，等副本再次开始。
        if (ctx.InDuty && !ctx.IsDutyStarted)
        {
            _emittedMoveRequestLastTick = false;
            if (ctx.IsDead)
                _recoveringFromDeath = true;
            ResetRecoveryShortcutState();
            ResetActiveScripts();
            ResetPerNodeState();
            ApplyCombatState(active: false, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            if (ctx.IsDead && ctx.IsRevivePromptOpen)
                TryConfirmReviveThrottled(ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 处理死亡复活与纯地面回跑（严禁瞬移）。
        if (TryHandleDeathRecovery(in ctx, out var recoveryResult))
        {
            _emittedMoveRequestLastTick = recoveryResult.MoveRequest.IsActive;
            return recoveryResult;
        }

        // 过场或切图读条期间暂停看门狗、移动请求与全部非转场等待计时（转场节点自身在 WaitingTransition 中继续检测）。
        if (ctx.IsCutscene || ctx.IsBetweenAreas)
        {
            if (_state != DutyFlowState.WaitingTransition)
            {
                _emittedMoveRequestLastTick = false;
                if (ctx.IsBetweenAreas || ctx.SawBetweenAreas)
                    _sawBetweenAreasOnNode = true;
                if (!float.IsNegativeInfinity(_lastPauseTickSec))
                    ShiftTimers(MathF.Max(0f, ctx.NowSec - _lastPauseTickSec));
                _lastPauseTickSec = ctx.NowSec;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }
        else
        {
            _lastPauseTickSec = float.NegativeInfinity;
        }

        if (ctx.IsBetweenAreas || ctx.SawBetweenAreas)
            _sawBetweenAreasOnNode = true;

        if (_discoverChests && TryLootOnRoute(in ctx, out var chestResult))
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            _emittedMoveRequestLastTick = chestResult.MoveRequest.IsActive;
            return chestResult;
        }

        DutyFlowStepResult stepResult = default;
        DutyFlowNode? executedNode = null;

        for (var advanceStep = 0; advanceStep < MaxSameTickAdvances; advanceStep++)
        {
            if (_document is null || (uint)_nodeIndex >= (uint)_document.Nodes.Count)
                break;

            var node = _document.Nodes[_nodeIndex];
            executedNode = node;
            var advancedFromPull = false;

            stepResult = node.Kind switch
            {
                DutyFlowNodeKind.PullAnchor => ExecutePullAnchor(in ctx, node, out advancedFromPull),
                DutyFlowNodeKind.Interactable => ExecuteInteractable(in ctx, node),
                DutyFlowNodeKind.BossArena => ExecuteBossArena(in ctx, node),
                DutyFlowNodeKind.Shortcut => ExecuteShortcut(in ctx, node),
                DutyFlowNodeKind.Transition => ExecuteTransition(in ctx, node),
                DutyFlowNodeKind.Wait => ExecuteWait(in ctx, node),
                DutyFlowNodeKind.Script => ExecuteScript(in ctx, node),
                _ => Fail(DutyFlowFailureReason.ValidationFailed, $"Unsupported node kind '{node.Kind}'.", abortDuty: false)
            };

            // 拉怪锚点到达并推进到下一可立即移动节点时，当帧直接重算并输出新移动请求，避免插入 1 帧空停击穿 Navex 平滑续走。
            if (!advancedFromPull
                || _document is null
                || (uint)_nodeIndex >= (uint)_document.Nodes.Count
                || !CanChainIntoNextNodeSameTick(in ctx, _document.Nodes[_nodeIndex]))
            {
                break;
            }
        }

        if (executedNode is not null
            && _document is not null
            && (uint)_nodeIndex < (uint)_document.Nodes.Count
            && ReferenceEquals(_document.Nodes[_nodeIndex], executedNode))
        {
            _lastNodePlayerPos = ctx.PlayerPosition;
            _hasLastNodePlayerPos = true;
        }

        _emittedMoveRequestLastTick = stepResult.MoveRequest.IsActive;
        return stepResult;
    }

    private bool CanChainIntoNextNodeSameTick(in DutyFlowContext ctx, DutyFlowNode nextNode)
    {
        if (_state != DutyFlowState.RunningNode)
            return false;

        return nextNode.Kind switch
        {
            DutyFlowNodeKind.PullAnchor => true,
            DutyFlowNodeKind.BossArena => !IsBossAlreadyDefeated(in ctx, nextNode)
                && (IsInsideBossArena(nextNode, ctx.PlayerPosition)
                    || !IsWithin(ctx.PlayerPosition, nextNode.Position.ToVector3(), nextNode.ToleranceYalms)),
            DutyFlowNodeKind.Interactable => !IsWithinInteractApproach(in ctx, nextNode, nextNode.InteractableKind, nextNode.MaxInteractDistanceYalms),
            DutyFlowNodeKind.Shortcut => !IsWithinInteractApproach(in ctx, nextNode, DutyInteractableKind.Shortcut, nextNode.MaxInteractDistanceYalms),
            DutyFlowNodeKind.Transition when !nextNode.UseReturnSpell => nextNode.Waypoints.Count > 0
                || (!HasEarlyTransitionCompleted(in ctx, nextNode) && !IsWithinTransitionApproach(in ctx, nextNode)),
            DutyFlowNodeKind.Wait => !IsWithin(ctx.PlayerPosition, nextNode.Position.ToVector3(), nextNode.ToleranceYalms),
            _ => false
        };
    }

    private bool IsBossAlreadyDefeated(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var effectiveBossDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _observedBossDataId;
        var alreadyDefeated = _completedNodeIds.Contains(node.Id)
            || (effectiveBossDataId != 0u && _defeatedBossDataIds.Contains(effectiveBossDataId));
        if (!alreadyDefeated)
            return false;

        InspectBossArenaActors(in ctx, node, effectiveBossDataId, out var bossAlive, out _, out _, out _, out _);
        return !bossAlive;
    }

    private static bool IsWithinInteractApproach(in DutyFlowContext ctx, DutyFlowNode node, DutyInteractableKind kind, float maxInteractDist)
    {
        var anchorPos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, kind, anchorPos, node.SearchRadiusYalms, out var actor);
        var targetPos = hasActor ? actor.Position : anchorPos;
        var interactDist = ResolveInteractApproachDistance(maxInteractDist, in actor, hasActor);
        return IsWithin(ctx.PlayerPosition, targetPos, interactDist);
    }

    private static bool IsWithinTransitionApproach(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var pos = node.Position.ToVector3();
        DutyFlowActor actor = default;
        var hasActor = node.DataId != 0u
            && TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, pos, node.SearchRadiusYalms, out actor);
        var targetPos = hasActor ? actor.Position : pos;
        var arrivalTolerance = node.DataId == 0u
            ? MathF.Min(node.ToleranceYalms, WalkThroughTransitionToleranceYalms)
            : ResolveInteractApproachDistance(node.MaxInteractDistanceYalms, in actor, hasActor);
        return IsWithin(ctx.PlayerPosition, targetPos, arrivalTolerance);
    }

    private DutyFlowStepResult ExecutePullAnchor(in DutyFlowContext ctx, DutyFlowNode node, out bool advancedNode)
    {
        advancedNode = false;
        // 玩家已在连续 PullAnchor 之后跨入下游 BossArena（如一波流/手动跑位绕过前置拉怪锚点）：立即衔接至 BossArena，避免整场 Boss 战滞留旧 PullAnchor。
        if (TryAdvanceIntoEnteredBossArena(in ctx))
        {
            advancedNode = true;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 若已提前踩过紧邻的跨楼层步行转场并落到目标楼层（即使瞬间与目标楼层怪交战），优先衔接至转场节点避免滞留旧拉怪锚点。
        if (TryAdvanceLandedCrossFloorTransition(in ctx, node))
        {
            advancedNode = true;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var profile = _roleProfile ?? DutyFlowRoleProfile.CreateDefault(ctx.PlayerRole);
        var effectivePolicy = node.PullPolicy ?? profile.PullPolicy;

        for (var wpStep = 0; wpStep < MaxSameTickAdvances; wpStep++)
        {
            // 战斗位移后跳过已经越过的旧路点，避免脱战后往回倒跑。
            SkipPassedWaypoints(ctx.PlayerPosition, node);

            var isFinalAnchor = _waypointIndex >= node.Waypoints.Count;
            var target = isFinalAnchor
                ? node.Position.ToVector3()
                : node.Waypoints[_waypointIndex].ToVector3();

            var ignoreCombat = node.IgnoreCombat;
            var senseRadius = MathF.Max(node.ClearRadiusYalms, PartyCombatSenseRadiusYalms);
            var engageHoldRange = MathF.Max(profile.EngageDistanceYalms + 4f, 18f);
            var hasEngagedHostileInPlayerRange = false;
            var partyOrEnemyCombat = !ignoreCombat && IsPartyOrEnemyInCombat(in ctx, target, senseRadius, engageHoldRange, out hasEngagedHostileInPlayerRange);
            var anyPartyInCombat = !ignoreCombat && HasAnyPartyMemberInCombat(in ctx);
            var nearPullTarget = IsWithin(ctx.PlayerPosition, target, MathF.Max(node.ClearRadiusYalms, node.ToleranceYalms));
            // 仅队友在远端开怪、本地玩家未进战且尚未靠近接敌射程或锚点时，继续沿路径前移靠近，不提前打断寻路停在原地。
            var shouldHoldForPartyCombat = partyOrEnemyCombat && (hasEngagedHostileInPlayerRange || nearPullTarget);
            var crossFloorOnlyCombat = !ignoreCombat && IsCrossFloorOnlyCombat(in ctx);
            var effectiveLocalInCombat = ctx.InCombat && !crossFloorOnlyCombat;
            var inCombatNow = !ignoreCombat && (effectiveLocalInCombat || shouldHoldForPartyCombat);

            // WallToWall 策略在尚未抵达终锚点且队伍安全（治疗存活且未超出牵引/低蓝阈值、自身未濒危）时继续往前拉怪，不中途停步。
            var allowWallToWallPush = effectivePolicy == DutyPullPolicy.WallToWall
                && (!isFinalAnchor || !IsWithin(ctx.PlayerPosition, target, node.ToleranceYalms))
                && !ShouldHoldWallToWallForSafety(in ctx, profile, target);

            if (inCombatNow && !allowWallToWallPush)
            {
                if (TryRunSetPosPullNpcCombatLanding(in ctx, out var combatLandingResult))
                    return combatLandingResult;

                AbortActiveSetPosPullNpcIfNeeded();
                _hadCombatOnCurrentNode = true;
                ClearSetPosPullNpcPostLandingTimer();
                _engageWaitStartSec = float.NegativeInfinity;
                _wasPullCombatActive = true;
                _combatClearSinceSec = float.NegativeInfinity;
                return HoldForCombat(in ctx);
            }

            // 脱战短防抖：吸收亲信队友慢半拍脱战或节点多波次宽限引起的 CombatHold <-> RunningNode 翻转。
            var combatExitDebounce = MathF.Max(CombatHoldExitDebounceSec, node.PostCombatWaveGraceSec);
            if (!ignoreCombat && !inCombatNow && _wasPullCombatActive && _state == DutyFlowState.CombatHold)
            {
                if (float.IsNegativeInfinity(_combatClearSinceSec))
                    _combatClearSinceSec = ctx.NowSec;
                if ((ctx.NowSec - _combatClearSinceSec) < combatExitDebounce)
                    return HoldForCombat(in ctx);

                _wasPullCombatActive = false;
                _combatClearSinceSec = float.NegativeInfinity;
            }
            else if (!inCombatNow)
            {
                _wasPullCombatActive = false;
                _combatClearSinceSec = float.NegativeInfinity;
            }

            // 脱战或行进中若玩家已经越过当前 PullAnchor 到达下游拉怪节点（严禁跨越门/机关/转场等必经门控），直接前向衔接，避免往回倒跑旧锚点。
            if (!inCombatNow && TryAdvancePassedPullNodes(in ctx, node, target))
            {
                advancedNode = true;
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            // SetPos 传送模式下，落向战斗点位或长距离路点前先高空悬停拉取滞后的亲信 NPC，减少道中单人落怪堆暴毙。
            if (TryRunSetPosPullNpc(in ctx, node, _waypointIndex, target, isFinalAnchor, out var pullNpcResult))
                return pullNpcResult;

            // 若需等待治疗回蓝或远离滞后治疗超过牵引距离，限时暂缓推进并挂起自动选敌；带进入/退出迟滞防 25y 边沿抖动。
            // 队友处于战斗中时绝不因治疗距离停步或抑制输出；治疗在玩家前方时也不得停步等待。
            var healerWaitCoolingDown = !float.IsNegativeInfinity(_healerWaitCooldownUntilSec)
                && ctx.NowSec < _healerWaitCooldownUntilSec;
            if (!ignoreCombat && !partyOrEnemyCombat && !anyPartyInCombat && !healerWaitCoolingDown && NeedsHealerWait(in ctx, profile, target))
            {
                if (float.IsNegativeInfinity(_healerWaitStartSec))
                    _healerWaitStartSec = ctx.NowSec;

                if ((ctx.NowSec - _healerWaitStartSec) < HealerWaitTimeoutSec)
                {
                    ApplyCombatState(active: false, suspendAutoTarget: true);
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    SetState(DutyFlowState.RunningNode);
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                _isWaitingForHealer = false;
                _healerWaitStartSec = float.NegativeInfinity;
                _healerWaitCooldownUntilSec = ctx.NowSec + HealerWaitTimeoutCooldownSec;
            }
            else
            {
                _healerWaitStartSec = float.NegativeInfinity;
                if (ignoreCombat || healerWaitCoolingDown || partyOrEnemyCombat || anyPartyInCombat)
                    _isWaitingForHealer = false;
            }

            if (IsWithin(ctx.PlayerPosition, target, node.ToleranceYalms))
            {
                ClearSetPosPullNpcLandingState();
                _lastReachedAnchorPos = target;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                if (!isFinalAnchor)
                {
                    _waypointIndex++;
                    ResetAutoSlopeSegmentState();
                    continue;
                }

                // WallToWall 到达终锚点时若处于战斗中，停下清怪（IgnoreCombat 节点直接推进）。
                if (inCombatNow)
                {
                    _hadCombatOnCurrentNode = true;
                    ClearSetPosPullNpcPostLandingTimer();
                    _engageWaitStartSec = float.NegativeInfinity;
                    _wasPullCombatActive = true;
                    _combatClearSinceSec = float.NegativeInfinity;
                    return HoldForCombat(in ctx);
                }

                // 到点后清怪半径内仍有存活敌人则等待开怪；限时未进入战斗说明这些敌人不会参战，继续推进。
                if (!ignoreCombat && HasHostileWithin(in ctx, target, node.ClearRadiusYalms))
                {
                    ClearSetPosPullNpcPostLandingTimer();
                    if (float.IsNegativeInfinity(_engageWaitStartSec))
                        _engageWaitStartSec = ctx.NowSec;
                    if ((ctx.NowSec - _engageWaitStartSec) < PullEngageTimeoutSec)
                        return HoldForCombat(in ctx);
                }

                var suspendCombat = ignoreCombat || crossFloorOnlyCombat;
                if (ShouldWaitAfterSetPosPullAnchorLanding(in ctx, node, target))
                {
                    ApplyCombatState(active: !suspendCombat, suspendAutoTarget: suspendCombat);
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    SetState(DutyFlowState.RunningNode);
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                advancedNode = true;
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            var suspendMoveCombat = ignoreCombat || crossFloorOnlyCombat;
            ApplyCombatState(active: !suspendMoveCombat, suspendAutoTarget: suspendMoveCombat);
            SetState(DutyFlowState.RunningNode);
            var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, target);
            var stopDist = Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f);
            var segOrigin = ResolveWaypointSegmentOrigin(node, _waypointIndex);
            return IssueMoveWithWatchdog(
                in ctx,
                target,
                stopDist,
                requestSprint: profile.UseSprintBetweenPulls && distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, target, segOrigin));
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult HoldForCombat(in DutyFlowContext ctx)
    {
        AbortActiveSetPosPullNpcIfNeeded();
        ApplyCombatState(active: true, suspendAutoTarget: false);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.CombatHold);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
    }

    private bool ShouldHoldWallToWallForSafety(in DutyFlowContext ctx, DutyFlowRoleProfile profile, Vector3 target)
    {
        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.GameObjectId == ctx.PlayerGameObjectId)
            {
                if (member.HpRatio < 0.35f)
                    return true;
                continue;
            }

            if (member.Role == DutyFlowRoleCategory.Healer && member.IsDead)
                return true;
        }

        return NeedsHealerWait(in ctx, profile, target);
    }

    private bool NeedsHealerWait(in DutyFlowContext ctx, DutyFlowRoleProfile profile, Vector3 target)
    {
        if (_document?.RequiresDirectTeleport == true || ShouldBypassHealerWaitForSetPosPullNpc(in ctx, target))
        {
            _isWaitingForHealer = false;
            return false;
        }

        if (HasAnyPartyMemberInCombat(in ctx))
        {
            _isWaitingForHealer = false;
            return false;
        }

        if (!TryGetHealer(in ctx, out var healer, excludeSelf: true))
        {
            _isWaitingForHealer = false;
            return false;
        }

        // 真人常规排本队列中，非坦克输出位不应因真人治疗领先或回蓝而原地停等/抑制战斗（由真人坦克与治疗主导推进节奏）。
        var resolvedRole = profile.Role != DutyFlowRoleCategory.None ? profile.Role : ctx.PlayerRole;
        if (!healer.IsNpcBuddy && resolvedRole != DutyFlowRoleCategory.Tank && HasAlivePartyTank(in ctx))
        {
            _isWaitingForHealer = false;
            return false;
        }

        var maxDist = MathF.Max(1f, profile.MaxHealerDistanceYalms);
        var enterMp = Math.Clamp(profile.WaitForHealerMpRatio, 0f, 1f);
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, healer.Position);
        // 治疗位于玩家行进方向前方或已进入下游节点时，向前推进反而缩小间距；原地等待只会拉大距离造成 30s 假死。
        var healerAhead = IsActorAheadOfPlayer(in ctx, healer.Position, target);
        var needDistEnter = !healerAhead && distSq > maxDist * maxDist;

        if (!_isWaitingForHealer)
        {
            if (healer.MpRatio < enterMp || needDistEnter)
            {
                _isWaitingForHealer = true;
                return true;
            }

            return false;
        }

        // 退出等待采用迟滞收缩（默认 25y -> 18y、MP +5%），防止在 25y 边沿反复急停起步。
        var resumeDist = MathF.Min(maxDist * 0.72f, MathF.Max(1f, maxDist - 7f));
        var resumeMp = MathF.Min(0.95f, enterMp + 0.05f);
        var needDistHold = !healerAhead && distSq > resumeDist * resumeDist;
        if (healer.MpRatio < resumeMp || needDistHold)
            return true;

        _isWaitingForHealer = false;
        return false;
    }

    private bool TryAdvanceIntoEnteredBossArena(in DutyFlowContext ctx)
    {
        if (_document is null || _document.RequiresDirectTeleport || _setPosPullNpcActive || _setPosPullNpcPendingLanding || _nodeIndex + 1 >= _document.Nodes.Count)
            return false;

        for (var j = _nodeIndex + 1; j < _document.Nodes.Count; j++)
        {
            var candidate = _document.Nodes[j];
            if (candidate.Kind == DutyFlowNodeKind.PullAnchor)
                continue;

            if (candidate.Kind != DutyFlowNodeKind.BossArena)
                return false;

            var entered = IsPlayerEnteredBossArena(in ctx, candidate);
            if (!entered)
                return false;

            AdvanceDirectlyToNode(j, ctx.PlayerPosition, ctx.NowSec);
            return true;
        }

        return false;
    }

    private static bool IsPlayerEnteredBossArena(in DutyFlowContext ctx, DutyFlowNode bossNode)
    {
        if (bossNode.ArenaBounds is { Shape: not DutyArenaShape.Unbounded })
        {
            if (IsInsideBossArena(bossNode, ctx.PlayerPosition))
                return true;
        }
        else if (IsWithin(ctx.PlayerPosition, bossNode.Position.ToVector3(), MathF.Max(bossNode.ToleranceYalms, UnboundedBossSafeEntryRadiusYalms)))
        {
            return true;
        }

        return ctx.EncounterInBossBattle
            && IsWithinHeight(ctx.PlayerPosition, bossNode.Position.ToVector3(), ResolveArenaLeashRadius(bossNode) + 5f, MaxArrivalHeightDeltaYalms);
    }

    private bool TryAdvanceLandedCrossFloorTransition(in DutyFlowContext ctx, DutyFlowNode currentNode)
    {
        if (ctx.IsBetweenAreas || _document is null || _document.RequiresDirectTeleport || _nodeIndex + 1 >= _document.Nodes.Count)
            return false;

        if (_setPosPullNpcActive && !(_sawBetweenAreasOnNode || ctx.SawBetweenAreas) && IsPlayerWithinSetPosPullNpcHoverZone(ctx.PlayerPosition))
            return false;

        var currPos = currentNode.Position.ToVector3();
        if (HasHostileWithin(in ctx, currPos, currentNode.ClearRadiusYalms))
            return false;

        var nextNode = _document.Nodes[_nodeIndex + 1];
        if (nextNode.Kind != DutyFlowNodeKind.Transition
            || nextNode.UseReturnSpell
            || IsVerticalLiftTransition(nextNode)
            || nextNode.ExpectedDestination is not { } transDest)
        {
            return false;
        }

        var playerPos = ctx.PlayerPosition;
        var transPos = nextNode.Position.ToVector3();
        var destPos = transDest.ToVector3();
        var notNearCurrent = !IsWithinHeight(playerPos, currPos, MathF.Max(currentNode.ToleranceYalms, 6f), MaxArrivalHeightDeltaYalms);
        var landedOnDestFloor = IsLandedOnCrossFloorTransitionDestination(playerPos, transPos, destPos);
        var spanEnough = Vector3.DistanceSquared(transPos, destPos) >= 12f * 12f
            || MathF.Abs(transPos.Y - destPos.Y) > CrossFloorDeltaYalms;
        var reachedDestAfterArea = (_sawBetweenAreasOnNode || ctx.SawBetweenAreas)
            && spanEnough
            && IsWithinHeight(playerPos, destPos, MathF.Max(nextNode.ToleranceYalms, 4f), MaxArrivalHeightDeltaYalms);
        if (!notNearCurrent || (!landedOnDestFloor && !reachedDestAfterArea))
            return false;

        AdvanceDirectlyToNode(_nodeIndex + 1, playerPos, ctx.NowSec);
        return true;
    }

    private bool TryAdvancePassedPullNodes(in DutyFlowContext ctx, DutyFlowNode currentNode, Vector3 currentTarget)
    {
        if (_document is null || _document.RequiresDirectTeleport || _setPosPullNpcActive || _setPosPullNpcPendingLanding || _nodeIndex + 1 >= _document.Nodes.Count)
            return false;

        var currPos = currentNode.Position.ToVector3();
        if (HasHostileWithin(in ctx, currPos, currentNode.ClearRadiusYalms))
            return false;

        var playerPos = ctx.PlayerPosition;
        var hasOrigin = _lastReachedAnchorPos.HasValue;
        var originPos = _lastReachedAnchorPos.GetValueOrDefault();
        var movedFromOriginSq = hasOrigin ? HorizontalDistanceSquared(playerPos, originPos) : 0f;
        var distToCurrTarget = MathF.Sqrt(HorizontalDistanceSquared(playerPos, currentTarget));
        var distToCurrAnchor = MathF.Sqrt(HorizontalDistanceSquared(playerPos, currPos));

        // 1. 多节点前向衔接：玩家经一波流或手动跑位已抵达更下游的同层 PullAnchor（中间仅隔 PullAnchor 且跳过的锚点无残余敌对），直接前跳至最远命中节点。
        if (movedFromOriginSq >= 15f * 15f)
        {
            var bestIdx = -1;
            var blockedByHostile = false;
            for (var j = _nodeIndex + 1; j < _document.Nodes.Count; j++)
            {
                var candidate = _document.Nodes[j];
                if (candidate.Kind != DutyFlowNodeKind.PullAnchor)
                    break;

                if (j > _nodeIndex + 1)
                {
                    var prevSkipped = _document.Nodes[j - 1];
                    if (HasHostileWithin(in ctx, prevSkipped.Position.ToVector3(), prevSkipped.ClearRadiusYalms))
                    {
                        blockedByHostile = true;
                        break;
                    }
                }

                if (TryGetClosestSameFloorNodePoint(playerPos, candidate, out var nearestPtDist))
                {
                    var captureRadius = MathF.Max(candidate.ClearRadiusYalms, 20f);
                    var refCurrDist = MathF.Min(distToCurrTarget, distToCurrAnchor);
                    if (nearestPtDist <= captureRadius && nearestPtDist + 15f < refCurrDist)
                        bestIdx = j;
                }
            }

            if (bestIdx > _nodeIndex)
            {
                AdvanceDirectlyToNode(bestIdx, playerPos, ctx.NowSec);
                return true;
            }

            if (blockedByHostile)
                return false;
        }

        // 2. 相邻 PullAnchor -> 非电梯/非返回 Transition：若玩家已落到目标楼层/落点且不在原锚点附近，直接衔接以防同坐标回拉。
        var nextNode = _document.Nodes[_nodeIndex + 1];
        if (nextNode.Kind == DutyFlowNodeKind.Transition
            && !nextNode.UseReturnSpell
            && !IsVerticalLiftTransition(nextNode)
            && nextNode.ExpectedDestination is { } transDest)
        {
            var transPos = nextNode.Position.ToVector3();
            var destPos = transDest.ToVector3();
            var notNearCurrent = !IsWithinHeight(playerPos, currPos, MathF.Max(currentNode.ToleranceYalms, 6f), MaxArrivalHeightDeltaYalms);
            var spanEnough = Vector3.DistanceSquared(transPos, destPos) >= 12f * 12f
                || MathF.Abs(transPos.Y - destPos.Y) > CrossFloorDeltaYalms;
            var landedOnDestFloor = IsLandedOnCrossFloorTransitionDestination(playerPos, transPos, destPos);
            var reachedDest = IsWithinHeight(playerPos, destPos, MathF.Max(nextNode.ToleranceYalms, 4f), MaxArrivalHeightDeltaYalms);
            if (notNearCurrent && spanEnough && (landedOnDestFloor || reachedDest))
            {
                AdvanceDirectlyToNode(_nodeIndex + 1, playerPos, ctx.NowSec);
                return true;
            }
        }

        // 3. 相邻 PullAnchor 走廊段前向衔接：玩家已越过当前锚点进入 currentNode -> next 的走廊段（含坡道爬升后已位于 next 同楼层）。
        if (nextNode.Kind != DutyFlowNodeKind.PullAnchor)
            return false;

        var nextEntry = nextNode.Waypoints.Count > 0
            ? nextNode.Waypoints[0].ToVector3()
            : nextNode.Position.ToVector3();
        if (MathF.Abs(playerPos.Y - nextEntry.Y) > MaxArrivalHeightDeltaYalms)
            return false;

        var segX = nextEntry.X - currPos.X;
        var segZ = nextEntry.Z - currPos.Z;
        var segLenSq = (segX * segX) + (segZ * segZ);
        if (segLenSq <= 16f)
            return false;

        var relX = playerPos.X - currPos.X;
        var relZ = playerPos.Z - currPos.Z;
        var dotForward = (relX * segX) + (relZ * segZ);
        if (dotForward <= 0f)
            return false;

        var segLen = MathF.Sqrt(segLenSq);
        var distToNextEntry = MathF.Sqrt(HorizontalDistanceSquared(playerPos, nextEntry));
        if (distToNextEntry + 2f >= segLen)
            return false;

        var projT = Math.Clamp(dotForward / segLenSq, 0f, 1f);
        var projX = currPos.X + (segX * projT);
        var projZ = currPos.Z + (segZ * projT);
        var latDx = playerPos.X - projX;
        var latDz = playerPos.Z - projZ;
        var maxLat = MathF.Max(18f, segLen * 0.45f);
        if ((latDx * latDx) + (latDz * latDz) > maxLat * maxLat)
            return false;

        // 发卡弯防护：须满足已爬上更高楼层坡道、或沿 origin -> currPos 方向已越过 currPos、或明显更靠近 nextEntry 且已离开起点。
        var climbedPastCurrent = MathF.Abs(playerPos.Y - currPos.Y) > MaxArrivalHeightDeltaYalms;
        var passedAlongApproach = false;
        if (hasOrigin)
        {
            var approachX = currPos.X - originPos.X;
            var approachZ = currPos.Z - originPos.Z;
            var approachLenSq = (approachX * approachX) + (approachZ * approachZ);
            passedAlongApproach = approachLenSq > 16f
                && (((playerPos.X - originPos.X) * approachX) + ((playerPos.Z - originPos.Z) * approachZ)) >= approachLenSq;
        }
        var clearlyCloserAndMoved = movedFromOriginSq >= 15f * 15f && distToNextEntry + 15f < distToCurrAnchor;
        if (!climbedPastCurrent && !passedAlongApproach && !clearlyCloserAndMoved)
            return false;

        AdvanceDirectlyToNode(_nodeIndex + 1, playerPos, ctx.NowSec);
        return true;
    }

    private static bool TryGetClosestSameFloorNodePoint(Vector3 playerPos, DutyFlowNode node, out float bestDist)
    {
        bestDist = float.PositiveInfinity;
        var found = false;

        var pos = node.Position.ToVector3();
        if (MathF.Abs(playerPos.Y - pos.Y) <= MaxArrivalHeightDeltaYalms)
        {
            bestDist = MathF.Sqrt(HorizontalDistanceSquared(playerPos, pos));
            found = true;
        }

        for (var i = 0; i < node.Waypoints.Count; i++)
        {
            var wp = node.Waypoints[i].ToVector3();
            if (MathF.Abs(playerPos.Y - wp.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var d = MathF.Sqrt(HorizontalDistanceSquared(playerPos, wp));
            if (d < bestDist)
            {
                bestDist = d;
                found = true;
            }
        }

        return found;
    }

    private void AdvanceDirectlyToNode(int nextIndex, Vector3 currentPos, float nowSec)
    {
        ResetPerNodeState();
        _lastReachedAnchorPos = currentPos;
        _watchdog.Reset(currentPos, nowSec);
        if (_lastSuspendAutoTarget)
            ApplyCombatState(active: _lastCombatActive, suspendAutoTarget: false);

        if (_document is null || (uint)nextIndex >= (uint)_document.Nodes.Count)
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            SetState(DutyFlowState.Completed);
            return;
        }

        _nodeIndex = nextIndex;
        SetState(DutyFlowState.RunningNode);
    }

    private bool IsActorAheadOfPlayer(in DutyFlowContext ctx, Vector3 actorPos, Vector3 currentTarget)
    {
        var playerPos = ctx.PlayerPosition;
        var playerToTargetSq = HorizontalDistanceSquared(playerPos, currentTarget);
        var actorToTargetSq = HorizontalDistanceSquared(actorPos, currentTarget);
        if (actorToTargetSq + 1f < playerToTargetSq)
            return true;

        var toTargetX = currentTarget.X - playerPos.X;
        var toTargetZ = currentTarget.Z - playerPos.Z;
        var toActorX = actorPos.X - playerPos.X;
        var toActorZ = actorPos.Z - playerPos.Z;
        if ((toTargetX * toActorX) + (toTargetZ * toActorZ) > 0f)
            return true;

        // 玩家卡在旧节点或刚过拐角时，若治疗已显著靠近任一下游节点（比玩家更靠前），同样视为领先前方。
        if (_document is not null)
        {
            var limit = Math.Min(_document.Nodes.Count, _nodeIndex + 6);
            for (var j = _nodeIndex + 1; j < limit; j++)
            {
                var nodePos = _document.Nodes[j].Position.ToVector3();
                if (MathF.Abs(actorPos.Y - nodePos.Y) > CrossFloorDeltaYalms)
                    continue;

                var actorNodeSq = HorizontalDistanceSquared(actorPos, nodePos);
                var playerNodeSq = HorizontalDistanceSquared(playerPos, nodePos);
                if (actorNodeSq + 25f < playerNodeSq && actorNodeSq <= 35f * 35f)
                    return true;
            }
        }

        return false;
    }

    private static bool HasAnyPartyMemberInCombat(in DutyFlowContext ctx)
    {
        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (!member.IsDead && member.InCombat)
                return true;
        }

        return false;
    }

    private static bool HasAlivePartyTank(in DutyFlowContext ctx)
    {
        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.GameObjectId != ctx.PlayerGameObjectId && !member.IsDead && member.Role == DutyFlowRoleCategory.Tank)
                return true;
        }

        return false;
    }

    private DutyFlowStepResult ExecuteInteractable(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (node.InteractableKind == DutyInteractableKind.Chest && !WantsChest(node.Position.ToVector3()))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Chest disabled by duty settings.");

        if (!node.AllowInCombat && ctx.InCombat)
        {
            // 战斗会打断读条与确认框，战斗时长也不能计入交互超时。
            _awaitingYesNoConfirm = false;
            _interactApproached = false;
            _interactSettled = false;
            _interactSettleUntilSec = float.NegativeInfinity;
            _interactStartSec = float.NegativeInfinity;
            _interactBusyStartSec = float.NegativeInfinity;
            _lastInteractAttemptSec = float.NegativeInfinity;
            _interactTightenedApproachDistYalms = float.NaN;
            _interactStepInStartSec = float.NegativeInfinity;
            _interactStepInBlocked = false;
            ApplyCombatState(active: true, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        var isTransport = IsTransportInteractable(node);
        if (isTransport)
        {
            EnsureNodeEntryRecorded(in ctx);
            if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
            {
                _lastReachedAnchorPos = ctx.PlayerPosition;
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);

        // 若正在等待 SelectYesno 弹窗确认，严格依赖端口三态结果，绝不假成功跳过。
        if (_awaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: isTransport);

        if (_transitionSubmitted && isTransport)
            return PollTransportInteractCompletion(in ctx, node);

        if (_interactSubmitted)
        {
            if (isTransport)
                return PollTransportInteractCompletion(in ctx, node);

            // 清怪后可能已离开物件：物件仍在且够不着时重新走过去，其余情况继续等待上次交互的结果。
            if (ctx.IsPlayerBusy
                || !TryFindActor(in ctx, _activeInteractGameObjectId, out var pending)
                || !pending.IsInteractable
                || IsWithin(ctx.PlayerPosition, pending.Position, ResolveEffectiveInteractApproachDistance(node.MaxInteractDistanceYalms, in pending, hasActor: true)))
            {
                return PollInteractCompletion(in ctx, node);
            }

            _interactSubmitted = false;
            _interactStartSec = float.NegativeInfinity;
            _interactBusyStartSec = float.NegativeInfinity;
            _interactTightenedApproachDistYalms = float.NaN;
            _interactStepInStartSec = float.NegativeInfinity;
            _interactStepInBlocked = false;
        }

        // 查找真实 64 位 GameObjectId 目标。
        var anchorPos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, anchorPos, node.SearchRadiusYalms, out var targetActor);

        if (hasActor && targetActor.Kind == DutyFlowActorKind.Chest && !WantsChest(targetActor.Position))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Chest disabled by duty settings.");

        // 本局已经完成过的一次性机关/门/开关在团灭回跑后若已消失，直接跳过，避免 15s 报 InteractTargetMissing。
        if (!isTransport && !hasActor && _completedNodeIds.Contains(node.Id))
        {
            var skipCheckRadius = MathF.Max(node.SearchRadiusYalms, MathF.Max(1.0f, node.MaxInteractDistanceYalms));
            if (IsWithin(ctx.PlayerPosition, anchorPos, skipCheckRadius))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Interactable '{node.Id}' already completed earlier in this run");
        }

        var targetPos = hasActor ? targetActor.Position : anchorPos;
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
        var interactDist = ResolveEffectiveInteractApproachDistance(node.MaxInteractDistanceYalms, in targetActor, hasActor);

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            var blockedAtCollisionLimit = false;
            if (float.IsFinite(_interactTightenedApproachDistYalms))
            {
                if (!float.IsNegativeInfinity(_interactStartSec) && (ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
                {
                    if (IsOptionalInteractable(node))
                        return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) timed out after {node.InteractTimeoutSec:F1}s");

                    return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={targetActor.GameObjectId} had no effect before timeout.", abortDuty: false);
                }

                if (!float.IsNegativeInfinity(_interactStepInStartSec) && (ctx.NowSec - _interactStepInStartSec) >= InteractStepInMaxMoveSec)
                {
                    _interactTightenedApproachDistYalms = MathF.Sqrt(distSq) + InteractStepInBlockedMarginYalms;
                    _interactStepInBlocked = true;
                    _interactStepInStartSec = float.NegativeInfinity;
                    blockedAtCollisionLimit = true;
                }
            }

            if (!blockedAtCollisionLimit)
            {
                _interactApproached = true;
                _interactSettled = false;
                _interactSettleUntilSec = float.NegativeInfinity;
                SetState(DutyFlowState.RunningNode);
                var stopFactor = float.IsFinite(_interactTightenedApproachDistYalms) ? 0.65f : 0.75f;
                var stopDist = Math.Clamp(interactDist * stopFactor, 0.45f, 3.8f);
                return IssueMoveWithWatchdog(
                    in ctx,
                    targetPos,
                    stopDist,
                    requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                    bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos));
            }
        }
        else
        {
            _interactStepInStartSec = float.NegativeInfinity;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离或上一帧刚结束宏观移动后的首帧先停步静置 0.25s，防止残余 RMIWalk 惯性打断短读条交互（如升降梯）。
        if (!_interactSettled && (_interactApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _interactApproached = false;
            _interactSettled = true;
            _interactSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!float.IsNegativeInfinity(_interactSettleUntilSec) && ctx.NowSec < _interactSettleUntilSec)
        {
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _interactSettleUntilSec = float.NegativeInfinity;

        if (!hasActor || targetActor.GameObjectId == 0UL)
        {
            if (!isTransport && _completedNodeIds.Contains(node.Id))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Interactable '{node.Id}' already completed earlier in this run");

            if (float.IsNegativeInfinity(_interactStartSec))
                _interactStartSec = ctx.NowSec;

            SetState(DutyFlowState.Interacting);
            var missingTimeout = IsOptionalInteractable(node)
                ? (node.Optional
                    ? MathF.Min(node.InteractTimeoutSec, MathF.Max(0.5f, node.MissingSkipTimeoutSec))
                    : MathF.Min(node.InteractTimeoutSec, MissingChestSkipTimeoutSec))
                : node.InteractTimeoutSec;
            if ((ctx.NowSec - _interactStartSec) >= missingTimeout)
            {
                if (IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) not found within {missingTimeout:F1}s");

                return Fail(DutyFlowFailureReason.InteractTargetMissing, $"Interact target DataId={node.DataId} not found before timeout.", abortDuty: false);
            }

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        _activeInteractGameObjectId = targetActor.GameObjectId;
        _activeInteractDataId = targetActor.DataId;
        if (float.IsNegativeInfinity(_interactStartSec))
            _interactStartSec = ctx.NowSec;

        SetState(DutyFlowState.Interacting);

        if ((ctx.NowSec - _lastInteractAttemptSec) >= DefaultInteractRetryIntervalSec)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            if (isTransport)
                CapturePreInteractTransitionOrigin(in ctx);
            var res = _port.TryInteract(targetActor.GameObjectId, targetActor.DataId, node.InteractableKind);
            if (res.IsFailed)
            {
                if (IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) failed: {res.Reason}");

                return Fail(DutyFlowFailureReason.InteractTimeout, res.Reason, abortDuty: false);
            }

            if (res.IsSucceeded)
            {
                _interactSubmitted = true;
                if (node.RequiresYesNo || ctx.IsYesNoOpen)
                {
                    _awaitingYesNoConfirm = true;
                    return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: isTransport);
                }

                if (isTransport)
                {
                    BeginTransitionWait(in ctx);
                    return PollTransportInteractCompletion(in ctx, node);
                }

                // 与 NPC 对话没有可观察的物件变化，以接受交互为准；其余物件须等到它消失或不可再交互。
                if (node.InteractableKind == DutyInteractableKind.Npc)
                {
                    _completedNodeIds.Add(node.Id);
                    AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                }
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
        {
            if (IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) timed out after {node.InteractTimeoutSec:F1}s");

            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={targetActor.GameObjectId} timed out.", abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>升降梯/传送门等带位移目标的交互物件：必须确认位移、切图或到达落点后才推进，不可仅凭物件消失判定。</summary>
    private DutyFlowStepResult PollTransportInteractCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (PauseTransitionTimerIfLoadingOrCutscene(in ctx))
        {
            _lastInteractAttemptSec = ctx.NowSec;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _lastInteractAttemptSec = ctx.NowSec;
            var dialogTimeout = MathF.Max(node.InteractTimeoutSec, node.TransitionTimeoutSec);
            return (ctx.NowSec - _transitionStartSec) >= dialogTimeout
                ? Fail(DutyFlowFailureReason.TransitionTimeout, $"Transport interactable '{node.Id}' dialog timed out.", abortDuty: false)
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!ctx.IsBetweenAreas && HasTransitioned(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var timeout = MathF.Max(node.InteractTimeoutSec, node.TransitionTimeoutSec);
        if ((ctx.NowSec - _transitionStartSec) >= timeout)
            return Fail(DutyFlowFailureReason.TransitionTimeout, $"Transport interactable '{node.Id}' did not complete transition before timeout.", abortDuty: false);

        if (ctx.IsPlayerBusy || ctx.IsBetweenAreas)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!node.RequiresYesNo
            && (ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec
            && TryFindActor(in ctx, _activeInteractGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            if (TryStepCloserOnNoEffect(in ctx, node, in actor, clearTransitionSubmitted: true, out var stepInResult))
                return stepInResult;

            _lastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, node.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>交互提交只代表请求已发出：读条、拾取或开门完成后，物件才会消失或不可再交互。</summary>
    private DutyFlowStepResult PollInteractCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.Interacting);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (float.IsNegativeInfinity(_interactStartSec))
            _interactStartSec = ctx.NowSec;
        // 确认框打开时角色也算占用，但关不掉就必须计入超时。
        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _lastInteractAttemptSec = ctx.NowSec;
            return (ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec
                ? (IsOptionalInteractable(node)
                    ? SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) SelectYesno dialog timed out")
                    : Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false))
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsPlayerBusy)
            return WaitForBusyInteraction(in ctx, node);

        _interactBusyStartSec = float.NegativeInfinity;

        if (!TryFindActor(in ctx, _activeInteractGameObjectId, out var target) || !target.IsInteractable)
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            _completedNodeIds.Add(node.Id);
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
        {
            if (IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}, GameObjectId={target.GameObjectId}) stayed interactable until timeout");

            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);
        }

        // 读条被打断或距离偏远静默无反应时，先递进贴近再重试。
        if ((ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec)
        {
            if (TryStepCloserOnNoEffect(in ctx, node, in target, clearTransitionSubmitted: false, out var stepInResult))
                return stepInResult;

            _lastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(target.GameObjectId, target.DataId, node.InteractableKind);
            if (retry.IsFailed)
            {
                if (IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) retry failed: {retry.Reason}");

                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
            }
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult WaitForBusyInteraction(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (float.IsNegativeInfinity(_interactBusyStartSec))
            _interactBusyStartSec = ctx.NowSec;

        // Let an active cast finish without extending the deadline for retries.
        var busyLimit = MathF.Max(node.InteractTimeoutSec, InteractBusyTimeoutMinSec);
        if (ctx.NowSec - _interactBusyStartSec < busyLimit)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (node.Kind == DutyFlowNodeKind.Interactable && IsOptionalInteractable(node))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) stayed busy for {busyLimit:F1}s");

        var label = node.Kind == DutyFlowNodeKind.Script ? "Script interaction" : "Interaction";
        return Fail(
            DutyFlowFailureReason.InteractTimeout,
            $"{label} with GameObjectId={_activeInteractGameObjectId} remained busy for {busyLimit:F1}s without completing.",
            abortDuty: false);
    }

    private DutyFlowStepResult PollYesNoConfirmation(in DutyFlowContext ctx, DutyFlowNode node, bool beginTransitionOnConfirm = false)
    {
        if (float.IsNegativeInfinity(_interactStartSec))
            _interactStartSec = ctx.NowSec;

        SetState(DutyFlowState.Interacting);
        // 点击后确认框要过几帧才消失，逐帧重复点击没有意义。
        var confirmRes = DutyFlowPortResult.Waiting();
        if (ctx.NowSec >= _nextDialogStepSec)
        {
            _nextDialogStepSec = ctx.NowSec + DialogStepIntervalSec;
            confirmRes = _port.TryConfirmSelectYesNo(accept: true);
        }

        if (confirmRes.IsSucceeded)
        {
            _awaitingYesNoConfirm = false;
            if (beginTransitionOnConfirm)
            {
                BeginTransitionWait(in ctx);
                return node.Kind == DutyFlowNodeKind.Interactable && IsTransportInteractable(node)
                    ? PollTransportInteractCompletion(in ctx, node)
                    : PollTransitionCompletion(in ctx, node);
            }

            _interactStartSec = ctx.NowSec;
            _lastInteractAttemptSec = ctx.NowSec;
            if (node.InteractableKind == DutyInteractableKind.Npc
                || !_interactSubmitted
                || !TryFindActor(in ctx, _activeInteractGameObjectId, out var target)
                || !target.IsInteractable)
            {
                _lastReachedAnchorPos = ctx.PlayerPosition;
                if (node.Kind == DutyFlowNodeKind.Interactable && !IsTransportInteractable(node))
                    _completedNodeIds.Add(node.Id);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            }
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (confirmRes.IsFailed)
        {
            var unavailable = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase);
            if (!unavailable && !beginTransitionOnConfirm && IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) SelectYesno failed: {confirmRes.Reason}");

            var reason = unavailable
                ? DutyFlowFailureReason.YesNoHandlerUnavailable
                : DutyFlowFailureReason.YesNoConfirmFailed;
            return Fail(reason, confirmRes.Reason, abortDuty: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
        {
            if (!beginTransitionOnConfirm && IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) SelectYesno confirmation timed out");

            return Fail(DutyFlowFailureReason.InteractTimeout, "Timed out waiting for SelectYesno confirmation.", abortDuty: false);
        }

        // 视线受阻或读条被打断时确认框不会出现，隔一段时间重新交互。
        if (ctx.IsPlayerBusy || ctx.IsYesNoOpen)
        {
            _lastInteractAttemptSec = ctx.NowSec;
        }
        else if ((ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec
            && TryFindActor(in ctx, _activeInteractGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            var retryKind = node.Kind == DutyFlowNodeKind.Shortcut
                ? DutyInteractableKind.Shortcut
                : node.InteractableKind;
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, retryKind);
            if (retry.IsFailed)
            {
                if (!beginTransitionOnConfirm && IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) retry failed: {retry.Reason}");

                return Fail(
                    beginTransitionOnConfirm ? DutyFlowFailureReason.TransitionTimeout : DutyFlowFailureReason.InteractTimeout,
                    retry.Reason,
                    abortDuty: false);
            }
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>流程没有写明会弹确认框时，仍要回答由本次交互弹出的确认框，否则角色会一直停在占用状态。</summary>
    private bool AnswerOpenDialog(in DutyFlowContext ctx, out DutyFlowStepResult? failure)
    {
        failure = null;
        if (!ctx.IsYesNoOpen)
            return false;

        if (ctx.NowSec >= _nextDialogStepSec)
        {
            _nextDialogStepSec = ctx.NowSec + DialogStepIntervalSec;
            var confirmRes = _port.TryConfirmSelectYesNo(accept: true);
            if (confirmRes.IsFailed)
            {
                var reason = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                    ? DutyFlowFailureReason.YesNoHandlerUnavailable
                    : DutyFlowFailureReason.YesNoConfirmFailed;
                failure = Fail(reason, confirmRes.Reason, abortDuty: false);
            }
        }

        return true;
    }

    private DutyFlowStepResult ExecuteScript(in DutyFlowContext ctx, DutyFlowNode node)
    {
        // 战斗保持：重置当前交互重试计时，但保留脚本实例与已累计的进度并暂停脚本超时计时。
        if (!node.AllowInCombat && ctx.InCombat)
        {
            if (float.IsNegativeInfinity(_scriptCombatHoldSinceSec) && !float.IsNegativeInfinity(_scriptStartSec))
                _scriptCombatHoldSinceSec = ctx.NowSec;
            ResetScriptInteractState();
            ApplyCombatState(active: true, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        if (!float.IsNegativeInfinity(_scriptCombatHoldSinceSec))
        {
            var holdDelta = ctx.NowSec - _scriptCombatHoldSinceSec;
            if (holdDelta > 0f && float.IsFinite(holdDelta))
                Shift(ref _scriptStartSec, holdDelta);
            _scriptCombatHoldSinceSec = float.NegativeInfinity;
        }

        // 除非显式跳过，否则先步行到达节点锚点坐标后再启动脚本步骤。
        if (!node.SkipArrivalBeforeScript && !_arrivedAtNode)
        {
            var anchorPos = node.Position.ToVector3();
            if (!IsWithin(ctx.PlayerPosition, anchorPos, node.ToleranceYalms))
            {
                var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, anchorPos);
                SetState(DutyFlowState.RunningNode);
                return IssueMoveWithWatchdog(
                    in ctx,
                    anchorPos,
                    node.ToleranceYalms * StopDistanceFactor,
                    requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                    bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, anchorPos));
            }

            _arrivedAtNode = true;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        }

        var scriptKey = node.ScriptKey ?? string.Empty;
        if (!_activeScripts.TryGetValue(scriptKey, out var script))
        {
            if (_scriptResolver is null)
                return Fail(DutyFlowFailureReason.ScriptUnavailable, $"No script resolver configured for '{scriptKey}'.", abortDuty: false);

            var resolveStatus = _scriptResolver.TryResolveNonBlocking(
                scriptKey,
                _document?.DutyKey,
                _document?.TerritoryId ?? 0u,
                out var resolved,
                out var resolveError);
            if (resolveStatus == DutyFlowScriptResolveStatus.Pending)
            {
                // 后台 Roslyn 预编译尚未完成：非阻塞等待并重置看门狗，就绪后下一帧自动继续执行。
                ApplyCombatState(active: false, suspendAutoTarget: true);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.WaitingTransition);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
            }

            if (resolveStatus != DutyFlowScriptResolveStatus.Ready || resolved is null)
            {
                var detail = string.IsNullOrWhiteSpace(resolveError)
                    ? $"Script '{scriptKey}' could not be resolved."
                    : resolveError;
                return Fail(DutyFlowFailureReason.ScriptUnavailable, detail, abortDuty: false);
            }

            resolved.Reset();
            _activeScripts[scriptKey] = resolved;
            script = resolved;
        }

        if (float.IsNegativeInfinity(_scriptStartSec))
            _scriptStartSec = ctx.NowSec;

        var elapsedSec = Elapsed(_scriptStartSec, ctx.NowSec);
        if (elapsedSec >= node.ScriptTimeoutSec)
            return Fail(DutyFlowFailureReason.ScriptFailed, "Script step timed out.", abortDuty: false);

        var scriptCtx = new DutyFlowScriptContext
        {
            Flow = ctx,
            NodeId = node.Id,
            StepKey = node.ScriptStep ?? string.Empty,
            NodePosition = node.Position.ToVector3(),
            ElapsedSec = elapsedSec,
            LastCompletedInteractDataId = _scriptLastCompletedInteractDataId,
            CompletedInteractCount = _scriptCompletedInteractCount
        };

        DutyFlowScriptResult res;
        try
        {
            res = script.TickStep(in scriptCtx);
        }
        catch (Exception ex)
        {
            return Fail(DutyFlowFailureReason.ScriptFailed, ex.Message, abortDuty: false);
        }

        switch (res.Command)
        {
            case DutyFlowScriptCommandKind.Wait:
                ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.RunningNode);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);

            case DutyFlowScriptCommandKind.MoveTo:
            {
                if (!float.IsFinite(res.TargetPosition.X)
                    || !float.IsFinite(res.TargetPosition.Y)
                    || !float.IsFinite(res.TargetPosition.Z))
                {
                    return Fail(DutyFlowFailureReason.ScriptFailed, "Script MoveTo target position contains NaN or Infinity.", abortDuty: false);
                }

                ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);
                SetState(DutyFlowState.RunningNode);
                var stopDist = float.IsFinite(res.StopDistanceYalms)
                    ? Math.Clamp(res.StopDistanceYalms, 0.35f, 5f)
                    : 1.5f;
                return IssueMoveWithWatchdog(in ctx, res.TargetPosition, stopDist, res.RequestSprint, res.ShouldJump, bypassNavmesh: res.BypassNavmesh);
            }

            case DutyFlowScriptCommandKind.Interact:
                return ExecuteScriptInteract(in ctx, node, in res);

            case DutyFlowScriptCommandKind.Complete:
                _completedNodeIds.Add(node.Id);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

            case DutyFlowScriptCommandKind.SkipTo:
            {
                if (string.IsNullOrWhiteSpace(res.SkipToNodeId)
                    || _nodeIndexById is null
                    || !_nodeIndexById.TryGetValue(res.SkipToNodeId, out var targetIndex))
                {
                    return Fail(
                        DutyFlowFailureReason.ScriptFailed,
                        $"Script SkipTo target node '{res.SkipToNodeId}' was not found.",
                        abortDuty: false);
                }

                var maxSkips = Math.Max(8, _document!.Nodes.Count * 2);
                if (_scriptSkipCount >= maxSkips)
                {
                    return Fail(
                        DutyFlowFailureReason.ScriptFailed,
                        $"Script SkipTo exceeded hop budget ({maxSkips}); possible cycle targeting '{res.SkipToNodeId}'.",
                        abortDuty: false);
                }

                _scriptSkipCount++;
                _completedNodeIds.Add(node.Id);
                ResetPerNodeState();
                if (_lastSuspendAutoTarget)
                    ApplyCombatState(active: _lastCombatActive, suspendAutoTarget: false);
                _nodeIndex = targetIndex;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.RunningNode);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            case DutyFlowScriptCommandKind.Fail:
                return Fail(DutyFlowFailureReason.ScriptFailed, res.FailureReason ?? "Script reported failure.", abortDuty: false);

            default:
                return Fail(DutyFlowFailureReason.ScriptFailed, $"Unsupported script command '{res.Command}'.", abortDuty: false);
        }
    }

    private DutyFlowStepResult ExecuteScriptInteract(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowScriptResult res)
    {
        if (_scriptActiveTargetDataId != res.TargetDataId
            || _scriptActiveTargetGameObjectId != res.TargetGameObjectId)
        {
            ResetScriptInteractState();
            _scriptActiveTargetDataId = res.TargetDataId;
            _scriptActiveTargetGameObjectId = res.TargetGameObjectId;
        }

        ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);

        var maxInteractDist = MathF.Max(
            1.0f,
            float.IsFinite(res.MaxInteractDistanceYalms) && res.MaxInteractDistanceYalms > 0f
                ? res.MaxInteractDistanceYalms
                : node.MaxInteractDistanceYalms);

        if (_awaitingYesNoConfirm)
            return PollScriptYesNoConfirmation(in ctx, node, in res);

        if (_interactSubmitted)
        {
            if (ctx.IsPlayerBusy
                || !TryFindActor(in ctx, _activeInteractGameObjectId, out var pending)
                || !pending.IsInteractable
                || IsWithin(ctx.PlayerPosition, pending.Position, maxInteractDist))
            {
                return PollScriptInteractCompletion(in ctx, node, in res);
            }

            _interactSubmitted = false;
            _interactStartSec = float.NegativeInfinity;
            _interactBusyStartSec = float.NegativeInfinity;
        }

        var fallbackPos = res.FallbackPosition ?? node.Position.ToVector3();
        var searchRadius = float.IsFinite(res.SearchRadiusYalms) && res.SearchRadiusYalms > 0f
            ? res.SearchRadiusYalms
            : node.SearchRadiusYalms;

        DutyFlowActor targetActor;
        bool hasActor;
        if (res.TargetGameObjectId != 0UL)
            hasActor = TryFindActor(in ctx, res.TargetGameObjectId, out targetActor) && targetActor.IsInteractable;
        else
            hasActor = TryFindInteractTarget(in ctx, res.TargetDataId, res.InteractableKind, fallbackPos, searchRadius, out targetActor);

        var targetPos = hasActor ? targetActor.Position : fallbackPos;
        if ((res.InteractableKind == DutyInteractableKind.Chest || hasActor && targetActor.Kind == DutyFlowActorKind.Chest)
            && !WantsChest(targetPos))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Script chest disabled by duty settings.");
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);

        if (!IsWithin(ctx.PlayerPosition, targetPos, maxInteractDist))
        {
            _interactApproached = true;
            _interactSettled = false;
            _interactSettleUntilSec = float.NegativeInfinity;
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(
                in ctx,
                targetPos,
                maxInteractDist * 0.75f,
                requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                forceJump: res.ShouldJump,
                bypassNavmesh: res.BypassNavmesh || ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos));
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离或上一帧刚结束宏观移动后的首帧先停步静置 0.25s，防止残余惯性打断短读条交互。
        if (!_interactSettled && (_interactApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _interactApproached = false;
            _interactSettled = true;
            _interactSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!float.IsNegativeInfinity(_interactSettleUntilSec) && ctx.NowSec < _interactSettleUntilSec)
        {
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _interactSettleUntilSec = float.NegativeInfinity;

        if (!hasActor || targetActor.GameObjectId == 0UL)
        {
            if (float.IsNegativeInfinity(_interactStartSec))
                _interactStartSec = ctx.NowSec;

            SetState(DutyFlowState.Interacting);
            if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
                return Fail(DutyFlowFailureReason.InteractTargetMissing, $"Script interact target DataId={res.TargetDataId} not found before timeout.", abortDuty: false);

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        _activeInteractGameObjectId = targetActor.GameObjectId;
        _activeInteractDataId = targetActor.DataId;
        if (float.IsNegativeInfinity(_interactStartSec))
            _interactStartSec = ctx.NowSec;

        SetState(DutyFlowState.Interacting);

        if ((ctx.NowSec - _lastInteractAttemptSec) >= DefaultInteractRetryIntervalSec)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            var portRes = _port.TryInteract(targetActor.GameObjectId, targetActor.DataId, res.InteractableKind);
            if (portRes.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, portRes.Reason, abortDuty: false);

            if (portRes.IsSucceeded)
            {
                _interactSubmitted = true;
                if (res.RequiresYesNo || ctx.IsYesNoOpen)
                {
                    _awaitingYesNoConfirm = true;
                    return PollScriptYesNoConfirmation(in ctx, node, in res);
                }

                // NPC 对话无物件消失信号，以接受交互为准；其余物件等消失或不可交互后上报完成。
                if (res.InteractableKind == DutyInteractableKind.Npc)
                    CompleteScriptInteract(_activeInteractDataId != 0u ? _activeInteractDataId : res.TargetDataId);

                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Script interaction with GameObjectId={targetActor.GameObjectId} timed out.", abortDuty: false);

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollScriptInteractCompletion(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowScriptResult res)
    {
        SetState(DutyFlowState.Interacting);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (float.IsNegativeInfinity(_interactStartSec))
            _interactStartSec = ctx.NowSec;

        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _lastInteractAttemptSec = ctx.NowSec;
            return (ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec
                ? Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false)
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsPlayerBusy)
            return WaitForBusyInteraction(in ctx, node);

        _interactBusyStartSec = float.NegativeInfinity;

        if (!TryFindActor(in ctx, _activeInteractGameObjectId, out var target) || !target.IsInteractable)
        {
            CompleteScriptInteract(_activeInteractDataId != 0u ? _activeInteractDataId : res.TargetDataId);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Script interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);

        if ((ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(target.GameObjectId, target.DataId, res.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollScriptYesNoConfirmation(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowScriptResult res)
    {
        if (float.IsNegativeInfinity(_interactStartSec))
            _interactStartSec = ctx.NowSec;

        SetState(DutyFlowState.Interacting);
        var confirmRes = DutyFlowPortResult.Waiting();
        if (ctx.NowSec >= _nextDialogStepSec)
        {
            _nextDialogStepSec = ctx.NowSec + DialogStepIntervalSec;
            confirmRes = _port.TryConfirmSelectYesNo(accept: true);
        }

        if (confirmRes.IsSucceeded)
        {
            _awaitingYesNoConfirm = false;
            _interactStartSec = ctx.NowSec;
            _lastInteractAttemptSec = ctx.NowSec;
            if (res.InteractableKind == DutyInteractableKind.Npc
                || !_interactSubmitted
                || !TryFindActor(in ctx, _activeInteractGameObjectId, out var target)
                || !target.IsInteractable)
            {
                CompleteScriptInteract(_activeInteractDataId != 0u ? _activeInteractDataId : res.TargetDataId);
            }

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (confirmRes.IsFailed)
        {
            var reason = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                ? DutyFlowFailureReason.YesNoHandlerUnavailable
                : DutyFlowFailureReason.YesNoConfirmFailed;
            return Fail(reason, confirmRes.Reason, abortDuty: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, "Timed out waiting for SelectYesno confirmation.", abortDuty: false);

        if (ctx.IsPlayerBusy || ctx.IsYesNoOpen)
        {
            _lastInteractAttemptSec = ctx.NowSec;
        }
        else if ((ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec
            && TryFindActor(in ctx, _activeInteractGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, res.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private void CompleteScriptInteract(uint completedDataId)
    {
        _scriptCompletedInteractCount++;
        _scriptLastCompletedInteractDataId = completedDataId;
        ResetScriptInteractState();
    }

    private void ResetScriptInteractState()
    {
        _activeInteractGameObjectId = 0UL;
        _activeInteractDataId = 0u;
        _interactSubmitted = false;
        _interactApproached = false;
        _interactSettled = false;
        _interactSettleUntilSec = float.NegativeInfinity;
        _awaitingYesNoConfirm = false;
        _nextDialogStepSec = float.NegativeInfinity;
        _interactStartSec = float.NegativeInfinity;
        _interactBusyStartSec = float.NegativeInfinity;
        _lastInteractAttemptSec = float.NegativeInfinity;
        _interactTightenedApproachDistYalms = float.NaN;
        _interactStepInStartSec = float.NegativeInfinity;
        _interactStepInBlocked = false;
        _scriptActiveTargetDataId = 0u;
        _scriptActiveTargetGameObjectId = 0UL;
    }

    private DutyFlowStepResult ExecuteBossArena(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var engagePos = node.Position.ToVector3();
        var effectiveBossDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _observedBossDataId;
        InspectBossArenaActors(
            in ctx,
            node,
            effectiveBossDataId,
            out var bossAlive,
            out var bossInCombat,
            out var aliveBossDataId,
            out var hasBossCorpse,
            out var corpseBossDataId);

        // 团灭回跑或热重载时，本局已确认击杀且当前无存活首领的房间直接跳过，避免空等 120s 超时。
        var alreadyDefeated = _completedNodeIds.Contains(node.Id)
            || (effectiveBossDataId != 0u && _defeatedBossDataIds.Contains(effectiveBossDataId));
        if (alreadyDefeated && !bossAlive)
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 解除限制时首领可能一击倒下，来不及观察到交战；看到它的尸体同样说明已经打过。
        // 此处仅标记已开打并捕获 DataId，须走满 BossGoneConfirmSec（3s）后再记入 _defeatedBossDataIds，
        // 避免同 DataId 分身/小怪死亡或短暂转阶段在下一帧绕过 3s 确认窗直接跳过。
        if (!bossAlive && hasBossCorpse)
        {
            _bossEngaged = true;
            var defeatedId = effectiveBossDataId != 0u ? effectiveBossDataId : corpseBossDataId;
            if (defeatedId != 0u)
                _observedBossDataId = defeatedId;
        }

        // 队友可能先开打：无论是否配置 PrimaryBossDataId，仍在场外（或仅踩在紫线边缘）时必须继续走入安全场地内，避免被封锁线关在门外。
        var inArena = _arrivedAtNode || IsPlayerSafelyInsideBossArena(node, ctx.PlayerPosition);
        var crossFloorOnlyCombat = IsCrossFloorOnlyCombat(in ctx);
        var allowCrossFloorBossDefeatConfirm = crossFloorOnlyCombat && _bossEngaged && !bossAlive && inArena;
        if (ctx.InCombat && !allowCrossFloorBossDefeatConfirm)
        {
            if (effectiveBossDataId != 0u)
            {
                if ((bossAlive && (bossInCombat || ctx.EncounterInBossBattle))
                    || (inArena && (!bossAlive || ctx.EncounterInBossBattle)))
                {
                    _bossEngaged = true;
                }
            }
            else if (bossAlive && (bossInCombat || ctx.EncounterInBossBattle))
            {
                _bossEngaged = true;
                if (aliveBossDataId != 0u)
                    _observedBossDataId = aliveBossDataId;
            }
            else if (inArena && (ctx.EncounterInBossBattle || (!bossAlive && !HasNonBossEnemyInCombat(in ctx))))
            {
                _bossEngaged = true;
            }

            if (TryRunSetPosPullNpcCombatLanding(in ctx, out var bossCombatLandingResult))
                return bossCombatLandingResult;

            AbortActiveSetPosPullNpcIfNeeded();
            _arrivedAtNode = inArena;
            _bossGoneSinceSec = float.NegativeInfinity;
            _engageWaitStartSec = float.NegativeInfinity;

            if (inArena)
                return HoldForCombat(in ctx);

            ApplyCombatState(active: true, suspendAutoTarget: false);
            SetState(DutyFlowState.CombatHold);
            return IssueMoveWithWatchdog(in ctx, engagePos, Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f), requestSprint: false);
        }

        if (allowCrossFloorBossDefeatConfirm)
            _arrivedAtNode = true;

        if (!_arrivedAtNode)
        {
            var profile = _roleProfile ?? DutyFlowRoleProfile.CreateDefault(ctx.PlayerRole);
            var effectivePolicy = node.PullPolicy ?? profile.PullPolicy;
            var resolvedRole = profile.Role != DutyFlowRoleCategory.None ? profile.Role : ctx.PlayerRole;
            var isNonTankRole = resolvedRole != DutyFlowRoleCategory.Tank;
            var hasNpcTank = TryGetNpcTank(in ctx, out var npcTank);
            var npcTankLeads = !_bossEngaged && hasNpcTank && (effectivePolicy == DutyPullPolicy.NpcTankLead || isNonTankRole);
            var npcTankEngaged = hasNpcTank && (npcTank.InCombat || bossInCombat || ctx.EncounterInBossBattle);
            var isUnboundedArena = node.ArenaBounds is null || node.ArenaBounds.Shape == DutyArenaShape.Unbounded;

            // NPC 坦克已率先接战（即使本地玩家 InCombat 尚未翻真）：立即解除自动选敌挂起并进入战斗保持；有界场地仍在场外时先跨过紫线。
            if (npcTankLeads && npcTankEngaged)
            {
                if (TryRunSetPosPullNpcCombatLanding(in ctx, out var npcTankCombatLandingResult))
                    return npcTankCombatLandingResult;

                AbortActiveSetPosPullNpcIfNeeded();
                _npcTankWaitStartSec = float.NegativeInfinity;
                if (inArena || (isUnboundedArena && _arrivedAtStaging))
                {
                    _arrivedAtNode = true;
                    _lastReachedAnchorPos = ctx.PlayerPosition;
                    return HoldForCombat(in ctx);
                }

                ApplyCombatState(active: true, suspendAutoTarget: false);
                SetState(DutyFlowState.CombatHold);
                return IssueMoveWithWatchdog(
                    in ctx,
                    engagePos,
                    Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f),
                    requestSprint: false,
                    bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, engagePos));
            }

            // 由 NPC 坦克领跑且尚未接战：先以挂起自动选敌/关战斗态停在场地入口内安全候战点，避免远程/治疗/近战直冲 Boss 中心脸开怪。
            if (npcTankLeads && !_npcTankWaitTimedOut)
            {
                EnsureNodeEntryRecorded(in ctx);
                var stagingPos = ComputeBossStagingPosition(in ctx, node, profile);
                var stagingTolerance = isUnboundedArena
                    ? Math.Clamp(node.ToleranceYalms, 1.0f, 2.5f)
                    : Math.Clamp(node.ToleranceYalms, 0.5f, 1.5f);
                var alreadyCloserInside = inArena
                    && HorizontalDistanceSquared(ctx.PlayerPosition, engagePos) <= HorizontalDistanceSquared(stagingPos, engagePos);
                var atStaging = _arrivedAtStaging
                    || IsWithin(ctx.PlayerPosition, stagingPos, stagingTolerance)
                    || alreadyCloserInside;

                if (!atStaging)
                {
                    if (TryRunSetPosPullNpc(in ctx, node, waypointIndex: 0, stagingPos, isCombatTarget: true, out var stagingPullNpcResult))
                        return stagingPullNpcResult;

                    ApplyCombatState(active: false, suspendAutoTarget: true);
                    SetState(DutyFlowState.RunningNode);
                    var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, stagingPos);
                    var stopDist = Math.Clamp(stagingTolerance * StopDistanceFactor, 0.35f, 1.5f);
                    return IssueMoveWithWatchdog(
                        in ctx,
                        stagingPos,
                        stopDist,
                        requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                        bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, stagingPos));
                }

                _arrivedAtStaging = true;
                _lastReachedAnchorPos = ctx.PlayerPosition;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

                if (node.WaitForParty && !ArePartyMembersWithin(in ctx, node.PartyGatherDistanceYalms))
                {
                    if (float.IsNegativeInfinity(_waitStartSec))
                        _waitStartSec = ctx.NowSec;

                    ApplyCombatState(active: false, suspendAutoTarget: true);
                    SetState(DutyFlowState.WaitingTransition);
                    if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
                        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

                    if ((ctx.NowSec - _waitStartSec) < node.WaitTimeoutSec)
                        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                if (float.IsNegativeInfinity(_npcTankWaitStartSec))
                    _npcTankWaitStartSec = ctx.NowSec;

                ApplyCombatState(active: false, suspendAutoTarget: true);
                SetState(DutyFlowState.WaitingTransition);
                if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

                if ((ctx.NowSec - _npcTankWaitStartSec) < NpcTankEngageWaitTimeoutSec)
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

                _npcTankWaitTimedOut = true;
                _npcTankWaitStartSec = float.NegativeInfinity;
            }

            if (!IsWithin(ctx.PlayerPosition, engagePos, node.ToleranceYalms))
            {
                if (TryRunSetPosPullNpc(in ctx, node, waypointIndex: 0, engagePos, isCombatTarget: true, out var engagePullNpcResult))
                    return engagePullNpcResult;

                ApplyCombatState(active: true, suspendAutoTarget: false);
                SetState(DutyFlowState.RunningNode);
                var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, engagePos);
                return IssueMoveWithWatchdog(in ctx, engagePos, Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f), requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms, bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, engagePos));
            }

            _arrivedAtNode = true;
            _lastReachedAnchorPos = engagePos;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 击杀判定：曾经开打、人在场内且脱战，首领持续不在存活列表里。脱战而首领仍存活说明它已重置，回到等待开怪。
        if (_bossEngaged && !bossAlive)
        {
            if (float.IsNegativeInfinity(_bossGoneSinceSec))
                _bossGoneSinceSec = ctx.NowSec;

            if ((ctx.NowSec - _bossGoneSinceSec) >= BossGoneConfirmSec)
            {
                var defeatedId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _observedBossDataId;
                if (defeatedId != 0u)
                    _defeatedBossDataIds.Add(defeatedId);
                _completedNodeIds.Add(node.Id);
                if (_discoverChests && _openBossChests)
                    BeginRoomLoot(node, ctx.NowSec);
                ApplyCombatState(active: false, suspendAutoTarget: false);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        _bossGoneSinceSec = float.NegativeInfinity;

        // 限时等待队友集合并挂起自动选敌；超时仍继续开怪，队友会在战斗中跟上。
        if (node.WaitForParty && !ArePartyMembersWithin(in ctx, node.PartyGatherDistanceYalms))
        {
            if (float.IsNegativeInfinity(_waitStartSec))
                _waitStartSec = ctx.NowSec;

            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
            if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

            if ((ctx.NowSec - _waitStartSec) < node.WaitTimeoutSec)
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (float.IsNegativeInfinity(_engageWaitStartSec))
            _engageWaitStartSec = ctx.NowSec;
        if ((ctx.NowSec - _engageWaitStartSec) >= BossEngageTimeoutSec)
        {
            return Fail(
                DutyFlowFailureReason.WaitTimeout,
                bossAlive
                    ? $"Boss {effectiveBossDataId} was not engaged at node '{node.Id}'."
                    : $"Boss {effectiveBossDataId} was not found at node '{node.Id}'.",
                abortDuty: false);
        }

        return HoldForCombat(in ctx);
    }

    private DutyFlowStepResult ExecuteShortcut(in DutyFlowContext ctx, DutyFlowNode node)
    {
        EnsureNodeEntryRecorded(in ctx);

        // 若捷径在交互前或确认弹窗瞬间已完成传送落地，优先判定落地并推进，防止落地后反向跨图寻路。
        if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!ctx.IsBetweenAreas && !node.AllowInCombat && ctx.InCombat)
        {
            ResetInteractionAndTransitionAttemptTimers();
            return HoldForCombat(in ctx);
        }

        if (_transitionSubmitted)
        {
            if (AnswerOpenDialog(in ctx, out var dialogFailure) && dialogFailure.HasValue)
                return dialogFailure.Value;
            RetryShortcutInteract(in ctx, node);
            return PollTransitionCompletion(in ctx, node);
        }

        if (_awaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);

        var pos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, DutyInteractableKind.Shortcut, pos, node.SearchRadiusYalms, out var shortcutActor);
        var targetPos = hasActor ? shortcutActor.Position : pos;
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
        var interactDist = ResolveInteractApproachDistance(node.MaxInteractDistanceYalms, in shortcutActor, hasActor);

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            _interactApproached = true;
            _interactSettled = false;
            _interactSettleUntilSec = float.NegativeInfinity;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            var stopDist = Math.Clamp(interactDist * 0.75f, 0.45f, 3.8f);
            return IssueMoveWithWatchdog(
                in ctx,
                targetPos,
                stopDist,
                requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos));
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离或上一帧刚结束宏观移动后的首帧先停步静置 0.25s，避免残余移动惯性打断捷径交互。
        if (!_interactSettled && (_interactApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _interactApproached = false;
            _interactSettled = true;
            _interactSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!float.IsNegativeInfinity(_interactSettleUntilSec) && ctx.NowSec < _interactSettleUntilSec)
        {
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _interactSettleUntilSec = float.NegativeInfinity;

        // 捷径可能在首领倒下后才出现，未出现前不能当作已经触发。
        if (!hasActor && node.DataId != 0u)
            return WaitForTransitionStart(in ctx, node, $"shortcut DataId={node.DataId} is not available");

        if (hasActor && shortcutActor.GameObjectId != 0UL)
        {
            _activeInteractGameObjectId = shortcutActor.GameObjectId;
            _activeInteractDataId = shortcutActor.DataId;
            if (float.IsNegativeInfinity(_interactStartSec))
                _interactStartSec = ctx.NowSec;

            if ((ctx.NowSec - _lastInteractAttemptSec) < DefaultInteractRetryIntervalSec)
                return WaitForTransitionStart(in ctx, node, "shortcut interact throttle");

            _lastInteractAttemptSec = ctx.NowSec;
            CapturePreInteractTransitionOrigin(in ctx);
            SetState(DutyFlowState.Interacting);
            var res = _port.TryInteract(shortcutActor.GameObjectId, shortcutActor.DataId, DutyInteractableKind.Shortcut);
            if (res.IsWaiting)
                return WaitForTransitionStart(in ctx, node, res.Reason);
            if (res.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, res.Reason, abortDuty: false);

            if (node.RequiresYesNo || ctx.IsYesNoOpen)
            {
                _awaitingYesNoConfirm = true;
                return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);
            }
        }

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    /// <summary>视线受阻或读条被打断时捷径不会生效，物件仍可交互就隔一段时间再试。</summary>
    private void RetryShortcutInteract(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (ctx.IsPlayerBusy || ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            return;
        }

        if (node.RequiresYesNo
            || (ctx.NowSec - _lastInteractAttemptSec) < SubmittedInteractRetryIntervalSec
            || !TryFindActor(in ctx, _activeInteractGameObjectId, out var actor)
            || !actor.IsInteractable)
        {
            return;
        }

        _lastInteractAttemptSec = ctx.NowSec;
        _port.TryInteract(actor.GameObjectId, actor.DataId, DutyInteractableKind.Shortcut);
    }

    private DutyFlowStepResult ExecuteTransition(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (node.UseReturnSpell)
            return ExecuteReturn(in ctx, node);

        EnsureNodeEntryRecorded(in ctx);

        // 步行踩点转场可能在进入 ToleranceYalms 之前就提前触发切图/传送：
        // 必须在检查 _transitionSubmitted 与距离之前优先判定落地，避免落地后反向跨图寻路。
        if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var allowCrossFloorWalkThrough = node.DataId == 0u && !node.UseReturnSpell && IsCrossFloorOnlyCombat(in ctx);
        if (!ctx.IsBetweenAreas && !node.AllowInCombat && ctx.InCombat && !allowCrossFloorWalkThrough)
        {
            ResetInteractionAndTransitionAttemptTimers();
            return HoldForCombat(in ctx);
        }

        if (_transitionSubmitted)
        {
            if (AnswerOpenDialog(in ctx, out var dialogFailure) && dialogFailure.HasValue)
                return dialogFailure.Value;
            return PollTransitionCompletion(in ctx, node);
        }

        if (_awaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);

        // 支持转场节点自带前置路点（例如先绕过走廊拐角，再垂直步入传送区）；同帧推进避免拐角处插入空停帧。
        if (node.Waypoints.Count > 0)
        {
            for (var wpStep = 0; wpStep < MaxSameTickAdvances && _waypointIndex < node.Waypoints.Count; wpStep++)
            {
                SkipPassedWaypoints(ctx.PlayerPosition, node);
                if (_waypointIndex >= node.Waypoints.Count)
                    break;

                var wp = node.Waypoints[_waypointIndex].ToVector3();
                if (IsWithin(ctx.PlayerPosition, wp, node.ToleranceYalms))
                {
                    _lastReachedAnchorPos = wp;
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    _waypointIndex++;
                    ResetAutoSlopeSegmentState();
                    continue;
                }

                ApplyCombatState(active: false, suspendAutoTarget: true);
                SetState(DutyFlowState.RunningNode);
                var wpDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, wp);
                var wpOrigin = ResolveWaypointSegmentOrigin(node, _waypointIndex);
                return IssueMoveWithWatchdog(in ctx, wp, Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f), requestSprint: wpDistSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms, bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, wp, wpOrigin), allowOffMeshTransition: IsOffMeshWalkThroughTransition(node));
            }
        }

        var pos = node.Position.ToVector3();
        DutyFlowActor actor = default;
        var hasActor = node.DataId != 0u
            && TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, pos, node.SearchRadiusYalms, out actor);
        var targetPos = hasActor ? actor.Position : pos;
        // 无 DataId 的步行踩点转场需要走到更贴近触发中心的位置（<= 0.5y），避免停在触发圈外空等超时。
        var arrivalTolerance = node.DataId == 0u
            ? MathF.Min(node.ToleranceYalms, WalkThroughTransitionToleranceYalms)
            : ResolveInteractApproachDistance(node.MaxInteractDistanceYalms, in actor, hasActor);
        if (!IsWithin(ctx.PlayerPosition, targetPos, arrivalTolerance))
        {
            if (!_hasDirectMoveApproachOrigin)
            {
                _hasDirectMoveApproachOrigin = true;
                _directMoveApproachOriginPos = ctx.PlayerPosition;
            }
            _interactApproached = true;
            _interactSettled = false;
            _interactSettleUntilSec = float.NegativeInfinity;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
            var stopDist = node.DataId == 0u
                ? arrivalTolerance * StopDistanceFactor
                : Math.Clamp(arrivalTolerance * 0.75f, 0.45f, 3.8f);
            var transSegOrigin = ResolveWaypointSegmentOrigin(node, node.Waypoints.Count);
            return IssueMoveWithWatchdog(
                in ctx,
                targetPos,
                stopDist,
                requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos, transSegOrigin),
                allowOffMeshTransition: IsOffMeshWalkThroughTransition(node));
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (node.DataId != 0u)
        {
            if (!_interactSettled && (_interactApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
            {
                _interactApproached = false;
                _interactSettled = true;
                _interactSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
                SetState(DutyFlowState.Interacting);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            if (!float.IsNegativeInfinity(_interactSettleUntilSec) && ctx.NowSec < _interactSettleUntilSec)
            {
                SetState(DutyFlowState.Interacting);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
            _interactSettleUntilSec = float.NegativeInfinity;

            if (!hasActor || actor.GameObjectId == 0UL)
                return WaitForTransitionStart(in ctx, node, $"transition DataId={node.DataId} is not available");

            _activeInteractGameObjectId = actor.GameObjectId;
            _activeInteractDataId = actor.DataId;
            if (float.IsNegativeInfinity(_interactStartSec))
                _interactStartSec = ctx.NowSec;

            if ((ctx.NowSec - _lastInteractAttemptSec) < DefaultInteractRetryIntervalSec)
                return WaitForTransitionStart(in ctx, node, "transition interact throttle");

            _lastInteractAttemptSec = ctx.NowSec;
            CapturePreInteractTransitionOrigin(in ctx);
            SetState(DutyFlowState.Interacting);
            var res = _port.TryInteract(actor.GameObjectId, actor.DataId, node.InteractableKind);
            if (res.IsWaiting)
                return WaitForTransitionStart(in ctx, node, res.Reason);
            if (res.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, res.Reason, abortDuty: false);

            if (node.RequiresYesNo || ctx.IsYesNoOpen)
            {
                _awaitingYesNoConfirm = true;
                return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);
            }
        }

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    /// <summary>使用返回并等待落地；战斗中先清怪，读条被打断会重试，始终用不了且写明落点时改为步行。</summary>
    private DutyFlowStepResult ExecuteReturn(in DutyFlowContext ctx, DutyFlowNode node)
    {
        EnsureNodeEntryRecorded(in ctx);

        var destination = node.ExpectedDestination?.ToVector3();
        if (destination is { } walkTarget
            && (_walkInsteadOfReturn || !_port.Capabilities.HasFlag(DutyFlowCapabilities.UseReturn)))
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
            return WalkToTransitionDestination(in ctx, node, walkTarget);
        }

        // 未经弹窗确认或重试间隙提前完成传送落地时优先识别位移/切区，避免无 ExpectedDestination 时持续重复返回。
        if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (_transitionSubmitted
            && (ctx.IsPlayerBusy
                || ctx.IsBetweenAreas
                || (ctx.NowSec - _lastInteractAttemptSec) < SubmittedInteractRetryIntervalSec
                || HasTransitioned(in ctx, node)))
        {
            // 读条期间不计入重试间隔，读条结束后仍未移动才说明被打断。
            if (ctx.IsPlayerBusy)
                _lastInteractAttemptSec = ctx.NowSec;
            return PollTransitionCompletion(in ctx, node);
        }

        _transitionSubmitted = false;
        if (ctx.InCombat)
        {
            _approachStartSec = float.NegativeInfinity;
            _interactSettled = false;
            _interactSettleUntilSec = float.NegativeInfinity;
            return HoldForCombat(in ctx);
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);
        if (destination is { } landing && IsWithin(ctx.PlayerPosition, landing, MathF.Max(node.ToleranceYalms, 4f)))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 上一帧仍在宏观移动时先停步静置 0.25s 再施放返回，防止残余滑步惯性立即打断返回读条。
        if (!_interactSettled && (ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _interactSettled = true;
            _interactSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!float.IsNegativeInfinity(_interactSettleUntilSec) && ctx.NowSec < _interactSettleUntilSec)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _interactSettleUntilSec = float.NegativeInfinity;

        if (float.IsNegativeInfinity(_approachStartSec))
            _approachStartSec = ctx.NowSec;
        if (destination is not null && (ctx.NowSec - _approachStartSec) >= node.TransitionTimeoutSec)
        {
            _walkInsteadOfReturn = true;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _lastInteractAttemptSec) < DefaultInteractRetryIntervalSec)
            return WaitForTransitionStart(in ctx, node, "return is not ready");

        _lastInteractAttemptSec = ctx.NowSec;
        CapturePreInteractTransitionOrigin(in ctx);
        var result = _port.TryUseReturn();
        if (result.IsWaiting)
            return WaitForTransitionStart(in ctx, node, result.Reason);
        if (result.IsFailed)
            return Fail(DutyFlowFailureReason.TransitionTimeout, result.Reason, abortDuty: false);

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    private DutyFlowStepResult WalkToTransitionDestination(in DutyFlowContext ctx, DutyFlowNode node, Vector3 destination)
    {
        if (ctx.InCombat)
            return HoldForCombat(in ctx);

        var arrival = MathF.Max(node.ToleranceYalms, 4f);
        if (IsWithin(ctx.PlayerPosition, destination, arrival))
        {
            _lastReachedAnchorPos = destination;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        SetState(DutyFlowState.RunningNode);
        return IssueMoveWithWatchdog(in ctx, destination, arrival * StopDistanceFactor, requestSprint: true);
    }

    private DutyFlowStepResult WaitForTransitionStart(in DutyFlowContext ctx, DutyFlowNode node, string reason)
    {
        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (float.IsNegativeInfinity(_approachStartSec))
        {
            _approachStartSec = ctx.NowSec;
            _lastApproachTickSec = ctx.NowSec;
        }
        else if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_lastApproachTickSec) && float.IsFinite(ctx.NowSec))
                _approachStartSec += MathF.Max(0f, ctx.NowSec - _lastApproachTickSec);
            _lastApproachTickSec = ctx.NowSec;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        else
        {
            _lastApproachTickSec = ctx.NowSec;
        }

        return (ctx.NowSec - _approachStartSec) >= node.TransitionTimeoutSec
            ? Fail(DutyFlowFailureReason.TransitionTimeout, $"Transition node '{node.Id}' could not start: {reason}", abortDuty: false)
            : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollTransitionCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.WaitingTransition);

        if (PauseTransitionTimerIfLoadingOrCutscene(in ctx))
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!ctx.IsBetweenAreas && HasTransitioned(in ctx, node))
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var elapsed = ctx.NowSec - _transitionStartSec;
        if (elapsed >= node.TransitionTimeoutSec)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return Fail(DutyFlowFailureReason.TransitionTimeout, $"Transition node '{node.Id}' timed out.", abortDuty: false);
        }

        // 启用绕过导航网格与定时直走的步行踩点转场：沿接近方向持续直走穿过传送触发面。
        var directWalkTransition = IsExplicitDirectWalk(node);
        if (node.DataId == 0u
            && !node.UseReturnSpell
            && directWalkTransition
            && node.DirectMoveDurationSec > 0f
            && elapsed < node.DirectMoveDurationSec)
        {
            var origin = node.Waypoints.Count > 0
                ? node.Waypoints[^1].ToVector3()
                : (_hasDirectMoveApproachOrigin
                    ? _directMoveApproachOriginPos
                    : (_hasNodeEntryPos ? _nodeEntryPos : _transitionStartPos));
            var targetPos = node.Position.ToVector3();
            var dirXZ = new Vector2(targetPos.X - origin.X, targetPos.Z - origin.Z);
            if (dirXZ.LengthSquared() > 1e-4f)
            {
                var heading = Vector2.Normalize(dirXZ);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                var directMove = new DutyFlowMoveRequest(
                    IsActive: true,
                    TargetPosition: targetPos + new Vector3(heading.X * 10f, 0f, heading.Y * 10f),
                    StopDistanceYalms: 0.35f,
                    RequestSprint: false,
                    ShouldJump: false,
                    DeflectDirectionXZ: Vector2.Zero,
                    ShouldReplan: false,
                    BypassNavmesh: true,
                    DirectMoveDirectionXZ: heading,
                    AllowOffMeshTransition: true);
                return BuildResult(directMove, default, shouldAbort: false);
            }

            // 起点与目标重合（例如跳转/恢复直接落在节点上）时退回绕过导航的轻推移动，避免无声卡在原地。
            var fallbackTarget = ComputeWalkThroughNudgeTarget(node, ctx.PlayerPosition, elapsed);
            var fallbackDirXZ = new Vector2(fallbackTarget.X - ctx.PlayerPosition.X, fallbackTarget.Z - ctx.PlayerPosition.Z);
            var fallbackHeading = fallbackDirXZ.LengthSquared() > 1e-4f ? Vector2.Normalize(fallbackDirXZ) : Vector2.Zero;
            return IssueMoveWithWatchdog(
                in ctx,
                fallbackTarget,
                stopDist: 0.15f,
                requestSprint: false,
                bypassNavmesh: true,
                directMoveDirectionXZ: fallbackHeading,
                allowOffMeshTransition: true);
        }

        // 无 DataId 步行踩点转场若到位后超过 3 秒仍未进入过图读条，不再静止干等超时，重新贴近节点坐标并交替微步轻推。
        if (node.DataId == 0u && !node.UseReturnSpell && elapsed >= WalkThroughTransitionNudgeDelaySec)
        {
            var maxNudgeRadius = WalkThroughTransitionNudgeOffsetYalms + 0.5f;
            var isNearAnchor = HorizontalDistanceSquared(ctx.PlayerPosition, node.Position.ToVector3())
                <= maxNudgeRadius * maxNudgeRadius;
            var useDirectNudge = directWalkTransition || isNearAnchor;
            var nudgeTarget = ComputeWalkThroughNudgeTarget(node, ctx.PlayerPosition, elapsed);
            var nudgeDirXZ = new Vector2(nudgeTarget.X - ctx.PlayerPosition.X, nudgeTarget.Z - ctx.PlayerPosition.Z);
            var nudgeHeading = useDirectNudge && nudgeDirXZ.LengthSquared() > 1e-4f
                ? Vector2.Normalize(nudgeDirXZ)
                : Vector2.Zero;
            return IssueMoveWithWatchdog(
                in ctx,
                nudgeTarget,
                stopDist: 0.15f,
                requestSprint: false,
                bypassNavmesh: useDirectNudge,
                directMoveDirectionXZ: nudgeHeading,
                allowOffMeshTransition: useDirectNudge);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private bool PauseTransitionTimerIfLoadingOrCutscene(in DutyFlowContext ctx)
    {
        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_lastTransitionTickSec) && float.IsFinite(ctx.NowSec))
                _transitionStartSec += MathF.Max(0f, ctx.NowSec - _lastTransitionTickSec);
            _lastTransitionTickSec = ctx.NowSec;
            return true;
        }

        _lastTransitionTickSec = ctx.NowSec;
        return false;
    }

    private Vector3 ComputeWalkThroughNudgeTarget(DutyFlowNode node, Vector3 playerPos, float elapsed)
    {
        var anchor = node.Position.ToVector3();
        var maxNudgeRadius = WalkThroughTransitionNudgeOffsetYalms + 0.5f;
        if (HorizontalDistanceSquared(playerPos, anchor) > maxNudgeRadius * maxNudgeRadius)
            return anchor;

        var phase = (int)MathF.Floor((elapsed - WalkThroughTransitionNudgeDelaySec) / WalkThroughTransitionNudgeFlipIntervalSec);
        var approachOrigin = node.Waypoints.Count > 0
            ? node.Waypoints[^1].ToVector3()
            : (_hasNodeEntryPos ? _nodeEntryPos : anchor);
        var forward = new Vector2(anchor.X - approachOrigin.X, anchor.Z - approachOrigin.Z);
        if (forward.LengthSquared() < 1e-4f)
            forward = new Vector2(0f, 1f);
        else
            forward = Vector2.Normalize(forward);

        var right = new Vector2(-forward.Y, forward.X);
        // 经由中心零偏移中转，避免直接由 +right 跳到 -right（2.4y > 看门狗目标切换阈值 2.0y）引起无效重置。
        var offset = (phase % 6) switch
        {
            0 => forward * WalkThroughTransitionNudgeOffsetYalms,
            1 => Vector2.Zero,
            2 => right * WalkThroughTransitionNudgeOffsetYalms,
            3 => Vector2.Zero,
            4 => -right * WalkThroughTransitionNudgeOffsetYalms,
            _ => Vector2.Zero
        };
        return new Vector3(anchor.X + offset.X, anchor.Y, anchor.Z + offset.Y);
    }

    private void ResetInteractionAndTransitionAttemptTimers()
    {
        _awaitingYesNoConfirm = false;
        _interactApproached = false;
        _interactSettled = false;
        _interactSettleUntilSec = float.NegativeInfinity;
        _approachStartSec = float.NegativeInfinity;
        _lastApproachTickSec = float.NegativeInfinity;
        _interactStartSec = float.NegativeInfinity;
        _interactBusyStartSec = float.NegativeInfinity;
        _lastInteractAttemptSec = float.NegativeInfinity;
        _interactTightenedApproachDistYalms = float.NaN;
        _interactStepInStartSec = float.NegativeInfinity;
        _interactStepInBlocked = false;
        _transitionSubmitted = false;
        _transitionStartSec = float.NegativeInfinity;
        _lastTransitionTickSec = float.NegativeInfinity;
        _hasPreTransitionOrigin = false;
        _preTransitionOriginPos = Vector3.Zero;
        _preTransitionOriginTerritoryId = 0u;
    }

    private bool HasTransitioned(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var territoryChanged = ctx.TerritoryId != 0u && _transitionStartTerritoryId != 0u && ctx.TerritoryId != _transitionStartTerritoryId;
        var isVerticalLift = IsVerticalLiftTransition(node);
        if (isVerticalLift && ctx.IsPlayerBusy)
            return false;

        var destHeightTol = isVerticalLift ? LiftDestinationHeightToleranceYalms : MaxArrivalHeightDeltaYalms;
        var reachedDest = node.ExpectedDestination is { } dest
            && IsWithinHeight(ctx.PlayerPosition, dest.ToVector3(), MathF.Max(node.ToleranceYalms, 4f), destHeightTol);

        // 垂直升降梯显式配置了预期落点时，严格按收紧高度容差确认已落底，防止悬空 5y 提前判到达绕过位移阈值。
        if (isVerticalLift && node.ExpectedDestination is not null)
            return territoryChanged || reachedDest;

        var displaced = Vector3.DistanceSquared(ctx.PlayerPosition, _transitionStartPos)
            >= node.TransitionMinDisplacementYalms * node.TransitionMinDisplacementYalms;
        return territoryChanged || reachedDest || displaced;
    }

    private DutyFlowStepResult ExecuteWait(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (node.IgnoreCombat)
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
        }
        else
        {
            ApplyCombatState(
                active: node.WaitCondition == DutyFlowWaitCondition.InCombat
                    || (node.WaitCondition == DutyFlowWaitCondition.OutOfCombat && ctx.InCombat),
                suspendAutoTarget: false);
        }

        var pos = node.Position.ToVector3();
        if (!_arrivedAtNode && !IsWithin(ctx.PlayerPosition, pos, node.ToleranceYalms))
        {
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, pos, node.ToleranceYalms * StopDistanceFactor, requestSprint: false, bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, pos));
        }

        if (!_arrivedAtNode)
        {
            _arrivedAtNode = true;
            _lastReachedAnchorPos = pos;
            _waitStartSec = ctx.NowSec;
            _waitStartTerritoryId = ctx.TerritoryId;
        }

        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

        if (_waitStartTerritoryId == 0u && ctx.TerritoryId != 0u)
            _waitStartTerritoryId = ctx.TerritoryId;

        var elapsed = ctx.NowSec - _waitStartSec;
        var satisfied = node.WaitCondition switch
        {
            DutyFlowWaitCondition.None => elapsed >= node.WaitTimeoutSec,
            DutyFlowWaitCondition.PartyGathered => ArePartyMembersWithin(
                in ctx,
                node.WaitThreshold > 0f ? node.WaitThreshold : node.PartyGatherDistanceYalms,
                checkHeight: node.HoldPositionDuringWait),
            DutyFlowWaitCondition.OutOfCombat => !ctx.InCombat,
            DutyFlowWaitCondition.AreaChanged => ctx.TerritoryId != 0u && _waitStartTerritoryId != 0u && ctx.TerritoryId != _waitStartTerritoryId && !ctx.IsBetweenAreas,
            DutyFlowWaitCondition.HealerMp => !TryGetHealer(in ctx, out var h) || h.MpRatio >= node.WaitThreshold,
            DutyFlowWaitCondition.DutyStarted => ctx.IsDutyStarted,
            DutyFlowWaitCondition.ManualSignal => ctx.ManualWaitSignal,
            DutyFlowWaitCondition.InCombat => ctx.InCombat,
            _ => false
        };

        if (satisfied)
        {
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (node.WaitCondition != DutyFlowWaitCondition.None && elapsed >= node.WaitTimeoutSec)
        {
            if (node.ContinueOnTimeout)
            {
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            return Fail(DutyFlowFailureReason.WaitTimeout, $"Wait node '{node.Id}' timed out waiting for {node.WaitCondition}.", abortDuty: false);
        }

        if (node.HoldPositionDuringWait)
        {
            var holdStopDist = Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f);
            var holdMove = new DutyFlowMoveRequest(
                IsActive: true,
                TargetPosition: pos,
                StopDistanceYalms: holdStopDist,
                RequestSprint: false,
                ShouldJump: false,
                DeflectDirectionXZ: Vector2.Zero,
                ShouldReplan: false,
                BypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, pos),
                HoldPosition: true);
            return BuildResult(holdMove, default, shouldAbort: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private bool TryHandleDeathRecovery(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        if (ctx.IsDead)
        {
            if (!_recoveringFromDeath)
            {
                ResetChestSearch(clearHistory: false);
                ResetNodeProgressAfterDeath();
            }
            _recoveringFromDeath = true;
            ResetRecoveryShortcutState();
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

            if (ctx.IsRevivePromptOpen)
                TryConfirmReviveThrottled(ctx.NowSec);

            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        _nextReviveAttemptSec = float.NegativeInfinity;

        if (!_recoveringFromDeath)
        {
            result = default;
            return false;
        }

        if (_usingRecoveryShortcut)
            return ExecuteRecoveryShortcut(in ctx, out result);

        if (_lastReachedAnchorPos is not { } returnPos)
        {
            _recoveringFromDeath = false;
            result = default;
            return false;
        }

        // 原地被复活且战斗仍在继续时，直接回到节点逻辑，不先跑回上一个锚点。
        if (ctx.InCombat || IsWithin(ctx.PlayerPosition, returnPos, DeathReturnArrivalYalms))
        {
            _recoveringFromDeath = false;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        // 若复活后回到副本起点、不同楼层或相距过远（如跨转场区域），优先使用复活点附近的实景捷径；
        // 无可用实景捷径时再重锚到同层最近捷径或流程节点，不再徒步硬走跨图坐标。
        var heightDiff = MathF.Abs(ctx.PlayerPosition.Y - returnPos.Y);
        var horizDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, returnPos);
        if (heightDiff > CrossFloorDeltaYalms || horizDistSq > DeathSameSectionMaxDistanceYalms * DeathSameSectionMaxDistanceYalms)
        {
            if (TryFindLiveRecoveryShortcut(in ctx, out var shortcutActor))
            {
                _usingRecoveryShortcut = true;
                _recoveryShortcutObjectId = shortcutActor.GameObjectId;
                _recoveryShortcutStartPos = ctx.PlayerPosition;
                _recoveryShortcutStartSec = ctx.NowSec;
                _recoveryShortcutBusyStartSec = float.NegativeInfinity;
                _recoveryShortcutLastTickSec = ctx.NowSec;
                return ExecuteRecoveryShortcut(in ctx, out result);
            }

            ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        SetState(DutyFlowState.RunningNode);
        result = IssueMoveWithWatchdog(in ctx, returnPos, DeathReturnArrivalYalms * 0.8f, requestSprint: true);
        return true;
    }

    private bool ExecuteRecoveryShortcut(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        if (ctx.InCombat)
        {
            ResetRecoveryShortcutState();
            ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        // 宿主可能只在两次流程更新之间观察到切图。只有提交捷径后的切图才属于本次传送。
        if (_recoveryShortcutSubmitted && (ctx.IsBetweenAreas || ctx.SawBetweenAreas))
            _recoveryShortcutSawBetweenAreas = true;

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_recoveryShortcutLastTickSec) && float.IsFinite(ctx.NowSec))
                _recoveryShortcutStartSec += MathF.Max(0f, ctx.NowSec - _recoveryShortcutLastTickSec);
            _recoveryShortcutLastTickSec = ctx.NowSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (ctx.IsPlayerBusy)
        {
            if (float.IsNegativeInfinity(_recoveryShortcutBusyStartSec))
                _recoveryShortcutBusyStartSec = ctx.NowSec;

            var busyLimit = MathF.Max(RecoveryShortcutTimeoutSec, InteractBusyTimeoutMinSec);
            if ((ctx.NowSec - _recoveryShortcutBusyStartSec) >= busyLimit)
            {
                ResetRecoveryShortcutState();
                ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
                result = default;
                return false;
            }

            if (!float.IsNegativeInfinity(_recoveryShortcutLastTickSec) && float.IsFinite(ctx.NowSec))
                _recoveryShortcutStartSec += MathF.Max(0f, ctx.NowSec - _recoveryShortcutLastTickSec);
        }
        else
        {
            _recoveryShortcutBusyStartSec = float.NegativeInfinity;
        }

        _recoveryShortcutLastTickSec = ctx.NowSec;

        // 切图结束时坐标可能仍在入口。只用提交交互后的实际位移确认落地，避免按旧坐标重选入口节点。
        var displacementSq = Vector3.DistanceSquared(ctx.PlayerPosition, _recoveryShortcutStartPos);
        var displaced = _recoveryShortcutSubmitted && float.IsFinite(displacementSq)
            && (displacementSq >= 12f * 12f
                || MathF.Abs(ctx.PlayerPosition.Y - _recoveryShortcutStartPos.Y) > CrossFloorDeltaYalms);
        if (displaced)
        {
            ResetRecoveryShortcutState();
            ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        var hasLiveActor = TryFindActor(in ctx, _recoveryShortcutObjectId, out var actor) && actor.IsInteractable;
        var isApproachingFarShortcut = !_recoveryShortcutSubmitted
            && hasLiveActor
            && (_recoveryShortcutApproached || !IsWithin(ctx.PlayerPosition, actor.Position, RecoveryShortcutInteractDistYalms));
        var effectiveTimeout = isApproachingFarShortcut ? RecoveryShortcutApproachTimeoutSec : RecoveryShortcutTimeoutSec;
        if ((ctx.NowSec - _recoveryShortcutStartSec) >= effectiveTimeout)
        {
            ResetRecoveryShortcutState();
            ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        // 等待落地期间沿用交互超时，不再靠近或重复点击旧场景中的捷径。
        if (_recoveryShortcutSawBetweenAreas)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (ctx.IsYesNoOpen)
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            if (ctx.NowSec >= _nextDialogStepSec)
            {
                _nextDialogStepSec = ctx.NowSec + DialogStepIntervalSec;
                var confirmRes = _port.TryConfirmSelectYesNo(accept: true);
                if (confirmRes.IsFailed)
                {
                    ResetRecoveryShortcutState();
                    ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
                    result = default;
                    return false;
                }
            }
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (!hasLiveActor)
        {
            if (!_recoveryShortcutSubmitted)
            {
                ResetRecoveryShortcutState();
                ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
                result = default;
                return false;
            }

            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        var recoveryInteractDist = ResolveInteractApproachDistance(RecoveryShortcutInteractDistYalms, in actor, hasActor: true);
        ApplyCombatState(active: false, suspendAutoTarget: true);
        if (!IsWithin(ctx.PlayerPosition, actor.Position, recoveryInteractDist))
        {
            _recoveryShortcutApproached = true;
            _recoveryShortcutSettled = false;
            _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
            SetState(DutyFlowState.RunningNode);
            var stopDist = Math.Clamp(recoveryInteractDist * 0.75f, 0.45f, 3.8f);
            result = IssueMoveWithWatchdog(in ctx, actor.Position, stopDist, requestSprint: true);
            return true;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (!_recoveryShortcutSettled && (_recoveryShortcutApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _recoveryShortcutApproached = false;
            _recoveryShortcutSettled = true;
            _recoveryShortcutSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            // 仅在首次提交交互前重置交互等待计时，防止提交后因位置抖动离开又回到 3.5y 内而无限续命。
            if (!_recoveryShortcutSubmitted)
                _recoveryShortcutStartSec = ctx.NowSec;
            SetState(DutyFlowState.Interacting);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (!float.IsNegativeInfinity(_recoveryShortcutSettleUntilSec) && ctx.NowSec < _recoveryShortcutSettleUntilSec)
        {
            SetState(DutyFlowState.Interacting);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }
        _recoveryShortcutSettleUntilSec = float.NegativeInfinity;

        if (!ctx.IsPlayerBusy)
        {
            var retryInterval = _recoveryShortcutSubmitted ? SubmittedInteractRetryIntervalSec : DefaultInteractRetryIntervalSec;
            if ((ctx.NowSec - _recoveryShortcutLastInteractSec) >= retryInterval)
            {
                _recoveryShortcutLastInteractSec = ctx.NowSec;
                var res = _port.TryInteract(actor.GameObjectId, actor.DataId, DutyInteractableKind.Shortcut);
                if (res.IsFailed)
                {
                    ResetRecoveryShortcutState();
                    ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
                    result = default;
                    return false;
                }

                if (res.IsSucceeded)
                {
                    _recoveryShortcutSubmitted = true;
                    _recoveryShortcutStartPos = ctx.PlayerPosition;
                }
            }
        }

        SetState(_recoveryShortcutSubmitted ? DutyFlowState.WaitingTransition : DutyFlowState.Interacting);
        result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        return true;
    }

    private void ReanchorAfterDeath(Vector3 playerPos, float nowSec)
    {
        var reanchorIdx = FindDeathRecoveryReanchorNodeIndex(playerPos);
        _recoveringFromDeath = false;
        _lastReachedAnchorPos = playerPos;
        if (reanchorIdx >= 0 && reanchorIdx != _nodeIndex)
        {
            ResetPerNodeState();
            _nodeIndex = reanchorIdx;
        }
        _watchdog.Reset(playerPos, nowSec);
        SetState(DutyFlowState.RunningNode);
    }

    private static bool TryFindLiveRecoveryShortcut(in DutyFlowContext ctx, out DutyFlowActor found)
    {
        var span = ctx.NearbyActors.Span;
        var maxDistSq = RecoveryShortcutSearchRadiusYalms * RecoveryShortcutSearchRadiusYalms;
        var entranceMaxDistSq = EntranceShortcutRecoverySearchRadiusYalms * EntranceShortcutRecoverySearchRadiusYalms;
        var bestDistSq = float.MaxValue;
        var hasFound = false;
        var bestEntranceDistSq = float.MaxValue;
        var hasEntranceFallback = false;
        DutyFlowActor entranceFallback = default;
        found = default;

        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (actor.Kind != DutyFlowActorKind.Shortcut
                || !actor.IsInteractable
                || actor.GameObjectId == 0UL
                || actor.DataId == DungeonExitPointDataId)
            {
                continue;
            }

            var deltaY = MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y);
            var dSq = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            if (deltaY <= MaxArrivalHeightDeltaYalms && dSq <= maxDistSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                found = actor;
                hasFound = true;
                continue;
            }

            if (actor.DataId == DungeonEntranceShortcutDataId
                && deltaY <= EntranceShortcutRecoveryMaxHeightDeltaYalms
                && dSq <= entranceMaxDistSq
                && dSq < bestEntranceDistSq)
            {
                bestEntranceDistSq = dSq;
                entranceFallback = actor;
                hasEntranceFallback = true;
            }
        }

        if (hasFound)
            return true;

        if (hasEntranceFallback)
        {
            found = entranceFallback;
            return true;
        }

        return false;
    }

    private DutyFlowStepResult IssueMoveWithWatchdog(
        in DutyFlowContext ctx,
        Vector3 target,
        float stopDist,
        bool requestSprint,
        bool forceJump = false,
        bool bypassNavmesh = false,
        Vector2 directMoveDirectionXZ = default,
        bool allowOffMeshTransition = false)
    {
        if (ctx.IsPlayerBusy)
        {
            if (float.IsNegativeInfinity(_moveBusyStartSec))
                _moveBusyStartSec = ctx.NowSec;

            if ((ctx.NowSec - _moveBusyStartSec) < MoveBusyFreezeLimitSec)
            {
                _watchdog.Freeze(ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
            }

            // 持续占用超过独立上限：解除冻结放行看门狗计时，防止非读条占用永久挂死，同时仍不发移动请求。
            var busyStuck = _watchdog.Evaluate(ctx.PlayerPosition, target - ctx.PlayerPosition, isSupposedToMove: true, ctx.NowSec, isExternallyPaused: false);
            if (busyStuck.ShouldAbortDuty)
                return Fail(DutyFlowFailureReason.StuckAbort, $"Watchdog aborted after {busyStuck.StuckDurationSec:F1}s stuck while player remained busy.", abortDuty: true, stuck: busyStuck);

            return BuildResult(DutyFlowMoveRequest.None, busyStuck, shouldAbort: false, in ctx);
        }

        _moveBusyStartSec = float.NegativeInfinity;
        var externallyPaused = IsExternallyPausedForWatchdog(in ctx);
        var isMacroNavFailing = ctx.MacroBlockKind == MacroNavigationBlockKind.NavexFailed
            && ctx.MacroNavConsecutiveFailures >= 2;
        var stuck = _watchdog.Evaluate(
            ctx.PlayerPosition,
            target - ctx.PlayerPosition,
            isSupposedToMove: !externallyPaused,
            ctx.NowSec,
            isExternallyPaused: externallyPaused,
            isMacroNavFailing: isMacroNavFailing);
        if (stuck.ShouldAbortDuty)
            return Fail(DutyFlowFailureReason.StuckAbort, $"Watchdog aborted after {stuck.StuckDurationSec:F1}s stuck.", abortDuty: true, stuck: stuck);

        // Auto 启发式斜坡直走若在直走本身执行期间被看门狗升阶至 NavexReplan（例如折返楼梯或带护栏坡道）：
        // 解除当前目标段的自动直走锁存并回退至 Navex 寻路脱困（显式 DirectWalk / BypassNavmesh 节点不受影响）。
        // 严禁在 Navex 失败触发的 MicroDeflect 恢复（Stage==Normal）首帧误置抑制标记，避免永久锁死回失败的 Navex。
        var effectiveBypass = bypassNavmesh;
        if (effectiveBypass
            && stuck.ShouldReplan
            && stuck.Stage == StuckRecoveryStage.NavexReplan
            && _wasAutoSlopeBypassLastTick
            && ctx.MacroBlockKind != MacroNavigationBlockKind.NavexFailed
            && _hasLatchedSlopeBypass
            && Vector3.DistanceSquared(_latchedSlopeBypassTarget, target) <= 0.25f
            && !IsCurrentNodeExplicitDirectWalk())
        {
            _hasLatchedSlopeBypass = false;
            _hasSuppressedAutoSlopeBypass = true;
            _suppressedAutoSlopeTarget = target;
            effectiveBypass = false;
        }

        var isAutoSlopeBypass = effectiveBypass
            && _hasLatchedSlopeBypass
            && Vector3.DistanceSquared(_latchedSlopeBypassTarget, target) <= 0.25f
            && !IsCurrentNodeExplicitDirectWalk();
        _wasAutoSlopeBypassLastTick = isAutoSlopeBypass;

        var move = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: target,
            StopDistanceYalms: stopDist,
            RequestSprint: requestSprint,
            ShouldJump: stuck.ShouldJump || forceJump,
            DeflectDirectionXZ: stuck.ShouldDeflect ? stuck.DeflectDirectionXZ : Vector2.Zero,
            ShouldReplan: stuck.ShouldReplan,
            BypassNavmesh: effectiveBypass,
            DirectMoveDirectionXZ: directMoveDirectionXZ,
            AllowOffMeshTransition: allowOffMeshTransition,
            IsAutoSlopeBypass: isAutoSlopeBypass);

        return BuildResult(move, stuck, shouldAbort: false, in ctx);
    }

    private static bool IsExternallyPausedForWatchdog(in DutyFlowContext ctx)
    {
        // 严禁把 NavexPlanning / NavexFailed / NavexPartialArrived 视作外部暂停，否则 3s/7s/180s 自救将被持续冻结或清零。
        if (ctx.MacroBlockKind != MacroNavigationBlockKind.None)
            return ctx.MacroBlockKind == MacroNavigationBlockKind.ExternalPreemption;

        return ctx.IsMovementBlockedExternally;
    }

    private void CapturePreInteractTransitionOrigin(in DutyFlowContext ctx)
    {
        if (_hasPreTransitionOrigin)
            return;

        _hasPreTransitionOrigin = true;
        _preTransitionOriginPos = ctx.PlayerPosition;
        _preTransitionOriginTerritoryId = ctx.TerritoryId;
    }

    private void BeginTransitionWait(in DutyFlowContext ctx)
    {
        _transitionSubmitted = true;
        if (float.IsNegativeInfinity(_transitionStartSec))
            _transitionStartSec = ctx.NowSec;
        _lastTransitionTickSec = ctx.NowSec;
        _lastInteractAttemptSec = ctx.NowSec;
        if (_hasPreTransitionOrigin)
        {
            _transitionStartTerritoryId = _preTransitionOriginTerritoryId;
            _transitionStartPos = _preTransitionOriginPos;
        }
        else
        {
            _transitionStartTerritoryId = ctx.TerritoryId;
            _transitionStartPos = ctx.PlayerPosition;
        }
        SetState(DutyFlowState.WaitingTransition);
    }

    private void AdvanceToNextNode(DutyFlowNode currentNode, Vector3 currentPos, float nowSec)
    {
        ResetPerNodeState();
        _watchdog.Reset(currentPos, nowSec);
        if (_lastSuspendAutoTarget)
            ApplyCombatState(active: _lastCombatActive, suspendAutoTarget: false);

        if (_document is null)
        {
            SetState(DutyFlowState.Completed);
            return;
        }

        int nextIndex;
        if (!string.IsNullOrWhiteSpace(currentNode.NextNodeId)
            && _nodeIndexById is not null
            && _nodeIndexById.TryGetValue(currentNode.NextNodeId, out var explicitIdx))
        {
            nextIndex = explicitIdx;
        }
        else
        {
            nextIndex = _nodeIndex + 1;
        }

        if (nextIndex >= _document.Nodes.Count)
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            SetState(DutyFlowState.Completed);
            return;
        }

        _nodeIndex = nextIndex;
        SetState(DutyFlowState.RunningNode);
    }

    private DutyFlowStepResult Fail(
        DutyFlowFailureReason reason,
        string detail,
        bool abortDuty,
        StuckRecoveryDecision stuck = default)
    {
        ApplyCombatState(active: false, suspendAutoTarget: false);
        _failureReason = reason;
        _failureDetail = detail;
        SetState(DutyFlowState.Failed);
        return BuildResult(DutyFlowMoveRequest.None, stuck, shouldAbort: abortDuty);
    }

    private void ClearAllState()
    {
        ResetChestSearch(clearHistory: true);
        _document = null;
        _documentHasManualSkyWait = false;
        _nodeIndexById = null;
        _roleProfile = null;
        _state = DutyFlowState.Idle;
        _failureReason = DutyFlowFailureReason.None;
        _failureDetail = string.Empty;
        _nodeIndex = 0;
        _isPaused = false;
        _pausedAtSec = float.NegativeInfinity;
        _lastNotifiedNodeIndex = -1;
        _lastNotifiedState = DutyFlowState.Idle;
        _recoveringFromDeath = false;
        _lastReachedAnchorPos = null;
        _emittedMoveRequestLastTick = false;
        _defeatedBossDataIds.Clear();
        _completedNodeIds.Clear();
        ClearActiveScripts();
        _scriptSkipCount = 0;
        _lastPauseTickSec = float.NegativeInfinity;
        _nextReviveAttemptSec = float.NegativeInfinity;
        _healerWaitCooldownUntilSec = float.NegativeInfinity;
        ResetPostDutyChestState();
        ResetRecoveryShortcutState();
        ResetPerNodeState();
        _watchdog.Clear();
    }

    private void ResetActiveScripts()
    {
        foreach (var script in _activeScripts.Values)
            script.Reset();
    }

    private void ClearActiveScripts()
    {
        ResetActiveScripts();
        _activeScripts.Clear();
    }

    private bool PauseWaitTimerIfLoadingOrCutscene(in DutyFlowContext ctx)
    {
        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_lastPauseTickSec))
            {
                var pauseDelta = MathF.Max(0f, ctx.NowSec - _lastPauseTickSec);
                Shift(ref _waitStartSec, pauseDelta);
                Shift(ref _npcTankWaitStartSec, pauseDelta);
            }
            _lastPauseTickSec = ctx.NowSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return true;
        }

        _lastPauseTickSec = float.NegativeInfinity;
        return false;
    }

    private void TryConfirmReviveThrottled(float nowSec)
    {
        if (!float.IsNegativeInfinity(_nextReviveAttemptSec) && nowSec < _nextReviveAttemptSec)
            return;

        _nextReviveAttemptSec = nowSec + DialogStepIntervalSec;
        _port.TryConfirmRevive();
    }

    /// <summary>
    /// 玩家阵亡后必须重新到达并确认。已知首领 DataId（配置值或战斗中动态捕获值）时保留“曾开打”标记：
    /// 队友可能已击杀，到场后仍会核对首领是否存活；无任何可核对 DataId 时只能要求重新开打。
    /// </summary>
    private void ResetNodeProgressAfterDeath()
    {
        var preservedBossId = _observedBossDataId;
        var hasKnownBossId = (_document is not null && (uint)_nodeIndex < (uint)_document.Nodes.Count && _document.Nodes[_nodeIndex].PrimaryBossDataId != 0u)
            || preservedBossId != 0u;
        var keepEngaged = _bossEngaged && hasKnownBossId;
        ResetActiveScripts();
        ResetPerNodeState();
        _bossEngaged = keepEngaged;
        if (keepEngaged)
            _observedBossDataId = preservedBossId;
    }

    private void ResetRecoveryShortcutState()
    {
        _usingRecoveryShortcut = false;
        _recoveryShortcutObjectId = 0UL;
        _recoveryShortcutStartPos = Vector3.Zero;
        _recoveryShortcutStartSec = float.NegativeInfinity;
        _recoveryShortcutBusyStartSec = float.NegativeInfinity;
        _recoveryShortcutLastTickSec = float.NegativeInfinity;
        _recoveryShortcutSubmitted = false;
        _recoveryShortcutApproached = false;
        _recoveryShortcutSettled = false;
        _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
        _recoveryShortcutLastInteractSec = float.NegativeInfinity;
        _recoveryShortcutSawBetweenAreas = false;
    }

    private void ResetPerNodeState()
    {
        _waypointIndex = 0;
        _arrivedAtNode = false;
        _arrivedAtStaging = false;
        _bossEngaged = false;
        _observedBossDataId = 0u;
        _bossGoneSinceSec = float.NegativeInfinity;
        _engageWaitStartSec = float.NegativeInfinity;
        _npcTankWaitStartSec = float.NegativeInfinity;
        _npcTankWaitTimedOut = false;
        _healerWaitStartSec = float.NegativeInfinity;
        _isWaitingForHealer = false;
        _wasPullCombatActive = false;
        _combatClearSinceSec = float.NegativeInfinity;
        _moveBusyStartSec = float.NegativeInfinity;
        _approachStartSec = float.NegativeInfinity;
        _lastApproachTickSec = float.NegativeInfinity;
        _activeInteractGameObjectId = 0UL;
        _activeInteractDataId = 0u;
        _interactSubmitted = false;
        _interactApproached = false;
        _interactSettled = false;
        _interactSettleUntilSec = float.NegativeInfinity;
        _awaitingYesNoConfirm = false;
        _nextDialogStepSec = float.NegativeInfinity;
        _interactStartSec = float.NegativeInfinity;
        _interactBusyStartSec = float.NegativeInfinity;
        _lastInteractAttemptSec = float.NegativeInfinity;
        _interactTightenedApproachDistYalms = float.NaN;
        _interactStepInStartSec = float.NegativeInfinity;
        _interactStepInBlocked = false;
        _transitionSubmitted = false;
        _walkInsteadOfReturn = false;
        _transitionStartSec = float.NegativeInfinity;
        _lastTransitionTickSec = float.NegativeInfinity;
        _transitionStartTerritoryId = 0u;
        _transitionStartPos = Vector3.Zero;
        _hasPreTransitionOrigin = false;
        _preTransitionOriginPos = Vector3.Zero;
        _preTransitionOriginTerritoryId = 0u;
        _hasNodeEntryPos = false;
        _nodeEntryPos = Vector3.Zero;
        _nodeEntryTerritoryId = 0u;
        _hasDirectMoveApproachOrigin = false;
        _directMoveApproachOriginPos = Vector3.Zero;
        _hasLastNodePlayerPos = false;
        _lastNodePlayerPos = Vector3.Zero;
        _sawBetweenAreasOnNode = false;
        ResetAutoSlopeSegmentState();
        ResetSetPosPullNpcState();
        _hadCombatOnCurrentNode = false;
        _waitStartSec = float.NegativeInfinity;
        _waitStartTerritoryId = 0u;
        _scriptStartSec = float.NegativeInfinity;
        _scriptCombatHoldSinceSec = float.NegativeInfinity;
        _scriptLastCompletedInteractDataId = 0u;
        _scriptCompletedInteractCount = 0;
        _scriptActiveTargetDataId = 0u;
        _scriptActiveTargetGameObjectId = 0UL;
        _lastPauseTickSec = float.NegativeInfinity;
    }

    private void SetState(DutyFlowState next)
    {
        var changed = _state != next || _nodeIndex != _lastNotifiedNodeIndex || next != _lastNotifiedState;
        _state = next;
        if (changed && _document is not null && (uint)_nodeIndex < (uint)_document.Nodes.Count)
        {
            _lastNotifiedNodeIndex = _nodeIndex;
            _lastNotifiedState = next;
            var node = _document.Nodes[_nodeIndex];
            _port.OnNodeChanged(_nodeIndex, node.Id, node.Kind, next);
        }
    }

    private void ShiftTimers(float delta)
    {
        if (delta <= 0f || !float.IsFinite(delta))
            return;

        Shift(ref _bossGoneSinceSec, delta);
        Shift(ref _engageWaitStartSec, delta);
        Shift(ref _npcTankWaitStartSec, delta);
        Shift(ref _healerWaitStartSec, delta);
        Shift(ref _healerWaitCooldownUntilSec, delta);
        Shift(ref _combatClearSinceSec, delta);
        Shift(ref _moveBusyStartSec, delta);
        Shift(ref _approachStartSec, delta);
        Shift(ref _lastApproachTickSec, delta);
        Shift(ref _nextDialogStepSec, delta);
        Shift(ref _interactSettleUntilSec, delta);
        Shift(ref _interactStartSec, delta);
        Shift(ref _interactBusyStartSec, delta);
        Shift(ref _lastInteractAttemptSec, delta);
        Shift(ref _interactStepInStartSec, delta);
        Shift(ref _transitionStartSec, delta);
        Shift(ref _lastTransitionTickSec, delta);
        Shift(ref _waitStartSec, delta);
        Shift(ref _setPosPullNpcStartSec, delta);
        Shift(ref _setPosPullNpcLastPauseTickSec, delta);
        Shift(ref _setPosPullNpcLandingStartSec, delta);
        Shift(ref _setPosPullNpcLandingLastPauseTickSec, delta);
        Shift(ref _setPosPullNpcPostLandingStartSec, delta);
        Shift(ref _setPosPullNpcPostLandingLastPauseTickSec, delta);
        Shift(ref _scriptStartSec, delta);
        Shift(ref _scriptCombatHoldSinceSec, delta);
        Shift(ref _recoveryShortcutStartSec, delta);
        Shift(ref _recoveryShortcutBusyStartSec, delta);
        Shift(ref _recoveryShortcutLastTickSec, delta);
        Shift(ref _recoveryShortcutSettleUntilSec, delta);
        Shift(ref _recoveryShortcutLastInteractSec, delta);
        Shift(ref _nextReviveAttemptSec, delta);
        ShiftPostDutyChestTimers(delta);
    }

    private static void Shift(ref float value, float delta)
    {
        if (!float.IsNegativeInfinity(value) && float.IsFinite(value))
            value += delta;
    }

    private (DutyFlowWaitPhase Phase, float ElapsedSec, float TimeoutSec) ResolveWaitTelemetry(float nowSec)
    {
        if (_document is null || (uint)_nodeIndex >= (uint)_document.Nodes.Count)
            return (DutyFlowWaitPhase.None, 0f, 0f);

        var node = _document.Nodes[_nodeIndex];
        if (_recoveringFromDeath)
            return (DutyFlowWaitPhase.DeathRecovery, 0f, 0f);
        if (_setPosPullNpcActive)
            return (DutyFlowWaitPhase.SetPosPullNpc, Elapsed(_setPosPullNpcStartSec, nowSec), SetPosPullNpcTimeoutSec);
        if (node.Kind == DutyFlowNodeKind.Script && !float.IsNegativeInfinity(_scriptStartSec))
        {
            var evalScriptNow = !float.IsNegativeInfinity(_scriptCombatHoldSinceSec) ? _scriptCombatHoldSinceSec : nowSec;
            return (DutyFlowWaitPhase.ScriptExecution, Elapsed(_scriptStartSec, evalScriptNow), node.ScriptTimeoutSec);
        }
        if (_awaitingYesNoConfirm)
            return (DutyFlowWaitPhase.YesNoConfirm, Elapsed(_interactStartSec, nowSec), node.InteractTimeoutSec);
        if (_interactSubmitted && node.Kind == DutyFlowNodeKind.Interactable)
            return (DutyFlowWaitPhase.InteractCompletion, Elapsed(_interactStartSec, nowSec), node.InteractTimeoutSec);
        if (!float.IsNegativeInfinity(_interactStartSec) && node.Kind == DutyFlowNodeKind.Interactable)
            return (DutyFlowWaitPhase.InteractTarget, Elapsed(_interactStartSec, nowSec), node.InteractTimeoutSec);
        if (_transitionSubmitted)
            return (DutyFlowWaitPhase.TransitionPoll, Elapsed(_transitionStartSec, nowSec), node.TransitionTimeoutSec);
        if (!float.IsNegativeInfinity(_approachStartSec) && node.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition)
            return (DutyFlowWaitPhase.TransitionStart, Elapsed(_approachStartSec, nowSec), node.TransitionTimeoutSec);
        if (!float.IsNegativeInfinity(_bossGoneSinceSec))
            return (DutyFlowWaitPhase.BossGoneConfirm, Elapsed(_bossGoneSinceSec, nowSec), BossGoneConfirmSec);
        if (!float.IsNegativeInfinity(_waitStartSec) && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossGather, Elapsed(_waitStartSec, nowSec), node.WaitTimeoutSec);
        if (!float.IsNegativeInfinity(_engageWaitStartSec) && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossEngage, Elapsed(_engageWaitStartSec, nowSec), BossEngageTimeoutSec);
        if (!float.IsNegativeInfinity(_npcTankWaitStartSec) && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossEngage, Elapsed(_npcTankWaitStartSec, nowSec), NpcTankEngageWaitTimeoutSec);
        if (!float.IsNegativeInfinity(_healerWaitStartSec))
            return (DutyFlowWaitPhase.HealerWait, Elapsed(_healerWaitStartSec, nowSec), HealerWaitTimeoutSec);
        if (!float.IsNegativeInfinity(_engageWaitStartSec))
            return (DutyFlowWaitPhase.PullEngage, Elapsed(_engageWaitStartSec, nowSec), PullEngageTimeoutSec);
        if (!float.IsNegativeInfinity(_waitStartSec) && node.Kind == DutyFlowNodeKind.Wait)
            return (DutyFlowWaitPhase.WaitNode, Elapsed(_waitStartSec, nowSec), node.WaitTimeoutSec);
        return (DutyFlowWaitPhase.None, 0f, 0f);
    }

    private static float Elapsed(float startSec, float nowSec) =>
        float.IsNegativeInfinity(startSec) || !float.IsFinite(startSec) || !float.IsFinite(nowSec)
            ? 0f
            : MathF.Max(0f, nowSec - startSec);

    private void ApplyCombatState(bool active, bool suspendAutoTarget)
    {
        if (_lastCombatActive == active && _lastSuspendAutoTarget == suspendAutoTarget)
            return;

        _lastCombatActive = active;
        _lastSuspendAutoTarget = suspendAutoTarget;
        _port.SetCombatActive(active, suspendAutoTarget);
    }

    private DutyFlowStepResult BuildResult(in DutyFlowMoveRequest move, in StuckRecoveryDecision stuck, bool shouldAbort) =>
        BuildResult(in move, in stuck, shouldAbort, combatAnchor: ComputeCombatAnchor(hasCtx: false, default));

    private DutyFlowStepResult BuildResult(in DutyFlowMoveRequest move, in StuckRecoveryDecision stuck, bool shouldAbort, in DutyFlowContext ctx) =>
        BuildResult(in move, in stuck, shouldAbort, combatAnchor: ComputeCombatAnchor(hasCtx: true, in ctx));

    private DutyFlowStepResult BuildResult(in DutyFlowMoveRequest move, in StuckRecoveryDecision stuck, bool shouldAbort, in DutyFlowCombatAnchor combatAnchor)
    {
        var nodeId = string.Empty;
        var kind = DutyFlowNodeKind.PullAnchor;
        var total = 0;
        if (_document is not null)
        {
            total = _document.Nodes.Count;
            if ((uint)_nodeIndex < (uint)total)
            {
                nodeId = _document.Nodes[_nodeIndex].Id;
                kind = _document.Nodes[_nodeIndex].Kind;
            }
        }

        return new DutyFlowStepResult(
            _state,
            _nodeIndex,
            total,
            nodeId,
            kind,
            _failureReason,
            _failureDetail,
            move,
            ActiveArenaBounds,
            stuck,
            shouldAbort,
            _awaitingYesNoConfirm,
            _activeInteractGameObjectId,
            combatAnchor);
    }

    private DutyFlowCombatAnchor ComputeCombatAnchor(bool hasCtx, in DutyFlowContext ctx)
    {
        if (_document is null || (uint)_nodeIndex >= (uint)_document.Nodes.Count)
            return DutyFlowCombatAnchor.None;

        var node = _document.Nodes[_nodeIndex];
        var isBossArena = node.Kind == DutyFlowNodeKind.BossArena;
        var isCombatHold = _state == DutyFlowState.CombatHold;
        if (!isCombatHold && !isBossArena)
            return DutyFlowCombatAnchor.None;

        var isInsideBoss = isBossArena && (_arrivedAtNode || (hasCtx && IsPlayerSafelyInsideBossArena(node, ctx.PlayerPosition)));
        if (isBossArena && !isCombatHold && !isInsideBoss && (!hasCtx || !ctx.InCombat))
            return DutyFlowCombatAnchor.None;

        var anchorPos = isBossArena
            ? (node.ArenaBounds is { Shape: not DutyArenaShape.Unbounded }
                ? node.ArenaBounds.Center.ToVector3()
                : node.Position.ToVector3())
            : (_waypointIndex < node.Waypoints.Count
                ? node.Waypoints[_waypointIndex].ToVector3()
                : node.Position.ToVector3());
        var leashRadius = isBossArena
            ? ResolveArenaLeashRadius(node)
            : MathF.Max(node.ClearRadiusYalms, 25f);
        // 非首领走廊持战期，若坦克将怪群一波流拉出旧锚点拴绳范围（如爬坡拉至下一波），按实时交战怪群或交战坦克位置重定锚点，避免战斗走位被旧路点 25y 拴绳锁死在射程外。
        if (isCombatHold && !isBossArena && hasCtx)
            RecenterNonBossCombatAnchor(in ctx, ref anchorPos, ref leashRadius);
        var pullPolicy = node.PullPolicy ?? _roleProfile?.PullPolicy ?? DutyPullPolicy.NpcTankLead;

        return new DutyFlowCombatAnchor(
            IsActive: true,
            IsNonBossCombatHold: isCombatHold && !isBossArena,
            IsBossArena: isBossArena,
            IsInsideBossArena: isInsideBoss,
            AnchorPosition: anchorPos,
            LeashRadiusYalms: leashRadius,
            PullPolicy: pullPolicy);
    }

    private static void RecenterNonBossCombatAnchor(in DutyFlowContext ctx, ref Vector3 anchorPos, ref float leashRadius)
    {
        var baseLeashSq = leashRadius * leashRadius;
        var sum = Vector3.Zero;
        var engagedCount = 0;
        var anyBeyondBaseLeash = false;

        var nearby = ctx.NearbyActors.Span;
        for (var i = 0; i < nearby.Length; i++)
        {
            ref readonly var actor = ref nearby[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                continue;
            if (!actor.InCombat && (actor.CurrentTargetObjectId == 0UL || !IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId)))
                continue;
            var dy = MathF.Min(MathF.Abs(anchorPos.Y - actor.Position.Y), MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y));
            if (dy > CrossFloorDeltaYalms)
                continue;

            sum += actor.Position;
            engagedCount++;
            if (HorizontalDistanceSquared(anchorPos, actor.Position) > baseLeashSq)
                anyBeyondBaseLeash = true;
        }

        if (engagedCount > 0 && anyBeyondBaseLeash)
        {
            var centroid = sum / engagedCount;
            var maxSpreadSq = 0f;
            for (var i = 0; i < nearby.Length; i++)
            {
                ref readonly var actor = ref nearby[i];
                if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                    continue;
                if (!actor.InCombat && (actor.CurrentTargetObjectId == 0UL || !IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId)))
                    continue;
                var dy = MathF.Min(MathF.Abs(anchorPos.Y - actor.Position.Y), MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y));
                if (dy > CrossFloorDeltaYalms)
                    continue;

                var dSq = HorizontalDistanceSquared(centroid, actor.Position);
                if (dSq > maxSpreadSq)
                    maxSpreadSq = dSq;
            }

            anchorPos = centroid;
            leashRadius = MathF.Max(leashRadius, MathF.Sqrt(maxSpreadSq) + 15f);
            return;
        }

        if (engagedCount == 0)
        {
            var party = ctx.PartyActors.Span;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.GameObjectId == ctx.PlayerGameObjectId || member.IsDead || !member.InCombat || member.Role != DutyFlowRoleCategory.Tank)
                    continue;
                var dy = MathF.Min(MathF.Abs(anchorPos.Y - member.Position.Y), MathF.Abs(ctx.PlayerPosition.Y - member.Position.Y));
                if (dy <= CrossFloorDeltaYalms && HorizontalDistanceSquared(anchorPos, member.Position) > baseLeashSq)
                {
                    anchorPos = member.Position;
                    return;
                }
            }
        }
    }

    private static float ResolveArenaLeashRadius(DutyFlowNode node)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null)
            return DefaultArenaRadiusYalms;

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => MathF.Max(bounds.Radius, 5f),
            DutyArenaShape.Rect => MathF.Max(MathF.Max(bounds.HalfWidth, bounds.HalfDepth), 5f),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 => ComputePolygonMaxRadius(bounds),
            _ => DefaultArenaRadiusYalms
        };
    }

    private static float ComputePolygonMaxRadius(DutyFlowArenaBounds bounds)
    {
        var center = bounds.Center.ToVector3();
        var maxSq = 0f;
        for (var i = 0; i < bounds.Vertices.Count; i++)
        {
            var dSq = HorizontalDistanceSquared(center, bounds.Vertices[i].ToVector3());
            if (dSq > maxSq)
                maxSq = dSq;
        }

        return maxSq > 25f ? MathF.Sqrt(maxSq) : DefaultArenaRadiusYalms;
    }

    private DutyFlowStepResult SkipOptionalNode(DutyFlowNode node, Vector3 currentPos, float nowSec, string reason)
    {
        var skippedIndex = _nodeIndex;
        _port.OnNodeSkipped(skippedIndex, node.Id, node.Kind, reason);
        _lastReachedAnchorPos = currentPos;
        AdvanceToNextNode(node, currentPos, nowSec);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private void EnsureNodeEntryRecorded(in DutyFlowContext ctx)
    {
        if (_hasNodeEntryPos)
            return;

        _hasNodeEntryPos = true;
        _nodeEntryPos = ctx.PlayerPosition;
        _nodeEntryTerritoryId = ctx.TerritoryId;
    }

    private bool HasEarlyTransitionCompleted(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var isVerticalLift = IsVerticalLiftTransition(node);
        if (isVerticalLift && ctx.IsPlayerBusy)
            return false;

        var territoryChanged = _hasNodeEntryPos
            && ctx.TerritoryId != 0u
            && _nodeEntryTerritoryId != 0u
            && ctx.TerritoryId != _nodeEntryTerritoryId;
        var destHeightTol = isVerticalLift ? LiftDestinationHeightToleranceYalms : MaxArrivalHeightDeltaYalms;
        var reachedDest = node.ExpectedDestination is { } dest
            && IsWithinHeight(ctx.PlayerPosition, dest.ToVector3(), MathF.Max(node.ToleranceYalms, 4f), destHeightTol);
        if (isVerticalLift && node.ExpectedDestination is not null)
            return territoryChanged || reachedDest;

        // 跨楼层/副地图转场：玩家海拔已离开本节点所在楼层超过 CrossFloorDeltaYalms 且落在 ExpectedDestination 所在楼层，
        // 即使实际落点偏离配置的 ExpectedDestination 较远或处于斜坡低处（如 974 trans_18 / 1314 trans_5），也须立即确认转场完成。
        var landedOnDestinationFloor = node.ExpectedDestination is { } floorDest
            && IsLandedOnCrossFloorTransitionDestination(ctx.PlayerPosition, node.Position.ToVector3(), floorDest.ToVector3());

        var minDisp = MathF.Max(node.TransitionMinDisplacementYalms, 12f);
        var minDispSq = minDisp * minDisp;
        var displacedAfterBetweenAreas = _sawBetweenAreasOnNode
            && _hasNodeEntryPos
            && (Vector3.DistanceSquared(ctx.PlayerPosition, _nodeEntryPos) >= minDispSq
                || MathF.Abs(ctx.PlayerPosition.Y - _nodeEntryPos.Y) > CrossFloorDeltaYalms);
        var singleTickJump = !ctx.WasMacroTeleportedLastFrame
            && _hasLastNodePlayerPos
            && (MathF.Abs(ctx.PlayerPosition.Y - _lastNodePlayerPos.Y) > CrossFloorDeltaYalms
                || Vector3.DistanceSquared(ctx.PlayerPosition, _lastNodePlayerPos) >= minDispSq)
            && (node.ExpectedDestination is null || reachedDest || landedOnDestinationFloor);
        return territoryChanged || reachedDest || landedOnDestinationFloor || displacedAfterBetweenAreas || singleTickJump;
    }

    private static bool IsLandedOnCrossFloorTransitionDestination(Vector3 playerPos, Vector3 transPos, Vector3 destPos)
    {
        var floorSpanY = MathF.Abs(transPos.Y - destPos.Y);
        if (floorSpanY <= CrossFloorDeltaYalms)
            return false;

        if (MathF.Abs(playerPos.Y - transPos.Y) <= CrossFloorDeltaYalms)
            return false;

        var destFloorTolY = Math.Clamp(floorSpanY * 0.45f, MaxArrivalHeightDeltaYalms, CrossFloorDeltaYalms);
        return MathF.Abs(playerPos.Y - destPos.Y) <= destFloorTolY;
    }

    private static bool IsVerticalLiftTransition(DutyFlowNode node) =>
        node.InteractableKind == DutyInteractableKind.Lift
        || (node.ExpectedDestination is { } dest
            && MathF.Abs(dest.Y - node.Position.Y) >= CrossFloorDeltaYalms
            && HorizontalDistanceSquared(node.Position.ToVector3(), dest.ToVector3()) <= 16f);

    private float ResolveEffectiveInteractApproachDistance(float maxInteractDistYalms, in DutyFlowActor actor, bool hasActor)
    {
        var baseDist = ResolveInteractApproachDistance(maxInteractDistYalms, in actor, hasActor);
        return float.IsFinite(_interactTightenedApproachDistYalms)
            ? MathF.Min(baseDist, _interactTightenedApproachDistYalms)
            : baseDist;
    }

    // 交互提交后无反应时按两档递进收紧接近半径；达到下限或受大型碰撞体阻挡后回退原地重试。
    private bool TryStepCloserOnNoEffect(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowActor target,
        bool clearTransitionSubmitted,
        out DutyFlowStepResult moveResult)
    {
        moveResult = default;
        if (_interactStepInBlocked)
            return false;

        var curDist = MathF.Sqrt(HorizontalDistanceSquared(ctx.PlayerPosition, target.Position));
        if (curDist <= InteractStepInMinDistanceYalms)
            return false;

        var firstTier = MathF.Max(
            InteractStepInMinDistanceYalms,
            MathF.Min(curDist - 0.8f, MathF.Min(node.MaxInteractDistanceYalms * 0.7f, InteractStepInFirstTierMaxYalms)));
        var nextLimit = !float.IsFinite(_interactTightenedApproachDistYalms)
            ? firstTier
            : InteractStepInMinDistanceYalms;
        if (nextLimit >= curDist - InteractStepInMinDeltaYalms)
            return false;

        _interactTightenedApproachDistYalms = nextLimit;
        _interactStepInStartSec = ctx.NowSec;
        _interactSubmitted = false;
        if (clearTransitionSubmitted)
            _transitionSubmitted = false;
        _interactApproached = true;
        _interactSettled = false;
        _interactSettleUntilSec = float.NegativeInfinity;
        SetState(DutyFlowState.RunningNode);
        var stopDist = Math.Clamp(nextLimit * 0.65f, 0.45f, 3.8f);
        moveResult = IssueMoveWithWatchdog(
            in ctx,
            target.Position,
            stopDist,
            requestSprint: false,
            bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, target.Position));
        return true;
    }

    private static float ResolveInteractApproachDistance(float maxInteractDistYalms, in DutyFlowActor actor, bool hasActor)
    {
        var baseDist = MathF.Max(1.0f, maxInteractDistYalms);
        if (!hasActor || !float.IsFinite(actor.HitboxRadiusYalms) || actor.HitboxRadiusYalms <= 0f)
            return baseDist;

        // 大型门/机关/装置的碰撞半径可能导致角色无法进入中心点 3.5y 内，叠加受限碰撞半径以便合法触达。
        return baseDist + Math.Clamp(actor.HitboxRadiusYalms, 0f, 4.0f);
    }

    private static bool IsOptionalInteractable(DutyFlowNode node) =>
        node.Optional || node.InteractableKind == DutyInteractableKind.Chest;

    private static bool IsTransportInteractable(DutyFlowNode node) =>
        node.InteractableKind is DutyInteractableKind.Lift or DutyInteractableKind.Portal
        && (node.ExpectedDestination is not null || node.TransitionMinDisplacementYalms > 0f);

    private void SkipPassedWaypoints(Vector3 playerPos, DutyFlowNode node)
    {
        if (_document?.RequiresDirectTeleport == true)
            return;

        var strictDirectWalk = IsExplicitDirectWalk(node);
        while (_waypointIndex < node.Waypoints.Count)
        {
            var wp = node.Waypoints[_waypointIndex].ToVector3();
            var next = (_waypointIndex + 1) < node.Waypoints.Count
                ? node.Waypoints[_waypointIndex + 1].ToVector3()
                : node.Position.ToVector3();

            var maxHeightDelta = MathF.Max(
                MaxArrivalHeightDeltaYalms,
                MathF.Min(CrossFloorDeltaYalms, MathF.Abs(next.Y - wp.Y) + 2f));
            if (MathF.Abs(playerPos.Y - next.Y) > maxHeightDelta)
                break;

            var segX = next.X - wp.X;
            var segZ = next.Z - wp.Z;
            var segLenSq = (segX * segX) + (segZ * segZ);
            if (segLenSq <= 1e-4f)
            {
                _waypointIndex++;
                ResetAutoSlopeSegmentState();
                continue;
            }

            // 距当前路点过远或横向偏离走廊过远时不跳过，防止发卡弯/平行走廊隔薄墙误跳拐角路点。
            var relX = playerPos.X - wp.X;
            var relZ = playerPos.Z - wp.Z;
            var distToWpSq = (relX * relX) + (relZ * relZ);
            var maxSkipDist = MathF.Max(node.ToleranceYalms * 2f, MaxSkipWaypointDistanceYalms);
            if (distToWpSq > maxSkipDist * maxSkipDist)
                break;

            var dot = (relX * segX) + (relZ * segZ);
            if (dot <= 0f)
                break;

            var segLen = MathF.Sqrt(segLenSq);
            var projT = Math.Clamp(dot / segLenSq, 0f, 1f);
            if (strictDirectWalk && (projT < 0.25f || distToWpSq >= segLenSq))
                break;

            var projX = wp.X + (segX * projT);
            var projZ = wp.Z + (segZ * projT);
            var latDx = playerPos.X - projX;
            var latDz = playerPos.Z - projZ;
            var latDistSq = (latDx * latDx) + (latDz * latDz);
            var maxLat = strictDirectWalk
                ? MathF.Min(2.0f, MathF.Max(0.75f, node.ToleranceYalms))
                : MathF.Min(MaxSkipWaypointLateralOffsetYalms, MathF.Max(node.ToleranceYalms, segLen * 0.35f));
            if (latDistSq > maxLat * maxLat)
                break;

            var distPlayerToNext = MathF.Sqrt(HorizontalDistanceSquared(playerPos, next));
            if (distPlayerToNext + 2.0f < segLen)
            {
                _waypointIndex++;
                ResetAutoSlopeSegmentState();
                continue;
            }

            break;
        }
    }

    private static bool IsExplicitDirectWalk(DutyFlowNode node) =>
        node.BypassNavmesh || node.NavigationMode == DutyFlowNavigationMode.DirectWalk;

    private static bool IsOffMeshWalkThroughTransition(DutyFlowNode node) =>
        node.Kind == DutyFlowNodeKind.Transition
        && node.DataId == 0u
        && !node.UseReturnSpell
        && IsExplicitDirectWalk(node);

    private bool IsCurrentNodeExplicitDirectWalk() =>
        _document is not null
        && (uint)_nodeIndex < (uint)_document.Nodes.Count
        && IsExplicitDirectWalk(_document.Nodes[_nodeIndex]);

    private void ResetAutoSlopeSegmentState()
    {
        _hasLatchedSlopeBypass = false;
        _latchedSlopeBypassTarget = Vector3.Zero;
        _hasSuppressedAutoSlopeBypass = false;
        _suppressedAutoSlopeTarget = Vector3.Zero;
        _wasAutoSlopeBypassLastTick = false;
    }

    private Vector3? ResolveWaypointSegmentOrigin(DutyFlowNode node, int targetWaypointIndex)
    {
        if (targetWaypointIndex > 0 && targetWaypointIndex - 1 < node.Waypoints.Count)
            return node.Waypoints[targetWaypointIndex - 1].ToVector3();
        if (_lastReachedAnchorPos is { } prevAnchor)
            return prevAnchor;
        if (_hasNodeEntryPos)
            return _nodeEntryPos;
        return null;
    }

    private bool ResolveBypassNavmesh(DutyFlowNode node, Vector3 playerPos, Vector3 targetPos, Vector3? segmentOrigin = null)
    {
        if (IsExplicitDirectWalk(node))
            return true;

        if (node.NavigationMode == DutyFlowNavigationMode.Navex)
            return false;

        if (_hasSuppressedAutoSlopeBypass && Vector3.DistanceSquared(_suppressedAutoSlopeTarget, targetPos) <= 0.25f)
            return false;

        if (_hasLatchedSlopeBypass && Vector3.DistanceSquared(_latchedSlopeBypassTarget, targetPos) <= 0.25f)
            return true;

        var isSlope = IsSlopeSegmentForDirectWalk(playerPos, targetPos)
            || (segmentOrigin is { } origin && IsSlopeSegmentForDirectWalk(origin, targetPos));
        if (isSlope)
        {
            _hasLatchedSlopeBypass = true;
            _latchedSlopeBypassTarget = targetPos;
            return true;
        }

        _hasLatchedSlopeBypass = false;
        return false;
    }

    /// <summary>判定给定路径段是否为适合直走路径点、跳过 Navex 寻路的斜坡段。</summary>
    internal static bool IsSlopeSegmentForDirectWalk(Vector3 from, Vector3 to)
    {
        if (!float.IsFinite(from.X) || !float.IsFinite(from.Y) || !float.IsFinite(from.Z)
            || !float.IsFinite(to.X) || !float.IsFinite(to.Y) || !float.IsFinite(to.Z))
        {
            return false;
        }

        var absDy = MathF.Abs(to.Y - from.Y);
        if (absDy < SlopeDirectWalkMinDeltaYalms || absDy > SlopeDirectWalkMaxDeltaYalms)
            return false;

        var horizDist = MathF.Sqrt(HorizontalDistanceSquared(from, to));
        if (!float.IsFinite(horizDist)
            || horizDist < SlopeDirectWalkMinHorizDistYalms
            || horizDist > SlopeDirectWalkMaxHorizDistYalms)
        {
            return false;
        }

        return (absDy / horizDist) >= SlopeDirectWalkMinGrade;
    }

    private static bool IsPartyOrEnemyInCombat(
        in DutyFlowContext ctx,
        Vector3 center,
        float radiusYalms,
        float playerEngageHoldRangeYalms,
        out bool hasEngagedHostileInPlayerRange)
    {
        var rSq = MathF.Max(1f, radiusYalms);
        rSq *= rSq;
        var engageSq = MathF.Max(1f, playerEngageHoldRangeYalms);
        engageSq *= engageSq;
        var hasLiveHostileNearby = false;
        var hasLiveHostileInEngageRange = false;
        var foundCombat = false;
        hasEngagedHostileInPlayerRange = false;

        var nearby = ctx.NearbyActors.Span;
        for (var i = 0; i < nearby.Length; i++)
        {
            ref readonly var actor = ref nearby[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                continue;
            // 连通斜坡拉怪（如 12.3y 坡道）允许放宽至 CrossFloorDeltaYalms，同时兼容按锚点或玩家任一端测高，避免怪物爬坡后瞬间脱检。
            var dyToCenter = MathF.Abs(center.Y - actor.Position.Y);
            var dyToPlayer = MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y);
            if (MathF.Min(dyToCenter, dyToPlayer) > CrossFloorDeltaYalms)
                continue;

            var nearCenter = HorizontalDistanceSquared(center, actor.Position) <= rSq;
            var playerDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            var nearPlayer = playerDistSq <= rSq;
            if (!nearCenter && !nearPlayer)
                continue;

            hasLiveHostileNearby = true;
            var inPlayerEngageReach = dyToPlayer <= CrossFloorDeltaYalms && playerDistSq <= engageSq;
            if (inPlayerEngageReach)
                hasLiveHostileInEngageRange = true;

            var engaged = actor.InCombat
                || (actor.CurrentTargetObjectId != 0UL && IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId));
            if (engaged)
            {
                foundCombat = true;
                if (inPlayerEngageReach)
                {
                    hasEngagedHostileInPlayerRange = true;
                    return true;
                }
            }
        }

        if (foundCombat)
            return true;

        if (!hasLiveHostileNearby)
            return false;

        if (HasAnyPartyMemberInCombat(in ctx))
        {
            hasEngagedHostileInPlayerRange = hasLiveHostileInEngageRange;
            return true;
        }

        return false;
    }

    private static bool IsPartyMemberObjectId(in DutyFlowContext ctx, ulong objectId)
    {
        if (objectId == 0UL)
            return false;
        if (objectId == ctx.PlayerGameObjectId)
            return true;

        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].GameObjectId == objectId)
                return true;
        }

        return false;
    }

    private int FindDeathRecoveryReanchorNodeIndex(Vector3 playerPos)
    {
        if (_document is null || _document.Nodes.Count == 0)
            return -1;

        var upperBound = Math.Min(_nodeIndex, _document.Nodes.Count - 1);
        var bestShortcutIdx = -1;
        var bestShortcutDistSq = 25f * 25f;
        var bestNodeIdx = -1;
        var bestNodeDistSq = float.MaxValue;

        for (var i = 0; i <= upperBound; i++)
        {
            var n = _document.Nodes[i];
            var pos = n.Position.ToVector3();
            if (MathF.Abs(playerPos.Y - pos.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var dSq = HorizontalDistanceSquared(playerPos, pos);
            if (n.Kind == DutyFlowNodeKind.Shortcut && dSq <= bestShortcutDistSq)
            {
                bestShortcutDistSq = dSq;
                bestShortcutIdx = i;
            }

            if (dSq < bestNodeDistSq)
            {
                bestNodeDistSq = dSq;
                bestNodeIdx = i;
            }
        }

        return bestShortcutIdx >= 0 ? bestShortcutIdx : bestNodeIdx;
    }

    private static bool TryFindInteractTarget(
        in DutyFlowContext ctx,
        uint dataId,
        DutyInteractableKind preferredKind,
        Vector3 anchorPos,
        float searchRadiusYalms,
        out DutyFlowActor found)
    {
        var span = ctx.NearbyActors.Span;
        var maxDistSq = MathF.Max(1f, searchRadiusYalms);
        maxDistSq *= maxDistSq;
        var bestDistSq = float.MaxValue;
        var hasFound = false;
        found = default;

        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (!actor.IsInteractable || actor.GameObjectId == 0UL)
                continue;

            var matches = dataId != 0u
                ? actor.DataId == dataId
                : MatchesInteractableKind(actor.Kind, preferredKind);
            if (!matches)
                continue;
            if (MathF.Abs(anchorPos.Y - actor.Position.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var dSq = HorizontalDistanceSquared(anchorPos, actor.Position);
            if (dSq <= maxDistSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                found = actor;
                hasFound = true;
            }
        }

        return hasFound;
    }

    private static bool MatchesInteractableKind(DutyFlowActorKind actorKind, DutyInteractableKind kind) => kind switch
    {
        DutyInteractableKind.Npc => actorKind == DutyFlowActorKind.Npc,
        DutyInteractableKind.Chest => actorKind == DutyFlowActorKind.Chest,
        DutyInteractableKind.Shortcut => actorKind is DutyFlowActorKind.Shortcut or DutyFlowActorKind.Interactable,
        _ => actorKind is DutyFlowActorKind.Interactable or DutyFlowActorKind.Npc or DutyFlowActorKind.Chest or DutyFlowActorKind.Shortcut
    };

    private static bool HasHostileWithin(in DutyFlowContext ctx, Vector3 center, float radiusYalms)
    {
        var span = ctx.NearbyActors.Span;
        var rSq = MathF.Max(1f, radiusYalms);
        rSq *= rSq;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (!actor.IsHostile || actor.IsDead)
                continue;
            if (HorizontalDistanceSquared(center, actor.Position) <= rSq
                && MathF.Abs(center.Y - actor.Position.Y) <= MaxArrivalHeightDeltaYalms)
                return true;
        }

        return false;
    }

    private static void InspectBossArenaActors(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        uint effectiveBossDataId,
        out bool bossAlive,
        out bool bossInCombat,
        out uint aliveBossDataId,
        out bool hasBossCorpse,
        out uint corpseBossDataId)
    {
        bossAlive = false;
        bossInCombat = false;
        aliveBossDataId = 0u;
        hasBossCorpse = false;
        corpseBossDataId = 0u;

        var span = ctx.NearbyActors.Span;
        if (effectiveBossDataId != 0u)
        {
            for (var i = 0; i < span.Length; i++)
            {
                ref readonly var actor = ref span[i];
                // 首领转阶段会暂时不可选中，因此只看种类与 DataId，不看能否选中。
                if (actor.Kind != DutyFlowActorKind.Enemy || actor.DataId != effectiveBossDataId)
                    continue;

                if (actor.IsDead)
                {
                    hasBossCorpse = true;
                    corpseBossDataId = effectiveBossDataId;
                }
                else
                {
                    bossAlive = true;
                    bossInCombat |= actor.InCombat;
                    aliveBossDataId = effectiveBossDataId;
                }
            }

            return;
        }

        // PrimaryBossDataId == 0 时优先匹配场地内标记为 IsBoss 的首领单位，避免拖进来的小怪误判。
        var matchedExplicitBoss = false;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsBoss || !IsInsideBossArena(node, actor.Position))
                continue;

            matchedExplicitBoss = true;
            if (actor.IsDead)
            {
                hasBossCorpse = true;
                if (corpseBossDataId == 0u && actor.DataId != 0u)
                    corpseBossDataId = actor.DataId;
            }
            else
            {
                bossAlive = true;
                bossInCombat |= actor.InCombat;
                if (aliveBossDataId == 0u && actor.DataId != 0u)
                    aliveBossDataId = actor.DataId;
            }
        }

        if (matchedExplicitBoss)
            return;

        // 兜底：若帧来源未填充 IsBoss 标志，则仅对场地内存活敌人做兜底（尸体不兜底，防小怪尸体误判击杀）。
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || actor.IsDead || !IsInsideBossArena(node, actor.Position))
                continue;

            bossAlive = true;
            bossInCombat |= actor.InCombat;
            if (aliveBossDataId == 0u && actor.DataId != 0u)
                aliveBossDataId = actor.DataId;
        }
    }

    private static bool HasNonBossEnemyInCombat(in DutyFlowContext ctx)
    {
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.Kind == DutyFlowActorKind.Enemy && !actor.IsBoss && !actor.IsDead && actor.InCombat)
                return true;
        }

        return false;
    }

    /// <summary>当前战斗状态是否仅由其他楼层（垂直高度差超过 <see cref="CrossFloorDeltaYalms"/>）的敌对单位维持，且非首领战。</summary>
    private static bool IsCrossFloorOnlyCombat(in DutyFlowContext ctx)
    {
        if (!ctx.InCombat || ctx.EncounterInBossBattle)
            return false;

        var hasCrossFloorHostile = false;
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.Kind != DutyFlowActorKind.Enemy || actor.IsDead)
                continue;
            if (!actor.IsHostile && !actor.IsBoss && !actor.InCombat)
                continue;

            if (MathF.Abs(actor.Position.Y - ctx.PlayerPosition.Y) <= CrossFloorDeltaYalms)
                return false;

            if (actor.IsHostile)
                hasCrossFloorHostile = true;
        }

        return hasCrossFloorHostile;
    }

    private static bool TryFindActor(in DutyFlowContext ctx, ulong gameObjectId, out DutyFlowActor found)
    {
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.GameObjectId != gameObjectId)
                continue;
            found = actor;
            return true;
        }

        found = default;
        return false;
    }

    private static bool IsWithin(Vector3 position, Vector3 target, float rangeYalms) =>
        IsWithinHeight(position, target, rangeYalms, MaxArrivalHeightDeltaYalms);

    private static bool IsWithinHeight(Vector3 position, Vector3 target, float rangeYalms, float maxHeightDeltaYalms) =>
        HorizontalDistanceSquared(position, target) <= rangeYalms * rangeYalms
        && MathF.Abs(position.Y - target.Y) <= maxHeightDeltaYalms;

    /// <summary>判定玩家是否已安全跨过首领房紫线进入内缩安全区，避免在场地边缘提前停步被关在门外。</summary>
    private static bool IsPlayerSafelyInsideBossArena(DutyFlowNode node, Vector3 position)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null || bounds.Shape == DutyArenaShape.Unbounded)
        {
            var safeRadius = MathF.Max(node.ToleranceYalms, UnboundedBossSafeEntryRadiusYalms);
            return IsWithin(position, node.Position.ToVector3(), safeRadius);
        }

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => IsWithin(
                position,
                bounds.Center.ToVector3(),
                MathF.Min(bounds.Radius, MathF.Max(2.0f, bounds.Radius - BossArenaEntryInsetYalms))),
            DutyArenaShape.Rect => IsInsideRectBounds(bounds, position, BossArenaEntryInsetYalms),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 =>
                IsInsideConvexPolygonBounds(bounds, position, BossArenaEntryInsetYalms),
            _ => IsWithin(position, node.Position.ToVector3(), MathF.Max(node.ToleranceYalms, UnboundedBossSafeEntryRadiusYalms))
        };
    }

    /// <summary>精确判定实体是否位于首领场地内（圆形、旋转矩形与凸多边形均按真实完整几何评估，不内缩）。</summary>
    private static bool IsInsideBossArena(DutyFlowNode node, Vector3 position)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null)
            return IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms);

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => IsWithin(position, bounds.Center.ToVector3(), bounds.Radius),
            DutyArenaShape.Rect => IsInsideRectBounds(bounds, position, insetYalms: 0f),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 => IsInsideConvexPolygonBounds(bounds, position, insetYalms: 0f),
            _ => IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms)
        };
    }

    private static bool IsInsideRectBounds(DutyFlowArenaBounds bounds, Vector3 position, float insetYalms) =>
        DutyFlowGeometry.IsInsideRectBounds(
            bounds,
            position.X,
            position.Y,
            position.Z,
            insetYalms,
            edgeEpsilonYalms: 0f,
            maxHeightDeltaYalms: MaxArrivalHeightDeltaYalms);

    private static bool IsInsideConvexPolygonBounds(DutyFlowArenaBounds bounds, Vector3 position, float insetYalms) =>
        DutyFlowGeometry.IsInsidePolygonBounds(
            bounds,
            position.X,
            position.Y,
            position.Z,
            insetYalms,
            edgeEpsilonYalms: 0f,
            maxHeightDeltaYalms: MaxArrivalHeightDeltaYalms);

    private Vector3 ComputeBossStagingPosition(in DutyFlowContext ctx, DutyFlowNode node, DutyFlowRoleProfile profile)
    {
        var engagePos = node.Position.ToVector3();
        var origin = _hasNodeEntryPos && _nodeEntryTerritoryId == ctx.TerritoryId
            ? _nodeEntryPos
            : ctx.PlayerPosition;
        var dx = origin.X - engagePos.X;
        var dz = origin.Z - engagePos.Z;
        var horizLen = MathF.Sqrt((dx * dx) + (dz * dz));
        if (horizLen < 0.001f)
            return engagePos;

        var dirX = dx / horizLen;
        var dirZ = dz / horizLen;
        var roleDist = profile.EngageDistanceYalms > 0f ? profile.EngageDistanceYalms : MaxUnboundedBossStagingDistanceYalms;

        var bounds = node.ArenaBounds;
        float stagingDist;
        if (bounds is not null && bounds.Shape != DutyArenaShape.Unbounded)
        {
            var boundaryDist = DutyFlowGeometry.ComputeDistanceToArenaBoundaryXZ(bounds, engagePos, dirX, dirZ);
            if (boundaryDist <= 0f)
                return engagePos;

            var maxInsideDist = MathF.Max(0f, boundaryDist - BossArenaStagingInsetYalms);
            stagingDist = MathF.Min(roleDist, maxInsideDist);
        }
        else
        {
            stagingDist = MathF.Max(node.ToleranceYalms, MathF.Min(roleDist, MaxUnboundedBossStagingDistanceYalms));
        }

        return new Vector3(
            engagePos.X + (dirX * stagingDist),
            engagePos.Y,
            engagePos.Z + (dirZ * stagingDist));
    }

    private static bool TryGetNpcTank(in DutyFlowContext ctx, out DutyFlowActor npcTank)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
            if (m.GameObjectId == ctx.PlayerGameObjectId || m.IsDead)
                continue;
            if (m.IsNpcBuddy && m.Role == DutyFlowRoleCategory.Tank)
            {
                npcTank = m;
                return true;
            }
        }

        npcTank = default;
        return false;
    }

    private static bool TryGetHealer(in DutyFlowContext ctx, out DutyFlowActor healer, bool excludeSelf = false)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
            if (excludeSelf && m.GameObjectId == ctx.PlayerGameObjectId)
                continue;
            if (m.Role == DutyFlowRoleCategory.Healer && !m.IsDead)
            {
                healer = m;
                return true;
            }
        }

        healer = default;
        return false;
    }

    private static bool ArePartyMembersWithin(in DutyFlowContext ctx, float maxDistYalms, bool checkHeight = false)
    {
        var span = ctx.PartyActors.Span;
        var rSq = MathF.Max(1f, maxDistYalms);
        rSq *= rSq;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
            if (m.IsDead || m.GameObjectId == ctx.PlayerGameObjectId)
                continue;

            if (HorizontalDistanceSquared(ctx.PlayerPosition, m.Position) > rSq)
                return false;

            if (checkHeight && MathF.Abs(ctx.PlayerPosition.Y - m.Position.Y) > MaxArrivalHeightDeltaYalms)
                return false;
        }

        return true;
    }

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }
}

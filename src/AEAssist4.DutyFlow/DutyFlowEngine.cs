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
    DeathRecovery = 12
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
public sealed class DutyFlowEngine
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
    // 停止距离略小于判定半径，避免恰好停在边界外而永远不算到达。
    private const float StopDistanceFactor = 0.8f;
    // 高度差超过该值视为不同楼层：多层副本里上下层坐标会水平重叠。
    private const float MaxArrivalHeightDeltaYalms = 5f;
    // 无 DataId 步行踩点转场时的紧贴到达容差，避免停在触发圈外导致转场超时。
    private const float WalkThroughTransitionToleranceYalms = 0.5f;
    // 无 DataId 步行踩点转场在到位后若持续未切图，延迟该秒数后重新移动并微步轻推。
    private const float WalkThroughTransitionNudgeDelaySec = 3f;
    private const float WalkThroughTransitionNudgeOffsetYalms = 1.2f;
    private const float WalkThroughTransitionNudgeFlipIntervalSec = 2f;
    // 跨楼层或远距离瞬移判定高度阈值。
    private const float CrossFloorDeltaYalms = 15f;
    // 死亡复活后同区直接回跑的最大水平距离；超出则按同层最近节点/捷径重锚。
    private const float DeathSameSectionMaxDistanceYalms = 60f;
    // 复活点附近实景捷径探测与交互参数（排除副本通关出口 2000139）。
    private const float RecoveryShortcutSearchRadiusYalms = 25f;
    private const float RecoveryShortcutInteractDistYalms = 3.5f;
    private const float RecoveryShortcutTimeoutSec = 15f;
    private const uint DungeonExitPointDataId = 2000139u;
    // 缺失或已开启宝箱在到点后等待刷出的最大秒数，超时自动跳过不中止副本。
    private const float MissingChestSkipTimeoutSec = 5f;
    // 小队/NPC 开怪感知半径。
    private const float PartyCombatSenseRadiusYalms = 35f;

    private readonly IDutyFlowPort _port;
    private readonly StuckWatchdog _watchdog;

    private DutyFlowDocument? _document;
    private Dictionary<string, int>? _nodeIndexById;
    private DutyFlowRoleProfile? _roleProfile;
    private DutyFlowState _state = DutyFlowState.Idle;
    private DutyFlowFailureReason _failureReason;
    private string _failureDetail = string.Empty;

    private int _nodeIndex;
    private int _waypointIndex;
    private bool _arrivedAtNode;
    private bool _bossEngaged;
    private uint _observedBossDataId;
    private float _bossGoneSinceSec = float.NegativeInfinity;
    private float _engageWaitStartSec = float.NegativeInfinity;
    private float _healerWaitStartSec = float.NegativeInfinity;
    private float _approachStartSec = float.NegativeInfinity;
    private float _lastApproachTickSec = float.NegativeInfinity;
    private bool _recoveringFromDeath;
    private Vector3? _lastReachedAnchorPos;

    private bool _usingRecoveryShortcut;
    private ulong _recoveryShortcutObjectId;
    private uint _recoveryShortcutDataId;
    private Vector3 _recoveryShortcutStartPos;
    private float _recoveryShortcutStartSec = float.NegativeInfinity;
    private float _recoveryShortcutLastTickSec = float.NegativeInfinity;
    private bool _recoveryShortcutSubmitted;
    private bool _recoveryShortcutApproached;
    private float _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
    private float _recoveryShortcutLastInteractSec = float.NegativeInfinity;
    private bool _recoveryShortcutSawBetweenAreas;

    private const float InteractStopSettleSec = 0.25f;

    private ulong _activeInteractGameObjectId;
    private uint _activeInteractDataId;
    private bool _interactSubmitted;
    private bool _interactApproached;
    private float _interactSettleUntilSec = float.NegativeInfinity;
    private bool _awaitingYesNoConfirm;
    private float _nextDialogStepSec = float.NegativeInfinity;
    private float _interactStartSec = float.NegativeInfinity;
    private float _lastInteractAttemptSec = float.NegativeInfinity;

    private bool _transitionSubmitted;
    private bool _walkInsteadOfReturn;
    private float _transitionStartSec = float.NegativeInfinity;
    private float _lastTransitionTickSec = float.NegativeInfinity;
    private uint _transitionStartTerritoryId;
    private Vector3 _transitionStartPos;

    private bool _hasNodeEntryPos;
    private Vector3 _nodeEntryPos;
    private uint _nodeEntryTerritoryId;
    private bool _hasLastNodePlayerPos;
    private Vector3 _lastNodePlayerPos;
    private bool _sawBetweenAreasOnNode;

    private float _waitStartSec = float.NegativeInfinity;
    private uint _waitStartTerritoryId;

    private bool _lastCombatActive;
    private bool _lastSuspendAutoTarget;
    private bool _isPaused;
    private float _pausedAtSec = float.NegativeInfinity;
    private int _lastNotifiedNodeIndex = -1;
    private DutyFlowState _lastNotifiedState = DutyFlowState.Idle;
    private readonly HashSet<uint> _defeatedBossDataIds = [];
    private readonly HashSet<string> _completedNodeIds = new(StringComparer.Ordinal);

    /// <summary>构造副本流程状态机。</summary>
    public DutyFlowEngine(IDutyFlowPort port, StuckWatchdog? watchdog = null)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _watchdog = watchdog ?? new StuckWatchdog();
    }

    /// <summary>当前装载的流程文档（停止或重置后必为 <c>null</c>）。</summary>
    public DutyFlowDocument? ActiveDocument => _document;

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
    public DutyFlowValidationResult CheckRunnable(DutyFlowDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var validation = DutyFlowValidator.Validate(document);
        if (!validation.IsValid)
            return validation;

        List<DutyFlowValidationIssue>? missing = null;
        var capabilities = _port.Capabilities;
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

        ResetPerNodeState();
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
        if (_isPaused || _state is DutyFlowState.Idle or DutyFlowState.Completed or DutyFlowState.Failed)
            return;

        _isPaused = true;
        _pausedAtSec = float.IsFinite(nowSec) ? nowSec : 0f;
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

        var validation = CheckRunnable(document);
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

        var mergedDefeated = new HashSet<uint>(_defeatedBossDataIds);
        if (externalDefeatedBossIds is not null)
        {
            foreach (var id in externalDefeatedBossIds)
            {
                if (id != 0u)
                    mergedDefeated.Add(id);
            }
        }

        _document = document;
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
        ResetRecoveryShortcutState();
        _lastReachedAnchorPos = ctx.PlayerPosition;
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
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
        }
        else if (ctx.InCombat)
        {
            if (node.Kind == DutyFlowNodeKind.BossArena)
            {
                _arrivedAtNode = IsInsideBossArena(node, ctx.PlayerPosition);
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
        if (_isPaused)
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

        if (_state is DutyFlowState.Idle or DutyFlowState.Completed or DutyFlowState.Failed)
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: _state == DutyFlowState.Failed && _failureReason is DutyFlowFailureReason.StuckAbort or DutyFlowFailureReason.ForcedAbort);

        if (_document is null)
            return Fail(DutyFlowFailureReason.NoActiveDocument, "No active DutyFlowDocument loaded.", abortDuty: false);

        if (ctx.ForceAbort)
            return Fail(DutyFlowFailureReason.ForcedAbort, "Flow aborted by caller.", abortDuty: true);

        if (ctx.IsDutyOver)
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            ResetPerNodeState();
            SetState(DutyFlowState.Completed);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 开场屏障尚未解除，或团灭后等待重新开始：保留当前节点，清空战斗进度，等副本再次开始。
        if (ctx.InDuty && !ctx.IsDutyStarted)
        {
            if (ctx.IsDead)
                _recoveringFromDeath = true;
            ResetRecoveryShortcutState();
            ResetPerNodeState();
            ApplyCombatState(active: false, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            if (ctx.IsDead && ctx.IsRevivePromptOpen)
                _port.TryConfirmRevive();
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 处理死亡复活与纯地面回跑（严禁瞬移）。
        if (TryHandleDeathRecovery(in ctx, out var recoveryResult))
            return recoveryResult;

        // 过场或切图读条期间暂停看门狗与移动请求（转场节点自身在 WaitingTransition 中继续检测）。
        if ((ctx.IsCutscene || ctx.IsBetweenAreas) && _state != DutyFlowState.WaitingTransition)
        {
            if (ctx.IsBetweenAreas)
                _sawBetweenAreasOnNode = true;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsBetweenAreas)
            _sawBetweenAreasOnNode = true;

        var node = _document.Nodes[_nodeIndex];

        var stepResult = node.Kind switch
        {
            DutyFlowNodeKind.PullAnchor => ExecutePullAnchor(in ctx, node),
            DutyFlowNodeKind.Interactable => ExecuteInteractable(in ctx, node),
            DutyFlowNodeKind.BossArena => ExecuteBossArena(in ctx, node),
            DutyFlowNodeKind.Shortcut => ExecuteShortcut(in ctx, node),
            DutyFlowNodeKind.Transition => ExecuteTransition(in ctx, node),
            DutyFlowNodeKind.Wait => ExecuteWait(in ctx, node),
            _ => Fail(DutyFlowFailureReason.ValidationFailed, $"Unsupported node kind '{node.Kind}'.", abortDuty: false)
        };

        if (_document is not null && (uint)_nodeIndex < (uint)_document.Nodes.Count && ReferenceEquals(_document.Nodes[_nodeIndex], node))
        {
            _lastNodePlayerPos = ctx.PlayerPosition;
            _hasLastNodePlayerPos = true;
        }

        return stepResult;
    }

    private DutyFlowStepResult ExecutePullAnchor(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var profile = _roleProfile ?? DutyFlowRoleProfile.CreateDefault(ctx.PlayerRole);

        // 战斗位移后跳过已经越过的旧路点，避免脱战后往回倒跑。
        SkipPassedWaypoints(ctx.PlayerPosition, node);

        var target = _waypointIndex < node.Waypoints.Count
            ? node.Waypoints[_waypointIndex].ToVector3()
            : node.Position.ToVector3();

        var senseRadius = MathF.Max(node.ClearRadiusYalms, PartyCombatSenseRadiusYalms);
        if (ctx.InCombat || IsPartyOrEnemyInCombat(in ctx, target, senseRadius))
        {
            _engageWaitStartSec = float.NegativeInfinity;
            return HoldForCombat(in ctx);
        }

        // 若需等待治疗回蓝或远离治疗超过牵引距离，限时暂缓推进；超时后继续走，避免队友卡位时永久停住。
        if (NeedsHealerWait(in ctx, profile))
        {
            if (float.IsNegativeInfinity(_healerWaitStartSec))
                _healerWaitStartSec = ctx.NowSec;

            if ((ctx.NowSec - _healerWaitStartSec) < HealerWaitTimeoutSec)
            {
                ApplyCombatState(active: false, suspendAutoTarget: false);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.RunningNode);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }
        else
        {
            _healerWaitStartSec = float.NegativeInfinity;
        }

        if (IsWithin(ctx.PlayerPosition, target, node.ToleranceYalms))
        {
            _lastReachedAnchorPos = target;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            if (_waypointIndex < node.Waypoints.Count)
            {
                _waypointIndex++;
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            // 到点后清怪半径内仍有存活敌人则等待开怪；限时未进入战斗说明这些敌人不会参战，继续推进。
            if (HasHostileWithin(in ctx, target, node.ClearRadiusYalms))
            {
                if (float.IsNegativeInfinity(_engageWaitStartSec))
                    _engageWaitStartSec = ctx.NowSec;
                if ((ctx.NowSec - _engageWaitStartSec) < PullEngageTimeoutSec)
                    return HoldForCombat(in ctx);
            }

            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        ApplyCombatState(active: true, suspendAutoTarget: false);
        SetState(DutyFlowState.RunningNode);
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, target);
        return IssueMoveWithWatchdog(in ctx, target, node.ToleranceYalms * StopDistanceFactor, requestSprint: profile.UseSprintBetweenPulls && distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
    }

    private DutyFlowStepResult HoldForCombat(in DutyFlowContext ctx)
    {
        ApplyCombatState(active: true, suspendAutoTarget: false);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.CombatHold);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
    }

    private static bool NeedsHealerWait(in DutyFlowContext ctx, DutyFlowRoleProfile profile) =>
        TryGetHealer(in ctx, out var healer, excludeSelf: true)
        && (healer.MpRatio < profile.WaitForHealerMpRatio
            || HorizontalDistanceSquared(ctx.PlayerPosition, healer.Position)
                > profile.MaxHealerDistanceYalms * profile.MaxHealerDistanceYalms);

    private DutyFlowStepResult ExecuteInteractable(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (!node.AllowInCombat && ctx.InCombat)
        {
            // 战斗会打断读条与确认框，战斗时长也不能计入交互超时。
            _awaitingYesNoConfirm = false;
            _interactApproached = false;
            _interactSettleUntilSec = float.NegativeInfinity;
            _interactStartSec = float.NegativeInfinity;
            _lastInteractAttemptSec = float.NegativeInfinity;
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
                || IsWithin(ctx.PlayerPosition, pending.Position, MathF.Max(1.0f, node.MaxInteractDistanceYalms)))
            {
                return PollInteractCompletion(in ctx, node);
            }

            _interactSubmitted = false;
            _interactStartSec = float.NegativeInfinity;
        }

        // 查找真实 64 位 GameObjectId 目标。
        var anchorPos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, anchorPos, node.SearchRadiusYalms, out var targetActor);

        // 本局已经完成过的一次性机关/门/开关在团灭回跑后若已消失，直接跳过，避免 15s 报 InteractTargetMissing。
        if (!isTransport && !hasActor && _completedNodeIds.Contains(node.Id))
        {
            var skipCheckRadius = MathF.Max(node.SearchRadiusYalms, MathF.Max(1.0f, node.MaxInteractDistanceYalms));
            if (IsWithin(ctx.PlayerPosition, anchorPos, skipCheckRadius))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Interactable '{node.Id}' already completed earlier in this run");
        }

        var targetPos = hasActor ? targetActor.Position : anchorPos;
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
        var interactDist = MathF.Max(1.0f, node.MaxInteractDistanceYalms);

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            _interactApproached = true;
            _interactSettleUntilSec = float.NegativeInfinity;
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, targetPos, interactDist * 0.75f, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离后的首帧先停步静置 0.25s，防止残余 RMIWalk 惯性打断短读条交互（如升降梯）。
        if (_interactApproached)
        {
            _interactApproached = false;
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
            var missingTimeout = node.InteractableKind == DutyInteractableKind.Chest
                ? MathF.Min(node.InteractTimeoutSec, MissingChestSkipTimeoutSec)
                : node.InteractTimeoutSec;
            if ((ctx.NowSec - _interactStartSec) >= missingTimeout)
            {
                if (node.InteractableKind == DutyInteractableKind.Chest)
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Chest DataId={node.DataId} not found within {missingTimeout:F1}s");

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
            var res = _port.TryInteract(targetActor.GameObjectId, targetActor.DataId, node.InteractableKind);
            if (res.IsFailed)
            {
                if (node.InteractableKind == DutyInteractableKind.Chest)
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Chest interaction failed: {res.Reason}");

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
            if (node.InteractableKind == DutyInteractableKind.Chest)
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Chest interaction timed out after {node.InteractTimeoutSec:F1}s");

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
                ? (node.InteractableKind == DutyInteractableKind.Chest
                    ? SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Chest SelectYesno dialog timed out")
                    : Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false))
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsPlayerBusy)
        {
            // 读条或剧情占用期间不重复提交，也不计入超时。
            _lastInteractAttemptSec = ctx.NowSec;
            _interactStartSec = ctx.NowSec;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!TryFindActor(in ctx, _activeInteractGameObjectId, out var target) || !target.IsInteractable)
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            _completedNodeIds.Add(node.Id);
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
        {
            if (node.InteractableKind == DutyInteractableKind.Chest)
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Chest GameObjectId={target.GameObjectId} stayed interactable until timeout");

            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);
        }

        // 读条被打断时物件仍在，隔一段时间再试。
        if ((ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(target.GameObjectId, target.DataId, node.InteractableKind);
            if (retry.IsFailed)
            {
                if (node.InteractableKind == DutyInteractableKind.Chest)
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Chest retry failed: {retry.Reason}");

                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
            }
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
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
            var reason = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                ? DutyFlowFailureReason.YesNoHandlerUnavailable
                : DutyFlowFailureReason.YesNoConfirmFailed;
            return Fail(reason, confirmRes.Reason, abortDuty: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, "Timed out waiting for SelectYesno confirmation.", abortDuty: false);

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
                if (!beginTransitionOnConfirm && node.InteractableKind == DutyInteractableKind.Chest)
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Chest retry failed: {retry.Reason}");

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

        // 队友可能先开打：无论是否配置 PrimaryBossDataId，仍在场外时必须继续走入场地，否则会被封锁线关在门外或站在射程外。
        var inArena = _arrivedAtNode || IsInsideBossArena(node, ctx.PlayerPosition);
        if (ctx.InCombat)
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

            _arrivedAtNode = inArena;
            _bossGoneSinceSec = float.NegativeInfinity;
            _engageWaitStartSec = float.NegativeInfinity;

            if (inArena)
                return HoldForCombat(in ctx);

            ApplyCombatState(active: true, suspendAutoTarget: false);
            SetState(DutyFlowState.CombatHold);
            return IssueMoveWithWatchdog(in ctx, engagePos, node.ToleranceYalms * StopDistanceFactor, requestSprint: false);
        }

        if (!_arrivedAtNode)
        {
            if (!IsWithin(ctx.PlayerPosition, engagePos, node.ToleranceYalms))
            {
                ApplyCombatState(active: true, suspendAutoTarget: false);
                SetState(DutyFlowState.RunningNode);
                var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, engagePos);
                return IssueMoveWithWatchdog(in ctx, engagePos, node.ToleranceYalms * StopDistanceFactor, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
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
                ApplyCombatState(active: false, suspendAutoTarget: false);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        _bossGoneSinceSec = float.NegativeInfinity;

        // 限时等待队友集合；超时仍继续开怪，队友会在战斗中跟上。
        if (node.WaitForParty && !ArePartyMembersWithin(in ctx, node.PartyGatherDistanceYalms))
        {
            if (float.IsNegativeInfinity(_waitStartSec))
                _waitStartSec = ctx.NowSec;

            if ((ctx.NowSec - _waitStartSec) < node.WaitTimeoutSec)
            {
                ApplyCombatState(active: false, suspendAutoTarget: false);
                SetState(DutyFlowState.WaitingTransition);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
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
        var interactDist = MathF.Max(1.0f, node.MaxInteractDistanceYalms);

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            _interactApproached = true;
            _interactSettleUntilSec = float.NegativeInfinity;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, targetPos, interactDist * 0.75f, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离后的首帧先停步静置 0.25s，避免残余移动惯性打断捷径交互。
        if (_interactApproached)
        {
            _interactApproached = false;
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

        if (!ctx.IsBetweenAreas && !node.AllowInCombat && ctx.InCombat)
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

        // 支持转场节点自带前置路点（例如先绕过走廊拐角，再垂直步入传送区）。
        if (node.Waypoints.Count > 0)
        {
            SkipPassedWaypoints(ctx.PlayerPosition, node);
            if (_waypointIndex < node.Waypoints.Count)
            {
                var wp = node.Waypoints[_waypointIndex].ToVector3();
                if (IsWithin(ctx.PlayerPosition, wp, node.ToleranceYalms))
                {
                    _lastReachedAnchorPos = wp;
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    _waypointIndex++;
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                ApplyCombatState(active: false, suspendAutoTarget: true);
                SetState(DutyFlowState.RunningNode);
                var wpDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, wp);
                return IssueMoveWithWatchdog(in ctx, wp, node.ToleranceYalms * StopDistanceFactor, requestSprint: wpDistSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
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
            : MathF.Max(1.0f, node.MaxInteractDistanceYalms);
        if (!IsWithin(ctx.PlayerPosition, targetPos, arrivalTolerance))
        {
            _interactApproached = true;
            _interactSettleUntilSec = float.NegativeInfinity;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
            return IssueMoveWithWatchdog(in ctx, targetPos, arrivalTolerance * StopDistanceFactor, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (node.DataId != 0u)
        {
            if (_interactApproached)
            {
                _interactApproached = false;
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
        var destination = node.ExpectedDestination?.ToVector3();
        if (destination is { } walkTarget
            && (_walkInsteadOfReturn || !_port.Capabilities.HasFlag(DutyFlowCapabilities.UseReturn)))
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
            return WalkToTransitionDestination(in ctx, node, walkTarget);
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
            return HoldForCombat(in ctx);
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);
        if (destination is { } landing && IsWithin(ctx.PlayerPosition, landing, MathF.Max(node.ToleranceYalms, 4f)))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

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

        // 无 DataId 步行踩点转场若到位后超过 3 秒仍未进入过图读条，不再静止干等超时，重新贴近节点坐标并交替微步轻推。
        if (node.DataId == 0u && !node.UseReturnSpell && elapsed >= WalkThroughTransitionNudgeDelaySec)
        {
            var nudgeTarget = ComputeWalkThroughNudgeTarget(node, ctx.PlayerPosition, elapsed);
            return IssueMoveWithWatchdog(in ctx, nudgeTarget, stopDist: 0.15f, requestSprint: false);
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
        var offset = (phase & 3) switch
        {
            0 => forward * WalkThroughTransitionNudgeOffsetYalms,
            1 => Vector2.Zero,
            2 => right * WalkThroughTransitionNudgeOffsetYalms,
            _ => -right * WalkThroughTransitionNudgeOffsetYalms
        };
        return new Vector3(anchor.X + offset.X, anchor.Y, anchor.Z + offset.Y);
    }

    private void ResetInteractionAndTransitionAttemptTimers()
    {
        _awaitingYesNoConfirm = false;
        _interactApproached = false;
        _interactSettleUntilSec = float.NegativeInfinity;
        _approachStartSec = float.NegativeInfinity;
        _lastApproachTickSec = float.NegativeInfinity;
        _interactStartSec = float.NegativeInfinity;
        _lastInteractAttemptSec = float.NegativeInfinity;
        _transitionSubmitted = false;
        _transitionStartSec = float.NegativeInfinity;
        _lastTransitionTickSec = float.NegativeInfinity;
    }

    private bool HasTransitioned(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var territoryChanged = ctx.TerritoryId != 0u && _transitionStartTerritoryId != 0u && ctx.TerritoryId != _transitionStartTerritoryId;
        var reachedDest = node.ExpectedDestination is { } dest
            && IsWithin(ctx.PlayerPosition, dest.ToVector3(), MathF.Max(node.ToleranceYalms, 4f));
        var displaced = Vector3.DistanceSquared(ctx.PlayerPosition, _transitionStartPos)
            >= node.TransitionMinDisplacementYalms * node.TransitionMinDisplacementYalms;
        return territoryChanged || reachedDest || displaced;
    }

    private DutyFlowStepResult ExecuteWait(in DutyFlowContext ctx, DutyFlowNode node)
    {
        ApplyCombatState(active: node.WaitCondition == DutyFlowWaitCondition.OutOfCombat && ctx.InCombat, suspendAutoTarget: false);

        var pos = node.Position.ToVector3();
        if (!_arrivedAtNode && !IsWithin(ctx.PlayerPosition, pos, node.ToleranceYalms))
        {
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, pos, node.ToleranceYalms * StopDistanceFactor, requestSprint: false);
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

        var elapsed = ctx.NowSec - _waitStartSec;
        var satisfied = node.WaitCondition switch
        {
            DutyFlowWaitCondition.None => elapsed >= node.WaitTimeoutSec,
            DutyFlowWaitCondition.PartyGathered => ArePartyMembersWithin(in ctx, node.WaitThreshold > 0f ? node.WaitThreshold : node.PartyGatherDistanceYalms),
            DutyFlowWaitCondition.OutOfCombat => !ctx.InCombat,
            DutyFlowWaitCondition.AreaChanged => ctx.TerritoryId != _waitStartTerritoryId && !ctx.IsBetweenAreas,
            DutyFlowWaitCondition.HealerMp => !TryGetHealer(in ctx, out var h) || h.MpRatio >= node.WaitThreshold,
            DutyFlowWaitCondition.DutyStarted => ctx.IsDutyStarted,
            DutyFlowWaitCondition.ManualSignal => ctx.ManualWaitSignal,
            _ => false
        };

        if (satisfied)
        {
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (node.WaitCondition != DutyFlowWaitCondition.None && elapsed >= node.WaitTimeoutSec)
            return Fail(DutyFlowFailureReason.WaitTimeout, $"Wait node '{node.Id}' timed out waiting for {node.WaitCondition}.", abortDuty: false);

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private bool TryHandleDeathRecovery(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        if (ctx.IsDead)
        {
            if (!_recoveringFromDeath)
                ResetNodeProgressAfterDeath();
            _recoveringFromDeath = true;
            ResetRecoveryShortcutState();
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

            if (ctx.IsRevivePromptOpen)
                _port.TryConfirmRevive();

            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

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
                _recoveryShortcutDataId = shortcutActor.DataId;
                _recoveryShortcutStartPos = ctx.PlayerPosition;
                _recoveryShortcutStartSec = ctx.NowSec;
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

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (ctx.IsBetweenAreas)
                _recoveryShortcutSawBetweenAreas = true;
            if (!float.IsNegativeInfinity(_recoveryShortcutLastTickSec) && float.IsFinite(ctx.NowSec))
                _recoveryShortcutStartSec += MathF.Max(0f, ctx.NowSec - _recoveryShortcutLastTickSec);
            _recoveryShortcutLastTickSec = ctx.NowSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (ctx.IsPlayerBusy && !float.IsNegativeInfinity(_recoveryShortcutLastTickSec) && float.IsFinite(ctx.NowSec))
            _recoveryShortcutStartSec += MathF.Max(0f, ctx.NowSec - _recoveryShortcutLastTickSec);

        _recoveryShortcutLastTickSec = ctx.NowSec;

        // 水平/高度位移仅在提交实景捷径交互后才视为传送落地，避免走向 12..25y 远的捷径途中被误判为已传送而自我取消。
        var displaced = _recoveryShortcutSawBetweenAreas
            || (_recoveryShortcutSubmitted
                && (Vector3.DistanceSquared(ctx.PlayerPosition, _recoveryShortcutStartPos) >= 12f * 12f
                    || MathF.Abs(ctx.PlayerPosition.Y - _recoveryShortcutStartPos.Y) > CrossFloorDeltaYalms));
        if (displaced)
        {
            ResetRecoveryShortcutState();
            ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        if ((ctx.NowSec - _recoveryShortcutStartSec) >= RecoveryShortcutTimeoutSec)
        {
            ResetRecoveryShortcutState();
            ReanchorAfterDeath(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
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

        if (!TryFindActor(in ctx, _recoveryShortcutObjectId, out var actor) || !actor.IsInteractable)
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

        ApplyCombatState(active: false, suspendAutoTarget: true);
        if (!IsWithin(ctx.PlayerPosition, actor.Position, RecoveryShortcutInteractDistYalms))
        {
            _recoveryShortcutApproached = true;
            _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
            SetState(DutyFlowState.RunningNode);
            result = IssueMoveWithWatchdog(in ctx, actor.Position, RecoveryShortcutInteractDistYalms * 0.75f, requestSprint: true);
            return true;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (_recoveryShortcutApproached)
        {
            _recoveryShortcutApproached = false;
            _recoveryShortcutSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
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
        var bestDistSq = float.MaxValue;
        var hasFound = false;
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

            if (MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var dSq = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            if (dSq <= maxDistSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                found = actor;
                hasFound = true;
            }
        }

        return hasFound;
    }

    private DutyFlowStepResult IssueMoveWithWatchdog(in DutyFlowContext ctx, Vector3 target, float stopDist, bool requestSprint)
    {
        var stuck = _watchdog.Evaluate(ctx.PlayerPosition, target - ctx.PlayerPosition, isSupposedToMove: !ctx.IsMovementBlockedExternally, ctx.NowSec);
        if (stuck.ShouldAbortDuty)
            return Fail(DutyFlowFailureReason.StuckAbort, $"Watchdog aborted after {stuck.StuckDurationSec:F1}s stuck.", abortDuty: true, stuck: stuck);

        var move = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: target,
            StopDistanceYalms: stopDist,
            RequestSprint: requestSprint,
            ShouldJump: stuck.ShouldJump,
            DeflectDirectionXZ: stuck.ShouldDeflect ? stuck.DeflectDirectionXZ : Vector2.Zero,
            ShouldReplan: stuck.ShouldReplan);

        return BuildResult(move, stuck, shouldAbort: false, in ctx);
    }

    private void BeginTransitionWait(in DutyFlowContext ctx)
    {
        _transitionSubmitted = true;
        _transitionStartSec = ctx.NowSec;
        _lastTransitionTickSec = ctx.NowSec;
        _lastInteractAttemptSec = ctx.NowSec;
        _transitionStartTerritoryId = ctx.TerritoryId;
        _transitionStartPos = ctx.PlayerPosition;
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
        _document = null;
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
        _defeatedBossDataIds.Clear();
        _completedNodeIds.Clear();
        ResetRecoveryShortcutState();
        ResetPerNodeState();
        _watchdog.Clear();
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
        ResetPerNodeState();
        _bossEngaged = keepEngaged;
        if (keepEngaged)
            _observedBossDataId = preservedBossId;
    }

    private void ResetRecoveryShortcutState()
    {
        _usingRecoveryShortcut = false;
        _recoveryShortcutObjectId = 0UL;
        _recoveryShortcutDataId = 0u;
        _recoveryShortcutStartPos = Vector3.Zero;
        _recoveryShortcutStartSec = float.NegativeInfinity;
        _recoveryShortcutLastTickSec = float.NegativeInfinity;
        _recoveryShortcutSubmitted = false;
        _recoveryShortcutApproached = false;
        _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
        _recoveryShortcutLastInteractSec = float.NegativeInfinity;
        _recoveryShortcutSawBetweenAreas = false;
    }

    private void ResetPerNodeState()
    {
        _waypointIndex = 0;
        _arrivedAtNode = false;
        _bossEngaged = false;
        _observedBossDataId = 0u;
        _bossGoneSinceSec = float.NegativeInfinity;
        _engageWaitStartSec = float.NegativeInfinity;
        _healerWaitStartSec = float.NegativeInfinity;
        _approachStartSec = float.NegativeInfinity;
        _lastApproachTickSec = float.NegativeInfinity;
        _activeInteractGameObjectId = 0UL;
        _activeInteractDataId = 0u;
        _interactSubmitted = false;
        _interactApproached = false;
        _interactSettleUntilSec = float.NegativeInfinity;
        _awaitingYesNoConfirm = false;
        _nextDialogStepSec = float.NegativeInfinity;
        _interactStartSec = float.NegativeInfinity;
        _lastInteractAttemptSec = float.NegativeInfinity;
        _transitionSubmitted = false;
        _walkInsteadOfReturn = false;
        _transitionStartSec = float.NegativeInfinity;
        _lastTransitionTickSec = float.NegativeInfinity;
        _transitionStartTerritoryId = 0u;
        _transitionStartPos = Vector3.Zero;
        _hasNodeEntryPos = false;
        _nodeEntryPos = Vector3.Zero;
        _nodeEntryTerritoryId = 0u;
        _hasLastNodePlayerPos = false;
        _lastNodePlayerPos = Vector3.Zero;
        _sawBetweenAreasOnNode = false;
        _waitStartSec = float.NegativeInfinity;
        _waitStartTerritoryId = 0u;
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
        Shift(ref _healerWaitStartSec, delta);
        Shift(ref _approachStartSec, delta);
        Shift(ref _lastApproachTickSec, delta);
        Shift(ref _nextDialogStepSec, delta);
        Shift(ref _interactSettleUntilSec, delta);
        Shift(ref _interactStartSec, delta);
        Shift(ref _lastInteractAttemptSec, delta);
        Shift(ref _transitionStartSec, delta);
        Shift(ref _lastTransitionTickSec, delta);
        Shift(ref _waitStartSec, delta);
        Shift(ref _recoveryShortcutStartSec, delta);
        Shift(ref _recoveryShortcutLastTickSec, delta);
        Shift(ref _recoveryShortcutSettleUntilSec, delta);
        Shift(ref _recoveryShortcutLastInteractSec, delta);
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

        var isInsideBoss = isBossArena && (_arrivedAtNode || (hasCtx && IsInsideBossArena(node, ctx.PlayerPosition)));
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
        var territoryChanged = _hasNodeEntryPos
            && ctx.TerritoryId != 0u
            && _nodeEntryTerritoryId != 0u
            && ctx.TerritoryId != _nodeEntryTerritoryId;
        var reachedDest = node.ExpectedDestination is { } dest
            && IsWithin(ctx.PlayerPosition, dest.ToVector3(), MathF.Max(node.ToleranceYalms, 4f));
        var minDisp = MathF.Max(node.TransitionMinDisplacementYalms, 12f);
        var minDispSq = minDisp * minDisp;
        var displacedAfterBetweenAreas = _sawBetweenAreasOnNode
            && _hasNodeEntryPos
            && (Vector3.DistanceSquared(ctx.PlayerPosition, _nodeEntryPos) >= minDispSq
                || MathF.Abs(ctx.PlayerPosition.Y - _nodeEntryPos.Y) > CrossFloorDeltaYalms);
        var singleTickJump = _hasLastNodePlayerPos
            && (MathF.Abs(ctx.PlayerPosition.Y - _lastNodePlayerPos.Y) > CrossFloorDeltaYalms
                || (Vector3.DistanceSquared(ctx.PlayerPosition, _lastNodePlayerPos) >= minDispSq
                    && (node.ExpectedDestination is null || reachedDest)));
        return territoryChanged || reachedDest || displacedAfterBetweenAreas || singleTickJump;
    }

    private static bool IsTransportInteractable(DutyFlowNode node) =>
        node.InteractableKind is DutyInteractableKind.Lift or DutyInteractableKind.Portal
        && (node.ExpectedDestination is not null || node.TransitionMinDisplacementYalms > 0f);

    private void SkipPassedWaypoints(Vector3 playerPos, DutyFlowNode node)
    {
        while (_waypointIndex < node.Waypoints.Count)
        {
            var wp = node.Waypoints[_waypointIndex].ToVector3();
            var next = (_waypointIndex + 1) < node.Waypoints.Count
                ? node.Waypoints[_waypointIndex + 1].ToVector3()
                : node.Position.ToVector3();

            if (MathF.Abs(playerPos.Y - next.Y) > MaxArrivalHeightDeltaYalms)
                break;

            var segX = next.X - wp.X;
            var segZ = next.Z - wp.Z;
            var segLenSq = (segX * segX) + (segZ * segZ);
            if (segLenSq <= 1e-4f)
            {
                _waypointIndex++;
                continue;
            }

            var relX = playerPos.X - wp.X;
            var relZ = playerPos.Z - wp.Z;
            var dot = (relX * segX) + (relZ * segZ);
            if (dot <= 0f)
                break;

            var distPlayerToNext = MathF.Sqrt(HorizontalDistanceSquared(playerPos, next));
            var segLen = MathF.Sqrt(segLenSq);
            if (distPlayerToNext + 2.0f < segLen)
            {
                _waypointIndex++;
                continue;
            }

            break;
        }
    }

    private static bool IsPartyOrEnemyInCombat(in DutyFlowContext ctx, Vector3 center, float radiusYalms)
    {
        var rSq = MathF.Max(1f, radiusYalms);
        rSq *= rSq;
        var hasLiveHostileNearby = false;

        var nearby = ctx.NearbyActors.Span;
        for (var i = 0; i < nearby.Length; i++)
        {
            ref readonly var actor = ref nearby[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                continue;
            if (MathF.Abs(center.Y - actor.Position.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var nearCenter = HorizontalDistanceSquared(center, actor.Position) <= rSq;
            var nearPlayer = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position) <= rSq;
            if (!nearCenter && !nearPlayer)
                continue;

            hasLiveHostileNearby = true;
            if (actor.InCombat)
                return true;
            if (actor.CurrentTargetObjectId != 0UL && IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId))
                return true;
        }

        if (!hasLiveHostileNearby)
            return false;

        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (!member.IsDead && member.InCombat)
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
        HorizontalDistanceSquared(position, target) <= rangeYalms * rangeYalms
        && MathF.Abs(position.Y - target.Y) <= MaxArrivalHeightDeltaYalms;

    /// <summary>精确判定玩家是否已进入首领场地（圆形、旋转矩形与凸多边形均按真实几何评估）。</summary>
    private static bool IsInsideBossArena(DutyFlowNode node, Vector3 position)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null)
            return IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms);

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => IsWithin(position, bounds.Center.ToVector3(), bounds.Radius),
            DutyArenaShape.Rect => IsInsideRectBounds(bounds, position),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 => IsInsideConvexPolygonBounds(bounds, position),
            _ => IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms)
        };
    }

    private static bool IsInsideRectBounds(DutyFlowArenaBounds bounds, Vector3 position)
    {
        if (MathF.Abs(position.Y - bounds.Center.Y) > MaxArrivalHeightDeltaYalms)
            return false;

        var dx = position.X - bounds.Center.X;
        var dz = position.Z - bounds.Center.Z;
        var cos = MathF.Cos(bounds.RotationRad);
        var sin = MathF.Sin(bounds.RotationRad);
        // 与游戏朝向及 ArenaBounds 约定一致：前向=(sin f, cos f) 对应 HalfDepth，侧向=(cos f, -sin f) 对应 HalfWidth。
        var forward = (dx * sin) + (dz * cos);
        var side = (dx * cos) - (dz * sin);
        return MathF.Abs(side) <= bounds.HalfWidth && MathF.Abs(forward) <= bounds.HalfDepth;
    }

    private static bool IsInsideConvexPolygonBounds(DutyFlowArenaBounds bounds, Vector3 position)
    {
        var refY = bounds.Vertices[0].Y;
        if (MathF.Abs(position.Y - refY) > MaxArrivalHeightDeltaYalms
            && MathF.Abs(position.Y - bounds.Center.Y) > MaxArrivalHeightDeltaYalms)
        {
            return false;
        }

        // 射线法判定点在多边形内，兼容顺时针与逆时针顶点序。
        var inside = false;
        var count = bounds.Vertices.Count;
        var px = position.X;
        var pz = position.Z;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            var xi = bounds.Vertices[i].X;
            var zi = bounds.Vertices[i].Z;
            var xj = bounds.Vertices[j].X;
            var zj = bounds.Vertices[j].Z;
            var intersects = ((zi > pz) != (zj > pz))
                && (px < ((xj - xi) * (pz - zi) / ((zj - zi) + 1e-12f)) + xi);
            if (intersects)
                inside = !inside;
        }

        return inside;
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

    private static bool ArePartyMembersWithin(in DutyFlowContext ctx, float maxDistYalms)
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

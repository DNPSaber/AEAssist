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
    private float _bossGoneSinceSec = float.NegativeInfinity;
    private float _engageWaitStartSec = float.NegativeInfinity;
    private float _healerWaitStartSec = float.NegativeInfinity;
    private float _approachStartSec = float.NegativeInfinity;
    private bool _recoveringFromDeath;
    private Vector3? _lastReachedAnchorPos;

    private ulong _activeInteractGameObjectId;
    private uint _activeInteractDataId;
    private bool _interactSubmitted;
    private bool _awaitingYesNoConfirm;
    private float _nextDialogStepSec = float.NegativeInfinity;
    private float _interactStartSec = float.NegativeInfinity;
    private float _lastInteractAttemptSec = float.NegativeInfinity;

    private bool _transitionSubmitted;
    private bool _walkInsteadOfReturn;
    private float _transitionStartSec = float.NegativeInfinity;
    private uint _transitionStartTerritoryId;
    private Vector3 _transitionStartPos;

    private float _waitStartSec = float.NegativeInfinity;
    private uint _waitStartTerritoryId;

    private bool _lastCombatActive;
    private bool _lastSuspendAutoTarget;
    private bool _isPaused;
    private float _pausedAtSec = float.NegativeInfinity;
    private int _lastNotifiedNodeIndex = -1;
    private DutyFlowState _lastNotifiedState = DutyFlowState.Idle;
    private readonly HashSet<uint> _defeatedBossDataIds = [];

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
                if (IsBossAlive(in ctx, node.PrimaryBossDataId, out _))
                    _bossEngaged = true;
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
                targetPos = kind == DutyFlowNodeKind.PullAnchor && _waypointIndex < totalWaypoints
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
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var node = _document.Nodes[_nodeIndex];

        return node.Kind switch
        {
            DutyFlowNodeKind.PullAnchor => ExecutePullAnchor(in ctx, node),
            DutyFlowNodeKind.Interactable => ExecuteInteractable(in ctx, node),
            DutyFlowNodeKind.BossArena => ExecuteBossArena(in ctx, node),
            DutyFlowNodeKind.Shortcut => ExecuteShortcut(in ctx, node),
            DutyFlowNodeKind.Transition => ExecuteTransition(in ctx, node),
            DutyFlowNodeKind.Wait => ExecuteWait(in ctx, node),
            _ => Fail(DutyFlowFailureReason.ValidationFailed, $"Unsupported node kind '{node.Kind}'.", abortDuty: false)
        };
    }

    private DutyFlowStepResult ExecutePullAnchor(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var profile = _roleProfile ?? DutyFlowRoleProfile.CreateDefault(ctx.PlayerRole);

        if (ctx.InCombat)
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

        // 依次走完 Waypoints 后再走 node.Position；途中进入战斗会先停下清怪。
        var target = _waypointIndex < node.Waypoints.Count
            ? node.Waypoints[_waypointIndex].ToVector3()
            : node.Position.ToVector3();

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
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private static bool NeedsHealerWait(in DutyFlowContext ctx, DutyFlowRoleProfile profile) =>
        TryGetHealer(in ctx, out var healer)
        && (healer.MpRatio < profile.WaitForHealerMpRatio
            || HorizontalDistanceSquared(ctx.PlayerPosition, healer.Position)
                > profile.MaxHealerDistanceYalms * profile.MaxHealerDistanceYalms);

    private DutyFlowStepResult ExecuteInteractable(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (!node.AllowInCombat && ctx.InCombat)
        {
            // 战斗会打断读条与确认框，战斗时长也不能计入交互超时。
            _awaitingYesNoConfirm = false;
            _interactStartSec = float.NegativeInfinity;
            _lastInteractAttemptSec = float.NegativeInfinity;
            ApplyCombatState(active: true, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);

        // 若正在等待 SelectYesno 弹窗确认，严格依赖端口三态结果，绝不假成功跳过。
        if (_awaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node);

        if (_interactSubmitted)
        {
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

        var targetPos = hasActor ? targetActor.Position : anchorPos;
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
        var interactDist = MathF.Max(1.0f, node.MaxInteractDistanceYalms);

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, targetPos, interactDist * 0.75f, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (!hasActor || targetActor.GameObjectId == 0UL)
        {
            if (float.IsNegativeInfinity(_interactStartSec))
                _interactStartSec = ctx.NowSec;

            SetState(DutyFlowState.Interacting);
            if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
                return Fail(DutyFlowFailureReason.InteractTargetMissing, $"Interact target DataId={node.DataId} not found before timeout.", abortDuty: false);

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
                return Fail(DutyFlowFailureReason.InteractTimeout, res.Reason, abortDuty: false);

            if (res.IsSucceeded)
            {
                _interactSubmitted = true;
                if (node.RequiresYesNo || ctx.IsYesNoOpen)
                {
                    _awaitingYesNoConfirm = true;
                    return PollYesNoConfirmation(in ctx, node);
                }

                // 与 NPC 对话没有可观察的物件变化，以接受交互为准；其余物件须等到它消失或不可再交互。
                if (node.InteractableKind == DutyInteractableKind.Npc)
                    AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={targetActor.GameObjectId} timed out.", abortDuty: false);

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
        if (AnswerOpenDialog(in ctx))
        {
            _lastInteractAttemptSec = ctx.NowSec;
            return (ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec
                ? Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false)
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
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _interactStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);

        // 读条被打断时物件仍在，隔一段时间再试。
        if ((ctx.NowSec - _lastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec)
        {
            _lastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(target.GameObjectId, target.DataId, node.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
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
                return PollTransitionCompletion(in ctx, node);
            }

            _interactStartSec = ctx.NowSec;
            _lastInteractAttemptSec = ctx.NowSec;
            if (node.InteractableKind == DutyInteractableKind.Npc
                || !_interactSubmitted
                || !TryFindActor(in ctx, _activeInteractGameObjectId, out var target)
                || !target.IsInteractable)
            {
                _lastReachedAnchorPos = ctx.PlayerPosition;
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
            _port.TryInteract(actor.GameObjectId, actor.DataId, beginTransitionOnConfirm ? DutyInteractableKind.Shortcut : node.InteractableKind);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>流程没有写明会弹确认框时，仍要回答由本次交互弹出的确认框，否则角色会一直停在占用状态。</summary>
    private bool AnswerOpenDialog(in DutyFlowContext ctx)
    {
        if (!ctx.IsYesNoOpen)
            return false;

        if (ctx.NowSec >= _nextDialogStepSec)
        {
            _nextDialogStepSec = ctx.NowSec + DialogStepIntervalSec;
            _port.TryConfirmSelectYesNo(accept: true);
        }

        return true;
    }

    private DutyFlowStepResult ExecuteBossArena(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var engagePos = node.Position.ToVector3();
        var bossAlive = IsBossAlive(in ctx, node.PrimaryBossDataId, out var bossInCombat);

        // 解除限制时首领可能一击倒下，来不及观察到交战；看到它的尸体同样说明已经打过。
        if (!bossAlive && HasBossCorpse(in ctx, node.PrimaryBossDataId))
        {
            _bossEngaged = true;
            if (node.PrimaryBossDataId != 0u)
                _defeatedBossDataIds.Add(node.PrimaryBossDataId);
        }

        // 队友可能先开打：玩家进场后站位才交给避险与循环，仍在场外时继续走进去，否则会站在射程外直到战斗结束。
        var inArena = _arrivedAtNode || IsInsideBossArena(node, ctx.PlayerPosition);
        if (ctx.InCombat && (node.PrimaryBossDataId == 0u ? inArena : bossAlive && (bossInCombat || inArena)))
        {
            _arrivedAtNode = inArena;
            _bossEngaged = true;
            _bossGoneSinceSec = float.NegativeInfinity;
            _engageWaitStartSec = float.NegativeInfinity;
            var hold = HoldForCombat(in ctx);
            return inArena
                ? hold
                : BuildResult(
                    DutyFlowMoveRequest.None with
                    {
                        IsActive = true,
                        TargetPosition = engagePos,
                        StopDistanceYalms = node.ToleranceYalms * StopDistanceFactor
                    },
                    default,
                    shouldAbort: false);
        }

        if (!_arrivedAtNode)
        {
            if (!IsWithin(ctx.PlayerPosition, engagePos, node.ToleranceYalms))
            {
                if (ctx.InCombat)
                    return HoldForCombat(in ctx);

                SetState(DutyFlowState.RunningNode);
                var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, engagePos);
                return IssueMoveWithWatchdog(in ctx, engagePos, node.ToleranceYalms * StopDistanceFactor, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
            }

            _arrivedAtNode = true;
            _lastReachedAnchorPos = engagePos;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (ctx.InCombat)
        {
            _bossGoneSinceSec = float.NegativeInfinity;
            _engageWaitStartSec = float.NegativeInfinity;
            return HoldForCombat(in ctx);
        }

        // 击杀判定：曾经开打、人在场内且脱战，首领持续不在存活列表里。脱战而首领仍存活说明它已重置，回到等待开怪。
        if (_bossEngaged && !bossAlive)
        {
            if (float.IsNegativeInfinity(_bossGoneSinceSec))
                _bossGoneSinceSec = ctx.NowSec;

            if ((ctx.NowSec - _bossGoneSinceSec) >= BossGoneConfirmSec)
            {
                if (node.PrimaryBossDataId != 0u)
                    _defeatedBossDataIds.Add(node.PrimaryBossDataId);
                ApplyCombatState(active: false, suspendAutoTarget: false);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        _bossGoneSinceSec = float.NegativeInfinity;

        // 限时等待队友集合；超时仍继续开怪，队友会在战斗中跟上。
        if (node.WaitForParty && !ArePartyMembersWithin(in ctx, node.PartyGatherDistanceYalms))
        {
            if (float.IsNegativeInfinity(_waitStartSec))
                _waitStartSec = ctx.NowSec;

            if ((ctx.NowSec - _waitStartSec) < node.WaitTimeoutSec)
            {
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
                    ? $"Boss {node.PrimaryBossDataId} was not engaged at node '{node.Id}'."
                    : $"Boss {node.PrimaryBossDataId} was not found at node '{node.Id}'.",
                abortDuty: false);
        }

        return HoldForCombat(in ctx);
    }

    private DutyFlowStepResult ExecuteShortcut(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (_transitionSubmitted)
        {
            AnswerOpenDialog(in ctx);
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
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, targetPos, interactDist * 0.75f, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 捷径可能在首领倒下后才出现，未出现前不能当作已经触发。
        if (!hasActor && node.DataId != 0u)
            return WaitForTransitionStart(in ctx, node, $"shortcut DataId={node.DataId} is not available");

        if (hasActor && shortcutActor.GameObjectId != 0UL)
        {
            _activeInteractGameObjectId = shortcutActor.GameObjectId;
            _activeInteractDataId = shortcutActor.DataId;
            if (float.IsNegativeInfinity(_interactStartSec))
                _interactStartSec = ctx.NowSec;
            SetState(DutyFlowState.Interacting);
            var res = _port.TryInteract(shortcutActor.GameObjectId, shortcutActor.DataId, DutyInteractableKind.Shortcut);
            if (res.IsWaiting)
                return WaitForTransitionStart(in ctx, node, res.Reason);
            if (res.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, res.Reason, abortDuty: false);

            if (node.RequiresYesNo || ctx.IsYesNoOpen)
            {
                _awaitingYesNoConfirm = true;
                _lastInteractAttemptSec = ctx.NowSec;
                return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);
            }
        }

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    /// <summary>视线受阻或读条被打断时捷径不会生效，物件仍可交互就隔一段时间再试。</summary>
    private void RetryShortcutInteract(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (ctx.IsPlayerBusy || ctx.IsBetweenAreas)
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

        if (_transitionSubmitted)
        {
            AnswerOpenDialog(in ctx);
            return PollTransitionCompletion(in ctx, node);
        }

        var pos = node.Position.ToVector3();
        if (!IsWithin(ctx.PlayerPosition, pos, node.ToleranceYalms))
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, pos);
            return IssueMoveWithWatchdog(in ctx, pos, node.ToleranceYalms * StopDistanceFactor, requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms);
        }

        if (node.DataId != 0u && TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, pos, node.SearchRadiusYalms, out var actor))
        {
            _activeInteractGameObjectId = actor.GameObjectId;
            _activeInteractDataId = actor.DataId;
            SetState(DutyFlowState.Interacting);
            var res = _port.TryInteract(actor.GameObjectId, actor.DataId, node.InteractableKind);
            if (res.IsWaiting)
                return WaitForTransitionStart(in ctx, node, res.Reason);
            if (res.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, res.Reason, abortDuty: false);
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
            _approachStartSec = ctx.NowSec;

        return (ctx.NowSec - _approachStartSec) >= node.TransitionTimeoutSec
            ? Fail(DutyFlowFailureReason.TransitionTimeout, $"Transition node '{node.Id}' could not start: {reason}", abortDuty: false)
            : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollTransitionCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (!ctx.IsBetweenAreas && HasTransitioned(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _transitionStartSec) >= node.TransitionTimeoutSec)
            return Fail(DutyFlowFailureReason.TransitionTimeout, $"Transition node '{node.Id}' timed out.", abortDuty: false);

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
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

        SetState(DutyFlowState.RunningNode);
        result = IssueMoveWithWatchdog(in ctx, returnPos, DeathReturnArrivalYalms * 0.8f, requestSprint: true);
        return true;
    }

    private DutyFlowStepResult IssueMoveWithWatchdog(in DutyFlowContext ctx, Vector3 target, float stopDist, bool requestSprint)
    {
        var stuck = _watchdog.Evaluate(ctx.PlayerPosition, target - ctx.PlayerPosition, isSupposedToMove: true, ctx.NowSec);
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

        return BuildResult(move, stuck, shouldAbort: false);
    }

    private void BeginTransitionWait(in DutyFlowContext ctx)
    {
        _transitionSubmitted = true;
        _transitionStartSec = ctx.NowSec;
        _lastInteractAttemptSec = ctx.NowSec;
        _transitionStartTerritoryId = ctx.TerritoryId;
        _transitionStartPos = ctx.PlayerPosition;
        SetState(DutyFlowState.WaitingTransition);
    }

    private void AdvanceToNextNode(DutyFlowNode currentNode, Vector3 currentPos, float nowSec)
    {
        ResetPerNodeState();
        _watchdog.Reset(currentPos, nowSec);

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
        ResetPerNodeState();
        _watchdog.Clear();
    }

    /// <summary>
    /// 玩家阵亡后必须重新到达并确认。已知首领 DataId 时保留“曾开打”标记：队友可能已击杀，
    /// 到场后仍会核对首领是否存活；没有 DataId 时无从核对，只能要求重新开打。
    /// </summary>
    private void ResetNodeProgressAfterDeath()
    {
        var keepEngaged = _bossEngaged
            && _document is not null
            && _document.Nodes[_nodeIndex].PrimaryBossDataId != 0u;
        ResetPerNodeState();
        _bossEngaged = keepEngaged;
    }

    private void ResetPerNodeState()
    {
        _waypointIndex = 0;
        _arrivedAtNode = false;
        _bossEngaged = false;
        _bossGoneSinceSec = float.NegativeInfinity;
        _engageWaitStartSec = float.NegativeInfinity;
        _healerWaitStartSec = float.NegativeInfinity;
        _approachStartSec = float.NegativeInfinity;
        _activeInteractGameObjectId = 0UL;
        _activeInteractDataId = 0u;
        _interactSubmitted = false;
        _awaitingYesNoConfirm = false;
        _nextDialogStepSec = float.NegativeInfinity;
        _interactStartSec = float.NegativeInfinity;
        _lastInteractAttemptSec = float.NegativeInfinity;
        _transitionSubmitted = false;
        _walkInsteadOfReturn = false;
        _transitionStartSec = float.NegativeInfinity;
        _transitionStartTerritoryId = 0u;
        _transitionStartPos = Vector3.Zero;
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
        Shift(ref _nextDialogStepSec, delta);
        Shift(ref _interactStartSec, delta);
        Shift(ref _lastInteractAttemptSec, delta);
        Shift(ref _transitionStartSec, delta);
        Shift(ref _waitStartSec, delta);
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

    private DutyFlowStepResult BuildResult(in DutyFlowMoveRequest move, in StuckRecoveryDecision stuck, bool shouldAbort)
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
            _activeInteractGameObjectId);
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

    private static bool IsBossAlive(in DutyFlowContext ctx, uint primaryBossDataId, out bool inCombat)
    {
        inCombat = false;
        if (primaryBossDataId == 0u)
            return false;

        var alive = false;
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            // 首领转阶段会暂时不可选中，因此只看种类与存活，不看能否选中。
            if (actor.DataId != primaryBossDataId || actor.IsDead || actor.Kind != DutyFlowActorKind.Enemy)
                continue;
            alive = true;
            inCombat |= actor.InCombat;
        }

        return alive;
    }

    private static bool HasBossCorpse(in DutyFlowContext ctx, uint primaryBossDataId)
    {
        if (primaryBossDataId == 0u)
            return false;

        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.DataId == primaryBossDataId && actor.IsDead && actor.Kind == DutyFlowActorKind.Enemy)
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

    /// <summary>以场地内切圆近似判断是否已进场；没有场地数据时取开怪点周围的常见射程。</summary>
    private static bool IsInsideBossArena(DutyFlowNode node, Vector3 position)
    {
        var bounds = node.ArenaBounds;
        return bounds?.Shape switch
        {
            DutyArenaShape.Circle => IsWithin(position, bounds.Center.ToVector3(), bounds.Radius),
            DutyArenaShape.Rect => IsWithin(position, bounds.Center.ToVector3(), MathF.Min(bounds.HalfWidth, bounds.HalfDepth)),
            _ => IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms)
        };
    }

    private static bool TryGetHealer(in DutyFlowContext ctx, out DutyFlowActor healer)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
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

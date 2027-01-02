using System.Collections.Frozen;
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
    StuckWatchdogSnapshot StuckSnapshot)
{
    public int LastReachedCheckpointNodeIndex { get; init; } = -1;
    public int LastPreDeathNodeIndex { get; init; } = -1;
}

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
    private const float InteractStopSettleSec = 0.25f;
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

    private delegate DutyFlowStepResult ExecuteNode(DutyFlowEngine engine, in DutyFlowContext ctx, DutyFlowNode node);
    private readonly record struct NodeStrategy(ExecuteNode Execute, bool ChainOnAdvance = false);

    private static readonly FrozenDictionary<DutyFlowNodeKind, NodeStrategy> NodeStrategies =
        new Dictionary<DutyFlowNodeKind, NodeStrategy>
        {
            [DutyFlowNodeKind.PullAnchor] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecutePullAnchor(in ctx, n), ChainOnAdvance: true),
            [DutyFlowNodeKind.Interactable] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecuteInteractable(in ctx, n)),
            [DutyFlowNodeKind.BossArena] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecuteBossArena(in ctx, n)),
            [DutyFlowNodeKind.Shortcut] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecuteShortcut(in ctx, n)),
            [DutyFlowNodeKind.Transition] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecuteTransition(in ctx, n)),
            [DutyFlowNodeKind.Wait] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecuteWait(in ctx, n)),
            [DutyFlowNodeKind.Script] = new(static (DutyFlowEngine e, in DutyFlowContext ctx, DutyFlowNode n) => e.ExecuteScript(in ctx, n)),
        }.ToFrozenDictionary();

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
    private NodeRuntimeState _node = new();
    private float _lastCutscenePauseTickSec = float.NegativeInfinity;
    private float _healerWaitCooldownUntilSec = float.NegativeInfinity;
    private bool _emittedMoveRequestLastTick;
    private int _scriptSkipCount;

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
        InitializeRecoveryRoute(document, 0);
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
        _recoveringFromDeath = false;
        ResetRecoveryShortcutState();
        InitializeRecoveryRoute(_document, nodeIndex);
        _lastReachedAnchorPos = currentPlayerPos;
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
        var checkpoint = !isTerritoryChange && _document is not null && _document.DutyKey == document.DutyKey
            && (uint)LastReachedCheckpointNodeIndex < (uint)_document.Nodes.Count
            ? _document.Nodes[LastReachedCheckpointNodeIndex] : null;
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
        InitializeRecoveryRoute(document, nodeIndex, checkpoint, _checkpointPosition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        var node = document.Nodes[nodeIndex];
        if (ctx.IsDead || ctx.IsRevivePromptOpen)
        {
            BeginDeathRecovery();
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
        }
        else if (ctx.IsYesNoOpen)
        {
            _node.Interact.AwaitingYesNoConfirm = node.RequiresYesNo;
            CapturePreInteractTransitionOrigin(in ctx);
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
        }
        else if (ctx.InCombat)
        {
            if (node.Kind == DutyFlowNodeKind.BossArena)
            {
                _node.ArrivedAtNode = IsPlayerSafelyInsideBossArena(node, ctx.PlayerPosition);
                InspectBossArenaActors(in ctx, node, node.PrimaryBossDataId, out var bossAlive, out var bossInCombat, out var aliveBossDataId, out _, out _);
                if ((node.PrimaryBossDataId != 0u && bossAlive)
                    || (bossAlive && (bossInCombat || ctx.EncounterInBossBattle))
                    || (_node.ArrivedAtNode && ctx.EncounterInBossBattle))
                {
                    _node.Boss.Engaged = true;
                    if (node.PrimaryBossDataId == 0u && aliveBossDataId != 0u)
                        _node.Boss.ObservedDataId = aliveBossDataId;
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
            if (ctx.IsDead && !_recoveringFromDeath)
            {
                BeginDeathRecovery();
                ResetChestSearch(clearHistory: false);
            }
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
                    _node.SawBetweenAreasOnNode = true;
                if (!float.IsNegativeInfinity(_lastCutscenePauseTickSec))
                    ShiftTimers(MathF.Max(0f, ctx.NowSec - _lastCutscenePauseTickSec));
                _lastCutscenePauseTickSec = ctx.NowSec;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }
        else
        {
            _lastCutscenePauseTickSec = float.NegativeInfinity;
        }

        if (ctx.IsBetweenAreas || ctx.SawBetweenAreas)
            _node.SawBetweenAreasOnNode = true;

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
            if (!NodeStrategies.TryGetValue(node.Kind, out var strategy))
                return Fail(DutyFlowFailureReason.ValidationFailed, $"Unsupported node kind '{node.Kind}'.", abortDuty: false);

            var previousIndex = _nodeIndex;
            stepResult = strategy.Execute(this, in ctx, node);

            // Chain an arrived anchor into the next movement request without a one-frame stop.
            if (!strategy.ChainOnAdvance || previousIndex == _nodeIndex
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
            _node.LastNodePlayerPos = ctx.PlayerPosition;
            _node.HasLastNodePlayerPos = true;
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

        EnterRouteNode(nextIndex);
        SetState(DutyFlowState.RunningNode);
    }

    private void AdvanceToNextNode(DutyFlowNode currentNode, Vector3 currentPos, float nowSec, bool reached = true)
    {
        if (reached && IsRecoveryCheckpoint(currentNode))
        {
            LastReachedCheckpointNodeIndex = _nodeIndex;
            _checkpointPosition = currentPos;
        }
        ResetPerNodeState();
        _watchdog.Reset(currentPos, nowSec);
        if (_lastSuspendAutoTarget)
            ApplyCombatState(active: _lastCombatActive, suspendAutoTarget: false);

        if (_document is null)
        {
            SetState(DutyFlowState.Completed);
            return;
        }

        var nextIndex = ResolveNextIndex(currentNode, _nodeIndex);

        if (nextIndex >= _document.Nodes.Count)
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            SetState(DutyFlowState.Completed);
            return;
        }

        EnterRouteNode(nextIndex);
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
        ClearRecoveryRoute();
        _emittedMoveRequestLastTick = false;
        _defeatedBossDataIds.Clear();
        _completedNodeIds.Clear();
        ClearActiveScripts();
        _scriptSkipCount = 0;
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
            _node.Interact.AwaitingYesNoConfirm,
            _node.Interact.ActiveGameObjectId,
            combatAnchor);
    }

    private DutyFlowStepResult SkipOptionalNode(DutyFlowNode node, Vector3 currentPos, float nowSec, string reason)
    {
        var skippedIndex = _nodeIndex;
        _port.OnNodeSkipped(skippedIndex, node.Id, node.Kind, reason);
        _lastReachedAnchorPos = currentPos;
        AdvanceToNextNode(node, currentPos, nowSec, reached: false);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }
}

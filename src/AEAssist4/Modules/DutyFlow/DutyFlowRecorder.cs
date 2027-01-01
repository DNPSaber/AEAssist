using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;

namespace AEAssist4.DutyFlow;

/// <summary>实采录制器单次保存结果。</summary>
public readonly record struct DutyFlowRecordSaveResult(
    bool Succeeded,
    string FilePath,
    string ErrorMessage,
    IReadOnlyList<DutyFlowValidationIssue> ValidationIssues);

/// <summary>
/// 游戏内副本流程实采录制器（默认关闭零开销）。
/// 按位移/高差自动采样 3D 路点，记录交互物件、跨区/瞬移捷径、首领交战与击杀，并支持校验后原子落盘 <c>*.flow.json</c>；
/// 同时保留原始录制样本与事件，供离线工具重新生成草稿。
/// </summary>
[Service]
public sealed class DutyFlowRecorder
{
    private readonly IClock _clock;

    /// <summary>自动采样直行段最大水平间距（yalms）。</summary>
    public const float AutoSampleHorizontalYalms = 42f;

    /// <summary>自动采样最小高度差（yalms，保护斜坡/楼梯地形高度）。</summary>
    public const float AutoSampleVerticalYalms = 3f;

    /// <summary>实时节点判定方向转折点的最小水平转向角（度）。</summary>
    public const float AutoSampleTurnAngleDegrees = 25f;

    /// <summary>实时节点建立直线段朝向所需的最小位移（yalms）。</summary>
    public const float AutoSampleTurnMinLegYalms = 4f;

    /// <summary>实时节点确认拐弯所需的拐后位移（yalms，抑制小幅抖动）。</summary>
    public const float AutoSampleTurnConfirmYalms = 2.5f;

    /// <summary>实时节点允许偏离直行射线的最大横向偏移（yalms，兼顾缓弯）。</summary>
    public const float AutoSampleLateralDeviationYalms = 3f;

    /// <summary>实时节点判定坡度变化的最小三维夹角（度）。</summary>
    public const float AutoSampleSlopeChangeDegrees = 18f;

    /// <summary>实时节点判定坡度变化的最小高度差（yalms）。</summary>
    public const float AutoSampleSlopeMinDeltaY = 1.0f;

    /// <summary>原始录制采样在直行段的最大水平间距（yalms；严格小于瞬移检测阈值，避免误判为跳点）。</summary>
    public const float RawStraightSampleYalms = 10f;

    /// <summary>原始录制采样的高度变化保护阈值（yalms）。</summary>
    public const float RawVerticalSampleYalms = 2.5f;

    /// <summary>原始录制采样判定方向转折点的最小水平转向角（度）。</summary>
    public const float RawTurnAngleDegrees = 20f;

    /// <summary>原始录制采样建立直线段朝向所需的最小位移（yalms）。</summary>
    public const float RawTurnMinLegYalms = 2.5f;

    /// <summary>原始录制采样确认拐弯所需的拐后位移（yalms）。</summary>
    public const float RawTurnConfirmYalms = 1.8f;

    /// <summary>原始录制采样允许偏离直行射线的最大横向偏移（yalms）。</summary>
    public const float RawLateralDeviationYalms = 1.8f;

    /// <summary>原始录制采样判定坡度变化的最小三维夹角（度）。</summary>
    public const float RawSlopeChangeDegrees = 15f;

    /// <summary>原始录制采样判定坡度变化的最小高度差（yalms）。</summary>
    public const float RawSlopeMinDeltaY = 0.8f;

    /// <summary>单帧位移超过该阈值视为瞬移/捷径（yalms）。</summary>
    public const float TeleportDetectYalms = 12f;

    private const float AutoSampleAlignBandYalms = 0.75f;
    private const float RawAlignBandYalms = 0.5f;
    private const float AlignStepAngleDegrees = 15f;
    private const float VerticalAlignToleranceYalms = 0.4f;
    private const float BreakFlushMinYalms = 3f;
    private const float RecoveryReanchorMinYalms = 3f;

    private static readonly float AutoSampleTurnCosThreshold = MathF.Cos(AutoSampleTurnAngleDegrees * (MathF.PI / 180f));
    private static readonly float AutoSampleSlopeCosThreshold = MathF.Cos(AutoSampleSlopeChangeDegrees * (MathF.PI / 180f));
    private static readonly float RawTurnCosThreshold = MathF.Cos(RawTurnAngleDegrees * (MathF.PI / 180f));
    private static readonly float RawSlopeCosThreshold = MathF.Cos(RawSlopeChangeDegrees * (MathF.PI / 180f));
    private static readonly float AlignStepCosThreshold = MathF.Cos(AlignStepAngleDegrees * (MathF.PI / 180f));

    private struct TurnPointTracker
    {
        public bool HasAnchor;
        public Vector3 AnchorPos;
        public bool HasHeading;
        public Vector2 HeadingXZ;
        public Vector3 Heading3D;
        public Vector3 CornerPos;
        public long CornerElapsedMs;
        public bool HasCorner;

        public void Reset(Vector3 anchorPos, long elapsedMs)
        {
            HasAnchor = true;
            AnchorPos = anchorPos;
            HasHeading = false;
            HeadingXZ = Vector2.Zero;
            Heading3D = Vector3.Zero;
            CornerPos = anchorPos;
            CornerElapsedMs = elapsedMs;
            HasCorner = false;
        }

        public void RebaseKeepingHeading(Vector3 newAnchorPos, long elapsedMs)
        {
            HasAnchor = true;
            AnchorPos = newAnchorPos;
            CornerPos = newAnchorPos;
            CornerElapsedMs = elapsedMs;
            HasCorner = true;
        }

        public void Clear()
        {
            HasAnchor = false;
            HasHeading = false;
            HasCorner = false;
            AnchorPos = Vector3.Zero;
            HeadingXZ = Vector2.Zero;
            Heading3D = Vector3.Zero;
            CornerPos = Vector3.Zero;
            CornerElapsedMs = 0;
        }
    }

    private readonly List<DutyFlowNode> _nodes = [];
    private readonly HashSet<uint> _recordedBosses = [];
    private readonly List<DutyFlowRecordingSample> _recordingSamples = [];
    private readonly List<DutyFlowRecordingEvent> _recordingEvents = [];

    private bool _isRecording;
    private uint _territoryId;
    private uint _contentFinderConditionId;
    private string _dutyKey = string.Empty;
    private string _displayName = string.Empty;
    private byte _minLevel = 1;
    private bool _hasPrevPos;
    private Vector3 _prevPos;
    private uint _prevTerritoryId;
    private bool _prevInCombat;
    private bool _prevControlSuspended;
    private bool _sawBetweenAreasDuringSuspension;
    private bool _hasLastActivePos;
    private Vector3 _lastActivePos;
    private uint _lastActiveTerritoryId;
    private long _lastActiveElapsedMs;
    private Vector3 _lastSamplePos;
    private bool _hasLastSample;
    private TurnPointTracker _liveTracker;
    private TurnPointTracker _rawTracker;
    private ulong _lastLoggedInteractObjId;
    private uint _activeBossDataId;
    private Vector3 _activeBossPos;
    private bool _bossActive;
    private bool _waitingForTeleportLanding;
    private Vector3 _teleportOriginPos;
    private int _pendingTransitionNodeIndex = -1;
    // 等待落地回填 Destination 的原始事件（仅交互/手动标记的捷径与转场）。
    private DutyFlowRecordingEvent? _pendingTransitionEvent;
    // 最近一次交互节点及其原始事件，用于晚到的 YesNo 回写。
    private DutyFlowNode? _lastInteractionNode;
    private DutyFlowRecordingEvent? _lastInteractionEvent;
    private long _lastInteractionElapsedMs;
    private string _lastStatusMessage = string.Empty;
    private int _nodeSeq;
    private long _recordingStartedAtMs;
    private Vector3 _lastRawSamplePosition;
    private uint _lastRawSampleTerritoryId;
    private bool _lastRawSampleInCombat;
    private bool _lastRawSampleControlSuspended;
    private bool _hasLastRawSample;

    private const long YesNoBackfillWindowMs = 10_000;

    public DutyFlowRecorder(IClock clock)
    {
        _clock = clock;
    }

    /// <summary>当前是否正在录制。</summary>
    public bool IsRecording => _isRecording;

    /// <summary>当前录制目标 TerritoryId。</summary>
    public uint RecordedTerritoryId => _territoryId;

    /// <summary>当前录制目标规范副本键（未指定时回退 <c>duty_&lt;territoryId&gt;</c>）。</summary>
    public string RecordedDutyKey => string.IsNullOrWhiteSpace(_dutyKey)
        ? (_territoryId != 0u ? $"duty_{_territoryId}" : string.Empty)
        : _dutyKey;

    /// <summary>当前已采样的节点数量。</summary>
    public int NodeCount => _nodes.Count;

    /// <summary>当前录制草稿的只读节点列表。</summary>
    public IReadOnlyList<DutyFlowNode> Nodes => _nodes;

    /// <summary>最近一次操作状态说明。</summary>
    public string LastStatusMessage => _lastStatusMessage;

    /// <summary>开始录制指定副本。</summary>
    public void Start(uint territoryId, uint conditionId, string? dutyKey, string? displayName, byte minLevel, Vector3 initialPos)
    {
        _nodes.Clear();
        _recordedBosses.Clear();
        _isRecording = true;
        _territoryId = territoryId;
        _contentFinderConditionId = conditionId;
        _dutyKey = string.IsNullOrWhiteSpace(dutyKey) ? $"duty_{territoryId}" : dutyKey.Trim();
        _displayName = string.IsNullOrWhiteSpace(displayName) ? _dutyKey : displayName.Trim();
        _minLevel = Math.Clamp(minLevel, (byte)1, (byte)100);
        _hasPrevPos = IsFinite(initialPos);
        _prevPos = initialPos;
        _prevTerritoryId = territoryId;
        _prevInCombat = false;
        _prevControlSuspended = false;
        _sawBetweenAreasDuringSuspension = false;
        _hasLastActivePos = false;
        _lastActivePos = Vector3.Zero;
        _lastActiveTerritoryId = territoryId;
        _lastActiveElapsedMs = 0;
        _hasLastSample = false;
        _liveTracker.Clear();
        _rawTracker.Clear();
        _lastLoggedInteractObjId = 0UL;
        _activeBossDataId = 0u;
        _activeBossPos = Vector3.Zero;
        _bossActive = false;
        _waitingForTeleportLanding = false;
        _teleportOriginPos = Vector3.Zero;
        _pendingTransitionNodeIndex = -1;
        _pendingTransitionEvent = null;
        _lastInteractionNode = null;
        _lastInteractionEvent = null;
        _lastInteractionElapsedMs = 0;
        _nodeSeq = 0;
        _lastStatusMessage = string.Empty;
        _recordingStartedAtMs = _clock.ElapsedMs;
        _recordingSamples.Clear();
        _recordingEvents.Clear();
        _lastRawSampleControlSuspended = false;
        _hasLastRawSample = false;

        if (_hasPrevPos)
        {
            AddPullAnchor(initialPos, "start");
            RecordRawSample(initialPos, territoryId, inCombat: false, isControlSuspended: false, elapsedMs: 0, force: true);
            _hasLastActivePos = true;
            _lastActivePos = initialPos;
            _lastActiveTerritoryId = territoryId;
            _lastActiveElapsedMs = 0;
        }
    }

    /// <summary>停止录制（保留当前草稿供校验或保存）。</summary>
    public void Stop()
    {
        RecordFinalRawSample();
        _isRecording = false;
        _bossActive = false;
        _waitingForTeleportLanding = false;
        _pendingTransitionNodeIndex = -1;
        _pendingTransitionEvent = null;
        _lastInteractionNode = null;
        _lastInteractionEvent = null;
        _lastInteractionElapsedMs = 0;
        _prevControlSuspended = false;
        _sawBetweenAreasDuringSuspension = false;
        _liveTracker.Clear();
        _rawTracker.Clear();
    }

    /// <summary>清空草稿并停止录制。</summary>
    public void Clear()
    {
        Stop();
        _nodes.Clear();
        _recordedBosses.Clear();
        _territoryId = 0u;
        _contentFinderConditionId = 0u;
        _dutyKey = string.Empty;
        _displayName = string.Empty;
        _hasPrevPos = false;
        _hasLastActivePos = false;
        _hasLastSample = false;
        _lastLoggedInteractObjId = 0UL;
        _nodeSeq = 0;
        _lastStatusMessage = string.Empty;
        _recordingSamples.Clear();
        _recordingEvents.Clear();
        _hasLastRawSample = false;
    }

    /// <summary>手动在当前位置插入指定类型的标记节点。</summary>
    public void MarkManualNode(DutyFlowNodeKind kind, Vector3 playerPos, uint dataId = 0u, bool requiresYesNo = false, string? label = null)
    {
        if (!_isRecording || !IsFinite(playerPos))
            return;

        var rawEvent = new DutyFlowRecordingEvent
        {
            ElapsedMs = CurrentElapsedMs(),
            Kind = DutyFlowRecordingEventKind.ManualMark,
            Position = DutyFlowVector3.FromVector3(playerPos),
            NodeKind = kind,
            DataId = dataId,
            RequiresYesNo = requiresYesNo,
            Label = label,
            TerritoryId = CurrentTerritoryId(),
            InteractableKind = kind == DutyFlowNodeKind.Interactable ? DutyInteractableKind.Generic : null,
        };
        RecordRawEvent(rawEvent);

        switch (kind)
        {
            case DutyFlowNodeKind.Interactable:
                AddInteractNode(playerPos, dataId, DutyInteractableKind.Generic, requiresYesNo, label);
                TrackInteraction(_nodes[^1], rawEvent);
                break;
            case DutyFlowNodeKind.BossArena:
                AddBossNode(playerPos, dataId, label);
                break;
            case DutyFlowNodeKind.Shortcut:
                TrackInteraction(_nodes[AddTransitionNode(DutyFlowNodeKind.Shortcut, playerPos, dataId, requiresYesNo, label)], rawEvent);
                _pendingTransitionEvent = rawEvent;
                break;
            case DutyFlowNodeKind.Transition:
                AddTransitionNode(DutyFlowNodeKind.Transition, playerPos, dataId, requiresYesNo, label);
                _pendingTransitionEvent = rawEvent;
                break;
            case DutyFlowNodeKind.Wait:
                AppendNode(new DutyFlowNode
                {
                    Id = NextId("wait"),
                    Kind = DutyFlowNodeKind.Wait,
                    Label = label,
                    Position = DutyFlowVector3.FromVector3(playerPos),
                    WaitCondition = DutyFlowWaitCondition.OutOfCombat,
                    WaitTimeoutSec = 10f
                });
                break;
            default:
                AddPullAnchor(playerPos, label);
                break;
        }
    }

    /// <summary>记录一次宿主真实触发的交互物件。</summary>
    public void RecordInteraction(ulong gameObjectId, uint dataId, DutyInteractableKind kind, Vector3 position, bool requiresYesNo)
    {
        if (!_isRecording || gameObjectId == 0UL || gameObjectId == _lastLoggedInteractObjId || !IsFinite(position))
            return;

        _lastLoggedInteractObjId = gameObjectId;
        var rawEvent = new DutyFlowRecordingEvent
        {
            ElapsedMs = CurrentElapsedMs(),
            Kind = DutyFlowRecordingEventKind.InteractObject,
            Position = DutyFlowVector3.FromVector3(position),
            DataId = dataId,
            InteractableKind = kind,
            RequiresYesNo = requiresYesNo,
            TerritoryId = CurrentTerritoryId(),
        };
        RecordRawEvent(rawEvent);
        if (kind == DutyInteractableKind.Shortcut)
        {
            var idx = AddTransitionNode(DutyFlowNodeKind.Shortcut, position, dataId, requiresYesNo, label: null);
            _pendingTransitionEvent = rawEvent;
            TrackInteraction(_nodes[idx], rawEvent);
        }
        else
        {
            AddInteractNode(position, dataId, kind, requiresYesNo, label: null);
            TrackInteraction(_nodes[^1], rawEvent);
        }
    }

    /// <summary>逐帧被动采样（未开启录制时首句直接返回，零开销）。</summary>
    public void UpdateFrame(in DutyFlowWorldState world, ReadOnlySpan<DutyFlowActor> nearbyActors, bool isYesNoOpen)
    {
        if (!_isRecording || !IsFinite(world.PlayerPosition))
            return;

        var pos = world.PlayerPosition;
        var nowMs = CurrentElapsedMs();
        if (_territoryId == 0u && world.TerritoryId != 0u)
            _territoryId = world.TerritoryId;

        // 若刚采样到交互节点且随后弹出 YesNo 确认框，回填 RequiresYesNo（即使期间短暂进入占用态也能回写）。
        if (isYesNoOpen
            && _nodes.Count > 0
            && _lastInteractionNode is { } lastInteractionNode
            && _lastInteractionEvent is { } interactionEvent
            && ReferenceEquals(_nodes[^1], lastInteractionNode)
            && nowMs - _lastInteractionElapsedMs <= YesNoBackfillWindowMs)
        {
            lastInteractionNode.RequiresYesNo = true;
            interactionEvent.RequiresYesNo = true;
        }

        var isControlSuspended = world.IsPlayerControlSuspended || world.IsBetweenAreas || world.IsDead;

        // 1. 主角被外部控制、过场/剧情占用、死亡或跨区读图期间：暂停移动路径点与原始位姿采集。
        if (isControlSuspended)
        {
            if (!_prevControlSuspended)
            {
                if (!_prevInCombat)
                    FlushActiveRouteBeforeBreak();

                var breakPos = _hasLastActivePos ? _lastActivePos : pos;
                var breakTerritory = _hasLastActivePos && _lastActiveTerritoryId != 0u
                    ? _lastActiveTerritoryId
                    : (world.TerritoryId != 0u ? world.TerritoryId : _territoryId);
                RecordRawSample(breakPos, breakTerritory, world.InCombat, isControlSuspended: true, nowMs, force: true);
                _liveTracker.Clear();
                _rawTracker.Clear();
                _sawBetweenAreasDuringSuspension = world.IsBetweenAreas;
            }
            else
            {
                _sawBetweenAreasDuringSuspension |= world.IsBetweenAreas;
            }

            if (!world.IsBetweenAreas)
                TrackBossLifecycle(in world, nearbyActors);

            _prevControlSuspended = true;
            _prevInCombat = world.InCombat;
            return;
        }

        // 2. 刚刚从被控/过场/过图态恢复控制：妥善衔接，不把被控位移误判为正常直连或异常跳点。
        if (_prevControlSuspended)
        {
            var sawBetweenAreas = _sawBetweenAreasDuringSuspension;
            _prevControlSuspended = false;
            _sawBetweenAreasDuringSuspension = false;

            var originTerr = _hasLastActivePos ? _lastActiveTerritoryId : _prevTerritoryId;
            var originPos = _hasLastActivePos ? _lastActivePos : _prevPos;
            var territoryChanged = originTerr != 0u && world.TerritoryId != 0u && world.TerritoryId != originTerr;

            if (_waitingForTeleportLanding
                && (Vector3.Distance(pos, _teleportOriginPos) >= TeleportDetectYalms || territoryChanged))
            {
                CompletePendingTeleportLanding(pos, world.TerritoryId, world.InCombat, nowMs);
                TrackBossLifecycle(in world, nearbyActors);
                return;
            }

            if (!world.InCombat
                && _hasLastActivePos
                && (territoryChanged || (sawBetweenAreas && Vector3.Distance(pos, originPos) >= TeleportDetectYalms)))
            {
                EmitAutomaticTransition(originPos, originTerr, pos, world.TerritoryId, isYesNoOpen, nowMs);
                TrackBossLifecycle(in world, nearbyActors);
                return;
            }

            if (world.InCombat)
            {
                RecordRawSample(pos, world.TerritoryId, inCombat: true, isControlSuspended: false, nowMs, force: true);
                TrackBossLifecycle(in world, nearbyActors);
                _liveTracker.Clear();
                _rawTracker.Clear();
                _prevTerritoryId = world.TerritoryId;
                _prevInCombat = true;
                return;
            }

            TrackBossLifecycle(in world, nearbyActors);
            ReanchorAfterBreak(pos, world.TerritoryId, nowMs, emitAnchorIfDisplaced: true);
            return;
        }

        // 3. 战斗中（InCombat）：排除战斗内走位、突进/击退跳点与路径点采集，仅保留首领生命周期监测与进战断点标记。
        if (world.InCombat)
        {
            if (!_prevInCombat)
            {
                FlushActiveRouteBeforeBreak();
                RecordRawSample(pos, world.TerritoryId, inCombat: true, isControlSuspended: false, nowMs, force: true);
                _liveTracker.Clear();
                _rawTracker.Clear();
            }
            else if (_prevTerritoryId != 0u && world.TerritoryId != 0u && world.TerritoryId != _prevTerritoryId)
            {
                RecordRawSample(pos, world.TerritoryId, inCombat: true, isControlSuspended: false, nowMs, force: true);
            }

            TrackBossLifecycle(in world, nearbyActors);
            _prevInCombat = true;
            _prevTerritoryId = world.TerritoryId;
            return;
        }

        // 4. 刚脱战首帧：先结算首领击杀，再以当前位置重新锚定，避免战斗内位移触发异常跳点或拉直连线。
        if (_prevInCombat)
        {
            var prevNodeCount = _nodes.Count;
            TrackBossLifecycle(in world, nearbyActors);
            var bossNodeAdded = _nodes.Count > prevNodeCount;

            var originTerr = _hasLastActivePos ? _lastActiveTerritoryId : _prevTerritoryId;
            var originPos = _hasLastActivePos ? _lastActivePos : _prevPos;
            var territoryChanged = originTerr != 0u && world.TerritoryId != 0u && world.TerritoryId != originTerr;
            if (_hasLastActivePos && territoryChanged)
            {
                EmitAutomaticTransition(originPos, originTerr, pos, world.TerritoryId, isYesNoOpen, nowMs);
                return;
            }

            ReanchorAfterBreak(pos, world.TerritoryId, nowMs, emitAnchorIfDisplaced: !bossNodeAdded);
            return;
        }

        // 5. 正常脱战且主角自主可控状态：处理捷径/过图落地、自动转场检测与方向转折点优先采样。
        if (_waitingForTeleportLanding)
        {
            var landedDist = Vector3.Distance(pos, _teleportOriginPos);
            if (landedDist >= TeleportDetectYalms || (_prevTerritoryId != 0u && world.TerritoryId != 0u && world.TerritoryId != _prevTerritoryId))
            {
                CompletePendingTeleportLanding(pos, world.TerritoryId, inCombat: false, nowMs);
                TrackBossLifecycle(in world, nearbyActors);
                return;
            }
        }
        else if (_hasPrevPos)
        {
            var jumpDist = Vector3.Distance(pos, _prevPos);
            var territoryChanged = _prevTerritoryId != 0u && world.TerritoryId != 0u && world.TerritoryId != _prevTerritoryId;
            if (jumpDist >= TeleportDetectYalms || territoryChanged)
            {
                EmitAutomaticTransition(_prevPos, _prevTerritoryId, pos, world.TerritoryId, isYesNoOpen, nowMs);
                TrackBossLifecycle(in world, nearbyActors);
                return;
            }
        }

        TrackBossLifecycle(in world, nearbyActors);

        // 实时路径点：直行段按 42y 稀疏兜底，拐角/坡度变化精准保留转折点，高差 >= 3y 保护地形高度。
        EvaluateLiveNodeSampling(pos, nowMs);

        // 原始录制采样：直行段拉长至 10y（严格低于 12y 瞬移阈值），拐角/坡度变化精准落点，高差 >= 2.5y 保护斜坡楼梯。
        EvaluateRawSampleRecording(pos, world.TerritoryId, nowMs);

        _hasPrevPos = true;
        _prevPos = pos;
        _prevTerritoryId = world.TerritoryId;
        _prevInCombat = false;
        _hasLastActivePos = true;
        _lastActivePos = pos;
        _lastActiveTerritoryId = world.TerritoryId;
        _lastActiveElapsedMs = nowMs;
    }

    /// <summary>构建当前录制草稿对应的 <see cref="DutyFlowDocument"/>。</summary>
    public DutyFlowDocument BuildDocument(DutyEntryMode entryMode)
    {
        var nodesCopy = new List<DutyFlowNode>(_nodes.Count);
        for (var i = 0; i < _nodes.Count; i++)
            nodesCopy.Add(CloneNode(_nodes[i]));

        var document = new DutyFlowDocument
        {
            SchemaVersion = DutyFlowDocument.CurrentSchemaVersion,
            TerritoryId = _territoryId,
            ContentFinderConditionId = _contentFinderConditionId,
            DutyKey = string.IsNullOrWhiteSpace(_dutyKey) ? $"duty_{_territoryId}" : _dutyKey,
            DisplayName = string.IsNullOrWhiteSpace(_displayName) ? _dutyKey : _displayName,
            MinLevel = Math.Clamp((int)_minLevel, 1, 100),
            PartySize = 4,
            SupportsTrust = entryMode == DutyEntryMode.Trust,
            SupportsDutySupport = entryMode == DutyEntryMode.DutySupport,
            SupportsDutyFinder = true,
            Nodes = nodesCopy
        };
        DutyFlowNodeLabeler.ApplyAutoLabels(document, overwriteExisting: false);
        return document;
    }

    /// <summary>构建当前录制的原始样本与事件文档，供离线生成工具使用。</summary>
    public DutyFlowRecordingDocument BuildRecording(DutyEntryMode entryMode)
    {
        return new DutyFlowRecordingDocument
        {
            SchemaVersion = DutyFlowRecordingDocument.CurrentSchemaVersion,
            TerritoryId = _territoryId,
            ContentFinderConditionId = _contentFinderConditionId,
            DutyKey = string.IsNullOrWhiteSpace(_dutyKey) ? $"duty_{_territoryId}" : _dutyKey,
            DisplayName = string.IsNullOrWhiteSpace(_displayName) ? _dutyKey : _displayName,
            MinLevel = Math.Clamp((int)_minLevel, 1, 100),
            PartySize = 4,
            SupportsTrust = entryMode == DutyEntryMode.Trust,
            SupportsDutySupport = entryMode == DutyEntryMode.DutySupport,
            SupportsDutyFinder = true,
            RecorderVersion = "1",
            Samples = [.. _recordingSamples],
            Events = [.. _recordingEvents],
        };
    }

    /// <summary>执行 <see cref="DutyFlowValidator.Validate"/> 严格校验并原子落盘 <c>&lt;flowsDirectory&gt;/&lt;territoryId&gt;.flow.json</c>。</summary>
    public DutyFlowRecordSaveResult ValidateAndSave(string flowsDirectory, DutyEntryMode entryMode)
    {
        if (string.IsNullOrWhiteSpace(flowsDirectory))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Flows directory is empty.", []);

        if (_territoryId == 0u)
            return new DutyFlowRecordSaveResult(false, string.Empty, "TerritoryId is zero.", []);

        return ValidateAndSaveToPath(Path.Combine(flowsDirectory, $"{_territoryId}.flow.json"), entryMode);
    }

    /// <summary>执行 <see cref="DutyFlowValidator.Validate"/> 严格校验并原子落盘到指定完整路径（用于 Pack v2 <c>duties/&lt;dutyKey&gt;/flow.json</c>）。</summary>
    public DutyFlowRecordSaveResult ValidateAndSaveToPath(string targetPath, DutyEntryMode entryMode)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Target path is empty.", []);

        if (_territoryId == 0u)
            return new DutyFlowRecordSaveResult(false, string.Empty, "TerritoryId is zero.", []);

        var doc = BuildDocument(entryMode);
        var result = WriteValidatedDocument(targetPath, doc);
        _lastStatusMessage = result.Succeeded ? $"Saved {targetPath} ({doc.Nodes.Count} nodes)." : result.ErrorMessage;
        return result;
    }

    internal static DutyFlowRecordSaveResult WriteValidatedDocument(string targetPath, DutyFlowDocument doc, bool overwrite = true)
    {
        var validation = DutyFlowValidator.Validate(doc);
        if (!validation.IsValid)
        {
            var firstErr = "Validation failed.";
            for (var i = 0; i < validation.Issues.Count; i++)
            {
                if (validation.Issues[i].Severity == DutyFlowValidationSeverity.Error)
                {
                    firstErr = $"[{validation.Issues[i].Code}] {validation.Issues[i].NodeId}: {validation.Issues[i].Message}";
                    break;
                }
            }

            return new DutyFlowRecordSaveResult(false, targetPath, firstErr, validation.Issues);
        }

        var parentDir = Path.GetDirectoryName(targetPath);
        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (!string.IsNullOrWhiteSpace(parentDir))
                Directory.CreateDirectory(parentDir);
            var json = JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, targetPath, overwrite);
            return new DutyFlowRecordSaveResult(true, targetPath, string.Empty, validation.Issues);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteTempFile(tempPath);
            return new DutyFlowRecordSaveResult(false, targetPath, ex.Message, validation.Issues);
        }
    }

    /// <summary>原子落盘原始录制数据到 <c>&lt;flowsDirectory&gt;/&lt;territoryId&gt;.recording.json</c>。</summary>
    public DutyFlowRecordSaveResult ValidateAndSaveRecording(string flowsDirectory, DutyEntryMode entryMode)
    {
        if (string.IsNullOrWhiteSpace(flowsDirectory))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Flows directory is empty.", []);

        if (_territoryId == 0u)
            return new DutyFlowRecordSaveResult(false, string.Empty, "TerritoryId is zero.", []);

        return ValidateAndSaveRecordingToPath(Path.Combine(flowsDirectory, $"{_territoryId}.recording.json"), entryMode);
    }

    /// <summary>原子落盘原始录制数据到指定完整路径（用于 Pack v2 <c>duties/&lt;dutyKey&gt;/recording.json</c>）。</summary>
    public DutyFlowRecordSaveResult ValidateAndSaveRecordingToPath(string targetPath, DutyEntryMode entryMode)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Target path is empty.", []);

        if (_territoryId == 0u)
            return new DutyFlowRecordSaveResult(false, string.Empty, "TerritoryId is zero.", []);

        if (_recordingSamples.Count == 0)
            return new DutyFlowRecordSaveResult(false, string.Empty, "No recorded samples.", []);

        RecordFinalRawSample();
        var parentDir = Path.GetDirectoryName(targetPath);
        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (!string.IsNullOrWhiteSpace(parentDir))
                Directory.CreateDirectory(parentDir);
            var json = JsonSerializer.Serialize(BuildRecording(entryMode), DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, targetPath, overwrite: true);
            _lastStatusMessage = $"Saved {targetPath} ({_recordingSamples.Count} samples, {_recordingEvents.Count} events).";
            return new DutyFlowRecordSaveResult(true, targetPath, string.Empty, []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteTempFile(tempPath);
            _lastStatusMessage = ex.Message;
            return new DutyFlowRecordSaveResult(false, targetPath, ex.Message, []);
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore temp cleanup failures.
        }
    }

    private long CurrentElapsedMs() => _clock.ElapsedMs - _recordingStartedAtMs;

    private uint CurrentTerritoryId() => _prevTerritoryId != 0u ? _prevTerritoryId : _territoryId;

    private void RecordRawEvent(DutyFlowRecordingEvent recordingEvent)
    {
        if (_isRecording)
            _recordingEvents.Add(recordingEvent);
    }

    private void TrackInteraction(DutyFlowNode node, DutyFlowRecordingEvent rawEvent)
    {
        _lastInteractionNode = node;
        _lastInteractionEvent = rawEvent;
        _lastInteractionElapsedMs = CurrentElapsedMs();
    }

    /// <summary>录制结束或保存前补一条最终非战斗可控采样，避免节流丢失终点；绝不补采战斗中或被控中位姿。</summary>
    private void RecordFinalRawSample()
    {
        if (!_isRecording || !_hasLastActivePos || _prevInCombat || _prevControlSuspended)
            return;

        if (_rawTracker.HasCorner && Vector3.Distance(_rawTracker.CornerPos, _lastActivePos) >= 1f)
            RecordRawSample(_rawTracker.CornerPos, _lastActiveTerritoryId, inCombat: false, isControlSuspended: false, _rawTracker.CornerElapsedMs, force: true);

        RecordRawSample(_lastActivePos, _lastActiveTerritoryId, inCombat: false, isControlSuspended: false, _lastActiveElapsedMs, force: true);
    }

    /// <summary>在进入战斗或被外部控制前，把最后一段脱战可控移动的尾端落盘，避免丢失进战/被控前的拐点或拉怪点。</summary>
    private void FlushActiveRouteBeforeBreak()
    {
        if (!_hasLastActivePos)
            return;

        if (_liveTracker.HasCorner
            && _hasLastSample
            && HorizontalDistance(_liveTracker.CornerPos, _lastSamplePos) >= BreakFlushMinYalms
            && HorizontalDistance(_liveTracker.CornerPos, _lastActivePos) >= BreakFlushMinYalms)
        {
            AddPullAnchor(_liveTracker.CornerPos, label: null);
        }

        if (!_hasLastSample
            || HorizontalDistance(_lastActivePos, _lastSamplePos) >= BreakFlushMinYalms
            || MathF.Abs(_lastActivePos.Y - _lastSamplePos.Y) >= AutoSampleVerticalYalms)
        {
            AddPullAnchor(_lastActivePos, label: null);
        }

        if (_rawTracker.HasCorner && Vector3.Distance(_rawTracker.CornerPos, _lastActivePos) >= 1f)
            RecordRawSample(_rawTracker.CornerPos, _lastActiveTerritoryId, inCombat: false, isControlSuspended: false, _rawTracker.CornerElapsedMs, force: true);

        RecordRawSample(_lastActivePos, _lastActiveTerritoryId, inCombat: false, isControlSuspended: false, _lastActiveElapsedMs, force: true);
    }

    private void ReanchorAfterBreak(Vector3 pos, uint territoryId, long nowMs, bool emitAnchorIfDisplaced)
    {
        if (emitAnchorIfDisplaced
            && (!_hasLastSample
                || HorizontalDistance(pos, _lastSamplePos) >= RecoveryReanchorMinYalms
                || MathF.Abs(pos.Y - _lastSamplePos.Y) >= AutoSampleVerticalYalms))
        {
            AddPullAnchor(pos, label: null);
        }
        else
        {
            _liveTracker.Reset(pos, nowMs);
        }

        RecordRawSample(pos, territoryId, inCombat: false, isControlSuspended: false, nowMs, force: true);

        _hasPrevPos = true;
        _prevPos = pos;
        _prevTerritoryId = territoryId;
        _prevInCombat = false;
        _hasLastActivePos = true;
        _lastActivePos = pos;
        _lastActiveTerritoryId = territoryId;
        _lastActiveElapsedMs = nowMs;
    }

    private void CompletePendingTeleportLanding(Vector3 pos, uint territoryId, bool inCombat, long nowMs)
    {
        if ((uint)_pendingTransitionNodeIndex < (uint)_nodes.Count)
            _nodes[_pendingTransitionNodeIndex].ExpectedDestination = DutyFlowVector3.FromVector3(pos);
        if (_pendingTransitionEvent is { } pendingEvent)
        {
            pendingEvent.Destination = DutyFlowVector3.FromVector3(pos);
            pendingEvent.DestinationTerritoryId = territoryId;
        }

        _waitingForTeleportLanding = false;
        _pendingTransitionNodeIndex = -1;
        _pendingTransitionEvent = null;

        if (!inCombat)
        {
            AddPullAnchor(pos, "landing");
            RecordRawSample(pos, territoryId, inCombat: false, isControlSuspended: false, nowMs, force: true);
            _hasLastActivePos = true;
            _lastActivePos = pos;
            _lastActiveTerritoryId = territoryId;
            _lastActiveElapsedMs = nowMs;
        }
        else
        {
            RecordRawSample(pos, territoryId, inCombat: true, isControlSuspended: false, nowMs, force: true);
            _liveTracker.Clear();
            _rawTracker.Clear();
        }

        _hasPrevPos = true;
        _prevPos = pos;
        _prevTerritoryId = territoryId;
        _prevInCombat = inCombat;
    }

    private void EmitAutomaticTransition(Vector3 originPos, uint originTerritoryId, Vector3 destPos, uint destTerritoryId, bool isYesNoOpen, long nowMs)
    {
        var territoryChanged = originTerritoryId != 0u && destTerritoryId != 0u && destTerritoryId != originTerritoryId;
        var kind = territoryChanged ? DutyFlowNodeKind.Transition : DutyFlowNodeKind.Shortcut;
        var idx = AddTransitionNode(
            kind,
            originPos,
            dataId: 0u,
            requiresYesNo: isYesNoOpen,
            label: territoryChanged ? "area-warp" : "teleport");
        _nodes[idx].ExpectedDestination = DutyFlowVector3.FromVector3(destPos);
        // 自动检测到的跳转已知落点，无需再等待落地（否则下一帧会覆盖落点并重复加 landing）。
        _waitingForTeleportLanding = false;
        _pendingTransitionNodeIndex = -1;
        AddPullAnchor(destPos, "landing");
        RecordRawEvent(new DutyFlowRecordingEvent
        {
            ElapsedMs = nowMs,
            Kind = DutyFlowRecordingEventKind.Transition,
            Position = DutyFlowVector3.FromVector3(originPos),
            Destination = DutyFlowVector3.FromVector3(destPos),
            NodeKind = kind,
            RequiresYesNo = isYesNoOpen,
            TerritoryId = originTerritoryId,
            DestinationTerritoryId = destTerritoryId,
        });
        RecordRawSample(destPos, destTerritoryId, inCombat: false, isControlSuspended: false, nowMs, force: true);

        _hasPrevPos = true;
        _prevPos = destPos;
        _prevTerritoryId = destTerritoryId;
        _prevInCombat = false;
        _hasLastActivePos = true;
        _lastActivePos = destPos;
        _lastActiveTerritoryId = destTerritoryId;
        _lastActiveElapsedMs = nowMs;
    }

    private void EvaluateLiveNodeSampling(Vector3 pos, long nowMs)
    {
        if (!_hasLastSample)
        {
            AddPullAnchor(pos, label: null);
            return;
        }

        for (var pass = 0; pass < 2; pass++)
        {
            if (!TryEvaluateTurnPoint(
                    ref _liveTracker,
                    pos,
                    nowMs,
                    AutoSampleHorizontalYalms,
                    AutoSampleVerticalYalms,
                    AutoSampleTurnMinLegYalms,
                    AutoSampleTurnConfirmYalms,
                    AutoSampleTurnCosThreshold,
                    AutoSampleLateralDeviationYalms,
                    AutoSampleAlignBandYalms,
                    AutoSampleSlopeCosThreshold,
                    AutoSampleSlopeMinDeltaY,
                    out var emitPos,
                    out _,
                    out var emittedCorner))
            {
                break;
            }

            AddPullAnchor(emitPos, label: null, resetTracker: false);
            if (!emittedCorner)
                break;
        }
    }

    private void EvaluateRawSampleRecording(Vector3 pos, uint territoryId, long nowMs)
    {
        if (!_hasLastRawSample || _lastRawSampleInCombat || _lastRawSampleControlSuspended || territoryId != _lastRawSampleTerritoryId)
        {
            RecordRawSample(pos, territoryId, inCombat: false, isControlSuspended: false, nowMs, force: true);
            return;
        }

        for (var pass = 0; pass < 2; pass++)
        {
            if (!TryEvaluateTurnPoint(
                    ref _rawTracker,
                    pos,
                    nowMs,
                    RawStraightSampleYalms,
                    RawVerticalSampleYalms,
                    RawTurnMinLegYalms,
                    RawTurnConfirmYalms,
                    RawTurnCosThreshold,
                    RawLateralDeviationYalms,
                    RawAlignBandYalms,
                    RawSlopeCosThreshold,
                    RawSlopeMinDeltaY,
                    out var emitPos,
                    out var emitMs,
                    out var emittedCorner))
            {
                break;
            }

            RecordRawSample(emitPos, territoryId, inCombat: false, isControlSuspended: false, emitMs, force: true, resetTracker: false);
            if (!emittedCorner)
                break;
        }
    }

    private static bool TryEvaluateTurnPoint(
        ref TurnPointTracker tracker,
        Vector3 pos,
        long elapsedMs,
        float maxStraightHorizontalYalms,
        float maxVerticalYalms,
        float minLegYalms,
        float turnConfirmYalms,
        float turnCosThreshold,
        float lateralDeviationYalms,
        float alignBandYalms,
        float slopeCosThreshold,
        float slopeMinDeltaY,
        out Vector3 emitPos,
        out long emitElapsedMs,
        out bool emittedCorner)
    {
        if (!tracker.HasAnchor)
        {
            emitPos = pos;
            emitElapsedMs = elapsedMs;
            emittedCorner = false;
            tracker.Reset(pos, elapsedMs);
            return true;
        }

        var delta = pos - tracker.AnchorPos;
        var horizDist = MathF.Sqrt((delta.X * delta.X) + (delta.Z * delta.Z));
        var absDy = MathF.Abs(delta.Y);

        if (!tracker.HasHeading)
        {
            if (absDy >= maxVerticalYalms)
            {
                emitPos = pos;
                emitElapsedMs = elapsedMs;
                emittedCorner = false;
                tracker.Reset(pos, elapsedMs);
                return true;
            }

            if (horizDist >= minLegYalms)
            {
                tracker.HeadingXZ = new Vector2(delta.X / horizDist, delta.Z / horizDist);
                var len3 = delta.Length();
                tracker.Heading3D = len3 > 1e-4f ? delta / len3 : Vector3.Zero;
                tracker.HasHeading = true;
                tracker.CornerPos = pos;
                tracker.CornerElapsedMs = elapsedMs;
                tracker.HasCorner = true;

                if (horizDist >= maxStraightHorizontalYalms)
                {
                    emitPos = pos;
                    emitElapsedMs = elapsedMs;
                    emittedCorner = false;
                    tracker.RebaseKeepingHeading(pos, elapsedMs);
                    return true;
                }
            }

            emitPos = default;
            emitElapsedMs = 0;
            emittedCorner = false;
            return false;
        }

        var relXZ = new Vector2(pos.X - tracker.AnchorPos.X, pos.Z - tracker.AnchorPos.Z);
        var proj = Vector2.Dot(relXZ, tracker.HeadingXZ);
        var lateral = MathF.Abs((relXZ.X * tracker.HeadingXZ.Y) - (relXZ.Y * tracker.HeadingXZ.X));

        var cornerDelta = pos - tracker.CornerPos;
        var cornerHoriz = MathF.Sqrt((cornerDelta.X * cornerDelta.X) + (cornerDelta.Z * cornerDelta.Z));
        var cornerAbsDy = MathF.Abs(cornerDelta.Y);
        var cornerDist3 = cornerDelta.Length();

        var turnedHoriz = lateral >= lateralDeviationYalms;
        var stepDotXZ = 1f;
        if (cornerHoriz >= 0.5f)
        {
            var stepDirXZ = new Vector2(cornerDelta.X / cornerHoriz, cornerDelta.Z / cornerHoriz);
            stepDotXZ = Vector2.Dot(tracker.HeadingXZ, stepDirXZ);
            if (cornerHoriz >= turnConfirmYalms && stepDotXZ <= turnCosThreshold)
                turnedHoriz = true;
        }

        var turnedSlope = false;
        var hasVerticalProfile = cornerAbsDy >= slopeMinDeltaY
            || MathF.Abs(tracker.CornerPos.Y - tracker.AnchorPos.Y) >= slopeMinDeltaY
            || MathF.Abs(tracker.Heading3D.Y) >= 0.2f;
        if (cornerDist3 >= turnConfirmYalms && hasVerticalProfile && tracker.Heading3D != Vector3.Zero)
        {
            var stepDir3 = cornerDelta / cornerDist3;
            if (Vector3.Dot(tracker.Heading3D, stepDir3) <= slopeCosThreshold)
                turnedSlope = true;
        }

        if ((turnedHoriz || turnedSlope) && tracker.HasCorner)
        {
            emitPos = tracker.CornerPos;
            emitElapsedMs = tracker.CornerElapsedMs;
            emittedCorner = true;
            tracker.Reset(emitPos, emitElapsedMs);

            var postTurnDelta = pos - emitPos;
            var postTurnHoriz = MathF.Sqrt((postTurnDelta.X * postTurnDelta.X) + (postTurnDelta.Z * postTurnDelta.Z));
            if (postTurnHoriz >= minLegYalms)
            {
                tracker.HeadingXZ = new Vector2(postTurnDelta.X / postTurnHoriz, postTurnDelta.Z / postTurnHoriz);
                var len3 = postTurnDelta.Length();
                tracker.Heading3D = len3 > 1e-4f ? postTurnDelta / len3 : Vector3.Zero;
                tracker.HasHeading = true;
                tracker.CornerPos = pos;
                tracker.CornerElapsedMs = elapsedMs;
                tracker.HasCorner = true;
            }

            return true;
        }

        if (horizDist >= maxStraightHorizontalYalms || absDy >= maxVerticalYalms)
        {
            emitPos = pos;
            emitElapsedMs = elapsedMs;
            emittedCorner = false;
            tracker.RebaseKeepingHeading(pos, elapsedMs);
            return true;
        }

        var cornerRelXZ = new Vector2(tracker.CornerPos.X - tracker.AnchorPos.X, tracker.CornerPos.Z - tracker.AnchorPos.Z);
        var cornerProj = Vector2.Dot(cornerRelXZ, tracker.HeadingXZ);
        var horizHeadingLen = MathF.Sqrt((tracker.Heading3D.X * tracker.Heading3D.X) + (tracker.Heading3D.Z * tracker.Heading3D.Z));
        var expectedY = horizHeadingLen > 1e-4f
            ? tracker.AnchorPos.Y + (MathF.Max(0f, proj) * (tracker.Heading3D.Y / horizHeadingLen))
            : tracker.AnchorPos.Y;
        var verticalAligned = MathF.Abs(pos.Y - expectedY) <= VerticalAlignToleranceYalms;
        var stepAligned = cornerHoriz < 0.5f || stepDotXZ >= AlignStepCosThreshold;

        if (lateral <= alignBandYalms && proj >= cornerProj && stepAligned && verticalAligned)
        {
            tracker.CornerPos = pos;
            tracker.CornerElapsedMs = elapsedMs;
            tracker.HasCorner = true;
        }

        emitPos = default;
        emitElapsedMs = 0;
        emittedCorner = false;
        return false;
    }

    private void RecordRawSample(
        Vector3 position,
        uint territoryId,
        bool inCombat,
        bool isControlSuspended,
        long elapsedMs,
        bool force = false,
        bool resetTracker = true)
    {
        if (!_isRecording)
            return;

        var sameState = _hasLastRawSample
            && territoryId == _lastRawSampleTerritoryId
            && inCombat == _lastRawSampleInCombat
            && isControlSuspended == _lastRawSampleControlSuspended;
        if (sameState)
        {
            var moved = Vector3.Distance(position, _lastRawSamplePosition);
            // 同状态下位置完全相同的采样不重复追加（含强制补采）；状态变化时总会落采样。
            if (moved < 0.01f)
                return;
            if (!force && moved < RawStraightSampleYalms && MathF.Abs(position.Y - _lastRawSamplePosition.Y) < RawVerticalSampleYalms)
                return;
        }

        _recordingSamples.Add(new DutyFlowRecordingSample
        {
            ElapsedMs = elapsedMs,
            Position = DutyFlowVector3.FromVector3(position),
            TerritoryId = territoryId,
            InCombat = inCombat,
            IsControlSuspended = isControlSuspended,
        });
        _lastRawSamplePosition = position;
        _lastRawSampleTerritoryId = territoryId;
        _lastRawSampleInCombat = inCombat;
        _lastRawSampleControlSuspended = isControlSuspended;
        _hasLastRawSample = true;

        if (resetTracker && !inCombat && !isControlSuspended)
            _rawTracker.Reset(position, elapsedMs);
    }

    private void TrackBossLifecycle(in DutyFlowWorldState world, ReadOnlySpan<DutyFlowActor> nearbyActors)
    {
        if (!_bossActive && world.InCombat)
        {
            for (var i = 0; i < nearbyActors.Length; i++)
            {
                ref readonly var actor = ref nearbyActors[i];
                if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsBoss || actor.IsDead || !actor.InCombat || actor.DataId == 0u)
                    continue;
                if (_recordedBosses.Contains(actor.DataId))
                    continue;

                // 仅当目标靠近玩家（<= 28y）时暂存为候选；真正击杀或脱战时若仍满足唯一性再确认。
                if (HorizontalDistance(world.PlayerPosition, actor.Position) <= 28f)
                {
                    _activeBossDataId = actor.DataId;
                    _activeBossPos = world.PlayerPosition;
                    _bossActive = true;
                    RecordRawEvent(new DutyFlowRecordingEvent
                    {
                        ElapsedMs = CurrentElapsedMs(),
                        Kind = DutyFlowRecordingEventKind.BossEngaged,
                        Position = DutyFlowVector3.FromVector3(_activeBossPos),
                        DataId = _activeBossDataId,
                        TerritoryId = world.TerritoryId,
                    });
                    break;
                }
            }
        }
        else if (_bossActive && !world.InCombat)
        {
            // 若该 DataId 已死亡，确认为首领/关键目标并写入 BossArena。
            for (var i = 0; i < nearbyActors.Length; i++)
            {
                ref readonly var actor = ref nearbyActors[i];
                if (actor.DataId == _activeBossDataId && actor.IsDead && _recordedBosses.Add(_activeBossDataId))
                {
                    RecordRawEvent(new DutyFlowRecordingEvent
                    {
                        ElapsedMs = CurrentElapsedMs(),
                        Kind = DutyFlowRecordingEventKind.BossDefeated,
                        Position = DutyFlowVector3.FromVector3(_activeBossPos),
                        DataId = _activeBossDataId,
                        TerritoryId = world.TerritoryId,
                    });
                    AddBossNode(_activeBossPos, _activeBossDataId, $"boss-{_recordedBosses.Count}");
                    break;
                }
            }

            _bossActive = false;
            _activeBossDataId = 0u;
        }
    }

    private void AddPullAnchor(Vector3 position, string? label, bool resetTracker = true)
    {
        AppendNode(new DutyFlowNode
        {
            Id = NextId("pull"),
            Kind = DutyFlowNodeKind.PullAnchor,
            Label = label,
            Position = DutyFlowVector3.FromVector3(position),
            ToleranceYalms = 2.5f,
            ClearRadiusYalms = 18f
        });
        _lastSamplePos = position;
        _hasLastSample = true;
        if (resetTracker)
            _liveTracker.Reset(position, CurrentElapsedMs());
    }

    private void AddInteractNode(Vector3 position, uint dataId, DutyInteractableKind kind, bool requiresYesNo, string? label)
    {
        AppendNode(new DutyFlowNode
        {
            Id = NextId("interact"),
            Kind = DutyFlowNodeKind.Interactable,
            Label = label,
            Position = DutyFlowVector3.FromVector3(position),
            DataId = dataId,
            InteractableKind = kind,
            RequiresYesNo = requiresYesNo,
            ToleranceYalms = 2.5f
        });
        _lastSamplePos = position;
        _hasLastSample = true;
        _liveTracker.Reset(position, CurrentElapsedMs());
    }

    private void AddBossNode(Vector3 position, uint bossDataId, string? label)
    {
        AppendNode(new DutyFlowNode
        {
            Id = NextId("boss"),
            Kind = DutyFlowNodeKind.BossArena,
            Label = label,
            Position = DutyFlowVector3.FromVector3(position),
            PrimaryBossDataId = bossDataId,
            WaitForParty = true,
            ToleranceYalms = 3.0f
        });
        _lastSamplePos = position;
        _hasLastSample = true;
        _liveTracker.Reset(position, CurrentElapsedMs());
    }

    private int AddTransitionNode(DutyFlowNodeKind kind, Vector3 position, uint dataId, bool requiresYesNo, string? label)
    {
        var idx = _nodes.Count;
        AppendNode(new DutyFlowNode
        {
            Id = NextId(kind == DutyFlowNodeKind.Shortcut ? "shortcut" : "transition"),
            Kind = kind,
            Label = label,
            Position = DutyFlowVector3.FromVector3(position),
            DataId = dataId,
            RequiresYesNo = requiresYesNo,
            ToleranceYalms = 2.5f
        });
        _pendingTransitionNodeIndex = idx;
        _pendingTransitionEvent = null;
        _teleportOriginPos = position;
        _waitingForTeleportLanding = true;
        _lastSamplePos = position;
        _hasLastSample = true;
        _liveTracker.Reset(position, CurrentElapsedMs());
        return idx;
    }

    private void AppendNode(DutyFlowNode node) => _nodes.Add(node);

    private string NextId(string prefix)
    {
        _nodeSeq++;
        return $"{prefix}_{_nodeSeq:D2}";
    }

    private static DutyFlowNode CloneNode(DutyFlowNode source) => new()
    {
        Id = source.Id,
        Kind = source.Kind,
        Label = source.Label,
        Position = source.Position,
        ToleranceYalms = source.ToleranceYalms,
        NextNodeId = source.NextNodeId,
        IsCheckpoint = source.IsCheckpoint,
        Waypoints = [.. source.Waypoints],
        ClearRadiusYalms = source.ClearRadiusYalms,
        PullPolicy = source.PullPolicy,
        DataId = source.DataId,
        InteractableKind = source.InteractableKind,
        RequiresYesNo = source.RequiresYesNo,
        AllowInCombat = source.AllowInCombat,
        MaxInteractDistanceYalms = source.MaxInteractDistanceYalms,
        SearchRadiusYalms = source.SearchRadiusYalms,
        InteractTimeoutSec = source.InteractTimeoutSec,
        BossKey = source.BossKey,
        PrimaryBossDataId = source.PrimaryBossDataId,
        ArenaBounds = source.ArenaBounds is null ? null : new DutyFlowArenaBounds
        {
            Shape = source.ArenaBounds.Shape,
            Center = source.ArenaBounds.Center,
            Radius = source.ArenaBounds.Radius,
            HalfWidth = source.ArenaBounds.HalfWidth,
            HalfDepth = source.ArenaBounds.HalfDepth,
            RotationRad = source.ArenaBounds.RotationRad,
            Vertices = [.. source.ArenaBounds.Vertices]
        },
        WaitForParty = source.WaitForParty,
        PartyGatherDistanceYalms = source.PartyGatherDistanceYalms,
        ExpectedDestination = source.ExpectedDestination,
        TransitionMinDisplacementYalms = source.TransitionMinDisplacementYalms,
        TransitionTimeoutSec = source.TransitionTimeoutSec,
        UseReturnSpell = source.UseReturnSpell,
        WaitCondition = source.WaitCondition,
        WaitThreshold = source.WaitThreshold,
        WaitTimeoutSec = source.WaitTimeoutSec
    };

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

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

    /// <summary>自动采样最小水平位移（雅尔姆）。</summary>
    public const float AutoSampleHorizontalYalms = 42f;

    /// <summary>自动采样最小高度差（雅尔姆）。</summary>
    public const float AutoSampleVerticalYalms = 3f;

    /// <summary>单帧位移超过该阈值视为瞬移/捷径（雅尔姆）。</summary>
    public const float TeleportDetectYalms = 12f;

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
    private Vector3 _lastSamplePos;
    private bool _hasLastSample;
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
    private long _lastRawSampleElapsedMs;
    private Vector3 _lastRawSamplePosition;
    private uint _lastRawSampleTerritoryId;
    private bool _lastRawSampleInCombat;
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
        _hasLastSample = false;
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
        _lastRawSampleElapsedMs = 0;
        _hasLastRawSample = false;

        if (_hasPrevPos)
        {
            AddPullAnchor(initialPos, "start");
            RecordRawSample(initialPos, territoryId, inCombat: false);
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
        if (_territoryId == 0u && world.TerritoryId != 0u)
            _territoryId = world.TerritoryId;

        if (_waitingForTeleportLanding)
        {
            var landedDist = Vector3.Distance(pos, _teleportOriginPos);
            if (landedDist >= TeleportDetectYalms || world.TerritoryId != _prevTerritoryId)
            {
                if ((uint)_pendingTransitionNodeIndex < (uint)_nodes.Count)
                    _nodes[_pendingTransitionNodeIndex].ExpectedDestination = DutyFlowVector3.FromVector3(pos);
                if (_pendingTransitionEvent is { } pendingEvent)
                {
                    pendingEvent.Destination = DutyFlowVector3.FromVector3(pos);
                    pendingEvent.DestinationTerritoryId = world.TerritoryId;
                }

                _waitingForTeleportLanding = false;
                _pendingTransitionNodeIndex = -1;
                _pendingTransitionEvent = null;
                AddPullAnchor(pos, "landing");
            }
        }
        else if (_hasPrevPos)
        {
            var jumpDist = Vector3.Distance(pos, _prevPos);
            var territoryChanged = _prevTerritoryId != 0u && world.TerritoryId != 0u && world.TerritoryId != _prevTerritoryId;
            if (jumpDist >= TeleportDetectYalms || territoryChanged)
            {
                var idx = AddTransitionNode(
                    territoryChanged ? DutyFlowNodeKind.Transition : DutyFlowNodeKind.Shortcut,
                    _prevPos,
                    dataId: 0u,
                    requiresYesNo: isYesNoOpen,
                    label: territoryChanged ? "area-warp" : "teleport");
                _nodes[idx].ExpectedDestination = DutyFlowVector3.FromVector3(pos);
                // 自动检测到的跳转已知落点，无需再等待落地（否则下一帧会覆盖落点并重复加 landing）。
                _waitingForTeleportLanding = false;
                _pendingTransitionNodeIndex = -1;
                AddPullAnchor(pos, "landing");
                RecordRawEvent(new DutyFlowRecordingEvent
                {
                    ElapsedMs = CurrentElapsedMs(),
                    Kind = DutyFlowRecordingEventKind.Transition,
                    Position = DutyFlowVector3.FromVector3(_prevPos),
                    Destination = DutyFlowVector3.FromVector3(pos),
                    NodeKind = territoryChanged ? DutyFlowNodeKind.Transition : DutyFlowNodeKind.Shortcut,
                    RequiresYesNo = isYesNoOpen,
                    TerritoryId = _prevTerritoryId,
                    DestinationTerritoryId = world.TerritoryId,
                });
            }
        }

        // 若刚采样到交互节点且随后弹出 YesNo 确认框，回填 RequiresYesNo。
        if (isYesNoOpen
            && _nodes.Count > 0
            && _lastInteractionNode is { } lastInteractionNode
            && _lastInteractionEvent is { } interactionEvent
            && ReferenceEquals(_nodes[^1], lastInteractionNode)
            && CurrentElapsedMs() - _lastInteractionElapsedMs <= YesNoBackfillWindowMs)
        {
            lastInteractionNode.RequiresYesNo = true;
            interactionEvent.RequiresYesNo = true;
        }

        // 首领交战与击杀监测（选血量占比异常或非零 DataId 且处于战斗中的首个高优先级敌对目标）。
        TrackBossLifecycle(in world, nearbyActors);

        // 按水平位移 >= 42y 或高度差 >= 3y 自动采样路点。
        if (!_hasLastSample
            || HorizontalDistance(pos, _lastSamplePos) >= AutoSampleHorizontalYalms
            || MathF.Abs(pos.Y - _lastSamplePos.Y) >= AutoSampleVerticalYalms)
        {
            AddPullAnchor(pos, label: null);
        }

        RecordRawSample(pos, world.TerritoryId, world.InCombat);

        _hasPrevPos = true;
        _prevPos = pos;
        _prevTerritoryId = world.TerritoryId;
        _prevInCombat = world.InCombat;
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

        var doc = BuildDocument(entryMode);
        var validation = DutyFlowValidator.Validate(doc);
        var targetPath = Path.Combine(flowsDirectory, $"{_territoryId}.flow.json");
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

            _lastStatusMessage = firstErr;
            return new DutyFlowRecordSaveResult(false, targetPath, firstErr, validation.Issues);
        }

        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(flowsDirectory);
            var json = JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, targetPath, overwrite: true);
            _lastStatusMessage = $"Saved {targetPath} ({doc.Nodes.Count} nodes).";
            return new DutyFlowRecordSaveResult(true, targetPath, string.Empty, validation.Issues);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteTempFile(tempPath);
            _lastStatusMessage = ex.Message;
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

        if (_recordingSamples.Count == 0)
            return new DutyFlowRecordSaveResult(false, string.Empty, "No recorded samples.", []);

        RecordFinalRawSample();
        var targetPath = Path.Combine(flowsDirectory, $"{_territoryId}.recording.json");
        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(flowsDirectory);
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

    /// <summary>录制结束或保存前补一条最终采样，避免节流丢失终点。</summary>
    private void RecordFinalRawSample()
    {
        if (_isRecording && _hasPrevPos)
            RecordRawSample(_prevPos, _prevTerritoryId, _prevInCombat, force: true);
    }

    private void RecordRawSample(Vector3 position, uint territoryId, bool inCombat, bool force = false)
    {
        if (!_isRecording)
            return;

        var elapsedMs = CurrentElapsedMs();
        var sameState = _hasLastRawSample
            && territoryId == _lastRawSampleTerritoryId
            && inCombat == _lastRawSampleInCombat;
        if (sameState)
        {
            var moved = Vector3.Distance(position, _lastRawSamplePosition);
            // 同状态下位置完全相同的采样无论间隔多久都不重复追加（含强制补采）；状态变化时总会落采样。
            if (moved < 0.01f)
                return;
            if (!force && elapsedMs - _lastRawSampleElapsedMs < 1000 && moved < 2f)
                return;
        }

        _recordingSamples.Add(new DutyFlowRecordingSample
        {
            ElapsedMs = elapsedMs,
            Position = DutyFlowVector3.FromVector3(position),
            TerritoryId = territoryId,
            InCombat = inCombat,
        });
        _lastRawSampleElapsedMs = elapsedMs;
        _lastRawSamplePosition = position;
        _lastRawSampleTerritoryId = territoryId;
        _lastRawSampleInCombat = inCombat;
        _hasLastRawSample = true;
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

    private void AddPullAnchor(Vector3 position, string? label)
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

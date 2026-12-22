using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.Framework.Di;

namespace AEAssist4.DutyFlow;

/// <summary>实采录制器单次保存结果。</summary>
public readonly record struct DutyFlowRecordSaveResult(
    bool Succeeded,
    string FilePath,
    string ErrorMessage,
    IReadOnlyList<DutyFlowValidationIssue> ValidationIssues);

/// <summary>
/// 游戏内副本流程实采录制器（默认关闭零开销）。
/// 按位移/高差自动采样 3D 路点，记录交互物件、跨区/瞬移捷径、首领交战与击杀，并支持校验后原子落盘 <c>*.flow.json</c>。
/// </summary>
[Service]
public sealed class DutyFlowRecorder
{
    /// <summary>自动采样最小水平位移（雅尔姆）。</summary>
    public const float AutoSampleHorizontalYalms = 42f;

    /// <summary>自动采样最小高度差（雅尔姆）。</summary>
    public const float AutoSampleVerticalYalms = 3f;

    /// <summary>单帧位移超过该阈值视为瞬移/捷径（雅尔姆）。</summary>
    public const float TeleportDetectYalms = 12f;

    private readonly List<DutyFlowNode> _nodes = [];
    private readonly HashSet<uint> _recordedBosses = [];

    private bool _isRecording;
    private uint _territoryId;
    private uint _contentFinderConditionId;
    private string _dutyKey = string.Empty;
    private string _displayName = string.Empty;
    private byte _minLevel = 1;
    private bool _hasPrevPos;
    private Vector3 _prevPos;
    private uint _prevTerritoryId;
    private Vector3 _lastSamplePos;
    private bool _hasLastSample;
    private ulong _lastLoggedInteractObjId;
    private uint _activeBossDataId;
    private Vector3 _activeBossPos;
    private bool _bossActive;
    private bool _waitingForTeleportLanding;
    private Vector3 _teleportOriginPos;
    private int _pendingTransitionNodeIndex = -1;
    private string _lastStatusMessage = string.Empty;
    private int _nodeSeq;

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
        _hasLastSample = false;
        _lastLoggedInteractObjId = 0UL;
        _activeBossDataId = 0u;
        _activeBossPos = Vector3.Zero;
        _bossActive = false;
        _waitingForTeleportLanding = false;
        _teleportOriginPos = Vector3.Zero;
        _pendingTransitionNodeIndex = -1;
        _nodeSeq = 0;
        _lastStatusMessage = string.Empty;

        if (_hasPrevPos)
            AddPullAnchor(initialPos, "start");
    }

    /// <summary>停止录制（保留当前草稿供校验或保存）。</summary>
    public void Stop()
    {
        _isRecording = false;
        _bossActive = false;
        _waitingForTeleportLanding = false;
        _pendingTransitionNodeIndex = -1;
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
    }

    /// <summary>手动在当前位置插入指定类型的标记节点。</summary>
    public void MarkManualNode(DutyFlowNodeKind kind, Vector3 playerPos, uint dataId = 0u, bool requiresYesNo = false, string? label = null)
    {
        if (!_isRecording || !IsFinite(playerPos))
            return;

        switch (kind)
        {
            case DutyFlowNodeKind.Interactable:
                AddInteractNode(playerPos, dataId, DutyInteractableKind.Generic, requiresYesNo, label);
                break;
            case DutyFlowNodeKind.BossArena:
                AddBossNode(playerPos, dataId, label);
                break;
            case DutyFlowNodeKind.Shortcut:
                AddTransitionNode(DutyFlowNodeKind.Shortcut, playerPos, dataId, requiresYesNo, label);
                break;
            case DutyFlowNodeKind.Transition:
                AddTransitionNode(DutyFlowNodeKind.Transition, playerPos, dataId, requiresYesNo, label);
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
        if (kind == DutyInteractableKind.Shortcut)
            AddTransitionNode(DutyFlowNodeKind.Shortcut, position, dataId, requiresYesNo, label: null);
        else
            AddInteractNode(position, dataId, kind, requiresYesNo, label: null);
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

                _waitingForTeleportLanding = false;
                _pendingTransitionNodeIndex = -1;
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
                AddPullAnchor(pos, "landing");
            }
        }

        // 若刚采样到交互节点且随后弹出 YesNo 确认框，回填 RequiresYesNo。
        if (isYesNoOpen && _nodes.Count > 0)
        {
            var tail = _nodes[^1];
            if (tail.Kind is DutyFlowNodeKind.Interactable or DutyFlowNodeKind.Shortcut)
                tail.RequiresYesNo = true;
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

        _hasPrevPos = true;
        _prevPos = pos;
        _prevTerritoryId = world.TerritoryId;
    }

    /// <summary>构建当前录制草稿对应的 <see cref="DutyFlowDocument"/>。</summary>
    public DutyFlowDocument BuildDocument(DutyEntryMode entryMode)
    {
        var nodesCopy = new List<DutyFlowNode>(_nodes.Count);
        for (var i = 0; i < _nodes.Count; i++)
            nodesCopy.Add(_nodes[i]);

        return new DutyFlowDocument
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

        try
        {
            Directory.CreateDirectory(flowsDirectory);
            var json = JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);
            var tempPath = targetPath + ".tmp";
            File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, targetPath, overwrite: true);
            _lastStatusMessage = $"Saved {targetPath} ({doc.Nodes.Count} nodes).";
            return new DutyFlowRecordSaveResult(true, targetPath, string.Empty, validation.Issues);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _lastStatusMessage = ex.Message;
            return new DutyFlowRecordSaveResult(false, targetPath, ex.Message, validation.Issues);
        }
    }

    private void TrackBossLifecycle(in DutyFlowWorldState world, ReadOnlySpan<DutyFlowActor> nearbyActors)
    {
        if (!_bossActive && world.InCombat)
        {
            for (var i = 0; i < nearbyActors.Length; i++)
            {
                ref readonly var actor = ref nearbyActors[i];
                if (actor.Kind != DutyFlowActorKind.Enemy || actor.IsDead || !actor.InCombat || actor.DataId == 0u)
                    continue;
                if (_recordedBosses.Contains(actor.DataId))
                    continue;

                // 仅当目标靠近玩家（<= 28y）时暂存为候选；真正击杀或脱战时若仍满足唯一性再确认。
                if (HorizontalDistance(world.PlayerPosition, actor.Position) <= 28f)
                {
                    _activeBossDataId = actor.DataId;
                    _activeBossPos = world.PlayerPosition;
                    _bossActive = true;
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

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

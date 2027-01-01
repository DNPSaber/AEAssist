using System.Numerics;
using System.Text.Json;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.DutyFlow;

internal enum WaypointGroundStatus : byte
{
    Unavailable,
    Missing,
    Offset,
    OnFloor
}

// Isolate edits from both the running document and the in-progress recording.
internal sealed class DutyFlowWaypointEditor
{
    private const int UndoLimit = 16;
    private const long ProbeIntervalMs = 200;
    private readonly List<Revision> _undo = [];
    private readonly string _filePath;
    private (DateTime Modified, long Length)? _loadedVersion;
    private long _nextProbeMs;

    private int _revision;
    private int _nextRevision;
    private int _savedRevision;
    private readonly record struct Revision(byte[] Data, int NodeIndex, int WaypointIndex, int Id);

    internal DutyFlowDocument Document { get; private set; }
    internal int SelectedIndex { get; private set; } = -1;
    internal int WaypointIndex { get; private set; } = -1;
    internal DutyFlowNode? SelectedNode => (uint)SelectedIndex < (uint)Document.Nodes.Count ? Document.Nodes[SelectedIndex] : null;
    internal bool IsWaypoint => WaypointIndex >= 0;
    internal bool CanUndo => _undo.Count > 0;
    internal bool IsDirty => _revision != _savedRevision;
    internal int Version { get; private set; }
    internal WaypointGroundStatus GroundStatus { get; private set; }
    internal Vector3 FloorPosition { get; private set; }
    internal bool CanAddWaypoint => SelectedNode?.Kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition;
    internal Vector3 SelectedPosition => SelectedNode is not { } node ? default :
        (IsWaypoint ? node.Waypoints[WaypointIndex] : node.Position).ToVector3();

    internal DutyFlowWaypointEditor(DutyFlowDocument source, string filePath, Vector3 playerPos)
    {
        _filePath = filePath;
        _loadedVersion = ReadVersion(filePath);
        Document = _loadedVersion is null ? Decode(Encode(source)) : Decode(File.ReadAllBytes(filePath));
        if (Document.TerritoryId != source.TerritoryId || Document.SchemaVersion != DutyFlowDocument.CurrentSchemaVersion
            || Document.Nodes.Exists(static n => n is null))
            throw new InvalidDataException("The saved draft does not match the current duty or schema.");
        SelectNearest(playerPos);
    }

    private static (DateTime Modified, long Length)? ReadVersion(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
    }

    private static byte[] Encode(DutyFlowDocument doc) =>
        JsonSerializer.SerializeToUtf8Bytes(doc, DutyFlowJsonContext.Default.DutyFlowDocument);

    private static DutyFlowDocument Decode(byte[] data) =>
        JsonSerializer.Deserialize(data, DutyFlowJsonContext.Default.DutyFlowDocument)
        ?? throw new InvalidDataException("Invalid duty flow draft.");

    internal void SelectNearest(Vector3 position)
    {
        var nearest = float.PositiveInfinity;
        var best = -1;
        var wp = -1;
        for (var i = 0; i < Document.Nodes.Count; i++)
        {
            var node = Document.Nodes[i];
            for (var j = -1; j < node.Waypoints.Count; j++)
            {
                var point = j < 0 ? node.Position : node.Waypoints[j];
                var distance = Vector3.DistanceSquared(point.ToVector3(), position);
                if (distance < nearest)
                {
                    nearest = distance;
                    best = i;
                    wp = j;
                }
            }
        }
        Select(best, wp);
    }

    internal void Step(bool forward)
    {
        if (SelectedNode is not { } node)
            return;

        if (forward)
        {
            if (IsWaypoint)
                Select(SelectedIndex, WaypointIndex + 1 < node.Waypoints.Count ? WaypointIndex + 1 : -1);
            else
            {
                var next = (SelectedIndex + 1) % Document.Nodes.Count;
                Select(next, Document.Nodes[next].Waypoints.Count == 0 ? -1 : 0);
            }
        }
        else if (!IsWaypoint && node.Waypoints.Count > 0)
            Select(SelectedIndex, node.Waypoints.Count - 1);
        else if (WaypointIndex > 0)
            Select(SelectedIndex, WaypointIndex - 1);
        else
            Select(SelectedIndex > 0 ? SelectedIndex - 1 : Document.Nodes.Count - 1);
    }

    private void Select(int index, int waypoint = -1)
    {
        SelectedIndex = index;
        WaypointIndex = waypoint;
        Version++;
        _nextProbeMs = 0;
        GroundStatus = WaypointGroundStatus.Unavailable;
        FloorPosition = default;
    }

    private void Capture()
    {
        if (_undo.Count >= UndoLimit)
            _undo.RemoveAt(0);
        _undo.Add(new Revision(Encode(Document), SelectedIndex, WaypointIndex, _revision));
        _revision = ++_nextRevision;
    }

    internal void Undo()
    {
        if (!CanUndo)
            return;
        var previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Document = Decode(previous.Data);
        _revision = previous.Id;
        Select(previous.NodeIndex, previous.WaypointIndex);
    }

    internal void Insert(Vector3 position, bool before = false)
    {
        if (!DutyFlowVector3.FromVector3(position).IsFinite)
            return;

        Capture();
        var index = Math.Max(0, SelectedIndex + (before ? 0 : 1));
        var seq = Document.Nodes.Count + 1;
        string id;
        do
        {
            id = $"point_{seq++}";
        } while (Document.Nodes.Exists(n => string.Equals(n.Id, id, StringComparison.Ordinal)));

        var inserted = new DutyFlowNode { Id = id, Position = DutyFlowVector3.FromVector3(position) };
        if (before && SelectedNode is { } selected)
        {
            foreach (var node in Document.Nodes)
                if (node.NextNodeId == selected.Id)
                    node.NextNodeId = id;
        }
        else if (SelectedNode is { } previous && !string.IsNullOrWhiteSpace(previous.NextNodeId))
        {
            inserted.NextNodeId = previous.NextNodeId;
            previous.NextNodeId = id;
        }
        Document.Nodes.Insert(index, inserted);
        Select(index);
    }

    internal void InsertWaypoint(Vector3 position)
    {
        var point = DutyFlowVector3.FromVector3(position);
        if (!point.IsFinite || !CanAddWaypoint || SelectedNode is not { } node)
            return;
        Capture();
        var index = IsWaypoint ? WaypointIndex + 1 : node.Waypoints.Count;
        node.Waypoints.Insert(index, point);
        Select(SelectedIndex, index);
    }

    internal bool Delete()
    {
        if (SelectedNode is not { } selected)
            return false;
        if (IsWaypoint)
        {
            Capture();
            selected.Waypoints.RemoveAt(WaypointIndex);
            Select(SelectedIndex, WaypointIndex < selected.Waypoints.Count ? WaypointIndex : -1);
            return true;
        }

        var nodes = Document.Nodes;
        var next = !string.IsNullOrWhiteSpace(selected.NextNodeId) ? selected.NextNodeId :
            SelectedIndex + 1 < nodes.Count ? nodes[SelectedIndex + 1].Id : null;
        if (SelectedIndex == 0 && nodes.Count > 1 && next != nodes[1].Id)
            return false;
        for (var i = 0; i < nodes.Count; i++)
        {
            // Null would fall through to another branch instead of preserving the explicit exit.
            if (nodes[i].NextNodeId == selected.Id && (next == nodes[i].Id || next is null && i != SelectedIndex - 1))
                return false;
        }

        Capture();
        if (SelectedIndex > 0 && string.IsNullOrWhiteSpace(nodes[SelectedIndex - 1].NextNodeId)
            && !string.IsNullOrWhiteSpace(selected.NextNodeId))
            nodes[SelectedIndex - 1].NextNodeId = selected.NextNodeId;
        foreach (var node in nodes)
            if (node.NextNodeId == selected.Id)
                node.NextNodeId = next;
        nodes.RemoveAt(SelectedIndex);
        Select(Math.Min(SelectedIndex, nodes.Count - 1));
        return true;
    }

    internal void Move(Vector3 position)
    {
        var point = DutyFlowVector3.FromVector3(position);
        if (SelectedNode is not { } node || !point.IsFinite)
            return;
        Capture();
        if (IsWaypoint)
            node.Waypoints[WaypointIndex] = point;
        else
            node.Position = point;
        Select(SelectedIndex, WaypointIndex);
    }

    internal void SetKind(DutyFlowNodeKind kind)
    {
        if (SelectedNode is not { } source || IsWaypoint
            || kind is not (DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Interactable or DutyFlowNodeKind.Transition or DutyFlowNodeKind.Wait)
            || (source.Waypoints.Count != 0 && kind is not (DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition))
            || (source.Kind == kind && (kind != DutyFlowNodeKind.Interactable || source.InteractableKind == DutyInteractableKind.Chest)))
            return;

        Capture();
        Document.Nodes[SelectedIndex] = new DutyFlowNode
        {
            Id = source.Id, Label = source.Label, Position = source.Position, ToleranceYalms = source.ToleranceYalms,
            Kind = kind, IsCheckpoint = source.IsCheckpoint, NextNodeId = source.NextNodeId,
            Waypoints = source.Waypoints,
            InteractableKind = kind == DutyFlowNodeKind.Interactable ? DutyInteractableKind.Chest : DutyInteractableKind.Generic,
            Optional = kind == DutyFlowNodeKind.Interactable,
            WaitCondition = kind == DutyFlowNodeKind.Wait ? DutyFlowWaitCondition.OutOfCombat : DutyFlowWaitCondition.None
        };
        Select(SelectedIndex);
    }

    internal void SetDestination(Vector3 position)
    {
        var point = DutyFlowVector3.FromVector3(position);
        if (!point.IsFinite || IsWaypoint || SelectedNode is not { Kind: DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut } node)
            return;
        Capture();
        node.ExpectedDestination = point;
        Select(SelectedIndex);
    }

    internal void ToggleCheckpoint()
    {
        if (IsWaypoint || SelectedNode is not { } node)
            return;
        Capture();
        node.IsCheckpoint = !node.IsCheckpoint;
        Select(SelectedIndex);
    }

    internal void ProbeFloor(IMemApiCollision? collision, Vector3 playerPos, long nowMs)
    {
        var point = SelectedPosition;
        if (SelectedNode is null || collision is not { IsAvailable: true }
            || Vector3.DistanceSquared(playerPos, point) > 120f * 120f)
        {
            GroundStatus = WaypointGroundStatus.Unavailable;
            return;
        }
        if (nowMs < _nextProbeMs)
            return;
        _nextProbeMs = nowMs + ProbeIntervalMs;
        if (!collision.TryProbeFloor(new Vector2(point.X, point.Z), point.Y, out var hit)
            || !float.IsFinite(hit.Point.Y))
        {
            GroundStatus = WaypointGroundStatus.Missing;
            return;
        }
        FloorPosition = new Vector3(point.X, hit.Point.Y, point.Z);
        GroundStatus = MathF.Abs(point.Y - hit.Point.Y) <= 0.15f ? WaypointGroundStatus.OnFloor : WaypointGroundStatus.Offset;
    }

    internal DutyFlowRecordSaveResult Save()
    {
        try
        {
            if (ReadVersion(_filePath) != _loadedVersion)
                return new(false, _filePath, "The draft changed on disk.", []);
            var result = DutyFlowRecorder.WriteValidatedDocument(_filePath, Document, overwrite: _loadedVersion is not null);
            if (result.Succeeded)
            {
                _savedRevision = _revision;
                _loadedVersion = ReadVersion(_filePath);
            }
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, _filePath, ex.Message, []);
        }
    }
}

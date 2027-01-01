using System.Numerics;
using System.Text.Json;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowService
{
    private readonly IMemApiCollision? _editorCollision;
    private readonly Dictionary<uint, DutyFlowWaypointEditor> _unsavedDrafts = [];

    internal DutyFlowWaypointEditor? WaypointEditor { get; private set; }
    internal long EditorElapsedMs => _clock.ElapsedMs;

    internal bool TryGetEditorPlayer(out uint territoryId, out Vector3 position)
    {
        territoryId = _duty.GetCurrentTerritoryId();
        position = default;
        if (_disposed || territoryId == 0 || _auras.IsBetweenAreas() || _dutyControl.IsInCutscene()
            || _configuration.ShouldDisableInPvp(_duty.IsPvP()) || _objectTable?.LocalPlayer is not { } player)
            return false;
        position = player.Position;
        return DutyFlowVector3.FromVector3(position).IsFinite;
    }

    internal bool OpenWaypointEditor()
    {
        if (!TryGetEditorPlayer(out var territoryId, out var playerPos) || _pathLayout is null)
            return false;

        CloseWaypointEditor();
        if (_unsavedDrafts.Remove(territoryId, out var draft))
        {
            WaypointEditor = draft;
            return true;
        }

        try
        {
            var source = ResolveEditorSource(territoryId);
            var key = ResolveSafeDutyKeySegment(source.DutyKey, territoryId);
            var path = Path.Combine(_pathLayout.StudioWorkspaceDirectory, "default", "duties", key, DutyFlowCatalog.CanonicalFileName);
            WaypointEditor = new DutyFlowWaypointEditor(source, path, playerPos);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException)
        {
            CoreLogger.Warning($"[DutyFlow] Cannot open the local waypoint draft for {territoryId}: {ex.Message}");
            return false;
        }
    }

    private DutyFlowDocument ResolveEditorSource(uint territoryId)
    {
        if (_recorder is { NodeCount: > 0 } && _recorder.RecordedTerritoryId == territoryId)
            return _recorder.BuildDocument(_configuration.DutyFlow.GetActiveRunPlan().EntryMode);
        if (_cycle.SelectedDocument is { } active && active.TerritoryId == territoryId)
            return active;
        if (_catalog.TryGetByTerritory(territoryId, out var doc)
            || _previewCatalog.TryGetByTerritory(territoryId, out doc))
            return doc;
        if (TryLoadSingleFlowByTerritory(_previewCatalog, territoryId, true, out var loaded, out _) && loaded is not null)
            return loaded;
        return new DutyFlowDocument
        {
            TerritoryId = territoryId,
            ContentFinderConditionId = _duty.DutyInfo()?.RowId ?? 0u,
            DutyKey = ResolveSafeDutyKeySegment(TryResolveOfficialDutyKeyByTerritory(territoryId), territoryId),
            DisplayName = _duty.DutyName()
        };
    }

    internal void CloseWaypointEditor(bool discard = false)
    {
        if (!discard && WaypointEditor is { IsDirty: true } draft)
            _unsavedDrafts[draft.Document.TerritoryId] = draft;
        WaypointEditor = null;
    }

    private void UpdateWaypointEditor()
    {
        if (WaypointEditor is not { } editor || !TryGetEditorPlayer(out var territoryId, out var position))
            return;
        if (territoryId != editor.Document.TerritoryId)
        {
            CloseWaypointEditor();
            return;
        }
        editor.ProbeFloor(_editorCollision, position, _clock.ElapsedMs);
    }
}

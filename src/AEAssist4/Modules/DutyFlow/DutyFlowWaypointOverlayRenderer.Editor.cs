using System.Numerics;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowWaypointOverlayRenderer
{
    private DutyFlowWaypointEditor? _lastEditor;
    private UiDangerButtonState _discard;
    private int _editorVersion = -1;
    private int _editorOffset = int.MinValue;
    private string _editorHeading = string.Empty;
    private string _floorOffset = string.Empty;
    private string? _editorFeedback;
    private bool _editorError;
    private string? _editorLanguage;
    private string _discardLabel = string.Empty;
    private string _confirmLabel = string.Empty;

    private void DrawEditorToolbar(DutyFlowWaypointEditor editor, Vector3 playerPos)
    {
        var language = _localization?.CurrentLanguage ?? _configuration.UiLanguage;
        if (!ReferenceEquals(_lastEditor, editor) || language != _editorLanguage)
        {
            _lastEditor = editor;
            _editorLanguage = language;
            _editorVersion = -1;
            _editorOffset = int.MinValue;
            _discardLabel = App.Loc("dutyflow.editor.discard") + "###df-discard";
            _confirmLabel = App.Loc("dutyflow.editor.confirm_discard") + "###df-discard";
            _discard.Reset();
        }
        if (_editorVersion != editor.Version)
        {
            _editorVersion = editor.Version;
            _editorHeading = editor.SelectedNode is null ? App.Loc("dutyflow.editor.empty")
                : editor.IsWaypoint
                    ? App.Loc("dutyflow.editor.waypoint", editor.SelectedIndex + 1, editor.WaypointIndex + 1)
                    : App.Loc("dutyflow.editor.node", editor.SelectedIndex + 1, editor.Document.Nodes.Count,
                        EditorKindLabel(editor.SelectedNode));
            _editorFeedback = null;
        }

        var style = new IslandPanelStyle(UiGlass.SurfaceAlpha(1f, UiGlass.PanelSurfaceAlpha),
            12f, 12f, 10f, Border: UiColors.IslandBorder, Shadow: true);
        using var theme = IslandTheme.Push(fadeId: 0x44464544u);
        using var windowStyle = IslandPanel.PushWindowStyle(style);
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new Vector2(24f, 160f) * ImGuiHelpers.GlobalScale, ImGuiCond.FirstUseEver);
        using var window = UiWindow.Begin("###ae4_dutyflow_waypoint_editor", IslandPanel.WindowFlags | ImGuiWindowFlags.NoFocusOnAppearing);
        if (!window.Visible)
            return;
        using var panel = IslandPanel.Begin(style);
        var accent = UiColors.Accent();
        var hasNode = editor.SelectedNode is not null;
        var canConvert = hasNode && !editor.IsWaypoint;
        var single = canConvert && editor.SelectedNode!.Waypoints.Count == 0;
        UiText.Label(_editorHeading);
        UiLayout.SameLine();
        DrawGroundBadge(editor);
        if (editor.IsDirty)
        {
            UiLayout.SameLine();
            StatusBadge.Draw(App.Loc("dutyflow.editor.unsaved"), UiColors.Warning);
        }

        if (Chip("##df-edit-prev", "dutyflow.editor.prev", hasNode, first: true))
            editor.Step(false);
        if (Chip("##df-edit-next", "dutyflow.editor.next", hasNode))
            editor.Step(true);
        if (Chip("##df-edit-nearest", "dutyflow.editor.nearest", hasNode))
            editor.SelectNearest(playerPos);
        if (Chip("##df-edit-move", "dutyflow.editor.move", hasNode))
            editor.Move(playerPos);
        if (Chip("##df-edit-snap", "dutyflow.editor.snap", editor.GroundStatus == WaypointGroundStatus.Offset))
            editor.Move(editor.FloorPosition);

        if (Chip("##df-edit-add", "dutyflow.editor.insert", true, first: true))
            editor.Insert(playerPos);
        if (Chip("##df-edit-before", "dutyflow.editor.before", hasNode))
            editor.Insert(playerPos, before: true);
        if (Chip("##df-edit-sub", "dutyflow.editor.sub", editor.CanAddWaypoint))
            editor.InsertWaypoint(playerPos);
        UiLayout.SameLine();
        if (IslandButton.Draw("##df-edit-remove", App.Loc("dutyflow.editor.remove"), IslandButtonKind.Chip, UiColors.Error, enabled: hasNode)
            && !editor.Delete())
        {
            _editorFeedback = App.Loc("dutyflow.editor.linked");
            _editorError = true;
        }
        if (Chip("##df-edit-undo", "dutyflow.editor.undo", editor.CanUndo))
            editor.Undo();

        var node = editor.SelectedNode;
        if (Chip("##df-edit-point", "dutyflow.editor.point", canConvert, node?.Kind == DutyFlowNodeKind.PullAnchor, first: true))
            editor.SetKind(DutyFlowNodeKind.PullAnchor);
        if (Chip("##df-edit-chest", "dutyflow.editor.chest", single,
            node is { Kind: DutyFlowNodeKind.Interactable, InteractableKind: DutyInteractableKind.Chest }))
            editor.SetKind(DutyFlowNodeKind.Interactable);
        if (Chip("##df-edit-transition", "dutyflow.editor.transition", canConvert, node?.Kind == DutyFlowNodeKind.Transition))
            editor.SetKind(DutyFlowNodeKind.Transition);
        if (Chip("##df-edit-landing", "dutyflow.editor.landing", canConvert && node?.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut))
            editor.SetDestination(playerPos);
        if (Chip("##df-edit-wait", "dutyflow.editor.wait", single, node?.Kind == DutyFlowNodeKind.Wait))
            editor.SetKind(DutyFlowNodeKind.Wait);

        if (Chip("##df-edit-checkpoint", "dutyflow.editor.checkpoint", canConvert, node?.IsCheckpoint == true, first: true))
            editor.ToggleCheckpoint();
        UiLayout.SameLine();
        if (IslandButton.Draw("##df-edit-save", App.Loc("dutyflow.editor.save"), IslandButtonKind.Primary, accent, enabled: hasNode))
        {
            var saved = editor.Save();
            _editorError = !saved.Succeeded;
            if (saved.Succeeded)
                _editorFeedback = App.Loc("dutyflow.editor.saved");
            else
            {
                CoreLogger.Warning($"[DutyFlow] Cannot save the local waypoint draft: {saved.ErrorMessage}");
                _editorFeedback = App.Loc("dutyflow.editor.save_failed");
                foreach (var issue in saved.ValidationIssues)
                {
                    if (issue.Severity != DutyFlowValidationSeverity.Error)
                        continue;
                    _editorFeedback = App.Loc("dutyflow.editor.invalid", issue.NodeId, issue.Code);
                    break;
                }
            }
        }
        if (Chip("##df-edit-close", "dutyflow.editor.hide", true))
            _service.CloseWaypointEditor();
        if (editor.IsDirty)
        {
            UiLayout.SameLine();
            if (UiDangerButton.Draw(_discardLabel, _confirmLabel,
                ref _discard, _service.EditorElapsedMs))
                _service.CloseWaypointEditor(discard: true);
        }
        if (_editorFeedback is not null)
        {
            using var color = UiColors.Push(ImGuiCol.Text, _editorError ? UiColors.Warning : UiColors.Success);
            UiText.Label(_editorFeedback);
        }
    }

    private static string EditorKindLabel(DutyFlowNode node) => node.Kind switch
    {
        DutyFlowNodeKind.PullAnchor => App.Loc("dutyflow.editor.point"),
        DutyFlowNodeKind.Interactable when node.InteractableKind == DutyInteractableKind.Chest => App.Loc("dutyflow.editor.chest"),
        DutyFlowNodeKind.Interactable => App.Loc("dutyflow.editor.interact"),
        DutyFlowNodeKind.Transition => App.Loc("dutyflow.editor.transition"),
        DutyFlowNodeKind.Shortcut => App.Loc("dutyflow.editor.shortcut"),
        DutyFlowNodeKind.BossArena => App.Loc("dutyflow.editor.boss"),
        DutyFlowNodeKind.Script => App.Loc("dutyflow.editor.script"),
        _ => App.Loc("dutyflow.editor.wait_node")
    };

    private static bool Chip(string id, string key, bool enabled, bool on = false, bool first = false)
    {
        if (!first)
            UiLayout.SameLine();
        return IslandButton.Draw(id, App.Loc(key), on ? IslandButtonKind.Tab : IslandButtonKind.Chip,
            UiColors.Accent(), isOn: on, enabled: enabled);
    }

    private void DrawGroundBadge(DutyFlowWaypointEditor editor)
    {
        switch (editor.GroundStatus)
        {
            case WaypointGroundStatus.OnFloor:
                StatusBadge.Draw(App.Loc("dutyflow.editor.on_floor"), UiColors.Success);
                break;
            case WaypointGroundStatus.Offset:
                var offset = (int)MathF.Round((editor.SelectedPosition.Y - editor.FloorPosition.Y) * 100f);
                if (_editorOffset != offset)
                {
                    _editorOffset = offset;
                    _floorOffset = App.Loc("dutyflow.editor.offset", offset / 100f);
                }
                StatusBadge.Draw(_floorOffset, UiColors.Warning);
                break;
            case WaypointGroundStatus.Missing:
                StatusBadge.Draw(App.Loc("dutyflow.editor.missing"), UiColors.Error);
                break;
            default:
                StatusBadge.Draw(App.Loc("dutyflow.editor.unknown"), UiColors.TextMuted());
                break;
        }
    }

    private static void DrawEditorSelection(ImDrawListPtr list, Vector2 origin, float scale,
        in WorldProjection projection, DutyFlowWaypointEditor editor, Vector3 playerPos)
    {
        var marker = LiftGround(editor.SelectedPosition);
        var color = ImGui.GetColorU32(editor.GroundStatus switch
        {
            WaypointGroundStatus.Missing => UiColors.Error,
            WaypointGroundStatus.Offset => UiColors.Warning,
            _ => UiColors.Accent()
        });
        DrawWorldPolygon3D(list, origin, in projection, marker, 1.15f, RingSegments, 0f, color, 2.5f * scale);
        if (IsFinite(playerPos))
            DrawWorldDashedSegment3D(list, origin, in projection, LiftGround(playerPos), marker, 0.6f, 0.45f, color, 1.5f * scale);
        if (editor.GroundStatus == WaypointGroundStatus.Offset)
        {
            var floor = LiftGround(editor.FloorPosition);
            DrawWorldSegment3D(list, origin, in projection, marker, floor, color, 2.3f * scale);
            DrawWorldPolygon3D(list, origin, in projection, floor, 0.35f, 4, 0f, color, 2f * scale);
        }
    }
}

using System.Numerics;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Studio;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

// Exercise the same draft operations as the in-game toolbar without an ImGui context.
public sealed class DutyFlowWaypointEditorTests
{
    private static DutyFlowDocument Source() => new()
    {
        DutyKey = "demo",
        TerritoryId = 1040,
        Nodes =
        [
            new DutyFlowNode { Id = "start", NextNodeId = "end", Position = new(0, 1, 0), IgnoreCombat = true },
            new DutyFlowNode { Id = "end", Position = new(30, 1, 0), Waypoints = [new(20, 1, 0)] }
        ]
    };

    [Fact]
    public void InsertDeleteAndUndoPreserveExplicitEdgesAndIsolateTheRunningRoute()
    {
        using var temp = new TemporaryDirectory();
        var source = Source();
        var editor = new DutyFlowWaypointEditor(source, Path.Combine(temp.Path, "flow.json"), Vector3.Zero);
        editor.Insert(new(10, 1, 0));
        var inserted = Assert.IsType<DutyFlowNode>(editor.SelectedNode);
        Assert.Equal(inserted.Id, editor.Document.Nodes[0].NextNodeId);
        Assert.Equal("end", inserted.NextNodeId);
        editor.SetKind(DutyFlowNodeKind.Interactable);
        Assert.Equal(DutyInteractableKind.Chest, editor.SelectedNode!.InteractableKind);
        Assert.True(editor.SelectedNode.Optional);
        Assert.True(editor.Delete());
        Assert.Equal("end", editor.Document.Nodes[0].NextNodeId);
        editor.Undo();
        Assert.Equal(inserted.Id, editor.SelectedNode!.Id);
        Assert.Equal(DutyInteractableKind.Chest, editor.SelectedNode.InteractableKind);
        editor.SetKind(DutyFlowNodeKind.Transition);
        editor.ToggleCheckpoint();
        editor.SetDestination(new(12, 3, 15));
        Assert.False(editor.SelectedNode!.Optional);
        Assert.True(editor.Document.Nodes[0].IgnoreCombat);

        var saved = editor.Save();
        Assert.True(saved.Succeeded, saved.ErrorMessage);
        Assert.False(editor.IsDirty);
        var loaded = new DutyFlowWaypointEditor(source, saved.FilePath, new(10, 1, 0));
        Assert.True(loaded.SelectedNode!.IsCheckpoint);
        Assert.Equal(new DutyFlowVector3(12, 3, 15), loaded.SelectedNode.ExpectedDestination);
        Assert.Equal("end", loaded.SelectedNode.NextNodeId);
        Assert.Equal(2, source.Nodes.Count);
        Assert.Equal("end", source.Nodes[0].NextNodeId);
        using var json = JsonDocument.Parse(File.ReadAllText(saved.FilePath));
        Assert.False(json.RootElement.GetProperty("nodes")[0].TryGetProperty("isCheckpoint", out _));
    }

    [Fact]
    public void DeletingALinkedNodePreservesTheImplicitPredecessorsDestination()
    {
        using var temp = new TemporaryDirectory();
        var source = Source();
        source.Nodes =
        [
            new DutyFlowNode { Id = "A", Position = new(0, 1, 0) },
            new DutyFlowNode { Id = "B", Position = new(10, 1, 0), NextNodeId = "D" },
            new DutyFlowNode { Id = "C", Position = new(30, 1, 0), NextNodeId = "E" },
            new DutyFlowNode { Id = "D", Position = new(20, 1, 0), NextNodeId = "C" },
            new DutyFlowNode { Id = "E", Position = new(40, 1, 0) }
        ];
        var editor = new DutyFlowWaypointEditor(source, Path.Combine(temp.Path, "flow.json"), new(10, 1, 0));
        Assert.Equal("B", editor.SelectedNode!.Id);
        Assert.True(editor.Delete());
        Assert.Equal("D", editor.Document.Nodes[0].NextNodeId);
        var saved = editor.Save();
        Assert.True(saved.Succeeded, saved.ErrorMessage);
        editor.Undo();
        Assert.Equal("B", editor.SelectedNode!.Id);
        Assert.Null(editor.Document.Nodes[0].NextNodeId);
    }

    [Fact]
    public void DeletingTheEntryCannotChangeTheStartOfALinkedRoute()
    {
        using var temp = new TemporaryDirectory();
        var source = Source();
        source.Nodes =
        [
            new DutyFlowNode { Id = "A", Position = new(0, 1, 0), NextNodeId = "C" },
            new DutyFlowNode { Id = "B", Position = new(20, 1, 0), NextNodeId = "D" },
            new DutyFlowNode { Id = "C", Position = new(10, 1, 0), NextNodeId = "B" },
            new DutyFlowNode { Id = "D", Position = new(30, 1, 0) }
        ];
        var editor = new DutyFlowWaypointEditor(source, Path.Combine(temp.Path, "flow.json"), Vector3.Zero);
        Assert.False(editor.Delete());
        Assert.False(editor.IsDirty);
        Assert.False(editor.CanUndo);
        Assert.Equal("A", editor.SelectedNode!.Id);
    }

    [Fact]
    public void SelectionWalksThroughSubpointsAndNeverDropsTheirParent()
    {
        using var temp = new TemporaryDirectory();
        var editor = new DutyFlowWaypointEditor(Source(), Path.Combine(temp.Path, "flow.json"), Vector3.Zero);
        editor.Step(forward: true);
        Assert.Equal("end", editor.SelectedNode!.Id);
        Assert.Equal(new Vector3(20, 1, 0), editor.SelectedPosition);
        editor.InsertWaypoint(new(23, 2, 1));
        editor.Move(new(24, 3, 2));
        Assert.Equal(1, editor.WaypointIndex);
        Assert.Equal(new Vector3(24, 3, 2), editor.SelectedPosition);
        Assert.True(editor.Delete());
        Assert.False(editor.IsWaypoint);
        Assert.Equal(new Vector3(30, 1, 0), editor.SelectedPosition);
        editor.SetKind(DutyFlowNodeKind.Interactable);
        Assert.Equal(DutyFlowNodeKind.PullAnchor, editor.SelectedNode.Kind);
        Assert.Single(editor.SelectedNode.Waypoints);
        editor.Step(forward: false);
        Assert.Equal(new Vector3(20, 1, 0), editor.SelectedPosition);
        editor.SelectNearest(new(0, 1, 0));
        editor.Insert(new(-4, 1, 0), before: true);
        Assert.Equal(0, editor.SelectedIndex);
        Assert.Equal(3, editor.Document.Nodes.Count);
        editor.Step(forward: false);
        Assert.Equal("end", editor.SelectedNode!.Id);
    }

    [Fact]
    public void ProbeDistinguishesMissingFloorFromUnavailableAndSnapIsExplicit()
    {
        using var temp = new TemporaryDirectory();
        var editor = new DutyFlowWaypointEditor(Source(), Path.Combine(temp.Path, "flow.json"), Vector3.Zero);
        var collision = new MockMemApiCollision { IsAvailable = true };
        collision.SetArenaFloor(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f), floorY: 0.25f);
        editor.ProbeFloor(collision, Vector3.Zero, 500);
        Assert.Equal(WaypointGroundStatus.Offset, editor.GroundStatus);
        Assert.Equal(1f, editor.SelectedPosition.Y);
        editor.ProbeFloor(collision, Vector3.Zero, 501);
        Assert.Equal(1, collision.RaycastCount);
        editor.Move(editor.FloorPosition);
        editor.ProbeFloor(collision, Vector3.Zero, 502);
        Assert.Equal(WaypointGroundStatus.OnFloor, editor.GroundStatus);
        Assert.Equal(0.25f, editor.SelectedPosition.Y);
        editor.SelectNearest(new(29, 1, 0));
        editor.ProbeFloor(collision, Vector3.Zero, 503);
        Assert.Equal(WaypointGroundStatus.Missing, editor.GroundStatus);
        editor.ProbeFloor(null, Vector3.Zero, 504);
        Assert.Equal(WaypointGroundStatus.Unavailable, editor.GroundStatus);
    }

    [Fact]
    public void InvalidOrStaleDraftLeavesTheLastGoodFileUntouched()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "flow.json");
        var editor = new DutyFlowWaypointEditor(Source(), path, Vector3.Zero);
        Assert.True(editor.Save().Succeeded);
        var original = File.ReadAllText(path);
        editor.Insert(new(500, 1, 0));
        var invalid = editor.Save();
        Assert.False(invalid.Succeeded);
        Assert.Contains(invalid.ValidationIssues, issue => issue.Severity == DutyFlowValidationSeverity.Error);
        Assert.Equal(original, File.ReadAllText(path));
        editor.Undo();
        Assert.False(editor.IsDirty);
        File.AppendAllText(path, "   ");
        editor.Insert(new(10, 1, 0));
        Assert.False(editor.Save().Succeeded);
        Assert.Equal(original + "   ", File.ReadAllText(path));
    }

    [Fact]
    public void ServiceKeepsEditsOffTheRunningRouteAndSavesOnlyInStudioWorkspace()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimePathLayout.Resolve(Path.Combine(temp.Path, "plugin"), Path.Combine(temp.Path, "config"));
        var custom = Path.Combine(temp.Path, "custom");
        var world = new SimulatedCombatWorld();
        world.SetHeader(9999u, 1);
        world.SetPlayer(world.Player with { Level = 100, PositionYalms = new(4, 2, 0) });
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        var config = new Configuration();
        config.DutyFlow.CustomFlowsDirectory = custom;
        services.AddSingleton(config);
        services.AddSingleton(layout);
        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<DutyFlowService>();
        Assert.True(service.OpenWaypointEditor());
        var editor = Assert.IsType<DutyFlowWaypointEditor>(service.WaypointEditor);
        editor.Insert(new(4, 2, 0));
        service.CloseWaypointEditor();
        Assert.True(service.OpenWaypointEditor());
        Assert.Same(editor, service.WaypointEditor);
        var saved = editor.Save();
        Assert.True(saved.Succeeded, saved.ErrorMessage);
        var workspace = new StudioWorkspace(new StudioOptions
        {
            PacksDirectory = Path.Combine(temp.Path, "packs"),
            WorkspaceDirectory = layout.StudioWorkspaceDirectory,
            CacheDirectory = Path.Combine(temp.Path, "cache"),
            CombatLogsDirectory = Path.Combine(temp.Path, "logs"),
            OpenBrowser = false
        });
        Assert.True(workspace.FlowCatalog.TryGetByTerritory(9999u, out var draft));
        Assert.Equal(new Vector3(4, 2, 0), Assert.Single(draft.Nodes).Position.ToVector3());
        var source = workspace.TryReadFlowSourceText("duty_9999", out var draftPath, out _);
        Assert.Equal(saved.FilePath, draftPath);
        Assert.Equal(File.ReadAllText(saved.FilePath), source);
        Assert.Empty(service.GetAvailableFlows(forceReload: true));
        Assert.False(File.Exists(Path.Combine(custom, "9999.flow.json")));
        service.CloseWaypointEditor();
        Assert.True(service.OpenWaypointEditor());
        Assert.Single(service.WaypointEditor!.Document.Nodes);
    }
}

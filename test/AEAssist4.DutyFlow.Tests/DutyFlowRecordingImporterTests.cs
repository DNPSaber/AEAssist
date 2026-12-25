using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>录制数据转流程的纯库行为测试。</summary>
public sealed class DutyFlowRecordingImporterTests
{
    private static DutyFlowRecordingDocument Recording() => new()
    {
        TerritoryId = 42,
        ContentFinderConditionId = 7,
        DisplayName = "Test",
        DutyKey = "test",
        SupportsTrust = true,
        Samples = Enumerable.Range(0, 13).Select(i => new DutyFlowRecordingSample
        {
            ElapsedMs = i * 100,
            TerritoryId = 42,
            Position = new DutyFlowVector3(i * 2, 1, 3)
        }).ToList()
    };

    [Fact]
    public void CompressesSortedSamplesAndPreservesEndpoint()
    {
        var recording = Recording();
        recording.Samples.Reverse();
        var result = new DutyFlowRecordingImporter().Import(recording);
        var route = Assert.Single(result.Document.Nodes);
        Assert.Equal(DutyFlowNodeKind.PullAnchor, route.Kind);
        Assert.Equal(24f, route.Position.X);
        // 24y 平直走廊无拐角且未超直行兜底间距（默认 32y），不产生冗余中间航点。
        Assert.Empty(route.Waypoints);
        Assert.Equal(0, result.Report.RouteWaypoints);
        Assert.True(result.Document.SupportsTrust);
        AssertValid(result);
    }

    [Fact]
    public void JsonRoundTripPreservesInteractionAndManualMarkInTimeOrder()
    {
        var recording = Recording();
        recording.Events.Add(new()
        {
            ElapsedMs = 850, Kind = DutyFlowRecordingEventKind.ManualMark,
            NodeKind = DutyFlowNodeKind.Wait, Label = "Pause", Position = new(17, 1, 3)
        });
        recording.Events.Add(new()
        {
            ElapsedMs = 450, Kind = DutyFlowRecordingEventKind.InteractObject,
            DataId = 99, RequiresYesNo = true, Label = "Door", Position = new(9, 1, 3)
        });
        var json = JsonSerializer.Serialize(recording, DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
        var result = new DutyFlowRecordingImporter().Import(json, new() { EntryMode = DutyEntryMode.DutySupport });
        Assert.False(result.Document.SupportsTrust);
        Assert.True(result.Document.SupportsDutySupport);
        var events = result.Document.Nodes.Where(n => n.Kind != DutyFlowNodeKind.PullAnchor).ToArray();
        Assert.Equal(2, events.Length);
        Assert.Equal(DutyFlowNodeKind.Interactable, events[0].Kind);
        Assert.Equal(99u, events[0].DataId);
        Assert.True(events[0].RequiresYesNo);
        Assert.Equal("Door", events[0].Label);
        Assert.Equal(DutyFlowNodeKind.Wait, events[1].Kind);
        Assert.Equal("Pause", events[1].Label);
        Assert.Equal(1, result.Report.ManualMarks);
        AssertValid(result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TransitionUsesDestinationOrNextSample(bool explicitDestination)
    {
        var recording = Recording();
        var destination = new DutyFlowVector3(100, 5, 2);
        recording.Events.Add(new()
        {
            ElapsedMs = 1200, Kind = DutyFlowRecordingEventKind.Transition,
            Position = new(22, 1, 3), Destination = explicitDestination ? destination : null
        });
        recording.Samples[^1].Position = destination;
        var result = new DutyFlowRecordingImporter().Import(recording);
        var transition = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        Assert.Equal(destination, transition.ExpectedDestination);
        Assert.Equal(1, result.Report.Transitions);
        AssertValid(result);
    }

    [Fact]
    public void TransitionWithoutDestinationSkipsOriginSamplesAndUsesLanding()
    {
        var recording = Recording();
        recording.Samples.RemoveRange(6, recording.Samples.Count - 6);
        var origin = new DutyFlowVector3(10, 1, 3);
        var landing = new DutyFlowVector3(100, 5, 2);
        recording.Samples.Add(new() { ElapsedMs = 600, TerritoryId = 42, Position = origin });
        recording.Samples.Add(new() { ElapsedMs = 700, TerritoryId = 42, Position = new(10.5f, 1, 3) });
        recording.Samples.Add(new() { ElapsedMs = 800, TerritoryId = 43, Position = landing });
        recording.Samples.Add(new() { ElapsedMs = 900, TerritoryId = 43, Position = new(104, 5, 2) });
        recording.Events.Add(new()
        {
            ElapsedMs = 600, Kind = DutyFlowRecordingEventKind.InteractObject, TerritoryId = 42,
            InteractableKind = DutyInteractableKind.Shortcut, Position = origin
        });
        var result = new DutyFlowRecordingImporter().Import(recording);
        var shortcut = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Shortcut);
        Assert.Equal(landing, shortcut.ExpectedDestination);
        Assert.DoesNotContain(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        Assert.Equal(1, result.Report.Transitions);
        AssertValid(result);
    }

    [Fact]
    public void CombatSamplesDoNotBecomeRouteNodes()
    {
        var recording = Recording();
        for (var i = 4; i <= 8; i++)
            recording.Samples[i].InCombat = true;
        var result = new DutyFlowRecordingImporter().Import(recording);
        var routes = result.Document.Nodes.Where(n => n.Kind == DutyFlowNodeKind.PullAnchor).ToArray();
        Assert.Equal(2, routes.Length);
        Assert.Equal(6f, routes[0].Position.X);
        Assert.Equal(24f, routes[1].Position.X);
        var points = routes.SelectMany(r => r.Waypoints.Append(r.Position)).Select(p => p.X).ToArray();
        Assert.DoesNotContain(points, x => x is >= 8f and <= 16f);
        Assert.DoesNotContain(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        AssertValid(result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BossLifecycleEventsOnlyReportCandidates(bool engaged)
    {
        var recording = Recording();
        if (engaged)
            recording.Events.Add(new() { Kind = DutyFlowRecordingEventKind.BossEngaged, DataId = 77, ElapsedMs = 200 });
        recording.Events.Add(new() { Kind = DutyFlowRecordingEventKind.BossDefeated, DataId = 77, ElapsedMs = 900 });
        // 未击杀的进战事件（灭团重置或普通小怪）同样只作候选提示。
        recording.Events.Add(new() { Kind = DutyFlowRecordingEventKind.BossEngaged, DataId = 88, ElapsedMs = 1000 });
        var result = new DutyFlowRecordingImporter().Import(recording);
        Assert.DoesNotContain(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.BossArena);
        Assert.Single(result.Document.Nodes);
        Assert.Equal(2, result.Report.BossCandidates);
        Assert.Equal(0, result.Report.BossNodes);
        Assert.Equal(0, result.Report.BossArenaManualRequired);
        Assert.Contains(result.Report.Warnings, w => w.Contains("77", StringComparison.Ordinal));
        Assert.Contains(result.Report.Warnings, w => w.Contains("88", StringComparison.Ordinal));
        AssertValid(result);
    }

    [Fact]
    public void ManualBossArenaMarkStillNeedsManualBounds()
    {
        var recording = Recording();
        recording.Events.Add(new()
        {
            ElapsedMs = 900, Kind = DutyFlowRecordingEventKind.ManualMark,
            NodeKind = DutyFlowNodeKind.BossArena, DataId = 77, Position = new(18, 1, 3)
        });
        var result = new DutyFlowRecordingImporter().Import(recording);
        var boss = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.BossArena);
        Assert.Null(boss.ArenaBounds);
        Assert.True(boss.WaitForParty);
        Assert.Equal(77u, boss.PrimaryBossDataId);
        Assert.Equal(1, result.Report.BossNodes);
        Assert.Equal(1, result.Report.BossArenaManualRequired);
        Assert.Equal(0, result.Report.BossCandidates);
        Assert.NotEmpty(result.Report.Warnings);
        AssertValid(result);
    }

    [Fact]
    public void RouteAnchorsUseConfiguredClearRadius()
    {
        var recording = Recording();
        recording.Events.Add(new()
        {
            ElapsedMs = 650, Kind = DutyFlowRecordingEventKind.ManualMark,
            NodeKind = DutyFlowNodeKind.PullAnchor, Position = new(12, 1, 3)
        });
        var importer = new DutyFlowRecordingImporter();
        var defaults = importer.Import(recording);
        Assert.All(defaults.Document.Nodes, n => Assert.Equal(18f, n.ClearRadiusYalms));
        Assert.Equal(3, defaults.Document.Nodes.Count);
        var custom = importer.Import(recording, new() { RouteClearRadiusYalms = 25f });
        Assert.All(custom.Document.Nodes, n => Assert.Equal(25f, n.ClearRadiusYalms));
        AssertValid(defaults);
        AssertValid(custom);
        Assert.Throws<ArgumentException>(() => importer.Import(recording, new() { RouteClearRadiusYalms = 0f }));
        Assert.Throws<ArgumentException>(() => importer.Import(recording, new() { RouteClearRadiusYalms = float.NaN }));
    }

    [Fact]
    public void NearlyCoincidentTrailingSampleDoesNotEmitExtraRoute()
    {
        var recording = Recording();
        recording.Events.Add(new()
        {
            ElapsedMs = 1250, Kind = DutyFlowRecordingEventKind.ManualMark,
            NodeKind = DutyFlowNodeKind.Wait, Position = new(24, 1, 3)
        });
        recording.Samples.Add(new() { ElapsedMs = 1300, TerritoryId = 42, Position = new(24.3f, 1, 3) });
        var result = new DutyFlowRecordingImporter().Import(recording);
        Assert.Equal(new[] { DutyFlowNodeKind.PullAnchor, DutyFlowNodeKind.Wait },
            result.Document.Nodes.Select(n => n.Kind).ToArray());
    }

    private static void AssertValid(DutyFlowRecordingImportResult result) =>
        Assert.True(result.Report.Validation.IsValid,
            string.Join("; ", result.Report.Validation.Issues
                .Where(i => i.Severity == DutyFlowValidationSeverity.Error)
                .Select(i => $"{i.Code} {i.NodeId}: {i.Message}")));

    private static float Horizontal(DutyFlowVector3 a, DutyFlowVector3 b) =>
        MathF.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    private static DutyFlowRecordingDocument Corridor(int count, float step) => new()
    {
        TerritoryId = 42,
        DutyKey = "corridor",
        DisplayName = "Corridor",
        Samples = Enumerable.Range(0, count).Select(i => new DutyFlowRecordingSample
        {
            ElapsedMs = i * 100,
            TerritoryId = 42,
            Position = new DutyFlowVector3(i * step, 1, 3)
        }).ToList()
    };

    [Theory]
    [InlineData(null, 4)]
    [InlineData(50f, 6)]
    public void LongCorridorIsSplitIntoMultipleValidAnchors(float? maxSegment, int expectedAnchors)
    {
        // 0..300y 连续走廊，超过校验器 120y 的相邻节点上限。
        var recording = Corridor(151, 2f);
        var options = new DutyFlowRecordingImportOptions();
        if (maxSegment is { } value)
            options.MaxRouteSegmentYalms = value;
        var result = new DutyFlowRecordingImporter().Import(recording, options);

        var anchors = result.Document.Nodes;
        Assert.All(anchors, n => Assert.Equal(DutyFlowNodeKind.PullAnchor, n.Kind));
        Assert.Equal(expectedAnchors, anchors.Count);
        Assert.Equal(300f, anchors[^1].Position.X);
        var limit = maxSegment ?? 80f;
        for (var i = 1; i < anchors.Count; i++)
            Assert.True(Horizontal(anchors[i - 1].Position, anchors[i].Position) <= limit);
        Assert.All(anchors.Skip(1), n => Assert.NotEmpty(n.Waypoints));
        Assert.Equal(anchors.Count, result.Report.RouteNodes);
        AssertValid(result);
    }

    [Fact]
    public void SparseGapAfterCombatIsInterpolatedWithinMaxSegment()
    {
        var recording = Corridor(3, 2f);
        recording.Samples.Add(new() { ElapsedMs = 300, TerritoryId = 42, InCombat = true, Position = new(10, 1, 3) });
        recording.Samples.Add(new() { ElapsedMs = 400, TerritoryId = 42, Position = new(204, 1, 3) });
        recording.Samples.Add(new() { ElapsedMs = 500, TerritoryId = 42, Position = new(206, 1, 3) });
        var result = new DutyFlowRecordingImporter().Import(recording);
        var anchors = result.Document.Nodes;
        Assert.All(anchors, n => Assert.Equal(DutyFlowNodeKind.PullAnchor, n.Kind));
        for (var i = 1; i < anchors.Count; i++)
            Assert.True(Horizontal(anchors[i - 1].Position, anchors[i].Position) <= 80f);
        Assert.Equal(206f, anchors[^1].Position.X);
        AssertValid(result);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(121f)]
    public void RejectsInvalidMaxRouteSegment(float value)
    {
        Assert.Throws<ArgumentException>(() =>
            new DutyFlowRecordingImporter().Import(Recording(), new() { MaxRouteSegmentYalms = value }));
    }

    [Fact]
    public void SameMillisecondSampleEntersRouteBeforeInteraction()
    {
        var recording = Recording();
        // 第 6 条采样（600ms）位于 x=12，与交互事件同毫秒：同一帧内采样先于交互落盘。
        recording.Events.Add(new()
        {
            ElapsedMs = 600, Kind = DutyFlowRecordingEventKind.InteractObject,
            DataId = 99, InteractableKind = DutyInteractableKind.Door, Position = new(12.5f, 1, 3)
        });
        var result = new DutyFlowRecordingImporter().Import(recording);
        var kinds = result.Document.Nodes.Select(n => n.Kind).ToArray();
        Assert.Equal(new[] { DutyFlowNodeKind.PullAnchor, DutyFlowNodeKind.Interactable, DutyFlowNodeKind.PullAnchor },
            kinds);
        Assert.Equal(12f, result.Document.Nodes[0].Position.X);
        Assert.DoesNotContain(result.Document.Nodes[2].Waypoints.Append(result.Document.Nodes[2].Position),
            p => p.X <= 12f);
        AssertValid(result);
    }

    [Fact]
    public void VerticalDropBecomesAutomaticTransition()
    {
        var recording = Recording();
        // 水平位置不变、下落 21y：仅看水平距离会漏判，3D 距离与录制器一致判为瞬移。
        recording.Samples.Add(new() { ElapsedMs = 1300, TerritoryId = 42, Position = new(24, -20, 3) });
        recording.Samples.Add(new() { ElapsedMs = 1400, TerritoryId = 42, Position = new(30, -20, 3) });
        var result = new DutyFlowRecordingImporter().Import(recording);
        var transition = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        Assert.Equal(new DutyFlowVector3(24, 1, 3), transition.Position);
        Assert.Equal(new DutyFlowVector3(24, -20, 3), transition.ExpectedDestination);
        Assert.Equal(DutyFlowNodeKind.PullAnchor, result.Document.Nodes[^1].Kind);
        Assert.Equal(-20f, result.Document.Nodes[^1].Position.Y);
        AssertValid(result);
    }

    [Fact]
    public void TerritoryChangeWithoutEventBecomesAutomaticTransition()
    {
        var recording = Recording();
        recording.Samples.Add(new() { ElapsedMs = 1300, TerritoryId = 43, Position = new(25, 1, 3) });
        recording.Samples.Add(new() { ElapsedMs = 1400, TerritoryId = 43, Position = new(35, 1, 3) });
        var result = new DutyFlowRecordingImporter().Import(recording);
        var transition = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        Assert.Equal(new DutyFlowVector3(25, 1, 3), transition.ExpectedDestination);
        Assert.Equal(1, result.Report.Transitions);
        AssertValid(result);
    }

    [Fact]
    public void StairsAreThinnedByThreeDimensionalDistance()
    {
        var recording = Recording();
        for (var i = 0; i < recording.Samples.Count; i++)
            recording.Samples[i].Position = new DutyFlowVector3(i, 1 + (i * 2), 3);
        var result = new DutyFlowRecordingImporter().Import(recording);
        var route = Assert.Single(result.Document.Nodes);
        // 楼梯每步上升 2y，按 MaxVerticalStepYalms=3y 高度保护每上升 4y 保留一个高度航点，防止地形高程丢失。
        Assert.Equal(new[] { 2f, 4f, 6f, 8f, 10f }, route.Waypoints.Select(p => p.X).ToArray());
        Assert.Equal(25f, route.Position.Y);
    }

    [Fact]
    public void VerticalOnlyRouteAfterManualMarkerIsNotDeduplicated()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "vertical",
            DisplayName = "Vertical",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 3) },
                new() { ElapsedMs = 500, TerritoryId = 42, Position = new(8, 1, 3) },
                new() { ElapsedMs = 600, TerritoryId = 42, Position = new(8, 3, 3) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 500, Kind = DutyFlowRecordingEventKind.ManualMark,
                    NodeKind = DutyFlowNodeKind.Wait, Position = new(8, 1, 3)
                }
            ]
        };

        var result = new DutyFlowRecordingImporter().Import(recording);
        Assert.Equal(3, result.Document.Nodes.Count);
        Assert.Equal(DutyFlowNodeKind.Wait, result.Document.Nodes[1].Kind);
        var verticalRoute = result.Document.Nodes[2];
        Assert.Equal(DutyFlowNodeKind.PullAnchor, verticalRoute.Kind);
        Assert.Equal(3f, verticalRoute.Position.Y);
        AssertValid(result);
    }

    [Fact]
    public void RejectsInvalidRecordingsWithContext()
    {
        var importer = new DutyFlowRecordingImporter();
        Assert.ThrowsAny<ArgumentException>(() => importer.Import(" "));
        Assert.Throws<InvalidDataException>(() => importer.Import("{"));
        var recording = Recording();
        recording.SchemaVersion = 2;
        Assert.Contains("SchemaVersion", Assert.Throws<InvalidDataException>(() => importer.Import(recording)).Message);
        recording.SchemaVersion = 1;
        recording.TerritoryId = 0;
        Assert.Contains("TerritoryId", Assert.Throws<InvalidDataException>(() => importer.Import(recording)).Message);
        recording.TerritoryId = 42;
        recording.Samples.Clear();
        Assert.Contains("samples", Assert.Throws<InvalidDataException>(() => importer.Import(recording)).Message);
    }

    [Fact]
    public void DeduplicatedTinySegmentBeforeBoundaryStillSplitsWithinMaxSegment()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "tiny_dedup",
            DisplayName = "TinyDedup",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 3) },
                new() { ElapsedMs = 100, TerritoryId = 42, Position = new(0.9f, 1, 3) },
                new() { ElapsedMs = 200, TerritoryId = 42, Position = new(120.8f, 1, 3) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 50, Kind = DutyFlowRecordingEventKind.ManualMark,
                    NodeKind = DutyFlowNodeKind.Wait, Position = new(0, 1, 3)
                }
            ]
        };

        var result = new DutyFlowRecordingImporter().Import(
            recording,
            new() { MaxRouteSegmentYalms = 120f, TeleportDistanceYalms = 200f });

        for (var i = 1; i < result.Document.Nodes.Count; i++)
            Assert.True(Horizontal(result.Document.Nodes[i - 1].Position, result.Document.Nodes[i].Position) <= 120f);
        Assert.Equal(120.8f, result.Document.Nodes[^1].Position.X);
        AssertValid(result);
    }

    [Fact]
    public void NonWarpEventAfterLongCombatGapIsBridgedWithinMaxSegment()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "combat_gap_boss",
            DisplayName = "CombatGapBoss",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 3) },
                new() { ElapsedMs = 100, TerritoryId = 42, InCombat = true, Position = new(50, 1, 3) },
                new() { ElapsedMs = 200, TerritoryId = 42, InCombat = true, Position = new(150, 1, 3) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 300, Kind = DutyFlowRecordingEventKind.ManualMark,
                    NodeKind = DutyFlowNodeKind.BossArena, DataId = 77, Position = new(200, 1, 3)
                }
            ]
        };

        var result = new DutyFlowRecordingImporter().Import(recording);

        Assert.True(result.Document.Nodes.Count >= 4);
        Assert.Equal(DutyFlowNodeKind.BossArena, result.Document.Nodes[^1].Kind);
        for (var i = 1; i < result.Document.Nodes.Count; i++)
            Assert.True(Horizontal(result.Document.Nodes[i - 1].Position, result.Document.Nodes[i].Position) <= 80f);
        AssertValid(result);
    }

    [Fact]
    public void TransitionWithoutDestinationDoesNotBridgeFromOrigin()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "orphan_warp",
            DisplayName = "OrphanWarp",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 3) },
                new() { ElapsedMs = 50, TerritoryId = 42, Position = new(10, 1, 3) },
                // 超过 30 秒无落点采样窗口后才出现远处采样，不得从旧起点强行插值桥接。
                new() { ElapsedMs = 45_000, TerritoryId = 42, Position = new(250, 1, 3) },
                new() { ElapsedMs = 45_500, TerritoryId = 42, Position = new(260, 1, 3) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 100, Kind = DutyFlowRecordingEventKind.Transition,
                    TerritoryId = 42, Position = new(10, 1, 3), Destination = null
                }
            ]
        };

        var result = new DutyFlowRecordingImporter().Import(recording);

        Assert.Equal(
            new[] { DutyFlowNodeKind.PullAnchor, DutyFlowNodeKind.Transition, DutyFlowNodeKind.PullAnchor },
            result.Document.Nodes.Select(n => n.Kind).ToArray());
        Assert.Equal(260f, result.Document.Nodes[^1].Position.X);
        AssertValid(result);
    }

    [Fact]
    public void ExplicitDestinationShortcutSkipsOriginSamplesBeyondThirtySeconds()
    {
        var destination = new DutyFlowVector3(100, 5, 2);
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "slow_warp",
            DisplayName = "SlowWarp",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 3) },
                new() { ElapsedMs = 100, TerritoryId = 42, Position = new(10, 1, 3) },
                new() { ElapsedMs = 20_000, TerritoryId = 42, Position = new(10.2f, 1, 3) },
                new() { ElapsedMs = 40_000, TerritoryId = 43, Position = destination },
                new() { ElapsedMs = 40_500, TerritoryId = 43, Position = new(110, 5, 2) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 100, Kind = DutyFlowRecordingEventKind.InteractObject,
                    InteractableKind = DutyInteractableKind.Shortcut,
                    TerritoryId = 42, DestinationTerritoryId = 43,
                    Position = new(10, 1, 3), Destination = destination
                }
            ]
        };

        var result = new DutyFlowRecordingImporter().Import(recording);

        var shortcut = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Shortcut);
        Assert.Equal(destination, shortcut.ExpectedDestination);
        Assert.DoesNotContain(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        Assert.Equal(1, result.Report.Transitions);
        AssertValid(result);
    }

    [Fact]
    public void ReportSerializesValidationSeverityAsString()
    {
        var recording = Recording();
        recording.Events.Add(new()
        {
            ElapsedMs = 900, Kind = DutyFlowRecordingEventKind.BossDefeated,
            DataId = 77, Position = new(18, 1, 3)
        });
        recording.DutyKey = string.Empty;
        var result = new DutyFlowRecordingImporter().Import(recording);

        var json = JsonSerializer.Serialize(result.Report, DutyFlowJsonContext.Default.DutyFlowRecordingImportReport);
        using var parsed = JsonDocument.Parse(json);
        var issues = parsed.RootElement.GetProperty("validation").GetProperty("issues");
        Assert.True(issues.GetArrayLength() > 0);
        Assert.All(issues.EnumerateArray(), item =>
        {
            var severity = item.GetProperty("severity");
            Assert.Equal(JsonValueKind.String, severity.ValueKind);
            Assert.Contains(severity.GetString(), new[] { "Warning", "Error" });
        });
    }

    [Fact]
    public void ControlSuspendedSamplesBreakRouteWithoutFalseTransition()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "ctrl_suspend",
            DisplayName = "ControlSuspended",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 0) },
                new() { ElapsedMs = 200, TerritoryId = 42, Position = new(10, 1, 0) },
                // 被击退/强制移动期间标记为 IsControlSuspended，位移 20y 不得生成假 Transition，也不得拉直连线。
                new() { ElapsedMs = 300, TerritoryId = 42, Position = new(10, 1, 0), IsControlSuspended = true },
                new() { ElapsedMs = 400, TerritoryId = 42, Position = new(20, 1, 0), IsControlSuspended = true },
                new() { ElapsedMs = 500, TerritoryId = 42, Position = new(30, 1, 0) },
                new() { ElapsedMs = 700, TerritoryId = 42, Position = new(40, 1, 0) }
            ]
        };

        var json = JsonSerializer.Serialize(recording, DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
        var result = new DutyFlowRecordingImporter().Import(json);

        Assert.DoesNotContain(result.Document.Nodes, n => n.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut);
        var routes = result.Document.Nodes.Where(n => n.Kind == DutyFlowNodeKind.PullAnchor).ToArray();
        Assert.Equal(2, routes.Length);
        Assert.Equal(10f, routes[0].Position.X);
        Assert.Equal(40f, routes[1].Position.X);
        Assert.DoesNotContain(routes.SelectMany(r => r.Waypoints.Append(r.Position)), p => MathF.Abs(p.X - 20f) < 0.01f);
        AssertValid(result);
    }

    [Fact]
    public void SimplificationKeepsExactTurningCornersAndRampTransitionsWhileKeepingStraightRunsSparse()
    {
        var samples = new System.Collections.Generic.List<DutyFlowRecordingSample>();
        long ms = 0;
        // 1) 直行 14y -> 90 度右转 14y -> 90 度左转 14y
        for (var x = 0; x <= 14; x += 2)
            samples.Add(new() { ElapsedMs = ms += 100, TerritoryId = 42, Position = new(x, 1, 0) });
        for (var z = 2; z <= 14; z += 2)
            samples.Add(new() { ElapsedMs = ms += 100, TerritoryId = 42, Position = new(14, 1, z) });
        for (var x = 16; x <= 28; x += 2)
            samples.Add(new() { ElapsedMs = ms += 100, TerritoryId = 42, Position = new(x, 1, 14) });

        var cornerResult = new DutyFlowRecordingImporter().Import(new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "corners",
            DisplayName = "Corners",
            Samples = samples
        });
        var cornerNode = Assert.Single(cornerResult.Document.Nodes);
        Assert.Equal(new[] { new DutyFlowVector3(14, 1, 0), new DutyFlowVector3(14, 1, 14) }, cornerNode.Waypoints);
        Assert.Equal(new DutyFlowVector3(28, 1, 14), cornerNode.Position);
        AssertValid(cornerResult);

        // 2) 平地 -> 斜坡 -> 平地（无水平转角，依靠高度偏离与坡度保护保留坡脚/坡顶与高程）
        var rampSamples = new System.Collections.Generic.List<DutyFlowRecordingSample>();
        ms = 0;
        for (var x = 0; x <= 10; x += 2)
            rampSamples.Add(new() { ElapsedMs = ms += 100, TerritoryId = 42, Position = new(x, 0, 0) });
        for (var x = 12; x <= 22; x += 2)
            rampSamples.Add(new() { ElapsedMs = ms += 100, TerritoryId = 42, Position = new(x, (x - 10) * 0.5f, 0) });
        for (var x = 24; x <= 32; x += 2)
            rampSamples.Add(new() { ElapsedMs = ms += 100, TerritoryId = 42, Position = new(x, 6, 0) });

        var rampResult = new DutyFlowRecordingImporter().Import(new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "ramp",
            DisplayName = "Ramp",
            Samples = rampSamples
        });
        var rampNode = Assert.Single(rampResult.Document.Nodes);
        Assert.Contains(rampNode.Waypoints, p => MathF.Abs(p.X - 10f) < 0.01f && MathF.Abs(p.Y) < 0.01f);
        Assert.Contains(rampNode.Waypoints, p => MathF.Abs(p.X - 22f) < 0.01f && MathF.Abs(p.Y - 6f) < 0.01f);
        Assert.Contains(rampNode.Waypoints, p => p.X > 10f && p.X < 22f && p.Y > 1f && p.Y < 5f);
        AssertValid(rampResult);
    }

    [Fact]
    public void TransitionLandingSearchSkipsCombatAndControlSuspendedSamples()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 42,
            DutyKey = "landing_skip",
            DisplayName = "LandingSkip",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 42, Position = new(0, 1, 0) },
                new() { ElapsedMs = 100, TerritoryId = 42, Position = new(10, 1, 0) },
                new() { ElapsedMs = 200, TerritoryId = 42, Position = new(40, 15, 0), IsControlSuspended = true },
                new() { ElapsedMs = 300, TerritoryId = 42, Position = new(55, 5, 0), InCombat = true },
                new() { ElapsedMs = 400, TerritoryId = 42, Position = new(70, 3, 0) },
                new() { ElapsedMs = 500, TerritoryId = 42, Position = new(78, 3, 0) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 100, Kind = DutyFlowRecordingEventKind.InteractObject,
                    InteractableKind = DutyInteractableKind.Shortcut,
                    TerritoryId = 42, Position = new(10, 1, 0)
                }
            ]
        };

        var result = new DutyFlowRecordingImporter().Import(recording);
        var shortcut = Assert.Single(result.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Shortcut);
        Assert.Equal(new DutyFlowVector3(70, 3, 0), shortcut.ExpectedDestination);
        AssertValid(result);
    }
}

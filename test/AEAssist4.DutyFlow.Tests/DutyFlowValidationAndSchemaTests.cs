using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

// Schema parsing and strict validation tests for DutyFlowDocument and real data/packs/_official/duties/d06haukke/flow.json.
public sealed class DutyFlowValidationAndSchemaTests
{
    private static string FindFlowPath(string dutyKey)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", dutyKey, "flow.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Unable to locate data/packs/_official/duties/{dutyKey}/flow.json.");
    }

    private static DutyFlowDocument CreateMinimalValidDocument() => new()
    {
        TerritoryId = 1040u,
        ContentFinderConditionId = 6u,
        DutyKey = "test_duty",
        DisplayName = "Test Duty",
        MinLevel = 28,
        PartySize = 4,
        Nodes =
        [
            new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1.5f, 0f) },
            new DutyFlowNode { Id = "n2", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 2.0f, 5f) },
            new DutyFlowNode { Id = "n3", Kind = DutyFlowNodeKind.BossArena, Position = new DutyFlowVector3(20f, 2.5f, 10f) }
        ]
    };

    [Fact]
    public void ValidatorRejectsEmptyNodes()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes.Clear();

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_EMPTY_NODES");
    }

    [Fact]
    public void ValidatorRejectsZeroElevationCollapse()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "flat_bad",
            AllowZeroElevation = false,
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 0f, 0f) },
                new DutyFlowNode { Id = "n2", Position = new DutyFlowVector3(10f, 0f, 0f) },
                new DutyFlowNode { Id = "n3", Position = new DutyFlowVector3(20f, 0f, 0f) }
            ]
        };

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_ZERO_ELEVATION_COLLAPSE");
    }

    [Fact]
    public void ValidatorRejectsNonFiniteCoordinates()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(float.NaN, 1f, 0f);

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_NON_FINITE_POS");
    }

    [Fact]
    public void ValidatorRejectsOversizedJumpWithoutTransitionOrShortcut()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(250f, 2f, 0f);

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_DISCONTINUOUS_NODES");
    }

    [Fact]
    public void RealHaukkeFlow1040ParsesAndPassesStrictValidation()
    {
        var path = FindFlowPath("d06haukke");
        var json = File.ReadAllText(path);
        var doc = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument);

        Assert.NotNull(doc);
        Assert.Equal(1040u, doc!.TerritoryId);
        Assert.Equal("d06haukke", doc.DutyKey);
        Assert.True(doc.Nodes.Count >= 10);

        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join(Environment.NewLine, validation.Issues.Select(i => $"{i.Code}: {i.Message}")));
        // 三个首领房上下重叠：高度写错会把角色带到别的楼层。
        Assert.Empty(validation.Issues);
    }

    [Fact]
    public void RealResearchFacilityFlowUsesWorldSpaceBossRoomsAndWalksThroughTheSecondRoom()
    {
        var doc = ReadResearchFacility();
        Assert.Empty(DutyFlowValidator.Validate(doc).Issues);
        var rooms = doc.Nodes.Where(n => n.Kind == DutyFlowNodeKind.BossArena).ToArray();
        Assert.Equal(4, rooms.Length);
        CheckRoom(rooms[1], new DutyFlowVector3(248f, 225.138f, 272f));
        CheckRoom(rooms[2], new DutyFlowVector3(230f, -96.46f, -181f));
        CheckRoom(rooms[3], new DutyFlowVector3(230f, -456.46f, 79f));

        // 二号从西门步行穿过同层房间，离开东门后才有踩线传送。
        var index = doc.Nodes.IndexOf(rooms[1]);
        Assert.Equal(DutyFlowNodeKind.PullAnchor, doc.Nodes[index - 1].Kind);
        Assert.Equal(DutyFlowNodeKind.PullAnchor, doc.Nodes[index + 1].Kind);
        Assert.True(doc.Nodes[index - 1].Position.X < 230f);
        Assert.True(doc.Nodes[index + 1].Position.X > 267f);

        static void CheckRoom(DutyFlowNode room, DutyFlowVector3 center)
        {
            var bounds = Assert.IsType<DutyFlowArenaBounds>(room.ArenaBounds);
            Assert.Equal(DutyArenaShape.Circle, bounds.Shape);
            Assert.InRange(DutyFlowVector3.HorizontalDistanceSquared(bounds.Center, center), 0f, 1f);
            Assert.InRange(MathF.Abs(bounds.Center.Y - center.Y), 0f, 1f);
            Assert.InRange(MathF.Abs(room.Position.Y - center.Y), 0f, 1f);
            Assert.True(DutyFlowVector3.HorizontalDistanceSquared(room.Position, center) < bounds.Radius * bounds.Radius);
        }
    }

    [Fact]
    public void RealResearchFacilityKeepsNavexOnTheTwoSlopedPulls()
    {
        var doc = ReadResearchFacility();
        // 一号后两段折坡不能在行进途中锁成直走，否则地面恢复时不再有可验证的路径。
        var ramp = doc.Nodes.Single(n => n.Id == "pull_8");
        var turn = doc.Nodes.Single(n => n.Id == "pull_9");
        foreach (var segment in new[] { ramp, turn })
        {
            Assert.Equal(DutyFlowNavigationMode.Navex, segment.NavigationMode);
            Assert.False(segment.BypassNavmesh);
        }
        var corner = Assert.Single(turn.Waypoints);
        Assert.InRange(MathF.Abs(corner.Y - 218.979f), 0f, 1f);
    }

    [Fact]
    public void RealResearchFacilityTransitionsUseTheObservedLandingsRatherThanTheNextWalkTarget()
    {
        var doc = ReadResearchFacility();
        var transitions = doc.Nodes.Where(n => n.Kind == DutyFlowNodeKind.Transition).ToArray();
        DutyFlowVector3[] arrivals =
        [
            new(-48.071f, 201.126f, 55.598f),
            new(-360.954f, -299.984f, -249.902f),
            new(308.826f, -27.923f, 275.825f),
            new(234.243f, -96.339f, -145.875f),
            new(230.159f, -456.458f, 96.892f)
        ];
        Assert.Equal(arrivals.Length, transitions.Length);
        for (var i = 0; i < transitions.Length; i++)
        {
            var node = transitions[i];
            Assert.NotNull(node.ExpectedDestination);
            var end = node.ExpectedDestination.Value;
            Assert.InRange(MathF.Abs(end.Y - arrivals[i].Y), 0f, 1f);
            Assert.InRange(DutyFlowVector3.HorizontalDistanceSquared(end, arrivals[i]), 0f, 16f);
        }
    }

    [Fact]
    public void RealResearchFacilitySeparatesThePlatformSwitchFromVerticalLifts()
    {
        var doc = ReadResearchFacility();
        var start = doc.Nodes.Single(n => n.DataId == 2005307u);
        Assert.Equal(DutyFlowNodeKind.Interactable, start.Kind);
        Assert.Equal(DutyInteractableKind.Lever, start.InteractableKind);
        Assert.Null(start.ExpectedDestination);
        // 平台激活后约 11 秒才进战，清场后出口屏障还会持续约 12 秒。
        var wait = doc.Nodes[doc.Nodes.IndexOf(start) + 1];
        Assert.Equal(DutyFlowNodeKind.Wait, wait.Kind);
        Assert.Equal(DutyFlowWaitCondition.None, wait.WaitCondition);
        Assert.InRange(wait.WaitTimeoutSec, 10f, 13f);
        var wave = doc.Nodes[doc.Nodes.IndexOf(start) + 2];
        Assert.Equal(DutyFlowNodeKind.PullAnchor, wave.Kind);
        Assert.InRange(wave.PostCombatWaveGraceSec, 11f, 14f);
        Assert.InRange(DutyFlowVector3.HorizontalDistanceSquared(wave.Position, wait.Position), 0f, 1f);

        // 电梯靠同一台面上的实际落底位置解除等待，离梯后的走廊与转场线均不属于落点。
        foreach (var id in new[] { 2005308u, 2005309u })
        {
            var lift = doc.Nodes.Single(n => n.DataId == id);
            Assert.Equal(DutyInteractableKind.Lift, lift.InteractableKind);
            Assert.NotNull(lift.ExpectedDestination);
            var end = lift.ExpectedDestination.Value;
            Assert.InRange(lift.Position.Y - end.Y, 28f, 33f);
            Assert.InRange(DutyFlowVector3.HorizontalDistanceSquared(lift.Position, end), 0f, 16f);
            Assert.InRange(MathF.Abs(end.Y - (id == 2005308u ? -58.163f : -89.269f)), 0f, 0.25f);
        }
    }

    private static DutyFlowDocument ReadResearchFacility()
    {
        var json = File.ReadAllText(FindFlowPath("d06aetherochemical_research_facility"));
        var doc = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        Assert.Equal(1110u, doc.TerritoryId);
        return doc;
    }

    [Fact]
    public void ValidatorWarnsWhenABossRoomLosesItsFloorHeight()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(10f, -18.8f, 5f);
        doc.Nodes[2].Position = new DutyFlowVector3(20f, 0f, 10f);

        var result = DutyFlowValidator.Validate(doc);
        Assert.True(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_SUSPECT_BOSS_FLOOR");
    }

    [Fact]
    public void NullCollectionsInJsonAreReadAsEmpty()
    {
        const string json = """
            {"schemaVersion":1,"territoryId":1040,"dutyKey":"nulls","roleProfiles":null,
             "nodes":[{"id":"a","kind":"PullAnchor","position":{"x":1,"y":1,"z":1},"waypoints":null},
                      {"id":"b","kind":"BossArena","position":{"x":2,"y":1,"z":1},"arenaBounds":{"shape":"Unbounded","vertices":null}}]}
            """;

        Assert.True(DutyFlowCatalog.TryParseAndValidate(
            "nulls", System.Text.Encoding.UTF8.GetBytes(json), DutyFlowValidationOptions.Default, out var doc, out _));
        Assert.Empty(doc!.Nodes[0].Waypoints);
        Assert.Empty(doc.RoleProfiles);
    }

    [Fact]
    public void ValidatorRejectsUnreachableNodeAfterForwardSkip()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[0].NextNodeId = "n3";

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_UNREACHABLE_NODE" && i.NodeId == "n2");
    }

    [Fact]
    public void ValidatorRejectsDiscontinuousWaypointSegment()
    {
        var doc = CreateMinimalValidDocument();
        doc.Nodes[1].Position = new DutyFlowVector3(40f, 2f, 0f);
        doc.Nodes[1].Waypoints.Add(new DutyFlowVector3(160f, 2f, 0f));

        var result = DutyFlowValidator.Validate(doc);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_WAYPOINT_DISCONTINUOUS" && i.NodeId == "n2");
    }

    [Fact]
    public void ValidatorWarnsOnOvershootingLaterWaypointAndAllowsMonotonicStairs()
    {
        // 非首路点过冲折返：即使存在高度差也必须告警（复现 1266 pull_2 / 1292 pull_1 类问题）。
        var overshootDoc = CreateMinimalValidDocument();
        overshootDoc.Nodes[0].Position = new DutyFlowVector3(0f, 0f, 0f);
        overshootDoc.Nodes[1].Position = new DutyFlowVector3(50f, 2f, 0f);
        overshootDoc.Nodes[1].Waypoints.Add(new DutyFlowVector3(25f, 1f, 0f));
        overshootDoc.Nodes[1].Waypoints.Add(new DutyFlowVector3(120f, 10f, 0f));

        var overshootResult = DutyFlowValidator.Validate(overshootDoc);
        Assert.Contains(overshootResult.Issues, i => i.Code == "DF_BACKTRACK_WAYPOINT" && i.NodeId == "n2");

        // 多层单调上升折返楼梯（模拟 1109 pull_20）：Y 单调变化且跨层不应误报。
        var stairsDoc = CreateMinimalValidDocument();
        stairsDoc.Nodes[0].Position = new DutyFlowVector3(0f, 10f, 0f);
        stairsDoc.Nodes[1].Position = new DutyFlowVector3(2f, 26f, 0f);
        stairsDoc.Nodes[1].Waypoints.Add(new DutyFlowVector3(22f, 18f, 0f));
        stairsDoc.Nodes[2].Position = new DutyFlowVector3(12f, 26f, 0f);

        var stairsResult = DutyFlowValidator.Validate(stairsDoc);
        Assert.DoesNotContain(stairsResult.Issues, i => i.Code == "DF_BACKTRACK_WAYPOINT");
    }

    [Fact]
    public void ValidatorRejectsBossPositionOutsideArenaBounds()
    {
        // 1) 圆形场地越界。
        var circleDoc = CreateMinimalValidDocument();
        circleDoc.Nodes[2].Position = new DutyFlowVector3(50f, 2.5f, 10f);
        circleDoc.Nodes[2].ArenaBounds = new DutyFlowArenaBounds
        {
            Shape = DutyArenaShape.Circle,
            Center = new DutyFlowVector3(20f, 2.5f, 10f),
            Radius = 18f
        };
        var circleRes = DutyFlowValidator.Validate(circleDoc);
        Assert.False(circleRes.IsValid);
        Assert.Contains(circleRes.Issues, i => i.Code == "DF_BOSS_POS_OUTSIDE_ARENA" && i.NodeId == "n3");

        // 2) 旋转矩形场地（45 度角点在外、内部点在内）。
        var rectDoc = CreateMinimalValidDocument();
        rectDoc.Nodes[2].Position = new DutyFlowVector3(38f, 2.5f, 28f);
        rectDoc.Nodes[2].ArenaBounds = new DutyFlowArenaBounds
        {
            Shape = DutyArenaShape.Rect,
            Center = new DutyFlowVector3(20f, 2.5f, 10f),
            HalfWidth = 20f,
            HalfDepth = 20f,
            RotationRad = MathF.PI / 4f
        };
        var rectRes = DutyFlowValidator.Validate(rectDoc);
        Assert.False(rectRes.IsValid);
        Assert.Contains(rectRes.Issues, i => i.Code == "DF_BOSS_POS_OUTSIDE_ARENA" && i.NodeId == "n3");

        // 3) 凸多边形场地高度偏移超过 5y 越界。
        var polyDoc = CreateMinimalValidDocument();
        polyDoc.Nodes[2].Position = new DutyFlowVector3(20f, 2.5f, 10f);
        polyDoc.Nodes[2].ArenaBounds = new DutyFlowArenaBounds
        {
            Shape = DutyArenaShape.ConvexPolygon,
            Center = new DutyFlowVector3(20f, 10f, 10f),
            Vertices =
            [
                new DutyFlowVector3(10f, 10f, 0f),
                new DutyFlowVector3(30f, 10f, 0f),
                new DutyFlowVector3(30f, 10f, 20f),
                new DutyFlowVector3(10f, 10f, 20f)
            ]
        };
        var polyRes = DutyFlowValidator.Validate(polyDoc);
        Assert.False(polyRes.IsValid);
        Assert.Contains(polyRes.Issues, i => i.Code == "DF_BOSS_POS_OUTSIDE_ARENA" && i.NodeId == "n3");
    }

    [Fact]
    public void ValidatorDetectsVerticalWallAndLargeElevationSteps()
    {
        // 垂直墙（|dY|>5 && hDist<5）直接报 Error。
        var wallDoc = CreateMinimalValidDocument();
        wallDoc.Nodes[0].Position = new DutyFlowVector3(0f, 1f, 0f);
        wallDoc.Nodes[1].Position = new DutyFlowVector3(1f, 8.2f, 0f);
        wallDoc.Nodes[2].Position = new DutyFlowVector3(12f, 8.2f, 0f);
        var wallRes = DutyFlowValidator.Validate(wallDoc);
        Assert.False(wallRes.IsValid);
        Assert.Contains(wallRes.Issues, i => i.Code == "DF_VERTICAL_WALL_STEP" && i.NodeId == "n2");

        // 超大无路点落差（|dY|=50 > 35）即使 hDist > |dY| 也必须告警（复现 1065 lgb_drop_9 盲区）。
        var dropDoc = CreateMinimalValidDocument();
        dropDoc.Nodes[0].Position = new DutyFlowVector3(0f, 90f, 0f);
        dropDoc.Nodes[1].Position = new DutyFlowVector3(80f, 40f, 0f);
        dropDoc.Nodes[2].Position = new DutyFlowVector3(90f, 40f, 0f);
        var dropRes = DutyFlowValidator.Validate(dropDoc);
        Assert.Contains(dropRes.Issues, i => i.Code == "DF_LARGE_ELEVATION_STEP" && i.NodeId == "n2");

        // 短距陡坡（|dY|=6, h=7 -> slope>0.75）报告警（复现 978 lgb_wp_22 / 1208 lgb_warp_20）。
        var steepDoc = CreateMinimalValidDocument();
        steepDoc.Nodes[0].Position = new DutyFlowVector3(0f, 10f, 0f);
        steepDoc.Nodes[1].Position = new DutyFlowVector3(7f, 16f, 0f);
        steepDoc.Nodes[2].Position = new DutyFlowVector3(20f, 16f, 0f);
        var steepRes = DutyFlowValidator.Validate(steepDoc);
        Assert.Contains(steepRes.Issues, i => i.Code == "DF_LARGE_ELEVATION_STEP" && i.NodeId == "n2");
    }

    [Fact]
    public void ValidatorWarnsOnWalkInTransitionCopyingPrecedingBossPositionUnlessCutscene()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 952u,
            DutyKey = "test_warp_copy",
            Nodes =
            [
                new DutyFlowNode { Id = "boss_1", Kind = DutyFlowNodeKind.BossArena, Position = new DutyFlowVector3(10f, 5f, 10f) },
                new DutyFlowNode
                {
                    Id = "trans_bad",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = new DutyFlowVector3(10f, 5f, 10f),
                    ExpectedDestination = new DutyFlowVector3(10f, 100f, 10f)
                }
            ]
        };

        var badRes = DutyFlowValidator.Validate(doc);
        Assert.Contains(badRes.Issues, i => i.Code == "DF_WARP_COPIED_BOSS_POS" && i.NodeId == "trans_bad");

        doc.Nodes[1].Label = "cutscene_transition";
        var cutsceneRes = DutyFlowValidator.Validate(doc);
        Assert.DoesNotContain(cutsceneRes.Issues, i => i.Code == "DF_WARP_COPIED_BOSS_POS");
    }

    [Fact]
    public void ValidatorWarnsOnPingPongRouteWithoutInteractableDetour()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1064u,
            DutyKey = "test_ping_pong",
            Nodes =
            [
                new DutyFlowNode { Id = "a1", Position = new DutyFlowVector3(0f, 10f, 0f) },
                new DutyFlowNode { Id = "b1", Position = new DutyFlowVector3(30f, 10f, 0f) },
                new DutyFlowNode { Id = "a2", Position = new DutyFlowVector3(0.5f, 10f, 0f) }
            ]
        };

        var pingRes = DutyFlowValidator.Validate(doc);
        Assert.Contains(pingRes.Issues, i => i.Code == "DF_PING_PONG_ROUTE" && i.NodeId == "a2");

        // 中间节点为 Interactable（如去拿钥匙再原路折返）不得误报。
        doc.Nodes[1].Kind = DutyFlowNodeKind.Interactable;
        var interactRes = DutyFlowValidator.Validate(doc);
        Assert.DoesNotContain(interactRes.Issues, i => i.Code == "DF_PING_PONG_ROUTE");
    }

    [Fact]
    public void ValidatorWarnsOnSelfDestWarpMissingYesNoAndSuspectZeroFloor()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1038u,
            DutyKey = "test_misc_warns",
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 10f, 0f) },
                new DutyFlowNode { Id = "zero_mid", Position = new DutyFlowVector3(15f, 0f, 0f) },
                new DutyFlowNode { Id = "n3", Position = new DutyFlowVector3(30f, 10f, 0f) },
                new DutyFlowNode
                {
                    Id = "shortcut_bad",
                    Kind = DutyFlowNodeKind.Shortcut,
                    DataId = 2000700u,
                    RequiresYesNo = false,
                    Position = new DutyFlowVector3(40f, 10f, 0f),
                    ExpectedDestination = new DutyFlowVector3(42f, 10f, 0f),
                    TransitionMinDisplacementYalms = 12f
                }
            ]
        };

        var res = DutyFlowValidator.Validate(doc);
        Assert.Contains(res.Issues, i => i.Code == "DF_SUSPECT_ZERO_FLOOR" && i.NodeId == "zero_mid");
        Assert.Contains(res.Issues, i => i.Code == "DF_SHORTCUT_MISSING_YESNO" && i.NodeId == "shortcut_bad");
        Assert.Contains(res.Issues, i => i.Code == "DF_WARP_SELF_DEST" && i.NodeId == "shortcut_bad");
    }

    [Fact]
    public void ValidatorTreatsLiftWithoutDestinationAsNonWarpForJumpChecks()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1208u,
            DutyKey = "test_non_warp_lift",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "lift_switch",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Lift,
                    DataId = 2013731u,
                    Position = new DutyFlowVector3(0f, 10f, 0f),
                    ExpectedDestination = null,
                    TransitionMinDisplacementYalms = 0f
                },
                new DutyFlowNode
                {
                    Id = "too_far",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(200f, 10f, 0f)
                }
            ]
        };

        var res = DutyFlowValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Issues, i => i.Code == "DF_DISCONTINUOUS_NODES" && i.NodeId == "too_far");
    }

    [Fact]
    public void CatalogLoadFromDirectoriesMergesAndOverridesWithoutDuplicates()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4-df-dual-" + Guid.NewGuid().ToString("N"));
        var bundledDir = Path.Combine(tempRoot, "bundled");
        var userDir = Path.Combine(tempRoot, "user");
        Directory.CreateDirectory(bundledDir);
        Directory.CreateDirectory(userDir);
        try
        {
            var baseDoc = CreateMinimalValidDocument();
            baseDoc.DisplayName = "Bundled";
            File.WriteAllText(
                Path.Combine(bundledDir, "1040.flow.json"),
                JsonSerializer.Serialize(baseDoc, DutyFlowJsonContext.Default.DutyFlowDocument));

            var userOverride = CreateMinimalValidDocument();
            userOverride.DisplayName = "UserOverride";
            File.WriteAllText(
                Path.Combine(userDir, "1040.flow.json"),
                JsonSerializer.Serialize(userOverride, DutyFlowJsonContext.Default.DutyFlowDocument));

            var extraDoc = new DutyFlowDocument
            {
                TerritoryId = 1041u,
                ContentFinderConditionId = 7u,
                DutyKey = "user_extra",
                DisplayName = "UserExtra",
                MinLevel = 30,
                PartySize = 4,
                Nodes =
                [
                    new DutyFlowNode { Id = "a1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1f, 0f) },
                    new DutyFlowNode { Id = "a2", Kind = DutyFlowNodeKind.BossArena, Position = new DutyFlowVector3(10f, 2f, 0f) },
                ]
            };
            File.WriteAllText(
                Path.Combine(userDir, "1041.flow.json"),
                JsonSerializer.Serialize(extraDoc, DutyFlowJsonContext.Default.DutyFlowDocument));

            var catalog = new DutyFlowCatalog();
            var count = catalog.LoadFromDirectories(bundledDir, userDir);
            Assert.Equal(2, count);
            Assert.Equal(2, catalog.Documents.Count);
            Assert.True(catalog.TryGetByTerritory(1040u, out var loaded1040));
            Assert.Equal("UserOverride", loaded1040.DisplayName);
            Assert.True(catalog.TryGetByTerritory(1041u, out var loaded1041));
            Assert.Equal("UserExtra", loaded1041.DisplayName);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

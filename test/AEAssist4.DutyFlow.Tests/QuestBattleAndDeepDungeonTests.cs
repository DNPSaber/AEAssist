using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

// Unit tests for QuestBattleDataCatalog, QuestBattleRuntimeAdapter, DeepDungeonFloorCatalog, and DeepDungeonFloorPathfinder.
public sealed class QuestBattleAndDeepDungeonTests
{
    private static string FindGlobalSubdir(string subdir)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "global", subdir);
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException($"Unable to locate data/packs/_official/global/{subdir}.");
    }

    [Fact]
    public void QuestBattleDataCatalogLoadsRealFlowsAndRoleplayIds()
    {
        var dir = FindGlobalSubdir("quest-battles");
        var catalog = new QuestBattleDataCatalog();
        catalog.LoadFromDirectory(dir);

        Assert.True(catalog.IsLoaded);
        Assert.Equal(1, catalog.FlowsSchemaVersion);
        Assert.Equal(1, catalog.RoleplaySchemaVersion);
        Assert.Equal(119, catalog.Flows.Count);
        Assert.Equal(187, catalog.RoleplayActions.Count);
        Assert.Equal(20, catalog.RoleplayStatuses.Count);

        Assert.True(catalog.TryGetFlowByClassName("PincerManeuver", out var pincer));
        Assert.Equal("QuestBattle", pincer.BaseType);
        Assert.Contains(2002521u, pincer.InteractableIds);
        Assert.False(pincer.IsNpcRotationFlow);

        Assert.True(catalog.TryGetFlowByInteractableId(2002521u, out var byOid));
        Assert.Equal("PincerManeuver", byOid.ClassName);

        Assert.Contains(catalog.Flows, f => f.IsNpcRotationFlow);

        Assert.True(catalog.IsRoleplayAction(6273u));
        Assert.True(catalog.TryGetRoleplayActionName(6273u, out var actionName));
        Assert.Equal("Pummel", actionName);
        Assert.False(catalog.IsRoleplayAction(0u));
        Assert.False(catalog.IsRoleplayAction(999999u));

        Assert.True(catalog.IsRoleplayStatus(1534u));
        Assert.True(catalog.TryGetRoleplayStatusName(1534u, out var statusName));
        Assert.Equal("RolePlaying", statusName);
        Assert.True(catalog.IsRoleplayStatus(2760u));
        Assert.False(catalog.IsRoleplayStatus(0u));
    }

    [Fact]
    public void QuestBattleRuntimeAdapterMatchesByPriorityAndAdvancesInteractables()
    {
        var catalog = new QuestBattleDataCatalog();
        catalog.LoadFromDirectory(FindGlobalSubdir("quest-battles"));

        var adapter = new QuestBattleRuntimeAdapter(catalog);
        adapter.BindContentFinderCondition(100u, "PincerManeuver");
        adapter.BindTerritory(200u, "ViolatorsWillBeShot");

        // CFC binding takes priority over TerritoryId and name.
        Assert.True(adapter.TryActivate(200u, 100u, "ViolatorsWillBeShot", out var cfcSnap));
        Assert.Equal("PincerManeuver", cfcSnap.ClassName);
        Assert.True(cfcSnap.HasPendingInteractable);
        Assert.Equal(2002521u, cfcSnap.ActiveInteractableId);
        Assert.Single(adapter.GetActiveInteractableIds());

        Assert.False(adapter.AdvanceInteractable());
        Assert.True(adapter.TryGetActiveObjective(out var exhausted));
        Assert.False(exhausted.HasPendingInteractable);
        Assert.Equal(0u, exhausted.ActiveInteractableId);

        // Falls back to TerritoryId when CFC is unbound.
        Assert.True(adapter.TryMatchFlow(200u, 999u, null, out var terrFlow));
        Assert.Equal("ViolatorsWillBeShot", terrFlow.ClassName);

        // Falls back to class name / source path matching.
        Assert.True(adapter.TryMatchFlow(0u, 0u, "pincermaneuver", out var nameFlow));
        Assert.Equal("PincerManeuver", nameFlow.ClassName);

        // Roleplay queries pass through cleanly.
        Assert.True(adapter.IsRoleplayAction(6274u));
        Assert.True(adapter.IsRoleplayStatus(1534u));

        // Reset clears active state without dropping bindings.
        adapter.Reset();
        Assert.False(adapter.HasActiveFlow);
        Assert.False(adapter.TryGetActiveObjective(out _));
        Assert.Empty(adapter.GetActiveInteractableIds());
        Assert.True(adapter.TryMatchFlow(200u, 0u, null, out _));
    }

    [Fact]
    public void DeepDungeonFloorCatalogLoadsRealTrashCastsTrapsAndFloors()
    {
        var dir = FindGlobalSubdir("deepdungeon");
        var catalog = new DeepDungeonFloorCatalog();
        catalog.LoadFromDirectory(dir);

        Assert.Equal(91, catalog.TrashCasts.Count);
        Assert.True(catalog.IsKnownTrashCast(44852u));
        Assert.True(catalog.TryGetTrashCast(44852u, out var malice));
        Assert.Equal("Malice", malice.Name);
        Assert.Equal("PTFloorModule.cs", malice.Source);
        Assert.True(catalog.TryGetTrashCast(32715u, out var berserk));
        Assert.Equal("Berserk", berserk.Name);
        Assert.Equal("EOFloorModule.cs", berserk.Source);
        Assert.False(catalog.IsKnownTrashCast(0u));

        Assert.Equal(8, catalog.RevealedTrapOids.Count);
        Assert.True(catalog.IsRevealedTrapOid(2007182u));
        Assert.False(catalog.IsRevealedTrapOid(0u));
        // Real exported data/packs/_official/global/deepdungeon/traps.json currently has 0 bronzeChestOids.
        Assert.Empty(catalog.BronzeChestOids);
        Assert.Equal(6, catalog.BadTraps.Count);
        Assert.True(catalog.IsNearBadTrap(-374.9f, 302.2f, 0.5f));
        Assert.False(catalog.IsNearBadTrap(0f, 0f, 1.0f));

        Assert.Equal(40, catalog.TrapsByTerritory.Count);
        Assert.Equal(14176, catalog.TotalTerritoryTrapCount);
        Assert.NotEmpty(catalog.GetTrapsForTerritory(561u));
        Assert.Empty(catalog.GetTrapsForTerritory(999999u));

        Assert.Equal(40, catalog.FloorSetCount);
        Assert.Equal(3920, catalog.TotalFloorTrapCount);
        Assert.True(catalog.TryGetFloorObstacles("1.1", out var floor11));
        Assert.Equal(98, floor11.Count);
        Assert.True(floor11[0].R > 0f);
        Assert.False(catalog.TryGetFloorObstacles("99.99", out _));
    }

    [Fact]
    public void DeepDungeonPathfinderFindsShortestPathRespectsBlockedWallsAndUnreachableRooms()
    {
        // Build a 5x5 grid with a loop:
        //   0 - 1 - 2
        //   |       |
        //   5 - 6 - 7
        var flags = new byte[DeepDungeonFloorPathfinder.RoomCount];
        Connect(flags, 0, 1);
        Connect(flags, 1, 2);
        Connect(flags, 0, 5);
        Connect(flags, 5, 6);
        Connect(flags, 6, 7);
        Connect(flags, 2, 7);
        flags[0] |= (byte)DeepDungeonRoomFlags.Home;
        flags[2] |= (byte)DeepDungeonRoomFlags.Passage;
        flags[5] |= (byte)DeepDungeonRoomFlags.Return;

        var pathfinder = new DeepDungeonFloorPathfinder();
        Span<byte> path = stackalloc byte[DeepDungeonFloorPathfinder.RoomCount];

        // Direct shortest path: 0 -> 1 -> 2 (length 3).
        Assert.True(pathfinder.TryFindPathToPassage(flags, 0, path, out var len));
        Assert.Equal([0, 1, 2], path[..len].ToArray());

        // Block wall between 0 and 1 -> must detour 0 -> 5 -> 6 -> 7 -> 2 (length 5).
        Span<byte> blocked = stackalloc byte[DeepDungeonFloorPathfinder.RoomCount];
        blocked[0] = (byte)DeepDungeonRoomFlags.ConnectionE;
        Assert.True(pathfinder.TryFindPathToPassage(flags, 0, path, out len, blocked));
        Assert.Equal([0, 5, 6, 7, 2], path[..len].ToArray());

        // Also block wall between 6 and 7 -> room 2 becomes unreachable.
        blocked[7] = (byte)DeepDungeonRoomFlags.ConnectionW;
        Assert.False(pathfinder.TryFindPathToPassage(flags, 0, path, out len, blocked));
        Assert.Equal(0, len);

        // Return cairn at room 5 is still reachable: 0 -> 5.
        Assert.True(pathfinder.TryFindPathToReturn(flags, 0, path, out len, blocked));
        Assert.Equal([0, 5], path[..len].ToArray());

        // Same start and target returns single-element path.
        Assert.True(pathfinder.TryFindShortestPath(flags, 0, 0, path, out len));
        Assert.Equal([0], path[..len].ToArray());

        // Out-of-bounds rooms fail cleanly.
        Assert.False(pathfinder.TryFindShortestPath(flags, -1, 2, path, out len));
        Assert.False(pathfinder.TryFindShortestPath(flags, 0, 25, path, out len));

        // Open door counting matches bidirectional connections.
        Assert.Equal(2, DeepDungeonFloorPathfinder.CountOpenDoors(flags[0]));
        Assert.Equal(0, DeepDungeonFloorPathfinder.CountOpenDoors(flags[24]));
    }

    [Fact]
    public void DeepDungeonPathfinderRejectsOneWayDoorAndShortBuffer()
    {
        var flags = new byte[DeepDungeonFloorPathfinder.RoomCount];
        // Only room 0 claims East door; room 1 does NOT claim West door.
        flags[0] = (byte)DeepDungeonRoomFlags.ConnectionE;

        var pathfinder = new DeepDungeonFloorPathfinder();
        Span<byte> path = stackalloc byte[DeepDungeonFloorPathfinder.RoomCount];
        Assert.False(pathfinder.TryFindShortestPath(flags, 0, 1, path, out var len));
        Assert.Equal(0, len);

        // Complete bidirectional 0 - 1 - 2, verify output buffer too small returns false cleanly.
        Connect(flags, 0, 1);
        Connect(flags, 1, 2);
        Span<byte> tiny = stackalloc byte[2];
        Assert.False(pathfinder.TryFindShortestPath(flags, 0, 2, tiny, out len));
        Assert.Equal(0, len);
    }

    [Fact]
    public void TransformationStatusIdsOverlapRoleplayCatalogAsExpected()
    {
        var catalog = new QuestBattleDataCatalog();
        catalog.LoadFromDirectory(FindGlobalSubdir("quest-battles"));

        // Verify the 3 quest-battle transformation statuses present in both TransformationStatusCatalog and roleplay-ids.json,
        // and confirm standard CC statuses (Stun=2, Sleep=3, Bind=13) are not in roleplay-ids.json.
        uint[] expectedRoleplayTransforms = [1534u, 2760u, 2379u];
        foreach (var statusId in expectedRoleplayTransforms)
        {
            Assert.True(catalog.IsRoleplayStatus(statusId), $"Expected roleplay status {statusId} in roleplay-ids.json.");
        }

        Assert.False(catalog.IsRoleplayStatus(2u));   // Stun
        Assert.False(catalog.IsRoleplayStatus(3u));   // Sleep
        Assert.False(catalog.IsRoleplayStatus(13u));  // Bind
    }

    private static void Connect(Span<byte> flags, int a, int b)
    {
        var delta = b - a;
        if (delta == 1)
        {
            flags[a] |= (byte)DeepDungeonRoomFlags.ConnectionE;
            flags[b] |= (byte)DeepDungeonRoomFlags.ConnectionW;
        }
        else if (delta == -1)
        {
            flags[a] |= (byte)DeepDungeonRoomFlags.ConnectionW;
            flags[b] |= (byte)DeepDungeonRoomFlags.ConnectionE;
        }
        else if (delta == DeepDungeonFloorPathfinder.GridSize)
        {
            flags[a] |= (byte)DeepDungeonRoomFlags.ConnectionS;
            flags[b] |= (byte)DeepDungeonRoomFlags.ConnectionN;
        }
        else if (delta == -DeepDungeonFloorPathfinder.GridSize)
        {
            flags[a] |= (byte)DeepDungeonRoomFlags.ConnectionN;
            flags[b] |= (byte)DeepDungeonRoomFlags.ConnectionS;
        }
    }
}

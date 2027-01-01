using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

// Regression tests for DutyFlowEngine single state machine: Stop() clears references, SelectYesno failure
// does not silently skip, and 64-bit GameObjectId is preserved end-to-end.
public sealed class DutyFlowEngineTests
{
    private sealed class FakeDutyFlowPort : IDutyFlowPort
    {
        public List<ulong> InteractedObjectIds { get; } = [];
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }
        public Func<bool, DutyFlowPortResult>? OnYesNo { get; set; }

        public DutyFlowCapabilities Capabilities { get; set; } = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractedObjectIds.Add(gameObjectId);
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) =>
            OnYesNo?.Invoke(accept) ?? DutyFlowPortResult.Failed("YesNo handler unavailable");
        public Func<DutyFlowPortResult>? OnReturn { get; set; }
        public DutyFlowPortResult TryUseReturn() => OnReturn?.Invoke() ?? DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    [Fact]
    public void StopClearsAllActiveDocumentAndRoleReferences()
    {
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "stop_test",
            Nodes =
            [
                new DutyFlowNode { Id = "p1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1f, 0f) }
            ]
        };

        var validation = engine.Start(doc, DutyFlowRoleCategory.Tank, Vector3.Zero, nowSec: 0f);
        Assert.True(validation.IsValid);
        Assert.Same(doc, engine.ActiveDocument);
        Assert.NotNull(engine.ActiveRoleProfile);
        Assert.Equal(DutyFlowState.RunningNode, engine.State);

        engine.Stop();
        Assert.Equal(DutyFlowState.Idle, engine.State);
        Assert.Null(engine.ActiveDocument);
        Assert.Null(engine.ActiveRoleProfile);
        Assert.Equal(0, engine.TotalNodes);
        Assert.Equal(string.Empty, engine.CurrentNodeId);
    }

    [Fact]
    public void SelectYesNoWithoutHandlerExplicitlyFailsInsteadOfSkippingAndPasses64BitGameObjectId()
    {
        const ulong high64BitObjectId = 0x0000_0001_0000_BEEFUL;
        var port = new FakeDutyFlowPort
        {
            OnYesNo = _ => DutyFlowPortResult.Failed("SelectYesno handler unavailable")
        };
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "yesno_test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "door_1",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Door,
                    DataId = 2000123u,
                    RequiresYesNo = true,
                    Position = new DutyFlowVector3(1f, 1f, 0f),
                    MaxInteractDistanceYalms = 4f
                },
                new DutyFlowNode
                {
                    Id = "after_door",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(5f, 1f, 0f)
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        var ctx = new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1040u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerRole = DutyFlowRoleCategory.Melee,
            PlayerPosition = Vector3.Zero,
            NearbyActors = new[]
            {
                new DutyFlowActor
                {
                    GameObjectId = high64BitObjectId,
                    DataId = 2000123u,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = new Vector3(1f, 1f, 0f),
                    IsInteractable = true
                }
            }
        };

        var step = engine.Tick(in ctx);
        Assert.Equal(high64BitObjectId, Assert.Single(port.InteractedObjectIds));
        Assert.Equal(DutyFlowState.Failed, step.State);
        Assert.Equal(DutyFlowFailureReason.YesNoHandlerUnavailable, engine.FailureReason);
        Assert.Equal(0, engine.CurrentNodeIndex);
    }

    private const uint BossId = 272u;
    private static readonly DutyFlowNode BossNode = new()
    {
        Id = "boss", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = BossId,
        Position = new DutyFlowVector3(0f, 1f, 0f), WaitForParty = false
    };
    private static readonly DutyFlowNode NextNode = new() { Id = "next", Position = new DutyFlowVector3(50f, 1f, 0f) };

    private static DutyFlowEngine Started(FakeDutyFlowPort port, params DutyFlowNode[] nodes)
    {
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument { TerritoryId = 1040u, DutyKey = "test", Nodes = [.. nodes] };
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);
        return engine;
    }

    private static DutyFlowContext At(float now, params DutyFlowActor[] actors) => new()
    {
        NowSec = now, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true,
        PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = actors
    };

    private static DutyFlowActor Boss(bool dead = false, bool inCombat = true) => new()
    {
        GameObjectId = 9UL, DataId = BossId, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
        IsDead = dead, InCombat = inCombat, Position = new Vector3(0f, 1f, 3f)
    };

    private static DutyFlowStepResult Tick(DutyFlowEngine engine, DutyFlowContext ctx) => engine.Tick(in ctx);

    private static DutyFlowContext InCombat(DutyFlowContext c) => new()
    {
        NowSec = c.NowSec, TerritoryId = c.TerritoryId, InDuty = true, IsDutyStarted = true, InCombat = true,
        PlayerPosition = c.PlayerPosition, NearbyActors = c.NearbyActors
    };

    [Fact]
    public void BossNodeAdvancesOnlyAfterTheEngagedBossIsConfirmedDead()
    {
        var engine = Started(new FakeDutyFlowPort(), BossNode, NextNode);

        Tick(engine, InCombat(At(1f, Boss())));
        // 脱战但首领仍存活：首领重置，不算击杀。
        for (var now = 2f; now < 12f; now++)
            Assert.Equal("boss", Tick(engine, At(now, Boss(inCombat: false))).NodeId);

        Tick(engine, InCombat(At(12f, Boss())));
        Assert.Equal("boss", Tick(engine, At(13f, Boss(dead: true))).NodeId);
        Assert.Equal("next", Tick(engine, At(16.5f, Boss(dead: true))).NodeId);
    }

    [Fact]
    public void BossKilledBeforeCombatIsObservedStillCounts()
    {
        var engine = Started(new FakeDutyFlowPort(), BossNode, NextNode);

        Assert.Equal("boss", Tick(engine, At(1f, Boss(inCombat: false))).NodeId);
        Assert.Equal("boss", Tick(engine, At(2f, Boss(dead: true, inCombat: false))).NodeId);
        // 尸体随后消失，仍按已击杀推进。
        Assert.Equal("next", Tick(engine, At(6f)).NodeId);
    }

    [Fact]
    public void WipeKeepsTheBossNodeAndRequiresANewKill()
    {
        var engine = Started(new FakeDutyFlowPort(), BossNode, NextNode);
        Tick(engine, InCombat(At(1f, Boss())));

        var wiped = new DutyFlowContext { NowSec = 2f, TerritoryId = 1040u, InDuty = true, IsDead = true, PlayerPosition = new Vector3(0f, 1f, 0f) };
        Assert.Equal("boss", Tick(engine, wiped).NodeId);
        // 重新开始后回到场内，首领尚未出现也不能推进。
        for (var now = 10f; now < 30f; now++)
            Assert.Equal("boss", Tick(engine, At(now)).NodeId);
    }

    private static DutyFlowContext StepAt(float time, float x, float z = 0f) =>
        At(time) with { PlayerPosition = new Vector3(x, 1f, z) };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecoveryUsesTheConfirmedCheckpointAndClearedCorridor(bool wipe)
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode { Id = "entry", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.ManualSignal, Position = new(0f, 1f, 0f) },
            new DutyFlowNode { Id = "gate", Position = new(6f, 1f, 0f), IsCheckpoint = true },
            new DutyFlowNode { Id = "cleared", Position = new(25f, 1f, 0f) },
            new DutyFlowNode { Id = "pack", Position = new(55f, 1f, 0f) });

        Tick(engine, At(1f) with { ManualWaitSignal = true });
        Assert.Equal(-1, engine.LastReachedCheckpointNodeIndex);
        Tick(engine, StepAt(2f, 6f));
        Assert.Equal(1, engine.LastReachedCheckpointNodeIndex);
        Assert.Equal("pack", Tick(engine, StepAt(3f, 25f)).NodeId);
        Tick(engine, StepAt(4f, 52f) with { IsDead = true, IsDutyStarted = !wipe });
        Tick(engine, At(5f) with { IsDead = true, IsDutyStarted = !wipe });
        var revived = Tick(engine, At(6f));
        Assert.Equal(3, engine.LastPreDeathNodeIndex);
        Assert.Equal("pack", revived.NodeId);
        Assert.Equal(new Vector3(55f, 1f, 0f), revived.MoveRequest.TargetPosition);
        Assert.False(engine.GetDebugSnapshot(Vector3.Zero, 6f).RecoveringFromDeath);

        engine.Stop();
        Assert.Equal(-1, engine.LastPreDeathNodeIndex);
        Assert.Equal(-1, engine.LastReachedCheckpointNodeIndex);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameSectionReviveIgnoresForwardPortalsAfterUnlockingACheckpoint(bool entranceAvailable)
    {
        var port = new FakeDutyFlowPort();
        var engine = Started(port,
            new DutyFlowNode { Id = "gate", Position = new(0, 1, 0), IsCheckpoint = true },
            NextNode);
        Assert.Equal("next", Tick(engine, At(1f)).NodeId);
        Assert.Equal(0, engine.LastReachedCheckpointNodeIndex);
        Tick(engine, StepAt(2f, 42f) with { IsDead = true });
        var portal = new DutyFlowActor
        {
            GameObjectId = 51UL, DataId = 2010000u, Kind = DutyFlowActorKind.Shortcut,
            Position = new(42, 1, 0), IsInteractable = true
        };
        var entrance = new DutyFlowActor
        {
            GameObjectId = 52UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut,
            Position = new(43, 1, 0), IsInteractable = entranceAvailable
        };
        var revived = Tick(engine, At(3f, portal, entrance) with { PlayerPosition = portal.Position });
        if (entranceAvailable)
            Assert.Equal(entrance.GameObjectId, Assert.Single(port.InteractedObjectIds));
        else
        {
            Assert.Empty(port.InteractedObjectIds);
            Assert.Equal("next", revived.NodeId);
            Assert.False(engine.GetDebugSnapshot(portal.Position, 3f).RecoveringFromDeath);
        }
    }

    [Fact]
    public void RespawnAcrossTheBossRoomRetainsTheDefeatedBossCheckpoint()
    {
        var port = new FakeDutyFlowPort();
        var arena = new DutyFlowNode
        {
            Id = "boss", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = BossId,
            Position = new(0, 1, 0), WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new(0, 1, 0), Radius = 24f }
        };
        var engine = Started(port, arena, NextNode);
        var farSide = new Vector3(17f, 1f, 0f);
        Tick(engine, InCombat(At(1f, Boss())) with { PlayerPosition = farSide });
        Tick(engine, At(2f, Boss(dead: true)) with { PlayerPosition = farSide });
        Assert.Equal("next", Tick(engine, At(6f, Boss(dead: true)) with { PlayerPosition = farSide }).NodeId);
        Assert.Equal(0, engine.LastReachedCheckpointNodeIndex);
        Tick(engine, StepAt(7f, 44f) with { IsDead = true });
        var revived = Tick(engine, StepAt(8f, -17f));
        Assert.Equal("next", revived.NodeId);
        Assert.Equal(0, engine.LastReachedCheckpointNodeIndex);
        Assert.Empty(port.InteractedObjectIds);
    }

    [Fact]
    public void RecoveryRetainsTheTurnAfterACheckpoint()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode { Id = "gate", Position = new(0f, 1f, 0f), IsCheckpoint = true },
            new DutyFlowNode { Id = "corner", Position = new(18f, 1f, 0f) },
            new DutyFlowNode { Id = "pack", Position = new(18f, 1f, 22f) });
        Tick(engine, At(1f));
        Assert.Equal("pack", Tick(engine, StepAt(2f, 18f)).NodeId);
        Tick(engine, StepAt(3f, 18f, 20f) with { IsDead = true });
        var revived = Tick(engine, At(4f));
        Assert.Equal("corner", revived.NodeId);
        Assert.Equal(new Vector3(18f, 1f, 0f), revived.MoveRequest.TargetPosition);
    }

    [Fact]
    public void CheckpointDoesNotCutAcrossAnUnclearedLoop()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode { Id = "gate", Position = new(0f, 1f, 0f), IsCheckpoint = true },
            new DutyFlowNode { Id = "corner", Position = new(18f, 1f, 0f) },
            new DutyFlowNode { Id = "bend", Position = new(18f, 1f, 18f) },
            new DutyFlowNode { Id = "pack", Position = new(1f, 1f, 6f) });
        Tick(engine, At(1f));
        Tick(engine, StepAt(2f, 18f));
        Assert.Equal("pack", Tick(engine, StepAt(3f, 18f, 18f)).NodeId);
        Tick(engine, StepAt(4f, 3f, 7f) with { IsDead = true });
        var revived = Tick(engine, At(5f));
        Assert.Equal("corner", revived.NodeId);
        Assert.Equal(new Vector3(18f, 1f, 0f), revived.MoveRequest.TargetPosition);
    }

    [Fact]
    public void CheckpointPreservesTheFirstUphillLegAfterDeath()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode { Id = "gate", Position = new(0f, 1f, 0f), IsCheckpoint = true },
            new DutyFlowNode { Id = "incline", Position = new(20f, 9f, 0f) },
            new DutyFlowNode { Id = "pack", Position = new(40f, 9f, 0f) });
        Tick(engine, At(1f));
        Assert.Equal("pack", Tick(engine, At(2f) with { PlayerPosition = new(20f, 9f, 0f) }).NodeId);
        Tick(engine, At(3f) with { PlayerPosition = new(37f, 9f, 0f), IsDead = true });
        var revived = Tick(engine, At(4f));
        Assert.Equal("incline", revived.NodeId);
        Assert.Equal(new Vector3(20, 9, 0), revived.MoveRequest.TargetPosition);
    }

    [Fact]
    public void AStationaryRespawnCannotBypassAnUphillSwitchback()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode
            {
                Id = "gate", Position = new(0, 1, 0), IsCheckpoint = true,
                Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.ManualSignal
            },
            new DutyFlowNode { Id = "incline", Position = new(30, 9, 0) },
            new DutyFlowNode { Id = "pack", Position = new(8, 1, 5) });
        Tick(engine, At(1f) with { ManualWaitSignal = true });
        Assert.Equal("pack", Tick(engine, At(2f) with { PlayerPosition = new(30, 9, 0) }).NodeId);
        Tick(engine, StepAt(3f, 8, 5) with { IsDead = true });
        foreach (var now in new[] { 4f, 5f })
        {
            var revived = Tick(engine, At(now));
            Assert.Equal("incline", revived.NodeId);
            Assert.Equal(new Vector3(30, 9, 0), revived.MoveRequest.TargetPosition);
        }
    }

    [Fact]
    public void AShortcutToACheckpointKeepsTheFirstCornerAfterReloadingLinkedNodes()
    {
        var port = new FakeDutyFlowPort();
        var gate = new DutyFlowNode { Id = "gate", Position = new(0, 1, 0), IsCheckpoint = true, NextNodeId = "corner" };
        var bend = new DutyFlowNode { Id = "bend", Position = new(18, 1, 18), NextNodeId = "pack" };
        var corner = new DutyFlowNode { Id = "corner", Position = new(18, 1, 0), NextNodeId = "bend" };
        var pack = new DutyFlowNode { Id = "pack", Position = new(1, 1, 6) };
        var doc = new DutyFlowDocument { TerritoryId = 1040, DutyKey = "test", Nodes = [gate, bend, corner, pack] };
        var engine = Started(port, gate, bend, corner, pack);
        Assert.Equal("corner", Tick(engine, At(1f)).NodeId);
        Assert.Equal("bend", Tick(engine, StepAt(2f, 18)).NodeId);
        Assert.Equal("pack", Tick(engine, StepAt(3f, 18, 18)).NodeId);
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Melee, 3, StepAt(4f, 18, 18)).IsValid);
        Assert.Equal(0, engine.LastReachedCheckpointNodeIndex);
        Tick(engine, StepAt(5f, 3, 7) with { IsDead = true });
        var shortcut = new DutyFlowActor
        {
            GameObjectId = 0x1_0000_005FUL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut,
            Position = new(-100, 1, 0), IsInteractable = true
        };
        Tick(engine, At(6f, shortcut) with { PlayerPosition = shortcut.Position });
        Assert.Single(port.InteractedObjectIds);
        Tick(engine, At(7f) with { PlayerPosition = shortcut.Position, IsBetweenAreas = true });
        var landing = Tick(engine, At(8f));
        Assert.Equal("corner", landing.NodeId);
        Assert.Equal(new Vector3(18, 1, 0), landing.MoveRequest.TargetPosition);
    }

    [Fact]
    public void SkippingARemotelyDefeatedBossDoesNotMarkItsRoomAsReached()
    {
        var boss = new DutyFlowNode
        {
            Id = "room", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = BossId,
            Position = new(150, 1, 0), WaitForParty = false
        };
        var doc = new DutyFlowDocument { TerritoryId = 1040, DutyKey = "test", Nodes = [boss, NextNode] };
        var engine = new DutyFlowEngine(new FakeDutyFlowPort());
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Melee, 0, At(1f), [BossId]).IsValid);
        Assert.Equal("next", Tick(engine, At(2f)).NodeId);
        Assert.Equal(-1, engine.LastReachedCheckpointNodeIndex);
    }

    [Fact]
    public void TimedOutWaitDoesNotUnlockAnUnconfirmedCheckpoint()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode
            {
                Id = "gate", Position = new(0f, 1f, 0f), Kind = DutyFlowNodeKind.Wait, IsCheckpoint = true,
                WaitCondition = DutyFlowWaitCondition.ManualSignal, WaitTimeoutSec = 2f, ContinueOnTimeout = true
            },
            new DutyFlowNode { Id = "pack", Position = new(18f, 1f, 0f) });
        Tick(engine, At(1f));
        Assert.Equal("pack", Tick(engine, At(4f)).NodeId);
        Assert.Equal(-1, engine.LastReachedCheckpointNodeIndex);
    }

    [Fact]
    public void RepeatedDeathKeepsReachedWaypointsAndManualJumpClearsInteractionState()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode { Id = "route", Position = new(30f, 1f, 0f), Waypoints = [new(10f, 1f, 0f), new(20f, 1f, 0f)] },
            new DutyFlowNode { Id = "door", Kind = DutyFlowNodeKind.Interactable, Position = new(40f, 1f, 0f), DataId = 7u });
        Tick(engine, StepAt(1f, 10f));
        Tick(engine, StepAt(2f, 10f) with { IsDead = true });
        Tick(engine, StepAt(3f, 10f) with { IsDead = true });
        var next = Tick(engine, StepAt(4f, 10f));
        Assert.Equal(new Vector3(20f, 1f, 0f), next.MoveRequest.TargetPosition);

        var door = new DutyFlowActor
        {
            GameObjectId = 0x1_0000_0001UL, DataId = 7u, Kind = DutyFlowActorKind.Interactable,
            Position = new(40f, 1f, 0f), IsInteractable = true
        };
        Assert.True(engine.JumpToNode(1, door.Position, 5f));
        Tick(engine, At(6f, door) with { PlayerPosition = door.Position });
        Assert.Equal(door.GameObjectId, engine.GetDebugSnapshot(door.Position, 6f).ActiveInteractGameObjectId);
        Assert.True(engine.JumpToNode(0, Vector3.Zero, 7f));
        var snapshot = engine.GetDebugSnapshot(Vector3.Zero, 7f);
        Assert.Equal(0UL, snapshot.ActiveInteractGameObjectId);
        Assert.False(snapshot.InteractSubmitted);
        Assert.Equal(0, snapshot.WaypointIndex);
        Assert.Equal(-1, snapshot.LastPreDeathNodeIndex);
        Assert.Equal(new Vector3(10f, 1f, 0f), Tick(engine, At(8f)).MoveRequest.TargetPosition);
    }

    [Fact]
    public void RecoveryUsesTheLiveShortcutEvenWhenFloorsOverlapWithinFifteenYalms()
    {
        var port = new FakeDutyFlowPort();
        var engine = Started(port,
            new DutyFlowNode { Id = "entry", Position = new(0f, 1f, 0f) },
            new DutyFlowNode { Id = "lift", Kind = DutyFlowNodeKind.Transition, Position = new(22f, 1f, 0f), ExpectedDestination = new(0f, 9f, 0f) },
            new DutyFlowNode { Id = "pack", Position = new(0f, 9f, 0f) });
        var upper = new Vector3(0f, 9f, 0f);
        Assert.True(engine.JumpToNode(2, upper, 0f));
        Tick(engine, At(1f) with { PlayerPosition = upper, IsDead = true });
        var shortcut = new DutyFlowActor
        {
            GameObjectId = 0x1_0000_005FUL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut,
            Position = new(0f, 1f, 0f), IsInteractable = true
        };
        var revived = Tick(engine, At(2f, shortcut));
        Assert.Equal(shortcut.GameObjectId, Assert.Single(port.InteractedObjectIds));
        Assert.False(revived.MoveRequest.IsActive);
        Assert.True(engine.GetDebugSnapshot(shortcut.Position, 2f).RecoveringFromDeath);
        Tick(engine, At(3f) with { IsBetweenAreas = true });
        Tick(engine, At(4f));
        Assert.True(engine.GetDebugSnapshot(shortcut.Position, 4f).RecoveringFromDeath);
        var landing = Tick(engine, At(5f) with { PlayerPosition = upper });
        Assert.False(engine.GetDebugSnapshot(upper, 5f).RecoveringFromDeath);
        Assert.Equal(DutyFlowState.Completed, landing.State);
        Assert.Single(port.InteractedObjectIds);
    }

    [Fact]
    public void ReloadRemapsOnlyAnUnchangedCheckpointBeforeTheResumeNode()
    {
        var checkpoint = new DutyFlowNode { Id = "gate", IsCheckpoint = true, Position = new(0f, 1f, 0f) };
        var engine = Started(new FakeDutyFlowPort(), checkpoint, NextNode);
        Tick(engine, At(1f));
        Assert.Equal(0, engine.LastReachedCheckpointNodeIndex);
        var reloaded = new DutyFlowDocument
        {
            TerritoryId = 1040u, DutyKey = "test",
            Nodes = [new DutyFlowNode { Id = "start", Position = new(-15f, 1f, 0f) }, checkpoint, NextNode]
        };
        Assert.True(engine.ResumeWithDocument(reloaded, DutyFlowRoleCategory.Melee, 2, At(2f)).IsValid);
        Assert.Equal(1, engine.LastReachedCheckpointNodeIndex);
        Assert.True(engine.ResumeWithDocument(reloaded, DutyFlowRoleCategory.Melee, 0, At(3f)).IsValid);
        Assert.Equal(-1, engine.LastReachedCheckpointNodeIndex);
    }

    [Fact]
    public void SkippedOptionalStepDoesNotUnlockItsCheckpoint()
    {
        var engine = Started(new FakeDutyFlowPort(),
            new DutyFlowNode
            {
                Id = "missing", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Chest,
                IsCheckpoint = true, Position = new(0f, 1f, 0f), Optional = true, MissingSkipTimeoutSec = 1f
            }, NextNode);
        for (var i = 1; i <= 8; i++)
            Tick(engine, At(i));
        Assert.Equal("next", engine.CurrentNodeId);
        Assert.Equal(-1, engine.LastReachedCheckpointNodeIndex);
    }

    [Fact]
    public void UnengagedBossFailsWithAReasonInsteadOfWaitingForever()
    {
        var engine = Started(new FakeDutyFlowPort(), BossNode, NextNode);
        for (var now = 1f; now < 130f; now++)
            Tick(engine, At(now, Boss(inCombat: false)));

        Assert.Equal(DutyFlowState.Failed, engine.State);
        Assert.Equal(DutyFlowFailureReason.WaitTimeout, engine.FailureReason);
        Assert.Contains("not engaged", engine.FailureDetail);
    }

    [Fact]
    public void InteractionAdvancesWhenTheObjectIsGoneNotWhenTheRequestIsSent()
    {
        var key = new DutyFlowNode { Id = "key", Kind = DutyFlowNodeKind.Interactable, DataId = 2000302u, Position = new DutyFlowVector3(1f, 1f, 0f) };
        var port = new FakeDutyFlowPort();
        var engine = Started(port, key, NextNode);
        var item = new DutyFlowActor { GameObjectId = 5UL, DataId = 2000302u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(1f, 1f, 0f) };

        Assert.Equal("key", Tick(engine, At(1f, item)).NodeId);
        Assert.Equal("key", Tick(engine, At(2f, item)).NodeId);
        Assert.Single(port.InteractedObjectIds);
        Assert.Equal("key", Tick(engine, At(4.5f, item)).NodeId);
        Assert.Equal(2, port.InteractedObjectIds.Count);
        Assert.Equal("next", Tick(engine, At(5f)).NodeId);
    }

    [Fact]
    public void InteractionWithoutAnyEffectTimesOut()
    {
        var key = new DutyFlowNode { Id = "key", Kind = DutyFlowNodeKind.Interactable, DataId = 2000302u, Position = new DutyFlowVector3(1f, 1f, 0f) };
        var engine = Started(new FakeDutyFlowPort(), key, NextNode);
        var item = new DutyFlowActor { GameObjectId = 5UL, DataId = 2000302u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(1f, 1f, 0f) };

        for (var now = 1f; now < 20f; now++)
            Tick(engine, At(now, item));

        Assert.Equal(DutyFlowFailureReason.InteractTimeout, engine.FailureReason);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnInteractionInterruptedByCombatIsResumedAfterwards(bool pickedUpDuringCombat)
    {
        var key = new DutyFlowNode { Id = "key", Kind = DutyFlowNodeKind.Interactable, DataId = 2000302u, Position = new DutyFlowVector3(1f, 1f, 0f) };
        var port = new FakeDutyFlowPort();
        var engine = Started(port, key, NextNode);
        var item = new DutyFlowActor { GameObjectId = 5UL, DataId = 2000302u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(1f, 1f, 0f) };

        Tick(engine, At(1f, item));
        // 战斗比交互超时更久，期间被拉离物件。
        for (var now = 2f; now < 60f; now++)
            Tick(engine, InCombat(At(now, item)));

        if (pickedUpDuringCombat)
        {
            Assert.Equal("next", Tick(engine, At(60f)).NodeId);
            return;
        }

        var away = new DutyFlowContext
        {
            NowSec = 60f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(20f, 1f, 0f), NearbyActors = new[] { item }
        };
        Assert.True(Tick(engine, away).MoveRequest.IsActive);
        // 刚回到交互距离先停步静置 0.25s 再提交交互。
        Assert.False(Tick(engine, At(63f, item)).MoveRequest.IsActive);
        Tick(engine, At(63.3f, item));
        Assert.Equal(2, port.InteractedObjectIds.Count);
        Assert.Equal("next", Tick(engine, At(64f)).NodeId);
    }

    [Theory]
    [InlineData(BossId)]
    [InlineData(0u)]
    public void ABossPulledByTeammatesIsStillWalkedToAndItsKillCounts(uint bossDataId)
    {
        var node = new DutyFlowNode
        {
            Id = "boss", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = bossDataId,
            Position = new DutyFlowVector3(0f, 1f, 0f), WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(0f, 1f, 0f), Radius = 15f }
        };
        var engine = Started(new FakeDutyFlowPort(), node, NextNode);

        DutyFlowContext Fighting(float now, float x) => new()
        {
            NowSec = now, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerPosition = new Vector3(x, 1f, 0f), NearbyActors = new[] { Boss() }
        };

        if (bossDataId != 0u)
            Assert.True(Tick(engine, Fighting(1f, 30f)).MoveRequest.IsActive);
        Assert.False(Tick(engine, Fighting(2f, 10f)).MoveRequest.IsActive);
        Tick(engine, At(3f, Boss(dead: true)));
        Assert.Equal("next", Tick(engine, At(7f, Boss(dead: true))).NodeId);
    }

    [Fact]
    public void ApproachingAPullIsNotBlockedByDistantEnemiesAndClearsThemOnArrival()
    {
        var engine = Started(new FakeDutyFlowPort(), new DutyFlowNode { Id = "pull", Position = new DutyFlowVector3(40f, 1f, 0f) }, NextNode);
        var mob = new DutyFlowActor { GameObjectId = 7UL, DataId = 1u, Kind = DutyFlowActorKind.Enemy, IsHostile = true, Position = new Vector3(42f, 1f, 0f) };

        Assert.True(Tick(engine, At(1f, mob)).MoveRequest.IsActive);
        var arrived = new DutyFlowContext { NowSec = 2f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(40f, 1f, 0f), NearbyActors = new[] { mob } };
        var held = Tick(engine, arrived);
        Assert.Equal("pull", held.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, held.State);
    }

    [Fact]
    public void ANodeOnAnotherFloorIsNotTreatedAsReached()
    {
        var engine = Started(new FakeDutyFlowPort(), new DutyFlowNode { Id = "below", Position = new DutyFlowVector3(0f, -18.8f, 0f) }, NextNode);
        var step = Tick(engine, At(1f));
        Assert.Equal("below", step.NodeId);
        Assert.True(step.MoveRequest.IsActive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReturnNodesWalkWhenADestinationIsKnownAndAreRefusedUpFrontOtherwise(bool hasDestination)
    {
        var node = new DutyFlowNode
        {
            Id = "return", Kind = DutyFlowNodeKind.Transition, UseReturnSpell = true, Position = new DutyFlowVector3(0f, 1f, 0f),
            ExpectedDestination = hasDestination ? new DutyFlowVector3(60f, 1f, 0f) : null
        };
        var engine = new DutyFlowEngine(new FakeDutyFlowPort { Capabilities = DutyFlowCapabilities.None });
        var doc = new DutyFlowDocument { TerritoryId = 1040u, DutyKey = "test", Nodes = [node] };

        var started = engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f);

        Assert.Equal(hasDestination, started.IsValid);
        if (hasDestination)
            Assert.Equal(new Vector3(60f, 1f, 0f), Tick(engine, At(1f)).MoveRequest.TargetPosition);
        else
            Assert.Contains(started.Issues, i => i.Code == "DF_CAPABILITY_RETURN");
    }

    private static readonly DutyFlowNode DoorNode = new()
    {
        Id = "door", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Door, DataId = 5u,
        Position = new DutyFlowVector3(1f, 1f, 0f), MaxInteractDistanceYalms = 4f, InteractTimeoutSec = 15f
    };

    private static DutyFlowActor Door(bool closed = true) => new()
    {
        GameObjectId = 50UL, DataId = 5u, Kind = DutyFlowActorKind.Interactable, Position = new Vector3(1f, 1f, 0f), IsInteractable = closed
    };

    private static DutyFlowContext With(DutyFlowContext c, bool busy = false, bool dialog = false, bool inCombat = false, Vector3? position = null) => new()
    {
        NowSec = c.NowSec, TerritoryId = c.TerritoryId, InDuty = true, IsDutyStarted = true, InCombat = inCombat,
        IsPlayerBusy = busy, IsYesNoOpen = dialog, PlayerPosition = position ?? c.PlayerPosition, NearbyActors = c.NearbyActors
    };

    [Fact]
    public void AnInteractionFinishingAfterTheRetryDeadlineStillCounts()
    {
        var port = new FakeDutyFlowPort();
        var engine = Started(port, DoorNode, NextNode);
        Tick(engine, At(1f, Door()));
        Tick(engine, With(At(15f, Door()), busy: true));
        Assert.Equal(DutyFlowState.Interacting, Tick(engine, With(At(17f, Door()), busy: true)).State);
        Assert.Equal("next", Tick(engine, At(18f, Door(closed: false))).NodeId);
        Assert.Single(port.InteractedObjectIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InterruptedInteractionsShareOneRetryDeadlineAcrossPauses(bool optional)
    {
        var port = new FakeDutyFlowPort();
        var node = new DutyFlowNode
        {
            Id = "key", Kind = DutyFlowNodeKind.Interactable, DataId = 5u, Optional = optional,
            Position = new DutyFlowVector3(1f, 1f, 0f), InteractTimeoutSec = 8f
        };
        var engine = Started(port, node, NextNode);
        Tick(engine, At(0f, Door()));
        Tick(engine, With(At(1f, Door()), busy: true));
        Tick(engine, At(4f, Door()));
        Tick(engine, With(At(5f, Door()), busy: true));
        engine.Pause(5.5f);
        engine.Resume(At(35.5f).PlayerPosition, 35.5f);

        Assert.Equal(DutyFlowState.Interacting, Tick(engine, At(37.9f, Door())).State);
        var last = Tick(engine, At(38f, Door()));
        if (optional)
            Assert.Equal("next", last.NodeId);
        else
            Assert.Equal(DutyFlowFailureReason.InteractTimeout, last.FailureReason);
        Assert.Equal([50UL, 50UL], port.InteractedObjectIds);
    }

    [Fact]
    public void ADialogTheFlowDidNotDeclareIsAnsweredWhileWaitingForTheDoor()
    {
        var answers = 0;
        var port = new FakeDutyFlowPort { OnYesNo = _ => { answers++; return DutyFlowPortResult.Waiting(); } };
        var engine = Started(port, DoorNode, NextNode);

        Tick(engine, At(1f, Door()));
        Assert.Equal(0, answers);
        Tick(engine, With(At(1.5f, Door()), busy: true, dialog: true));
        Assert.Equal(1, answers);
        Assert.Equal("door", engine.CurrentNodeId);
        Tick(engine, At(3f, Door(closed: false)));
        Assert.Equal("next", engine.CurrentNodeId);
    }

    [Fact]
    public void ADialogThatNeverClosesTimesOutInsteadOfWaitingForever()
    {
        var port = new FakeDutyFlowPort { OnYesNo = _ => DutyFlowPortResult.Waiting() };
        var engine = Started(port, DoorNode, NextNode);
        Tick(engine, At(1f, Door()));
        for (var now = 1.5f; now < 20f && engine.State != DutyFlowState.Failed; now += 0.5f)
            Tick(engine, With(At(now, Door()), busy: true, dialog: true));
        Assert.Equal(DutyFlowFailureReason.InteractTimeout, engine.FailureReason);
    }

    [Fact]
    public void AMissingDeclaredDialogIsRequestedAgain()
    {
        var port = new FakeDutyFlowPort { OnYesNo = _ => DutyFlowPortResult.Waiting() };
        var node = new DutyFlowNode
        {
            Id = "door", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Door, DataId = 5u, RequiresYesNo = true,
            Position = new DutyFlowVector3(1f, 1f, 0f), MaxInteractDistanceYalms = 4f, InteractTimeoutSec = 15f
        };
        var engine = Started(port, node, NextNode);
        Tick(engine, At(1f, Door()));
        Tick(engine, At(3f, Door()));
        Assert.Single(port.InteractedObjectIds);
        Tick(engine, At(4.5f, Door()));
        Assert.Equal(2, port.InteractedObjectIds.Count);
        port.OnYesNo = _ => DutyFlowPortResult.Succeeded;
        Tick(engine, At(5f, Door()));
        Assert.Equal("door", engine.CurrentNodeId);
        Tick(engine, At(5.5f, Door(closed: false)));
        Assert.Equal("next", engine.CurrentNodeId);
    }

    [Fact]
    public void AnNpcNodeAdvancesImmediatelyAfterYesNoConfirmation()
    {
        var port = new FakeDutyFlowPort { OnYesNo = _ => DutyFlowPortResult.Succeeded };
        var npcNode = new DutyFlowNode
        {
            Id = "npc", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Npc, DataId = 9u, RequiresYesNo = true,
            Position = new DutyFlowVector3(1f, 1f, 0f), MaxInteractDistanceYalms = 4f, InteractTimeoutSec = 15f
        };
        var npc = new DutyFlowActor
        {
            GameObjectId = 90UL, DataId = 9u, Kind = DutyFlowActorKind.Npc, Position = new Vector3(1f, 1f, 0f), IsInteractable = true
        };
        var engine = Started(port, npcNode, NextNode);

        Tick(engine, At(1f, npc));
        Assert.Equal("next", engine.CurrentNodeId);
    }

    private static DutyFlowNode ReturnNode(DutyFlowVector3? destination) => new()
    {
        Id = "return", Kind = DutyFlowNodeKind.Transition, UseReturnSpell = true, Position = new DutyFlowVector3(0f, 1f, 0f),
        ExpectedDestination = destination, TransitionTimeoutSec = 20f
    };

    [Fact]
    public void ReturnWaitsOutCombatRetriesAnInterruptedCastAndAdvancesAfterLanding()
    {
        var uses = 0;
        var port = new FakeDutyFlowPort { OnReturn = () => { uses++; return DutyFlowPortResult.Succeeded; } };
        var engine = Started(port, ReturnNode(null), NextNode);

        Assert.Equal(DutyFlowState.CombatHold, Tick(engine, With(At(1f), inCombat: true)).State);
        Assert.Equal(0, uses);
        Tick(engine, At(2f));
        Tick(engine, With(At(4f), busy: true));
        Tick(engine, At(6f));
        Assert.Equal(1, uses);
        // 读条结束 3 秒后人还在原地：被打断，重新使用。
        Tick(engine, At(7.5f));
        Assert.Equal(2, uses);
        Tick(engine, With(At(12f), busy: true));
        Tick(engine, With(At(13f), position: new Vector3(-80f, 1f, 0f)));
        Assert.Equal("next", engine.CurrentNodeId);
        Assert.Equal(2, uses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReturnThatStaysUnavailableWalksToTheKnownLandingOrStops(bool hasDestination)
    {
        var port = new FakeDutyFlowPort { OnReturn = () => DutyFlowPortResult.Waiting("cooldown") };
        var engine = Started(port, ReturnNode(hasDestination ? new DutyFlowVector3(60f, 1f, 0f) : null), NextNode);
        DutyFlowStepResult step = default;
        for (var now = 1f; now < 25f; now += 0.5f)
            step = Tick(engine, At(now));

        if (hasDestination)
            Assert.Equal(new Vector3(60f, 1f, 0f), step.MoveRequest.TargetPosition);
        else
            Assert.Equal(DutyFlowFailureReason.TransitionTimeout, engine.FailureReason);
    }

    [Fact]
    public void BossArenaOutsideCombatWithTrashMobsHoldsInPlaceInsteadOfRushingBoss()
    {
        var bossNode = new DutyFlowNode
        {
            Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = BossId,
            Position = new DutyFlowVector3(80f, 1f, 0f), WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(80f, 1f, 0f), Radius = 15f }
        };
        var engine = Started(new FakeDutyFlowPort(), bossNode, NextNode);
        var trash = new DutyFlowActor
        {
            GameObjectId = 701UL, DataId = 999u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            InCombat = true, Position = new Vector3(12f, 1f, 0f)
        };
        var idleBoss = new DutyFlowActor
        {
            GameObjectId = 9UL, DataId = BossId, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            IsBoss = true, InCombat = false, Position = new Vector3(80f, 1f, 0f)
        };

        var fightingTrash = new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true, InCombat = true,
            EncounterInBossBattle = false, PlayerPosition = new Vector3(10f, 1f, 0f),
            NearbyActors = new[] { trash, idleBoss }
        };
        var held = Tick(engine, fightingTrash);
        Assert.Equal("boss_2", held.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, held.State);
        Assert.False(held.MoveRequest.IsActive);
        Assert.True(held.CombatAnchor.IsNonBossCombatHold);
        Assert.False(held.CombatAnchor.IsBossArena);
        Assert.False(held.CombatAnchor.IsInsideBossArena);

        // 脱战并过防抖后恢复跑向 Boss 房，绝不跳过未击败的 boss_2。
        var outOfCombat1 = new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(10f, 1f, 0f), NearbyActors = new[] { idleBoss }
        };
        Tick(engine, outOfCombat1);
        var resumed = Tick(engine, outOfCombat1 with { NowSec = 3f });
        Assert.Equal("boss_2", resumed.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, resumed.State);
        Assert.True(resumed.MoveRequest.IsActive);
    }

    [Fact]
    public void BossArenaOutsideNpcTankEngagedWithTrashMobsHoldsInPlaceInsteadOfRushingBoss()
    {
        var bossNode = new DutyFlowNode
        {
            Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = BossId,
            Position = new DutyFlowVector3(80f, 1f, 0f), WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(80f, 1f, 0f), Radius = 15f }
        };
        var engine = Started(new FakeDutyFlowPort(), bossNode, NextNode);
        var npcTank = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Tank,
            Position = new Vector3(12f, 1f, 0f), InCombat = true, IsNpcBuddy = true
        };
        var trash = new DutyFlowActor
        {
            GameObjectId = 702UL, DataId = 999u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            InCombat = true, Position = new Vector3(14f, 1f, 0f)
        };
        var idleBoss = new DutyFlowActor
        {
            GameObjectId = 9UL, DataId = BossId, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            IsBoss = true, InCombat = false, Position = new Vector3(80f, 1f, 0f)
        };

        var ctx = new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true,
            InCombat = false, EncounterInBossBattle = false, PlayerRole = DutyFlowRoleCategory.Melee,
            PlayerPosition = new Vector3(10f, 1f, 0f),
            PartyActors = new[] { npcTank },
            NearbyActors = new[] { trash, idleBoss }
        };
        var held = Tick(engine, ctx);
        Assert.Equal("boss_2", held.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, held.State);
        Assert.False(held.MoveRequest.IsActive);
        Assert.True(held.CombatAnchor.IsNonBossCombatHold);
        Assert.False(held.CombatAnchor.IsBossArena);

        var cleared = ctx with { NowSec = 2f, PartyActors = new[] { npcTank with { InCombat = false } }, NearbyActors = new[] { idleBoss } };
        Tick(engine, cleared);
        var resumed = Tick(engine, cleared with { NowSec = 3f });
        Assert.Equal("boss_2", resumed.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, resumed.State);
        Assert.True(resumed.MoveRequest.IsActive);
    }

    [Fact]
    public void BossArenaOutsideCombatWithBossAlreadyEngagedStillRushesIntoArena()
    {
        var bossNode = new DutyFlowNode
        {
            Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = BossId,
            Position = new DutyFlowVector3(80f, 1f, 0f), WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(80f, 1f, 0f), Radius = 15f }
        };
        var engine = Started(new FakeDutyFlowPort(), bossNode, NextNode);
        var engagedBoss = new DutyFlowActor
        {
            GameObjectId = 9UL, DataId = BossId, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            IsBoss = true, InCombat = true, Position = new Vector3(80f, 1f, 0f)
        };

        var ctx = new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true, InCombat = true,
            EncounterInBossBattle = true, PlayerPosition = new Vector3(50f, 1f, 0f),
            NearbyActors = new[] { engagedBoss }
        };
        var step = Tick(engine, ctx);
        Assert.Equal("boss_2", step.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, step.State);
        Assert.True(step.MoveRequest.IsActive);
        Assert.True(step.CombatAnchor.IsBossArena);
        Assert.False(step.CombatAnchor.IsNonBossCombatHold);
    }
}

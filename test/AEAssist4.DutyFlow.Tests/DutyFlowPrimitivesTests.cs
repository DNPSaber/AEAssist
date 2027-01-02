using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>副本流程新原语测试：可选交互跳过、绕过导航网格直走转场、波次脱战宽限、进战等待条件与校验器约束。</summary>
public sealed class DutyFlowPrimitivesTests
{
    private readonly record struct SkippedNodeRecord(int NodeIndex, string NodeId, DutyFlowNodeKind Kind, string Reason);

    private sealed class FakeDutyFlowPort : IDutyFlowPort
    {
        public List<ulong> InteractedObjectIds { get; } = [];
        public List<SkippedNodeRecord> SkippedNodes { get; } = [];
        public List<(bool Active, bool SuspendAutoTarget)> CombatStateHistory { get; } = [];
        public bool LastCombatActive { get; private set; }
        public bool LastSuspendAutoTarget { get; private set; }
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }
        public Func<bool, DutyFlowPortResult>? OnYesNo { get; set; }
        public Func<DutyFlowPortResult>? OnReturn { get; set; }

        public DutyFlowCapabilities Capabilities { get; set; } = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractedObjectIds.Add(gameObjectId);
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) =>
            OnYesNo?.Invoke(accept) ?? DutyFlowPortResult.Failed("YesNo handler unavailable");

        public DutyFlowPortResult TryUseReturn() => OnReturn?.Invoke() ?? DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget)
        {
            LastCombatActive = active;
            LastSuspendAutoTarget = suspendAutoTarget;
            CombatStateHistory.Add((active, suspendAutoTarget));
        }

        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;

        public void OnNodeSkipped(int nodeIndex, string nodeId, DutyFlowNodeKind kind, string reason) =>
            SkippedNodes.Add(new SkippedNodeRecord(nodeIndex, nodeId, kind, reason));
    }

    private static DutyFlowContext CreateContext(
        float nowSec,
        Vector3 playerPos,
        bool inCombat = false,
        bool isBetweenAreas = false,
        ReadOnlyMemory<DutyFlowActor> nearbyActors = default) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1040u,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        IsBetweenAreas = isBetweenAreas,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerPosition = playerPos,
        NearbyActors = nearbyActors
    };

    private static DutyFlowDocument CreateMinimalValidDocument() => new()
    {
        TerritoryId = 1040u,
        DutyKey = "primitives_test",
        Nodes =
        [
            new DutyFlowNode
            {
                Id = "n1",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(0f, 1.5f, 0f)
            },
            new DutyFlowNode
            {
                Id = "n2",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(10f, 1.5f, 0f)
            }
        ]
    };

    [Fact]
    public void OptionalInteractableSkipsWhenMissingAfterMissingSkipTimeout()
    {
        // Optional=true skips after MissingSkipTimeoutSec and invokes OnNodeSkipped.
        var optPort = new FakeDutyFlowPort();
        var optEngine = new DutyFlowEngine(optPort);
        var optDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "opt_missing_skip",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "opt_gate",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Generic,
                    DataId = 2000555u,
                    Optional = true,
                    MissingSkipTimeoutSec = 2f,
                    InteractTimeoutSec = 10f,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f
                },
                new DutyFlowNode
                {
                    Id = "after_opt",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(5f, 1f, 0f)
                }
            ]
        };

        Assert.True(optEngine.Start(optDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        var startStep = optEngine.Tick(CreateContext(nowSec: 0f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Interacting, startStep.State);
        Assert.Empty(optPort.SkippedNodes);

        var waitingStep = optEngine.Tick(CreateContext(nowSec: 1.5f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Interacting, waitingStep.State);
        Assert.Equal(0, waitingStep.NodeIndex);
        Assert.Empty(optPort.SkippedNodes);

        var skippedStep = optEngine.Tick(CreateContext(nowSec: 2.0f, Vector3.Zero));
        Assert.Equal(DutyFlowState.RunningNode, skippedStep.State);
        Assert.Equal(1, skippedStep.NodeIndex);
        Assert.Equal("after_opt", skippedStep.NodeId);
        var skipped = Assert.Single(optPort.SkippedNodes);
        Assert.Equal(0, skipped.NodeIndex);
        Assert.Equal("opt_gate", skipped.NodeId);
        Assert.Equal(DutyFlowNodeKind.Interactable, skipped.Kind);
        Assert.NotEmpty(skipped.Reason);

        // Non-optional interactable still fails with InteractTargetMissing after InteractTimeoutSec.
        var reqPort = new FakeDutyFlowPort();
        var reqEngine = new DutyFlowEngine(reqPort);
        var reqDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "req_missing_fail",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "req_gate",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Generic,
                    DataId = 2000556u,
                    Optional = false,
                    MissingSkipTimeoutSec = 2f,
                    InteractTimeoutSec = 5f,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f
                },
                new DutyFlowNode
                {
                    Id = "after_req",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(5f, 1f, 0f)
                }
            ]
        };

        Assert.True(reqEngine.Start(reqDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        Assert.Equal(DutyFlowState.Interacting, reqEngine.Tick(CreateContext(nowSec: 0f, Vector3.Zero)).State);
        Assert.Equal(DutyFlowState.Interacting, reqEngine.Tick(CreateContext(nowSec: 2.5f, Vector3.Zero)).State);

        var failedStep = reqEngine.Tick(CreateContext(nowSec: 5.0f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Failed, failedStep.State);
        Assert.Equal(DutyFlowFailureReason.InteractTargetMissing, failedStep.FailureReason);
        Assert.Empty(reqPort.SkippedNodes);
    }

    [Fact]
    public void OptionalInteractableSkipsOnInteractTimeoutAndFailedRetry()
    {
        // Case 1: Optional interactable skips cleanly on interact timeout.
        var timeoutPort = new FakeDutyFlowPort
        {
            OnInteract = (_, _, _) => DutyFlowPortResult.Succeeded
        };
        var timeoutEngine = new DutyFlowEngine(timeoutPort);
        var timeoutActor = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 0x1001UL,
                DataId = 2000601u,
                Kind = DutyFlowActorKind.Interactable,
                Position = new Vector3(1f, 1f, 0f),
                IsInteractable = true
            }
        };
        var timeoutDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "opt_timeout_skip",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "opt_lever",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Generic,
                    DataId = 2000601u,
                    Optional = true,
                    InteractTimeoutSec = 4f,
                    Position = new DutyFlowVector3(1f, 1f, 0f),
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f
                },
                new DutyFlowNode
                {
                    Id = "after_lever",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(5f, 1f, 0f)
                }
            ]
        };

        Assert.True(timeoutEngine.Start(timeoutDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        var submitStep = timeoutEngine.Tick(CreateContext(nowSec: 1f, Vector3.Zero, nearbyActors: timeoutActor));
        Assert.Equal(DutyFlowState.Interacting, submitStep.State);
        Assert.Single(timeoutPort.InteractedObjectIds);

        var skipOnTimeout = timeoutEngine.Tick(CreateContext(nowSec: 5f, Vector3.Zero, nearbyActors: timeoutActor));
        Assert.Equal(DutyFlowState.RunningNode, skipOnTimeout.State);
        Assert.Equal(1, skipOnTimeout.NodeIndex);
        Assert.Equal("after_lever", skipOnTimeout.NodeId);
        Assert.Equal("opt_lever", Assert.Single(timeoutPort.SkippedNodes).NodeId);

        // Case 2: Optional interactable skips cleanly when retry TryInteract fails.
        var attempt = 0;
        var retryPort = new FakeDutyFlowPort
        {
            OnInteract = (_, _, _) => ++attempt == 1
                ? DutyFlowPortResult.Succeeded
                : DutyFlowPortResult.Failed("interaction blocked")
        };
        var retryEngine = new DutyFlowEngine(retryPort);
        var retryActor = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 0x1002UL,
                DataId = 2000602u,
                Kind = DutyFlowActorKind.Interactable,
                Position = new Vector3(1f, 1f, 0f),
                IsInteractable = true
            }
        };
        var retryDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "opt_retry_fail_skip",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "opt_retry",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Generic,
                    DataId = 2000602u,
                    Optional = true,
                    InteractTimeoutSec = 10f,
                    Position = new DutyFlowVector3(1f, 1f, 0f),
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f
                },
                new DutyFlowNode
                {
                    Id = "after_retry",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(5f, 1f, 0f)
                }
            ]
        };

        Assert.True(retryEngine.Start(retryDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        Assert.Equal(DutyFlowState.Interacting, retryEngine.Tick(CreateContext(nowSec: 1f, Vector3.Zero, nearbyActors: retryActor)).State);
        Assert.Equal(1, attempt);

        var skipOnRetryFail = retryEngine.Tick(CreateContext(nowSec: 4.1f, Vector3.Zero, nearbyActors: retryActor));
        Assert.Equal(2, attempt);
        Assert.Equal(DutyFlowState.RunningNode, skipOnRetryFail.State);
        Assert.Equal(1, skipOnRetryFail.NodeIndex);
        Assert.Equal("after_retry", skipOnRetryFail.NodeId);
        Assert.Equal("opt_retry", Assert.Single(retryPort.SkippedNodes).NodeId);
    }

    [Fact]
    public void BypassNavmeshTransitionEmitsDirectMoveHeadingAndStopsOnTransitionOrTimeout()
    {
        static DutyFlowDocument CreateTransitionDoc() => new()
        {
            TerritoryId = 1040u,
            DutyKey = "bypass_transition_test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "warp",
                    Kind = DutyFlowNodeKind.Transition,
                    DataId = 0u,
                    BypassNavmesh = true,
                    DirectMoveDurationSec = 3f,
                    TransitionTimeoutSec = 10f,
                    TransitionMinDisplacementYalms = 12f,
                    Position = new DutyFlowVector3(10f, 1f, 0f),
                    ToleranceYalms = 2f,
                    ExpectedDestination = new DutyFlowVector3(50f, 1f, 0f)
                },
                new DutyFlowNode
                {
                    Id = "after_warp",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(50f, 1f, 0f)
                }
            ]
        };

        // Approach from (0, 1, 0) to (10, 1, 0) along +X, emit direct heading during window, stop on IsBetweenAreas and HasTransitioned.
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port);
        Assert.True(engine.Start(CreateTransitionDoc(), DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var approach = engine.Tick(CreateContext(nowSec: 0f, new Vector3(0f, 1f, 0f)));
        Assert.Equal(DutyFlowState.RunningNode, approach.State);
        Assert.True(approach.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, approach.MoveRequest.TravelMode);

        var directStart = engine.Tick(CreateContext(nowSec: 1f, new Vector3(10f, 1f, 0f)));
        Assert.Equal(DutyFlowState.WaitingTransition, directStart.State);
        Assert.True(directStart.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, directStart.MoveRequest.TravelMode);
        Assert.InRange(directStart.MoveRequest.DirectMoveDirectionXZ.LengthSquared(), 0.99f, 1.01f);
        Assert.InRange(Vector2.Dot(directStart.MoveRequest.DirectMoveDirectionXZ, Vector2.UnitX), 0.99f, 1.01f);

        var loadingStep = engine.Tick(CreateContext(nowSec: 2f, new Vector3(10f, 1f, 0f), isBetweenAreas: true));
        Assert.Equal(DutyFlowState.WaitingTransition, loadingStep.State);
        Assert.False(loadingStep.MoveRequest.IsActive);
        Assert.Equal(Vector2.Zero, loadingStep.MoveRequest.DirectMoveDirectionXZ);

        var landedStep = engine.Tick(CreateContext(nowSec: 3f, new Vector3(50f, 1f, 0f), isBetweenAreas: false));
        Assert.Equal(DutyFlowState.RunningNode, landedStep.State);
        Assert.Equal(1, landedStep.NodeIndex);
        Assert.Equal("after_warp", landedStep.NodeId);
        Assert.False(landedStep.MoveRequest.IsActive);

        // Stuck past TransitionTimeoutSec fails cleanly with TransitionTimeout.
        var timeoutPort = new FakeDutyFlowPort();
        var timeoutEngine = new DutyFlowEngine(timeoutPort);
        Assert.True(timeoutEngine.Start(CreateTransitionDoc(), DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        timeoutEngine.Tick(CreateContext(nowSec: 0f, new Vector3(0f, 1f, 0f)));
        var direct = timeoutEngine.Tick(CreateContext(nowSec: 1f, new Vector3(10f, 1f, 0f)));
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, direct.MoveRequest.TravelMode);
        Assert.InRange(direct.MoveRequest.DirectMoveDirectionXZ.LengthSquared(), 0.99f, 1.01f);

        for (var t = 2f; t <= 10f; t += 1f)
        {
            var pending = timeoutEngine.Tick(CreateContext(nowSec: t, new Vector3(10f, 1f, 0f)));
            Assert.Equal(DutyFlowState.WaitingTransition, pending.State);
            if (t >= 4f && t < 5f)
            {
                // DF-003: BypassNavmesh walk-through nudge after DirectMoveDurationSec (3s) emits +X heading.
                Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, pending.MoveRequest.TravelMode);
                Assert.InRange(pending.MoveRequest.DirectMoveDirectionXZ.LengthSquared(), 0.99f, 1.01f);
                Assert.InRange(Vector2.Dot(pending.MoveRequest.DirectMoveDirectionXZ, Vector2.UnitX), 0.99f, 1.01f);
            }
        }

        var timeoutStep = timeoutEngine.Tick(CreateContext(nowSec: 11f, new Vector3(10f, 1f, 0f)));
        Assert.Equal(DutyFlowState.Failed, timeoutStep.State);
        Assert.Equal(DutyFlowFailureReason.TransitionTimeout, timeoutStep.FailureReason);
        Assert.False(timeoutStep.MoveRequest.IsActive);
    }

    [Fact]
    public void PostCombatWaveGraceSecHoldsCombatAcrossWaveGapAndResetsOnNextWave()
    {
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "wave_grace_test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_waves",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    PostCombatWaveGraceSec = 5f,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "next_anchor",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 1f, 0f),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        // Wave 1 in combat at t=0.
        var wave1 = engine.Tick(CreateContext(nowSec: 0f, Vector3.Zero, inCombat: true));
        Assert.Equal(DutyFlowState.CombatHold, wave1.State);
        Assert.Equal(0, wave1.NodeIndex);

        // Wave 1 clears at t=2s: grace window starts and holds CombatHold.
        var clear1 = engine.Tick(CreateContext(nowSec: 2f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, clear1.State);
        Assert.Equal(0, clear1.NodeIndex);

        var gap = engine.Tick(CreateContext(nowSec: 4.5f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, gap.State);
        Assert.Equal(0, gap.NodeIndex);

        // Wave 2 starts combat at t=5s: grace timer resets.
        var wave2 = engine.Tick(CreateContext(nowSec: 5f, Vector3.Zero, inCombat: true));
        Assert.Equal(DutyFlowState.CombatHold, wave2.State);
        Assert.Equal(0, wave2.NodeIndex);

        // Wave 2 clears at t=6s: must stay in CombatHold until t=11s.
        var clear2 = engine.Tick(CreateContext(nowSec: 6f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, clear2.State);
        Assert.Equal(0, clear2.NodeIndex);

        var stillHolding = engine.Tick(CreateContext(nowSec: 10.5f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, stillHolding.State);
        Assert.Equal(0, stillHolding.NodeIndex);

        var advanced = engine.Tick(CreateContext(nowSec: 11f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.RunningNode, advanced.State);
        Assert.Equal(1, advanced.NodeIndex);
        Assert.Equal("next_anchor", advanced.NodeId);
    }

    [Fact]
    public void WaitConditionInCombatKeepsCombatActiveAndCompletesOnCombatOrTimeout()
    {
        static DutyFlowDocument CreateWaitDoc() => new()
        {
            TerritoryId = 1040u,
            DutyKey = "wait_in_combat_test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "wait_combat",
                    Kind = DutyFlowNodeKind.Wait,
                    WaitCondition = DutyFlowWaitCondition.InCombat,
                    WaitTimeoutSec = 6f,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "after_wait",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 1f, 0f)
                }
            ]
        };

        // Case 1: Keeps combat active while waiting and advances immediately when InCombat becomes true.
        var combatPort = new FakeDutyFlowPort();
        var combatEngine = new DutyFlowEngine(combatPort);
        Assert.True(combatEngine.Start(CreateWaitDoc(), DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        var waiting = combatEngine.Tick(CreateContext(nowSec: 1f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);
        Assert.True(combatPort.LastCombatActive);
        Assert.False(combatPort.LastSuspendAutoTarget);

        var stillWaiting = combatEngine.Tick(CreateContext(nowSec: 3f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.WaitingTransition, stillWaiting.State);
        Assert.True(combatPort.LastCombatActive);

        var engaged = combatEngine.Tick(CreateContext(nowSec: 3.5f, Vector3.Zero, inCombat: true));
        Assert.Equal(DutyFlowState.RunningNode, engaged.State);
        Assert.Equal(1, engaged.NodeIndex);
        Assert.Equal("after_wait", engaged.NodeId);

        // Case 2: Times out cleanly with WaitTimeout if combat never starts.
        var timeoutPort = new FakeDutyFlowPort();
        var timeoutEngine = new DutyFlowEngine(timeoutPort);
        Assert.True(timeoutEngine.Start(CreateWaitDoc(), DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        Assert.Equal(DutyFlowState.WaitingTransition, timeoutEngine.Tick(CreateContext(nowSec: 1f, Vector3.Zero, inCombat: false)).State);
        Assert.True(timeoutPort.LastCombatActive);
        Assert.Equal(DutyFlowState.WaitingTransition, timeoutEngine.Tick(CreateContext(nowSec: 6.9f, Vector3.Zero, inCombat: false)).State);

        var timedOut = timeoutEngine.Tick(CreateContext(nowSec: 7f, Vector3.Zero, inCombat: false));
        Assert.Equal(DutyFlowState.Failed, timedOut.State);
        Assert.Equal(DutyFlowFailureReason.WaitTimeout, timedOut.FailureReason);
    }

    [Fact]
    public void ValidatorRejectsInvalidPrimitiveParameters()
    {
        var negDirectMoveDoc = CreateMinimalValidDocument();
        negDirectMoveDoc.Nodes[0].DirectMoveDurationSec = -0.5f;
        var negDirectMoveResult = DutyFlowValidator.Validate(negDirectMoveDoc);
        Assert.False(negDirectMoveResult.IsValid);
        Assert.Contains(negDirectMoveResult.Issues, i => i.Code == "DF_INVALID_DIRECT_MOVE_DURATION");

        var negWaveGraceDoc = CreateMinimalValidDocument();
        negWaveGraceDoc.Nodes[0].PostCombatWaveGraceSec = -1f;
        var negWaveGraceResult = DutyFlowValidator.Validate(negWaveGraceDoc);
        Assert.False(negWaveGraceResult.IsValid);
        Assert.Contains(negWaveGraceResult.Issues, i => i.Code == "DF_INVALID_WAVE_GRACE");

        var invalidSkipTimeoutDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "invalid_skip_timeout",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "opt_zero",
                    Kind = DutyFlowNodeKind.Interactable,
                    DataId = 2000777u,
                    Optional = true,
                    MissingSkipTimeoutSec = 0f,
                    Position = new DutyFlowVector3(0f, 1.5f, 0f)
                }
            ]
        };
        var invalidSkipResult = DutyFlowValidator.Validate(invalidSkipTimeoutDoc);
        Assert.False(invalidSkipResult.IsValid);
        Assert.Contains(invalidSkipResult.Issues, i => i.Code == "DF_INVALID_SKIP_TIMEOUT");
    }
}

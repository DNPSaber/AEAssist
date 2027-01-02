using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>校验 <see cref="DutyTransitionKind"/> 序列化兼容性、校验器规则与引擎状态机接线。</summary>
public sealed class DutyTransitionKindTests
{
    private static DutyFlowDocument CreateBaseDocument(DutyTransitionKind transitionKind, DutyFlowVector3? expectedDest) => new()
    {
        TerritoryId = 1065u,
        DutyKey = "test_transition_kind",
        Nodes =
        [
            new DutyFlowNode
            {
                Id = "upper",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(0f, 90f, 0f)
            },
            new DutyFlowNode
            {
                Id = "drop_or_lift",
                Kind = DutyFlowNodeKind.Transition,
                Position = new DutyFlowVector3(8f, 40f, 0f),
                TransitionKind = transitionKind,
                ExpectedDestination = expectedDest
            },
            new DutyFlowNode
            {
                Id = "lower",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(12f, 40f, 0f)
            }
        ]
    };

    [Fact]
    public void LegacyFlowJsonWithoutTransitionKind_DefaultsToAuto_AndOmitsDefaultOnWrite()
    {
        const string legacyJson = """
            {
              "schemaVersion": 1,
              "territoryId": 1036,
              "dutyKey": "sastasha",
              "nodes": [
                { "id": "n1", "kind": "PullAnchor", "position": { "x": 0, "y": 5, "z": 0 } }
              ]
            }
            """;

        var doc = JsonSerializer.Deserialize(legacyJson, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        Assert.Equal(DutyTransitionKind.Auto, doc.Nodes[0].TransitionKind);

        var serialized = JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.DoesNotContain("transitionKind", serialized, StringComparison.OrdinalIgnoreCase);

        doc.Nodes[0].TransitionKind = DutyTransitionKind.CliffDrop;
        var cliffJson = JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.Contains("\"transitionKind\": \"CliffDrop\"", cliffJson, StringComparison.Ordinal);

        var roundTripped = JsonSerializer.Deserialize(cliffJson, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(roundTripped);
        Assert.Equal(DutyTransitionKind.CliffDrop, roundTripped.Nodes[0].TransitionKind);
    }

    [Fact]
    public void Validator_AllowsAnnotatedDownwardCliffDropWithDestination_AndRejectsMissingDestination()
    {
        // Unannotated steep drop produces DF_LARGE_ELEVATION_STEP warning.
        var autoDoc = CreateBaseDocument(DutyTransitionKind.Auto, new DutyFlowVector3(10f, 40f, 0f));
        var autoRes = DutyFlowValidator.Validate(autoDoc);
        Assert.Contains(autoRes.Issues, i => i.Code == "DF_LARGE_ELEVATION_STEP" && i.NodeId == "drop_or_lift");

        // Annotated CliffDrop with explicit downward destination suppresses DF_LARGE_ELEVATION_STEP and passes cleanly.
        var cliffDoc = CreateBaseDocument(DutyTransitionKind.CliffDrop, new DutyFlowVector3(10f, 40f, 0f));
        cliffDoc.Nodes[1].Position = new DutyFlowVector3(6f, 40f, 0f);
        var cliffRes = DutyFlowValidator.Validate(cliffDoc);
        Assert.True(cliffRes.IsValid);
        Assert.DoesNotContain(cliffRes.Issues, i => i.Code is "DF_LARGE_ELEVATION_STEP" or "DF_VERTICAL_WALL_STEP");

        // CliffDrop without ExpectedDestination fails with DF_CLIFF_DROP_MISSING_DEST.
        var missingDestDoc = CreateBaseDocument(DutyTransitionKind.CliffDrop, expectedDest: null);
        var missingDestRes = DutyFlowValidator.Validate(missingDestDoc);
        Assert.False(missingDestRes.IsValid);
        Assert.Contains(missingDestRes.Issues, i => i.Code == "DF_CLIFF_DROP_MISSING_DEST" && i.NodeId == "drop_or_lift");
        Assert.DoesNotContain(missingDestRes.Issues, i => i.Code == "DF_TRANSITION_MISSING_DEST" && i.NodeId == "drop_or_lift");
    }

    [Fact]
    public void Validator_CliffDropUpwardStillReportsElevationStep_WhileVerticalLiftAllowsBoth()
    {
        var upwardCliff = CreateBaseDocument(DutyTransitionKind.CliffDrop, new DutyFlowVector3(10f, 35f, 0f));
        upwardCliff.Nodes[0].Position = new DutyFlowVector3(0f, 10f, 0f);
        upwardCliff.Nodes[1].Position = new DutyFlowVector3(8f, 60f, 0f);
        upwardCliff.Nodes[2].Position = new DutyFlowVector3(12f, 35f, 0f);
        var upwardCliffRes = DutyFlowValidator.Validate(upwardCliff);
        Assert.Contains(upwardCliffRes.Issues, i => i.Code == "DF_LARGE_ELEVATION_STEP" && i.NodeId == "drop_or_lift");

        var liftDoc = CreateBaseDocument(DutyTransitionKind.VerticalLift, new DutyFlowVector3(2f, 60f, 0f));
        liftDoc.Nodes[0].Position = new DutyFlowVector3(0f, 10f, 0f);
        liftDoc.Nodes[1].Position = new DutyFlowVector3(2f, 60f, 0f);
        liftDoc.Nodes[2].Position = new DutyFlowVector3(4f, 60f, 0f);
        var liftRes = DutyFlowValidator.Validate(liftDoc);
        Assert.True(liftRes.IsValid);
        Assert.DoesNotContain(liftRes.Issues, i => i.Code is "DF_LARGE_ELEVATION_STEP" or "DF_VERTICAL_WALL_STEP");
    }

    [Fact]
    public void Validator_RejectsUndefinedTransitionKindValue()
    {
        var doc = CreateBaseDocument((DutyTransitionKind)99, new DutyFlowVector3(10f, 40f, 0f));
        var res = DutyFlowValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Issues, i => i.Code == "DF_UNKNOWN_TRANSITION_KIND" && i.NodeId == "drop_or_lift");
    }

    [Fact]
    public void Engine_ReturnSpellTransitionKind_InvokesTryUseReturn()
    {
        var port = new ReturnSpyPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1036u,
            DutyKey = "test_return_kind",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "ret",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.ReturnSpell,
                    Position = new DutyFlowVector3(0f, 10f, 0f),
                    ExpectedDestination = new DutyFlowVector3(50f, 10f, 0f)
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Tank, new Vector3(0f, 10f, 0f), 1f).IsValid);
        var ctx = new DutyFlowContext
        {
            NowSec = 1f,
            InDuty = true,
            IsDutyStarted = true,
            TerritoryId = 1036u,
            PlayerPosition = new Vector3(0f, 10f, 0f)
        };
        engine.Tick(in ctx);
        Assert.Equal(1, port.ReturnCalls);
    }

    [Fact]
    public void Engine_VerticalLiftDoesNotCompleteWhileBusy_WhereasCliffDropCanCompleteByDestination()
    {
        var liftPort = new ReturnSpyPort();
        var liftEngine = new DutyFlowEngine(liftPort);
        var liftDoc = new DutyFlowDocument
        {
            TerritoryId = 1110u,
            DutyKey = "test_lift_busy",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "lift",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.VerticalLift,
                    Position = new DutyFlowVector3(0f, 0f, 0f),
                    ExpectedDestination = new DutyFlowVector3(0f, 20f, 0f)
                }
            ]
        };

        Assert.True(liftEngine.Start(liftDoc, DutyFlowRoleCategory.Tank, new Vector3(0f, 20f, 0f), 1f).IsValid);
        var liftCtxBusy = new DutyFlowContext
        {
            NowSec = 1f,
            InDuty = true,
            IsDutyStarted = true,
            TerritoryId = 1110u,
            PlayerPosition = new Vector3(0f, 20f, 0f),
            IsPlayerBusy = true
        };
        liftEngine.Tick(in liftCtxBusy);
        Assert.NotEqual(DutyFlowState.Completed, liftEngine.State);

        var cliffPort = new ReturnSpyPort();
        var cliffEngine = new DutyFlowEngine(cliffPort);
        var cliffDoc = new DutyFlowDocument
        {
            TerritoryId = 1065u,
            DutyKey = "test_cliff_drop",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "drop",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.CliffDrop,
                    Position = new DutyFlowVector3(0f, 40f, 0f),
                    ExpectedDestination = new DutyFlowVector3(0f, 10f, 0f)
                }
            ]
        };

        Assert.True(cliffEngine.Start(cliffDoc, DutyFlowRoleCategory.Tank, new Vector3(0f, 10f, 0f), 1f).IsValid);
        var cliffCtx = new DutyFlowContext
        {
            NowSec = 1f,
            InDuty = true,
            IsDutyStarted = true,
            TerritoryId = 1065u,
            PlayerPosition = new Vector3(0f, 10f, 0f)
        };
        cliffEngine.Tick(in cliffCtx);
        Assert.Equal(DutyFlowState.Completed, cliffEngine.State);
    }

    [Fact]
    public void Engine_PostCombatInteractableRetryFiresEvenWhenLastAttemptTimerIsInactive()
    {
        var port = new InteractRetrySpyPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1036u,
            DutyKey = "test_post_combat_retry",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "gate",
                    Kind = DutyFlowNodeKind.Interactable,
                    DataId = 20001u,
                    InteractableKind = DutyInteractableKind.Generic,
                    Position = new DutyFlowVector3(0f, 0f, 0f),
                    MaxInteractDistanceYalms = 5f,
                    InteractTimeoutSec = 10f
                }
            ]
        };

        var actor = new DutyFlowActor
        {
            GameObjectId = 500UL,
            DataId = 20001u,
            Kind = DutyFlowActorKind.Interactable,
            Position = Vector3.Zero,
            IsDead = false,
            IsHostile = false,
            IsBoss = false,
            IsInteractable = true,
            InCombat = false
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Tank, Vector3.Zero, 0f).IsValid);

        // 首次提交交互（t=0）。
        var ctx0 = new DutyFlowContext
        {
            NowSec = 0f,
            InDuty = true,
            IsDutyStarted = true,
            TerritoryId = 1036u,
            PlayerPosition = Vector3.Zero,
            NearbyActors = new[] { actor }
        };
        engine.Tick(in ctx0);
        Assert.Equal(1, port.InteractCalls);

        // 途中进战会重置 LastAttemptTimer 但保留 Submitted=true。
        var ctxCombat = ctx0 with { NowSec = 0.5f, InCombat = true };
        engine.Tick(in ctxCombat);

        // 脱战后即使 LastAttemptTimer 处于未运行态，也必须立即允许重试交互。
        var ctxAfter = ctx0 with { NowSec = 1.0f, InCombat = false };
        engine.Tick(in ctxAfter);
        Assert.True(port.InteractCalls >= 2);
    }

    [Fact]
    public void Engine_InteractWarpIsNotTreatedAsVerticalLift_AndValidatorWarnsUnusedTransitionKind()
    {
        var port = new ReturnSpyPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1110u,
            DutyKey = "test_interact_warp_not_lift",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "warp",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.InteractWarp,
                    DataId = 20002u,
                    Position = new DutyFlowVector3(0f, 0f, 0f),
                    ExpectedDestination = new DutyFlowVector3(0f, 20f, 0f)
                },
                new DutyFlowNode
                {
                    Id = "anchor_bad_kind",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    TransitionKind = DutyTransitionKind.CliffDrop,
                    Position = new DutyFlowVector3(0f, 20f, 0f)
                }
            ]
        };

        var val = DutyFlowValidator.Validate(doc);
        Assert.Contains(val.Issues, i => i.Code == "DF_UNUSED_TRANSITION_KIND" && i.NodeId == "anchor_bad_kind");

        var validWarpDoc = new DutyFlowDocument
        {
            TerritoryId = 1110u,
            DutyKey = "test_interact_warp_valid",
            Nodes = [doc.Nodes[0]]
        };
        Assert.True(engine.Start(validWarpDoc, DutyFlowRoleCategory.Tank, new Vector3(0f, 20f, 0f), 1f).IsValid);
        // 若被误判为 VerticalLift，IsPlayerBusy=true 会阻止其通过目的地完成；InteractWarp 不应走 VerticalLift 阻止路径。
        var method = typeof(DutyFlowEngine).GetMethod("IsVerticalLiftTransition", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        Assert.False((bool)method!.Invoke(null, [validWarpDoc.Nodes[0]])!);
    }

    private sealed class InteractRetrySpyPort : IDutyFlowPort
    {
        public int InteractCalls { get; private set; }
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractCalls++;
            return DutyFlowPortResult.Succeeded;
        }
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
    }

    private sealed class ReturnSpyPort : IDutyFlowPort
    {
        public int ReturnCalls { get; private set; }
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.ConfirmYesNo;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn()
        {
            ReturnCalls++;
            return DutyFlowPortResult.Succeeded;
        }
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
    }
}

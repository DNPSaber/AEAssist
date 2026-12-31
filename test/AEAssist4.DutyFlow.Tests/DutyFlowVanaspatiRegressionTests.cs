using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #420 末日树海万相森国（d03vanaspati）路线合法性与开局/原缺陷点位推进回归测试。
/// </summary>
public sealed class DutyFlowVanaspatiRegressionTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowDocument LoadVanaspatiFlow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d03vanaspati", "flow.json");
            if (File.Exists(candidate))
            {
                flowPath = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(flowPath);
        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath!), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        return doc!;
    }

    private static DutyFlowContext MakeContext(float nowSec, Vector3 pos) => new()
    {
        NowSec = nowSec,
        TerritoryId = 970u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Caster,
        PlayerPosition = pos
    };

    [Fact]
    public void Issue420_VanaspatiFlowHasNoBogusTransitionsAndValidatesCleanly()
    {
        var doc = LoadVanaspatiFlow();
        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);

        Assert.Equal(DutyFlowNodeKind.PullAnchor, doc.Nodes[0].Kind);
        Assert.DoesNotContain(
            doc.Nodes,
            n => n.Kind == DutyFlowNodeKind.Transition
                && (string.Equals(n.Label, "auto_transition", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n.Label, "cutscene_transition", StringComparison.OrdinalIgnoreCase)));

        var transitions = doc.Nodes
            .Select((node, index) => (node, index))
            .Where(pair => pair.node.Kind == DutyFlowNodeKind.Transition)
            .ToArray();
        var only = Assert.Single(transitions);
        Assert.Equal("trans_automove_6", only.node.Id);

        var boss2Index = doc.Nodes.FindIndex(n => n.Id == "boss_2_d032wrecker");
        var boss3Index = doc.Nodes.FindIndex(n => n.Id == "boss_3_d033svarbhanu");
        Assert.InRange(only.index, boss2Index + 1, boss3Index - 1);

        Assert.NotNull(only.node.ExpectedDestination);
        var dest = only.node.ExpectedDestination!.Value;
        Assert.InRange(dest.X, 270f, 290f);
        Assert.InRange(dest.Y, 31f, 42f);
        Assert.InRange(dest.Z, 145f, 190f);
    }

    [Fact]
    public void Issue420_VanaspatiOpeningAndOldTrans1PositionAdvanceWithoutStalling()
    {
        var doc = LoadVanaspatiFlow();
        var engine = new DutyFlowEngine(new StubFlowPort());
        var entryPos = new Vector3(-187.74f, 1.45f, 383.88f);

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, entryPos, nowSec: 0f).IsValid);

        var entryCtx = MakeContext(0.5f, entryPos);
        var firstStep = engine.Tick(in entryCtx);
        Assert.Equal(DutyFlowState.RunningNode, firstStep.State);
        Assert.True(firstStep.MoveRequest.IsActive);
        var expectedWp = doc.Nodes[0].Waypoints[0].ToVector3();
        Assert.Equal(expectedWp, firstStep.MoveRequest.TargetPosition);

        var pull2Index = doc.Nodes.FindIndex(n => n.Id == "pull_2");
        var pull3Index = doc.Nodes.FindIndex(n => n.Id == "pull_3");
        Assert.True(pull2Index >= 0 && pull3Index == pull2Index + 1);

        var oldTrans1Pos = new Vector3(-205.43f, 15.481f, 271.22f);
        var pull2Wp0 = doc.Nodes[pull2Index].Waypoints[0].ToVector3();
        Assert.True(engine.JumpToNode(pull2Index, pull2Wp0, nowSec: 1f));

        // 模拟玩家依次经过 pull_2 前置路点并到达原 trans_1 缺陷坐标（oldTrans1Pos）。
        var wpCtx = MakeContext(1.5f, pull2Wp0);
        var wpStep = engine.Tick(in wpCtx);
        Assert.Equal(DutyFlowState.RunningNode, wpStep.State);
        Assert.True(wpStep.MoveRequest.IsActive);
        Assert.Equal(oldTrans1Pos, wpStep.MoveRequest.TargetPosition);

        DutyFlowStepResult lastStep = default;
        var advanced = false;
        for (var i = 0; i < 40; i++)
        {
            var t = 2.0f + i * 0.5f;
            var ctx = MakeContext(t, oldTrans1Pos);
            lastStep = engine.Tick(in ctx);
            Assert.NotEqual(DutyFlowState.WaitingTransition, lastStep.State);
            Assert.NotEqual(DutyFlowState.Failed, lastStep.State);
            if (engine.CurrentNodeIndex == pull3Index)
            {
                advanced = true;
                break;
            }
        }

        Assert.True(advanced, $"Expected pull_2 to advance to pull_3 without stalling; actual index={engine.CurrentNodeIndex}, state={lastStep.State}.");
        Assert.True(lastStep.MoveRequest.IsActive);
        Assert.Equal(doc.Nodes[pull3Index].Waypoints[0].ToVector3(), lastStep.MoveRequest.TargetPosition);
    }
}

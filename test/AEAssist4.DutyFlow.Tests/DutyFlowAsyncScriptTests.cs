using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>副本流程引擎非阻塞异步脚本解析（Pending -&gt; Ready / Failed）行为测试。</summary>
public sealed class DutyFlowAsyncScriptTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities { get; set; } =
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.RunScripts;

        public List<(bool Active, bool SuspendAutoTarget)> CombatActiveCalls { get; } = [];

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
            => DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept)
            => DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget)
            => CombatActiveCalls.Add((active, suspendAutoTarget));

        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubScript : IDutyFlowScript
    {
        private readonly Func<DutyFlowScriptContext, DutyFlowScriptResult> _tick;

        public StubScript(string scriptKey, Func<DutyFlowScriptContext, DutyFlowScriptResult> tick)
        {
            ScriptKey = scriptKey;
            _tick = tick;
        }

        public string ScriptKey { get; }
        public int ResetCount { get; private set; }
        public int TickCount { get; private set; }

        public void Reset() => ResetCount++;

        public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx)
        {
            TickCount++;
            return _tick(ctx);
        }
    }

    private sealed class AsyncStubScriptResolver : IDutyFlowScriptResolver
    {
        public List<string> PrewarmedKeys { get; } = [];
        public DutyFlowScriptResolveStatus Status { get; set; } = DutyFlowScriptResolveStatus.Pending;
        public IDutyFlowScript? ReadyScript { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;

        public bool TryResolve(string scriptKey, out IDutyFlowScript? script, out string error)
        {
            if (Status == DutyFlowScriptResolveStatus.Ready && ReadyScript is not null)
            {
                script = ReadyScript;
                error = string.Empty;
                return true;
            }

            script = null;
            error = ErrorMessage;
            return false;
        }

        public void Prewarm(IReadOnlyList<string> scriptKeys, string? dutyKey = null, uint territoryId = 0u)
        {
            for (var i = 0; i < scriptKeys.Count; i++)
                PrewarmedKeys.Add(scriptKeys[i]);
        }

        public DutyFlowScriptResolveStatus TryResolveNonBlocking(
            string scriptKey,
            string? dutyKey,
            uint territoryId,
            out IDutyFlowScript? script,
            out string error)
        {
            if (Status == DutyFlowScriptResolveStatus.Ready && ReadyScript is not null)
            {
                script = ReadyScript;
                error = string.Empty;
                return DutyFlowScriptResolveStatus.Ready;
            }

            script = null;
            error = ErrorMessage;
            return Status;
        }
    }

    private static DutyFlowDocument CreateDocument(string scriptKey = "async_script") => new()
    {
        TerritoryId = 1036u,
        DutyKey = "async_script_test",
        DisplayName = "Async Script Test",
        MinLevel = 15,
        PartySize = 4,
        Nodes =
        [
            new DutyFlowNode
            {
                Id = "script_node",
                Kind = DutyFlowNodeKind.Script,
                Position = new DutyFlowVector3(10f, 0f, 5f),
                ToleranceYalms = 2.5f,
                ScriptKey = scriptKey,
                ScriptStep = "step_one",
                ScriptTimeoutSec = 10f,
                SkipArrivalBeforeScript = true
            },
            new DutyFlowNode
            {
                Id = "after_node",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(20f, 0f, 5f),
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 15f
            }
        ]
    };

    private static DutyFlowContext MakeContext(float nowSec, Vector3 pos) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1036u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 1UL,
        PlayerPosition = pos,
        NearbyActors = Array.Empty<DutyFlowActor>()
    };

    [Fact]
    public void CheckRunnablePrewarmsAndAcceptsPendingScriptStatusWithoutBlocking()
    {
        var doc = CreateDocument("sastasha_coral");
        var resolver = new AsyncStubScriptResolver
        {
            Status = DutyFlowScriptResolveStatus.Pending
        };
        var engine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: resolver);

        var validation = engine.CheckRunnable(doc);

        Assert.True(validation.IsValid);
        Assert.Empty(validation.Issues);
        Assert.Equal(["sastasha_coral"], resolver.PrewarmedKeys);
    }

    [Fact]
    public void EngineWaitsNonBlockinglyWhileScriptIsPendingAndResumesAutomaticallyOnceReady()
    {
        var doc = CreateDocument("sastasha_coral");
        var pos = doc.Nodes[0].Position.ToVector3();
        var script = new StubScript("sastasha_coral", _ => DutyFlowScriptResult.Complete());
        var resolver = new AsyncStubScriptResolver
        {
            Status = DutyFlowScriptResolveStatus.Pending,
            ReadyScript = script
        };
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port, scriptResolver: resolver);

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, pos, 0f).IsValid);

        // 脚本处于 Pending 编译中：不阻塞、不报错、不推进脚本、切至 WaitingTransition 并停手等待。
        var step1 = engine.Tick(MakeContext(1.0f, pos));
        Assert.False(step1.MoveRequest.IsActive);
        Assert.Equal(DutyFlowState.WaitingTransition, engine.State);
        Assert.Equal(0, script.ResetCount);
        Assert.Equal(0, script.TickCount);
        Assert.Equal(0, engine.CurrentNodeIndex);

        var step2 = engine.Tick(MakeContext(2.0f, pos));
        Assert.False(step2.MoveRequest.IsActive);
        Assert.Equal(DutyFlowState.WaitingTransition, engine.State);
        Assert.Equal(0, script.TickCount);

        // 后台编译就绪后切为 Ready：下一帧自动复位并执行脚本，完成后推进至下一节点。
        resolver.Status = DutyFlowScriptResolveStatus.Ready;
        _ = engine.Tick(MakeContext(2.5f, pos));

        Assert.Equal(1, script.ResetCount);
        Assert.Equal(1, script.TickCount);
        Assert.Equal(1, engine.CurrentNodeIndex);
        Assert.NotEqual(DutyFlowState.Failed, engine.State);
    }

    [Fact]
    public void EngineFailsCleanlyWhenPendingScriptTransitionsToFailed()
    {
        var doc = CreateDocument("broken_script");
        var pos = doc.Nodes[0].Position.ToVector3();
        var resolver = new AsyncStubScriptResolver
        {
            Status = DutyFlowScriptResolveStatus.Pending
        };
        var engine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: resolver);

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, pos, 0f).IsValid);
        _ = engine.Tick(MakeContext(1.0f, pos));
        Assert.Equal(DutyFlowState.WaitingTransition, engine.State);

        resolver.Status = DutyFlowScriptResolveStatus.Failed;
        resolver.ErrorMessage = "CS1002 syntax error";
        var step = engine.Tick(MakeContext(1.5f, pos));

        Assert.False(step.MoveRequest.IsActive);
        Assert.Equal(DutyFlowState.Failed, engine.State);
        Assert.Contains("CS1002", step.FailureDetail);
    }
}

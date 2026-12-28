using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>副本流程自定义脚本节点校验与引擎状态机行为测试。</summary>
public sealed class DutyFlowScriptTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities { get; set; } =
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.RunScripts;

        public List<(ulong ObjectId, uint DataId, DutyInteractableKind Kind)> InteractCalls { get; } = [];
        public int YesNoConfirmCalls { get; private set; }
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }
        public Func<bool, DutyFlowPortResult>? OnYesNo { get; set; }

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractCalls.Add((gameObjectId, dataId, kind));
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept)
        {
            YesNoConfirmCalls++;
            return OnYesNo?.Invoke(accept) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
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
        public DutyFlowScriptContext LastContext { get; private set; }

        public void Reset() => ResetCount++;

        public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx)
        {
            TickCount++;
            LastContext = ctx;
            return _tick(ctx);
        }
    }

    private sealed class StubScriptResolver : IDutyFlowScriptResolver
    {
        private readonly Dictionary<string, IDutyFlowScript> _scripts = new(StringComparer.OrdinalIgnoreCase);

        public string FailureMessage { get; set; } = "Script load failed.";

        public void Register(IDutyFlowScript script) => _scripts[script.ScriptKey] = script;

        public bool TryResolve(string scriptKey, out IDutyFlowScript? script, out string error)
        {
            if (_scripts.TryGetValue(scriptKey, out script))
            {
                error = string.Empty;
                return true;
            }

            script = null;
            error = FailureMessage;
            return false;
        }
    }

    private static DutyFlowDocument CreateSingleScriptDocument(
        string scriptKey = "test_script",
        string scriptStep = "step_one",
        float timeoutSec = 30f,
        bool skipArrival = false) => new()
    {
        TerritoryId = 1036u,
        DutyKey = "script_test",
        DisplayName = "Script Test",
        MinLevel = 15,
        PartySize = 4,
        Nodes =
        [
            new DutyFlowNode
            {
                Id = "script_node",
                Kind = DutyFlowNodeKind.Script,
                Position = new DutyFlowVector3(10f, 2f, 5f),
                ToleranceYalms = 2.5f,
                ScriptKey = scriptKey,
                ScriptStep = scriptStep,
                ScriptTimeoutSec = timeoutSec,
                SkipArrivalBeforeScript = skipArrival
            },
            new DutyFlowNode
            {
                Id = "after_node",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(20f, 2f, 5f),
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 15f
            }
        ]
    };

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        DutyFlowActor[]? nearbyActors = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1036u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 1UL,
        PlayerPosition = playerPos,
        NearbyActors = nearbyActors ?? []
    };

    [Fact]
    public void ValidatorRejectsEmptyScriptKey()
    {
        var doc = CreateSingleScriptDocument(scriptKey: "   ");

        var result = DutyFlowValidator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_SCRIPT_KEY_EMPTY" && i.NodeId == "script_node");
    }

    [Fact]
    public void ValidatorRejectsEmptyScriptStep()
    {
        var doc = CreateSingleScriptDocument(scriptStep: string.Empty);

        var result = DutyFlowValidator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_SCRIPT_STEP_EMPTY" && i.NodeId == "script_node");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.NaN)]
    public void ValidatorRejectsNonPositiveScriptTimeout(float timeoutSec)
    {
        var doc = CreateSingleScriptDocument(timeoutSec: timeoutSec);

        var result = DutyFlowValidator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "DF_INVALID_SCRIPT_TIMEOUT" && i.NodeId == "script_node");
    }

    [Fact]
    public void ValidatorAcceptsValidScriptNodeWithoutErrorsOrWarnings()
    {
        var doc = CreateSingleScriptDocument();

        var result = DutyFlowValidator.Validate(doc);

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void ValidatorDoesNotReportPingPongForInteractableBossArenaInteractable()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1036u,
            DutyKey = "ping_pong_check",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "switch_before",
                    Kind = DutyFlowNodeKind.Interactable,
                    Position = new DutyFlowVector3(62f, 33f, -31f),
                    DataId = 2000216u,
                    InteractableKind = DutyInteractableKind.Lever
                },
                new DutyFlowNode
                {
                    Id = "boss_room",
                    Kind = DutyFlowNodeKind.BossArena,
                    Position = new DutyFlowVector3(82f, 33f, -31f),
                    PrimaryBossDataId = 411u
                },
                new DutyFlowNode
                {
                    Id = "switch_after",
                    Kind = DutyFlowNodeKind.Interactable,
                    Position = new DutyFlowVector3(62f, 33f, -31f),
                    DataId = 2000216u,
                    InteractableKind = DutyInteractableKind.Lever
                }
            ]
        };

        var result = DutyFlowValidator.Validate(doc);

        Assert.True(result.IsValid);
        Assert.DoesNotContain(result.Issues, i => i.Code == "DF_PING_PONG_ROUTE");
    }

    [Fact]
    public void CheckRunnableValidatesScriptCapabilityAndResolver()
    {
        var doc = CreateSingleScriptDocument();
        var script = new StubScript("test_script", _ => DutyFlowScriptResult.Wait());
        var validResolver = new StubScriptResolver();
        validResolver.Register(script);

        var portNoScriptCap = new StubFlowPort { Capabilities = DutyFlowCapabilities.ConfirmYesNo };
        var engineNoCap = new DutyFlowEngine(portNoScriptCap, scriptResolver: validResolver);
        var noCapRes = engineNoCap.CheckRunnable(doc);
        Assert.False(noCapRes.IsValid);
        Assert.Contains(noCapRes.Issues, i => i.Code == "DF_CAPABILITY_SCRIPT");

        var portWithCap = new StubFlowPort();
        var engineNoResolver = new DutyFlowEngine(portWithCap, scriptResolver: null);
        var noResolverRes = engineNoResolver.CheckRunnable(doc);
        Assert.False(noResolverRes.IsValid);
        Assert.Contains(noResolverRes.Issues, i => i.Code == "DF_SCRIPT_LOAD_FAILED");

        var failingResolver = new StubScriptResolver { FailureMessage = "Missing script file." };
        var engineFailResolve = new DutyFlowEngine(portWithCap, scriptResolver: failingResolver);
        var failResolveRes = engineFailResolve.CheckRunnable(doc);
        Assert.False(failResolveRes.IsValid);
        Assert.Contains(failResolveRes.Issues, i => i.Code == "DF_SCRIPT_LOAD_FAILED");

        var engineOk = new DutyFlowEngine(portWithCap, scriptResolver: validResolver);
        var okRes = engineOk.CheckRunnable(doc);
        Assert.True(okRes.IsValid);
        Assert.Empty(okRes.Issues);
    }

    [Fact]
    public void InterruptedScriptInteractionsTimeOutBeforeTheScriptDoes()
    {
        var doc = CreateSingleScriptDocument();
        doc.Nodes[0].InteractTimeoutSec = 8f;
        var position = doc.Nodes[0].Position.ToVector3();
        var actor = new DutyFlowActor
        {
            GameObjectId = 50UL, DataId = 5u, Kind = DutyFlowActorKind.Interactable,
            Position = position, IsInteractable = true
        };
        var resolver = new StubScriptResolver();
        resolver.Register(new StubScript("test_script", _ => DutyFlowScriptResult.Interact(actor.DataId)));
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port, scriptResolver: resolver);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, position, 0f).IsValid);

        engine.Tick(MakeContext(0f, position, [actor]));
        engine.Tick(MakeContext(1f, position, [actor]) with { IsPlayerBusy = true });
        engine.Tick(MakeContext(4f, position, [actor]));
        engine.Tick(MakeContext(5f, position, [actor]) with { IsPlayerBusy = true });
        var last = engine.Tick(MakeContext(8f, position, [actor]));
        Assert.Equal(DutyFlowFailureReason.InteractTimeout, last.FailureReason);
        Assert.Equal(2, port.InteractCalls.Count);
    }

    [Fact]
    public void FullScriptExecutionCycleApproachesMovesInteractsWithYesNoAndCompletes()
    {
        const uint coralDataId = 2000214u;
        const ulong coralObjectId = 0x1001UL;
        var moveTarget = new Vector3(14f, 2f, 5f);
        var interactPos = new Vector3(18f, 2f, 5f);
        var nodePos = new Vector3(10f, 2f, 5f);

        var coralVisible = true;
        var observedAfterInteract = false;
        var stage = 0;

        var script = new StubScript("test_script", ctx =>
        {
            if (stage == 0)
            {
                stage = 1;
                return DutyFlowScriptResult.MoveTo(moveTarget, stopDistanceYalms: 1.0f);
            }

            if (stage == 1)
            {
                if (ctx.CompletedInteractCount == 1 && ctx.LastCompletedInteractDataId == coralDataId)
                {
                    observedAfterInteract = true;
                    return DutyFlowScriptResult.Complete();
                }

                return DutyFlowScriptResult.Interact(
                    coralDataId,
                    DutyInteractableKind.Generic,
                    requiresYesNo: true,
                    searchRadiusYalms: 25f,
                    maxInteractDistanceYalms: 3.5f,
                    fallbackPosition: interactPos);
            }

            return DutyFlowScriptResult.Complete();
        });

        var resolver = new StubScriptResolver();
        resolver.Register(script);

        var port = new StubFlowPort();
        port.OnYesNo = accept =>
        {
            Assert.True(accept);
            coralVisible = false;
            return DutyFlowPortResult.Succeeded;
        };

        var engine = new DutyFlowEngine(port, scriptResolver: resolver);
        var doc = CreateSingleScriptDocument(skipArrival: false);
        var startRes = engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f);
        Assert.True(startRes.IsValid);

        DutyFlowActor[] Actors() => coralVisible
            ? [
                new DutyFlowActor
                {
                    GameObjectId = coralObjectId,
                    DataId = coralDataId,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = interactPos,
                    IsInteractable = true
                }
            ]
            : [];

        // 1. Before arriving at node anchor, engine moves toward node.Position without ticking script.
        var step0 = engine.Tick(MakeContext(0.1f, Vector3.Zero, Actors()));
        Assert.True(step0.MoveRequest.IsActive);
        Assert.Equal(nodePos, step0.MoveRequest.TargetPosition);
        Assert.Equal(0, script.TickCount);

        // 2. Arrive at node anchor -> script ticks and returns MoveTo.
        var step1 = engine.Tick(MakeContext(0.5f, nodePos, Actors()));
        Assert.True(step1.MoveRequest.IsActive);
        Assert.Equal(moveTarget, step1.MoveRequest.TargetPosition);
        Assert.Equal(1, script.TickCount);

        // 3. Script returns Interact while player is far from interactPos -> engine moves toward actor.
        var step2 = engine.Tick(MakeContext(1.0f, moveTarget, Actors()));
        Assert.True(step2.MoveRequest.IsActive);
        Assert.Equal(interactPos, step2.MoveRequest.TargetPosition);

        // 4. Enter interact range -> first tick settles, next tick interacts and confirms YesNo.
        var stepSettle = engine.Tick(MakeContext(1.5f, interactPos, Actors()));
        Assert.Equal(DutyFlowState.Interacting, stepSettle.State);
        Assert.Empty(port.InteractCalls);

        var stepInteract = engine.Tick(MakeContext(2.0f, interactPos, Actors()));
        Assert.Equal(DutyFlowState.Interacting, stepInteract.State);
        Assert.Single(port.InteractCalls);
        Assert.Equal((coralObjectId, coralDataId, DutyInteractableKind.Generic), port.InteractCalls[0]);
        Assert.Equal(1, port.YesNoConfirmCalls);
        Assert.False(coralVisible);

        // 5. Next tick sees actor disappeared after YesNo confirmation and records completion.
        var stepDisappear = engine.Tick(MakeContext(2.5f, interactPos, Actors()));
        Assert.Equal(DutyFlowState.Interacting, stepDisappear.State);
        Assert.False(observedAfterInteract);

        // 6. Following tick observes LastCompletedInteractDataId and CompletedInteractCount == 1, then completes.
        var stepComplete = engine.Tick(MakeContext(3.0f, interactPos, Actors()));
        Assert.True(observedAfterInteract);
        Assert.Equal(1, script.LastContext.CompletedInteractCount);
        Assert.Equal(coralDataId, script.LastContext.LastCompletedInteractDataId);
        Assert.Equal("after_node", stepComplete.NodeId);
        Assert.Equal(1, stepComplete.NodeIndex);
    }

    [Fact]
    public void SkipToJumpsToTargetNodeAndFailsOnUnknownTarget()
    {
        var jumpScript = new StubScript("jump_script", _ => DutyFlowScriptResult.SkipTo("final_node"));
        var resolver = new StubScriptResolver();
        resolver.Register(jumpScript);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 1036u,
            DutyKey = "skip_test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "start_script",
                    Kind = DutyFlowNodeKind.Script,
                    Position = new DutyFlowVector3(0f, 2f, 0f),
                    ScriptKey = "jump_script",
                    ScriptStep = "jump",
                    SkipArrivalBeforeScript = true
                },
                new DutyFlowNode
                {
                    Id = "skipped_middle",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 2f, 0f)
                },
                new DutyFlowNode
                {
                    Id = "final_node",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(20f, 2f, 0f)
                }
            ]
        };

        var engine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: resolver);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, 0f).IsValid);

        var step = engine.Tick(MakeContext(0.1f, Vector3.Zero));
        Assert.Equal("final_node", step.NodeId);
        Assert.Equal(2, step.NodeIndex);
        Assert.Equal(DutyFlowState.RunningNode, step.State);

        var badJumpScript = new StubScript("jump_script", _ => DutyFlowScriptResult.SkipTo("does_not_exist"));
        var badResolver = new StubScriptResolver();
        badResolver.Register(badJumpScript);

        var badEngine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: badResolver);
        Assert.True(badEngine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, 0f).IsValid);

        var badStep = badEngine.Tick(MakeContext(0.1f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Failed, badStep.State);
        Assert.Equal(DutyFlowFailureReason.ScriptFailed, badStep.FailureReason);
    }

    [Fact]
    public void ScriptFailTimeoutAndExceptionTransitionToScriptFailed()
    {
        // 1. Explicit Fail command.
        var failScript = new StubScript("test_script", _ => DutyFlowScriptResult.Fail("explicit failure"));
        var failResolver = new StubScriptResolver();
        failResolver.Register(failScript);
        var failEngine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: failResolver);
        var failDoc = CreateSingleScriptDocument(skipArrival: true);
        Assert.True(failEngine.Start(failDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, 0f).IsValid);
        var failStep = failEngine.Tick(MakeContext(0.1f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Failed, failStep.State);
        Assert.Equal(DutyFlowFailureReason.ScriptFailed, failStep.FailureReason);

        // 2. Timeout (ScriptTimeoutSec).
        var waitScript = new StubScript("test_script", _ => DutyFlowScriptResult.Wait());
        var waitResolver = new StubScriptResolver();
        waitResolver.Register(waitScript);
        var waitEngine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: waitResolver);
        var waitDoc = CreateSingleScriptDocument(timeoutSec: 5f, skipArrival: true);
        Assert.True(waitEngine.Start(waitDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, 0f).IsValid);
        Assert.Equal(DutyFlowState.RunningNode, waitEngine.Tick(MakeContext(1.0f, Vector3.Zero)).State);
        var timeoutStep = waitEngine.Tick(MakeContext(6.5f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Failed, timeoutStep.State);
        Assert.Equal(DutyFlowFailureReason.ScriptFailed, timeoutStep.FailureReason);

        // 3. Thrown exception from TickStep.
        var throwScript = new StubScript("test_script", _ => throw new InvalidOperationException("boom"));
        var throwResolver = new StubScriptResolver();
        throwResolver.Register(throwScript);
        var throwEngine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: throwResolver);
        var throwDoc = CreateSingleScriptDocument(skipArrival: true);
        Assert.True(throwEngine.Start(throwDoc, DutyFlowRoleCategory.Melee, Vector3.Zero, 0f).IsValid);
        var throwStep = throwEngine.Tick(MakeContext(0.1f, Vector3.Zero));
        Assert.Equal(DutyFlowState.Failed, throwStep.State);
        Assert.Equal(DutyFlowFailureReason.ScriptFailed, throwStep.FailureReason);
    }

    [Fact]
    public void ResumeReusesTheCurrentScriptUntilTheResolverReplacesIt()
    {
        var resolver = new StubScriptResolver();
        var original = new StubScript("test_script", _ => DutyFlowScriptResult.Wait());
        resolver.Register(original);
        var doc = CreateSingleScriptDocument(skipArrival: true);
        var engine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: resolver);
        var ctx = MakeContext(0.1f, Vector3.Zero);
        Assert.True(engine.Start(doc, ctx.PlayerRole, ctx.PlayerPosition, 0f).IsValid);
        Assert.Equal("script_node", engine.Tick(in ctx).NodeId);

        Assert.True(engine.ResumeWithDocument(doc, ctx.PlayerRole, 0, in ctx).IsValid);
        Assert.Equal("script_node", engine.Tick(MakeContext(0.2f, Vector3.Zero)).NodeId);
        Assert.Equal(1, original.ResetCount);

        var replacement = new StubScript(original.ScriptKey, _ => DutyFlowScriptResult.Complete());
        resolver.Register(replacement);
        var reload = MakeContext(0.3f, Vector3.Zero);
        Assert.True(engine.ResumeWithDocument(doc, reload.PlayerRole, 0, in reload).IsValid);
        Assert.Equal("after_node", engine.Tick(MakeContext(0.4f, Vector3.Zero)).NodeId);
        Assert.Equal(2, original.TickCount);
        Assert.Equal(1, replacement.TickCount);
    }

    [Fact]
    public void StopAndStartInvokeScriptReset()
    {
        var script = new StubScript("test_script", _ => DutyFlowScriptResult.Wait());
        var resolver = new StubScriptResolver();
        resolver.Register(script);
        var doc = CreateSingleScriptDocument(skipArrival: true);
        var engine = new DutyFlowEngine(new StubFlowPort(), scriptResolver: resolver);

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, 0f).IsValid);
        Assert.Equal(0, script.ResetCount);

        engine.Tick(MakeContext(0.1f, Vector3.Zero));
        Assert.Equal(1, script.ResetCount);

        engine.Stop();
        Assert.Equal(2, script.ResetCount);

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, 1f).IsValid);
        engine.Tick(MakeContext(1.1f, Vector3.Zero));
        Assert.Equal(3, script.ResetCount);
    }
}

using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>副本流程审计盲区回归测试（覆盖 DF-001、DF-004、DF-006、DF-007、DF-008）。</summary>
public sealed class DutyFlowRegressionBlindSpotsTests
{
    private sealed class FakeDutyFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities { get; set; } =
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.RunScripts;

        public List<ulong> InteractedObjectIds { get; } = [];
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractedObjectIds.Add(gameObjectId);
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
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
        public int CrossNodeFlag { get; set; }

        public void Reset()
        {
            ResetCount++;
            CrossNodeFlag = 0;
        }

        public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => _tick(ctx);
    }

    private sealed class StubScriptResolver : IDutyFlowScriptResolver
    {
        private readonly Dictionary<string, IDutyFlowScript> _scripts = new(StringComparer.OrdinalIgnoreCase);

        public void Register(IDutyFlowScript script) => _scripts[script.ScriptKey] = script;

        public bool TryResolve(string scriptKey, out IDutyFlowScript? script, out string error)
        {
            if (_scripts.TryGetValue(scriptKey, out script))
            {
                error = string.Empty;
                return true;
            }

            script = null;
            error = $"Unknown script '{scriptKey}'.";
            return false;
        }
    }

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        uint territoryId = 1040u,
        bool inCombat = false,
        bool isDead = false,
        bool isPlayerBusy = false,
        ReadOnlyMemory<DutyFlowActor> nearbyActors = default) => new()
    {
        NowSec = nowSec,
        TerritoryId = territoryId,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        IsDead = isDead,
        IsPlayerBusy = isPlayerBusy,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerPosition = playerPos,
        NearbyActors = nearbyActors
    };

    [Fact]
    public void WipeMidScriptResetsActiveScriptWhileNormalAdvancePreservesState()
    {
        StubScript script = null!;
        script = new StubScript("wipe_test_script", ctx =>
        {
            if (ctx.StepKey == "step1")
            {
                script.CrossNodeFlag = 42;
                return DutyFlowScriptResult.Complete();
            }

            return DutyFlowScriptResult.Wait();
        });

        var resolver = new StubScriptResolver();
        resolver.Register(script);
        var engine = new DutyFlowEngine(new FakeDutyFlowPort(), scriptResolver: resolver);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "df001_wipe_script",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "step1",
                    Kind = DutyFlowNodeKind.Script,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    ScriptKey = "wipe_test_script",
                    ScriptStep = "step1",
                    ScriptTimeoutSec = 30f,
                    SkipArrivalBeforeScript = true
                },
                new DutyFlowNode
                {
                    Id = "step2",
                    Kind = DutyFlowNodeKind.Script,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    ScriptKey = "wipe_test_script",
                    ScriptStep = "step2",
                    ScriptTimeoutSec = 30f,
                    SkipArrivalBeforeScript = true
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        // Normal advance from step1 -> step2 must preserve cross-node script state without calling Reset() again (initial activation resets once at DutyFlowEngine.cs:1514).
        var afterStep1 = engine.Tick(MakeContext(nowSec: 1f, new Vector3(0f, 1f, 0f)));
        Assert.Equal("step2", afterStep1.NodeId);
        Assert.Equal(1, script.ResetCount);
        Assert.Equal(42, script.CrossNodeFlag);

        // Enter step2 normally (still alive): script state remains preserved.
        engine.Tick(MakeContext(nowSec: 2f, new Vector3(0f, 1f, 0f)));
        Assert.Equal(1, script.ResetCount);
        Assert.Equal(42, script.CrossNodeFlag);

        // Wipe mid-script: active script must be reset immediately so stale timers/flags cannot leak across wipe.
        engine.Tick(MakeContext(nowSec: 3f, new Vector3(0f, 1f, 0f), isDead: true));
        Assert.Equal(2, script.ResetCount);
        Assert.Equal(0, script.CrossNodeFlag);
    }

    [Fact]
    public void ScriptInteractResetsSubmittedStateWhenTargetGameObjectIdChangesWithSameDataId()
    {
        const uint sharedDataId = 2000500u;
        const ulong objectA = 0x101UL;
        const ulong objectB = 0x202UL;
        var targetId = objectA;

        var script = new StubScript("switch_oid_script", _ =>
            DutyFlowScriptResult.Interact(
                dataId: sharedDataId,
                kind: DutyInteractableKind.Generic,
                requiresYesNo: false,
                searchRadiusYalms: 30f,
                maxInteractDistanceYalms: 3.5f,
                targetGameObjectId: targetId));

        var resolver = new StubScriptResolver();
        resolver.Register(script);
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port, scriptResolver: resolver);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "df004_switch_oid",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "interact_pair",
                    Kind = DutyFlowNodeKind.Script,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    ScriptKey = "switch_oid_script",
                    ScriptStep = "pair",
                    ScriptTimeoutSec = 30f,
                    SkipArrivalBeforeScript = true
                }
            ]
        };

        var actors = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = objectA,
                DataId = sharedDataId,
                Kind = DutyFlowActorKind.Interactable,
                Position = new Vector3(1f, 1f, 0f),
                IsInteractable = true
            },
            new DutyFlowActor
            {
                GameObjectId = objectB,
                DataId = sharedDataId,
                Kind = DutyFlowActorKind.Interactable,
                Position = new Vector3(10f, 1f, 0f),
                IsInteractable = true
            }
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        // First interact targets objectA directly.
        var s1 = engine.Tick(MakeContext(nowSec: 0f, new Vector3(0f, 1f, 0f), nearbyActors: actors));
        Assert.Equal(DutyFlowState.Interacting, s1.State);
        Assert.Equal([objectA], port.InteractedObjectIds);

        // Switching TargetGameObjectId to objectB with identical DataId must reset submitted state and move to objectB.
        targetId = objectB;
        var s2 = engine.Tick(MakeContext(nowSec: 0.5f, new Vector3(0f, 1f, 0f), nearbyActors: actors));
        Assert.True(s2.MoveRequest.IsActive);
        Assert.Equal(10f, s2.MoveRequest.TargetPosition.X, precision: 2);

        // Arrive at objectB, wait out stop-settle delay, then interact with objectB.
        engine.Tick(MakeContext(nowSec: 1.0f, new Vector3(10f, 1f, 0f), nearbyActors: actors));
        var s4 = engine.Tick(MakeContext(nowSec: 1.5f, new Vector3(10f, 1f, 0f), nearbyActors: actors));
        Assert.Equal(DutyFlowState.Interacting, s4.State);
        Assert.Equal([objectA, objectB], port.InteractedObjectIds);
    }

    [Fact]
    public void ResumeWithDocumentClearsCompletedNodesAndScriptsOnTerritoryChange()
    {
        var scriptA = new StubScript("script_a", _ => DutyFlowScriptResult.Complete());
        var resolver = new StubScriptResolver();
        resolver.Register(scriptA);
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port, scriptResolver: resolver);

        var docA = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "df007_duty_a",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "door_1",
                    Kind = DutyFlowNodeKind.Script,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    ScriptKey = "script_a",
                    ScriptStep = "open",
                    ScriptTimeoutSec = 30f,
                    SkipArrivalBeforeScript = true
                },
                new DutyFlowNode
                {
                    Id = "pull_2",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 1f, 0f)
                }
            ]
        };

        var docB = new DutyFlowDocument
        {
            TerritoryId = 1041u,
            DutyKey = "df007_duty_b",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "door_1",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Door,
                    DataId = 2000800u,
                    Position = new DutyFlowVector3(0f, 1f, 0f),
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f,
                    InteractTimeoutSec = 10f
                },
                new DutyFlowNode
                {
                    Id = "after_door",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 1f, 0f)
                }
            ]
        };

        Assert.True(engine.Start(docA, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);
        var afterDoorA = engine.Tick(MakeContext(nowSec: 1f, new Vector3(0f, 1f, 0f), territoryId: 1040u));
        Assert.Equal("pull_2", afterDoorA.NodeId);
        Assert.Equal(1, scriptA.ResetCount);

        var doorBActor = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 0x800UL,
                DataId = 2000800u,
                Kind = DutyFlowActorKind.Interactable,
                Position = new Vector3(0f, 1f, 0f),
                IsInteractable = true
            }
        };
        var resumeCtx = MakeContext(nowSec: 2f, new Vector3(0f, 1f, 0f), territoryId: 1041u, nearbyActors: doorBActor);
        var resumeRes = engine.ResumeWithDocument(docB, DutyFlowRoleCategory.Melee, nodeIndex: 0, in resumeCtx);
        Assert.True(resumeRes.IsValid);
        Assert.Equal(2, scriptA.ResetCount);

        // Overlapping node id "door_1" in territory 1041 must execute rather than be skipped from territory 1040's progress.
        var tickB = engine.Tick(resumeCtx);
        Assert.Equal("door_1", tickB.NodeId);
        Assert.Equal(DutyFlowState.Interacting, tickB.State);
        Assert.Equal([0x800UL], port.InteractedObjectIds);
    }

    [Fact]
    public void StuckWatchdogKeepsAbortTimerAcrossModerateTargetDriftAndAbortsAt180s()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var pos = Vector3.Zero;

        // Alternate target by 2.5y (between 2.0y jitter threshold and 10.0y semantic reset threshold) every 30s.
        for (var t = 0f; t <= 180f; t += 1f)
        {
            var bucket = (int)(t / 30f);
            var targetVec = (bucket % 2 == 0) ? new Vector3(20f, 0f, 0f) : new Vector3(22.5f, 0f, 0f);
            var decision = watchdog.Evaluate(pos, targetVec, isSupposedToMove: true, nowSec: t, isExternallyPaused: false);
            if (t < 180f)
                Assert.False(decision.ShouldAbortDuty, $"Expected no abort before 180s (t={t}).");
        }

        // Next non-drift evaluation after 180s (matching bucket 6 target at (20, 0, 0)) must trigger AbortAndRequeue despite repeated 2.5y target drifts.
        var abortDecision = watchdog.Evaluate(pos, new Vector3(20f, 0f, 0f), isSupposedToMove: true, nowSec: 181f, isExternallyPaused: false);
        Assert.Equal(StuckRecoveryStage.AbortAndRequeue, abortDecision.Stage);
        Assert.True(abortDecision.ShouldAbortDuty);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RecoveryShortcut_WaitsForTheLandingBeforeSelectingANode(bool betweenAreasTick, bool actorStillVisible)
    {
        var (engine, port, shortcut) = SubmitRecoveryShortcut();
        var entrance = shortcut.Position;
        if (betweenAreasTick)
            engine.Tick(MakeContext(2.1f, entrance) with { IsBetweenAreas = true });

        // 宿主可能只记录到两次流程更新之间的切图，也可能先恢复入口坐标再收到实际落点。
        for (var frame = 0; frame < 4; frame++)
        {
            var t = 2.2f + frame;
            var position = entrance + new Vector3(frame * 0.25f, 0f, 0f);
            var waiting = engine.Tick(MakeContext(t, position,
                nearbyActors: actorStillVisible ? new[] { shortcut } : Array.Empty<DutyFlowActor>())
                with { SawBetweenAreas = !betweenAreasTick && frame == 0 });

            Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);
            Assert.False(waiting.MoveRequest.IsActive);
            Assert.True(engine.GetDebugSnapshot(position, t).RecoveringFromDeath);
        }

        var landing = new Vector3(-8f, 10f, 0f);
        var next = engine.Tick(MakeContext(5.4f, landing));
        Assert.False(engine.GetDebugSnapshot(landing, 5.4f).RecoveringFromDeath);
        Assert.Equal("checkpoint", next.NodeId);
        Assert.Single(port.InteractedObjectIds);
    }

    [Fact]
    public void RecoveryShortcut_WithoutDisplacementFallsBackAfterTimeout()
    {
        var (engine, port, shortcut) = SubmitRecoveryShortcut();
        var entrance = shortcut.Position;
        engine.Tick(MakeContext(2.1f, entrance) with { IsBetweenAreas = true });
        var waiting = engine.Tick(MakeContext(3f, entrance, nearbyActors: new[] { shortcut }));
        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);
        var expired = engine.Tick(MakeContext(18f, entrance));
        Assert.False(engine.GetDebugSnapshot(entrance, 18f).RecoveringFromDeath);
        Assert.Equal("entrance", expired.NodeId);
        Assert.Single(port.InteractedObjectIds);
    }

    [Fact]
    public void RecoveryShortcut_NonFiniteLandingDoesNotFinishRecovery()
    {
        var (engine, port, _) = SubmitRecoveryShortcut();
        var invalid = new Vector3(float.PositiveInfinity, 10f, 0f);
        var waiting = engine.Tick(MakeContext(2.1f, invalid) with { SawBetweenAreas = true });
        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);
        Assert.False(waiting.MoveRequest.IsActive);
        var next = engine.Tick(MakeContext(2.2f, new Vector3(-8f, 10f, 0f)));
        Assert.Equal("checkpoint", next.NodeId);
        Assert.Single(port.InteractedObjectIds);
    }

    [Fact]
    public void RecoveryShortcut_RetriesWhenNoLoadingOrDisplacementWasObserved()
    {
        var (engine, port, shortcut) = SubmitRecoveryShortcut();
        var retry = engine.Tick(MakeContext(5.2f, shortcut.Position, nearbyActors: new[] { shortcut }));
        Assert.Equal(DutyFlowState.WaitingTransition, retry.State);
        Assert.Equal(2, port.InteractedObjectIds.Count);
        Assert.All(port.InteractedObjectIds, id => Assert.Equal(shortcut.GameObjectId, id));
    }

    [Fact]
    public void RecoveryShortcut_ActualDisplacementAloneStillReanchors()
    {
        var (engine, port, _) = SubmitRecoveryShortcut();
        var landing = new Vector3(-8f, 10f, 0f);
        var next = engine.Tick(MakeContext(2.2f, landing));
        Assert.Equal("checkpoint", next.NodeId);
        Assert.False(engine.GetDebugSnapshot(landing, 2.2f).RecoveringFromDeath);
        Assert.Single(port.InteractedObjectIds);
    }

    private static (DutyFlowEngine Engine, FakeDutyFlowPort Port, DutyFlowActor Shortcut) SubmitRecoveryShortcut()
    {
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "recovery_landing",
            Nodes =
            [
                new DutyFlowNode { Id = "entrance", Position = new DutyFlowVector3(0f, 100f, 0f) },
                new DutyFlowNode
                {
                    Id = "transfer", Kind = DutyFlowNodeKind.Transition,
                    Position = new DutyFlowVector3(20f, 100f, 0f),
                    ExpectedDestination = new DutyFlowVector3(0f, 10f, 0f)
                },
                new DutyFlowNode { Id = "checkpoint", Position = new DutyFlowVector3(0f, 10f, 0f) },
                new DutyFlowNode { Id = "fight", Position = new DutyFlowVector3(30f, 10f, 0f) }
            ]
        };
        var fight = new Vector3(30f, 10f, 0f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, fight, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(3, fight, 0.05f));
        engine.Tick(MakeContext(0.2f, fight, inCombat: true));
        engine.Tick(MakeContext(1f, fight, isDead: true));
        var shortcut = new DutyFlowActor
        {
            GameObjectId = 901, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut,
            Position = new Vector3(-6f, 100f, 0f), IsInteractable = true
        };
        var start = engine.Tick(MakeContext(2f, shortcut.Position, nearbyActors: new[] { shortcut }));
        Assert.Equal(DutyFlowState.WaitingTransition, start.State);
        Assert.Single(port.InteractedObjectIds);
        return (engine, port, shortcut);
    }

    [Fact]
    public void ExecuteRecoveryShortcutReanchorsAfterBusyCapInsteadOfExtendingForever()
    {
        var port = new FakeDutyFlowPort();
        var engine = new DutyFlowEngine(port);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "df006_recovery_busy_cap",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "anchor_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, 0f, 0f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "anchor_2",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(20f, 0f, 0f),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        // Establish _lastReachedAnchorPos at (0, 0, 0) while holding in combat.
        engine.Tick(MakeContext(nowSec: 0f, Vector3.Zero, inCombat: true));

        // Die and respawn on a different floor with a live shortcut while permanently stuck in IsPlayerBusy.
        engine.Tick(MakeContext(nowSec: 1f, Vector3.Zero, isDead: true));
        var shortcutActors = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 0x901UL,
                DataId = 2000700u,
                Kind = DutyFlowActorKind.Shortcut,
                Position = new Vector3(0f, 100f, 0f),
                IsInteractable = true
            }
        };

        var respawnPos = new Vector3(0f, 100f, 0f);
        var enterShortcut = engine.Tick(MakeContext(nowSec: 2f, respawnPos, isPlayerBusy: true, nearbyActors: shortcutActors));
        Assert.Equal(DutyFlowState.Interacting, enterShortcut.State);
        Assert.True(engine.GetDebugSnapshot(respawnPos, 2f).RecoveringFromDeath);

        // Before the 15s busy cap expires, shortcut recovery stays active.
        var stillBusy = engine.Tick(MakeContext(nowSec: 16f, respawnPos, isPlayerBusy: true, nearbyActors: shortcutActors));
        Assert.Equal(DutyFlowState.Interacting, stillBusy.State);
        Assert.True(engine.GetDebugSnapshot(respawnPos, 16f).RecoveringFromDeath);

        // Once continuous IsPlayerBusy reaches the 15s cap, recovery shortcut must exit via reanchor.
        engine.Tick(MakeContext(nowSec: 17.5f, respawnPos, isPlayerBusy: true, nearbyActors: shortcutActors));
        Assert.False(engine.GetDebugSnapshot(respawnPos, 17.5f).RecoveringFromDeath);
    }
}

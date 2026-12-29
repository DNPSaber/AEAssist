using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>副本流程脚本宿主 Roslyn 编译、溶洞三色珊瑚实跑与安全拦截负缓存测试。</summary>
public sealed class DutyFlowScriptHostTests
{
    private const uint CoralBlueDataId = 2000213u;
    private const uint CoralRedDataId = 2000214u;
    private const uint CoralGreenDataId = 2000215u;
    private const uint InconspicuousSwitchDataId = 2000216u;

    private static readonly Vector3 CoralBluePos = new(75.87f, 35.101f, -32.537f);
    private static readonly Vector3 CoralRedPos = new(88.769f, 31.136f, -40.87f);
    private static readonly Vector3 CoralGreenPos = new(64.988f, 33.673f, -56.691f);
    private static readonly Vector3 SwitchPos = new(62.908f, 33.97f, -31.172f);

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

    private static string FindOfficialDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate data/packs/_official/duties.");
    }

    private static string CreateTempDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore cleanup errors for unloaded dynamic assembly cache files on Windows.
        }
    }

    [Theory]
    [Trait("suite", "slow")]
    [InlineData(2000212u, 2000213u)]
    [InlineData(2001548u, 2000214u)]
    [InlineData(2001549u, 2000215u)]
    public void SastashaScriptCompilesAndHandlesAllThreeCoralColors(uint memoDataId, uint expectedCoralDataId)
    {
        var dutiesDir = FindOfficialDutiesDirectory();
        var tempCacheDir = CreateTempDirectory("df_sastasha_cache");

        try
        {
            using var host = DutyFlowScriptHost.CreateForDirectory(Path.Combine(dutiesDir, "d01sastasha"), tempCacheDir);

            var hiddenDataIds = new HashSet<uint>();
            uint pendingYesNoDataId = 0u;
            var port = new StubFlowPort();
            port.OnInteract = (_, dataId, _) =>
            {
                if (dataId == InconspicuousSwitchDataId)
                    hiddenDataIds.Add(dataId);
                else
                    pendingYesNoDataId = dataId;
                return DutyFlowPortResult.Succeeded;
            };
            port.OnYesNo = accept =>
            {
                Assert.True(accept);
                if (pendingYesNoDataId != 0u)
                {
                    hiddenDataIds.Add(pendingYesNoDataId);
                    pendingYesNoDataId = 0u;
                }
                return DutyFlowPortResult.Succeeded;
            };

            var anchorPos = new Vector3(80f, 32f, -45f);
            var doc = new DutyFlowDocument
            {
                TerritoryId = 1036u,
                DutyKey = "d01sastasha",
                DisplayName = "Sastasha Script Test",
                MinLevel = 15,
                PartySize = 4,
                Nodes =
                [
                    new DutyFlowNode
                    {
                        Id = "read_memo",
                        Kind = DutyFlowNodeKind.Script,
                        Position = DutyFlowVector3.FromVector3(anchorPos),
                        ScriptKey = "1036_sastasha",
                        ScriptStep = "read_memo",
                        ScriptTimeoutSec = 30f,
                        SkipArrivalBeforeScript = true
                    },
                    new DutyFlowNode
                    {
                        Id = "coral_and_switch",
                        Kind = DutyFlowNodeKind.Script,
                        Position = DutyFlowVector3.FromVector3(anchorPos),
                        ScriptKey = "1036_sastasha",
                        ScriptStep = "coral_and_switch",
                        ScriptTimeoutSec = 30f,
                        SkipArrivalBeforeScript = true
                    },
                    new DutyFlowNode
                    {
                        Id = "done",
                        Kind = DutyFlowNodeKind.PullAnchor,
                        Position = new DutyFlowVector3(79.2f, 29.642f, -48.3f),
                        ToleranceYalms = 2.5f,
                        ClearRadiusYalms = 15f
                    }
                ]
            };

            DutyFlowActor[] BuildActors() =>
            [
                new DutyFlowActor
                {
                    GameObjectId = 0x100UL,
                    DataId = memoDataId,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = anchorPos,
                    IsInteractable = true
                },
                new DutyFlowActor
                {
                    GameObjectId = 0x201UL,
                    DataId = CoralBlueDataId,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = CoralBluePos,
                    IsInteractable = !hiddenDataIds.Contains(CoralBlueDataId)
                },
                new DutyFlowActor
                {
                    GameObjectId = 0x202UL,
                    DataId = CoralRedDataId,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = CoralRedPos,
                    IsInteractable = !hiddenDataIds.Contains(CoralRedDataId)
                },
                new DutyFlowActor
                {
                    GameObjectId = 0x203UL,
                    DataId = CoralGreenDataId,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = CoralGreenPos,
                    IsInteractable = !hiddenDataIds.Contains(CoralGreenDataId)
                },
                new DutyFlowActor
                {
                    GameObjectId = 0x300UL,
                    DataId = InconspicuousSwitchDataId,
                    Kind = DutyFlowActorKind.Interactable,
                    Position = SwitchPos,
                    IsInteractable = !hiddenDataIds.Contains(InconspicuousSwitchDataId)
                }
            ];

            var engine = new DutyFlowEngine(port, scriptResolver: host);
            var startRes = engine.Start(doc, DutyFlowRoleCategory.Melee, anchorPos, nowSec: 0f);
            Assert.True(startRes.IsValid, string.Join("; ", startRes.Issues.Select(i => $"{i.Code}: {i.Message}")));

            var playerPos = anchorPos;
            var nowSec = 0f;
            DutyFlowStepResult lastStep = default;
            var sawReadMemo = false;

            for (var tick = 0; tick < 60; tick++)
            {
                nowSec += 0.5f;
                if (engine.CurrentNodeId == "read_memo")
                    sawReadMemo = true;

                lastStep = engine.Tick(new DutyFlowContext
                {
                    NowSec = nowSec,
                    TerritoryId = 1036u,
                    InDuty = true,
                    IsDutyStarted = true,
                    PlayerRole = DutyFlowRoleCategory.Melee,
                    PlayerGameObjectId = 1UL,
                    PlayerPosition = playerPos,
                    NearbyActors = BuildActors()
                });

                if (lastStep.NodeId == "done")
                    break;

                if (lastStep.MoveRequest.IsActive)
                    playerPos = lastStep.MoveRequest.TargetPosition;
            }

            Assert.True(sawReadMemo);
            Assert.Equal("done", lastStep.NodeId);
            Assert.Equal(2, port.InteractCalls.Count);
            Assert.Equal(expectedCoralDataId, port.InteractCalls[0].DataId);
            Assert.Equal(InconspicuousSwitchDataId, port.InteractCalls[1].DataId);
            Assert.Equal(1, port.YesNoConfirmCalls);

            host.UnloadAll();
        }
        finally
        {
            TryDeleteDirectory(tempCacheDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void ScriptSafetyPolicyRejectsForbiddenApisAndHitsNegativeCache()
    {
        var tempScriptsDir = CreateTempDirectory("df_bad_scripts");
        var tempCacheDir = CreateTempDirectory("df_bad_scripts_cache");

        try
        {
            File.WriteAllText(
                Path.Combine(tempScriptsDir, "bad_setpos.cs"),
                """
                using AEAssist4.DutyFlow;

                namespace AEAssist4.DutyFlow.Scripts;

                public sealed class BadSetPosScript : IDutyFlowScript
                {
                    public string ScriptKey => "bad_setpos";
                    public void Reset() { }
                    private static void SetPos(float x, float y, float z) { }
                    public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx)
                    {
                        SetPos(1f, 2f, 3f);
                        return DutyFlowScriptResult.Complete();
                    }
                }
                """);

            File.WriteAllText(
                Path.Combine(tempScriptsDir, "bad_io.cs"),
                """
                using AEAssist4.DutyFlow;

                namespace AEAssist4.DutyFlow.Scripts;

                public sealed class BadIoScript : IDutyFlowScript
                {
                    public string ScriptKey => "bad_io";
                    public void Reset() { }
                    public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx)
                    {
                        _ = System.IO.File.ReadAllText("x");
                        return DutyFlowScriptResult.Complete();
                    }
                }
                """);

            using var host = DutyFlowScriptHost.CreateForDirectory(tempScriptsDir, tempCacheDir);

            Assert.False(host.TryResolve("bad_setpos", out var s1, out var err1));
            Assert.Null(s1);
            Assert.False(string.IsNullOrWhiteSpace(err1));
            Assert.Equal(1, host.NegativeCacheCount);
            Assert.False(host.LastResolvedFromNegativeCache);

            Assert.False(host.TryResolve("bad_setpos", out var s1Again, out _));
            Assert.Null(s1Again);
            Assert.Equal(1, host.NegativeCacheCount);
            Assert.True(host.LastResolvedFromNegativeCache);

            Assert.False(host.TryResolve("bad_io", out var s2, out var err2));
            Assert.Null(s2);
            Assert.False(string.IsNullOrWhiteSpace(err2));
            Assert.Equal(2, host.NegativeCacheCount);
            Assert.False(host.LastResolvedFromNegativeCache);

            Assert.False(host.TryResolve("bad_io", out var s2Again, out _));
            Assert.Null(s2Again);
            Assert.Equal(2, host.NegativeCacheCount);
            Assert.True(host.LastResolvedFromNegativeCache);

            Assert.False(host.TryResolve("../evil", out var s3, out var err3));
            Assert.Null(s3);
            Assert.False(string.IsNullOrWhiteSpace(err3));
        }
        finally
        {
            TryDeleteDirectory(tempScriptsDir);
            TryDeleteDirectory(tempCacheDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void SnowcloakScriptCompilesAndHandlesKeysDoorsAndMultiWaveGauntlet()
    {
        var dutiesDir = FindOfficialDutiesDirectory();
        var tempCacheDir = CreateTempDirectory("df_1062_cache");

        try
        {
            using var host = DutyFlowScriptHost.CreateForDirectory(dutiesDir, tempCacheDir);
            Assert.True(host.TryResolve("1062_snowcloak", "d26snowcloak", 1062u, out var resolved, out var err), err);
            Assert.NotNull(resolved);

            var tinyKeyVisible = true;
            var door1Visible = true;
            var fingerVisible = true;
            var door2Visible = true;
            var interacted = new List<uint>();

            var port = new StubFlowPort
            {
                OnInteract = (objId, dataId, _) =>
                {
                    interacted.Add(dataId);
                    if (dataId == 2004225u) tinyKeyVisible = false;
                    if (dataId == 2004203u) door1Visible = false;
                    if (dataId == 2004226u) fingerVisible = false;
                    if (dataId == 2004224u) door2Visible = false;
                    return DutyFlowPortResult.Succeeded;
                }
            };

            var key1Pos = new Vector3(82.516f, 5.642f, -52.476f);
            var door1Pos = new Vector3(60.017f, 4.667f, -45.932f);
            var gauntletPos = new Vector3(-58.033f, 28.4f, -9.251f);
            var key2Pos = new Vector3(-71.079f, 40.741f, 65.207f);

            var doc = new DutyFlowDocument
            {
                TerritoryId = 1062u,
                DutyKey = "d26snowcloak",
                Nodes =
                [
                    new DutyFlowNode
                    {
                        Id = "key1_and_door",
                        Kind = DutyFlowNodeKind.Script,
                        Position = DutyFlowVector3.FromVector3(key1Pos),
                        ToleranceYalms = 3f,
                        ScriptKey = "1062_snowcloak",
                        ScriptStep = "key1_and_door",
                        ScriptTimeoutSec = 60f
                    },
                    new DutyFlowNode
                    {
                        Id = "mid_1",
                        Kind = DutyFlowNodeKind.PullAnchor,
                        Position = new DutyFlowVector3(10f, 17f, -30f),
                        ToleranceYalms = 5f
                    },
                    new DutyFlowNode
                    {
                        Id = "gauntlet_room",
                        Kind = DutyFlowNodeKind.Script,
                        Position = DutyFlowVector3.FromVector3(gauntletPos),
                        ToleranceYalms = 3f,
                        AllowInCombat = true,
                        ScriptKey = "1062_snowcloak",
                        ScriptStep = "gauntlet_room",
                        ScriptTimeoutSec = 120f
                    },
                    new DutyFlowNode
                    {
                        Id = "key2_and_door",
                        Kind = DutyFlowNodeKind.Script,
                        Position = DutyFlowVector3.FromVector3(key2Pos),
                        ToleranceYalms = 3f,
                        ScriptKey = "1062_snowcloak",
                        ScriptStep = "key2_and_door",
                        ScriptTimeoutSec = 45f
                    },
                    new DutyFlowNode
                    {
                        Id = "done",
                        Kind = DutyFlowNodeKind.PullAnchor,
                        Position = DutyFlowVector3.FromVector3(key2Pos + new Vector3(20f, 0f, 0f))
                    }
                ]
            };

            var engine = new DutyFlowEngine(port, scriptResolver: host);
            var startRes = engine.Start(doc, DutyFlowRoleCategory.Melee, key1Pos, nowSec: 0f);
            Assert.True(startRes.IsValid, string.Join("; ", startRes.Issues.Select(i => i.Message)));

            var nowSec = 0f;
            var playerPos = key1Pos;
            var sawGatorApproach = false;

            for (var tick = 0; tick < 80; tick++)
            {
                nowSec += 0.5f;
                var inCombat = false;
                var actors = new List<DutyFlowActor>();
                if (engine.CurrentNodeId == "key1_and_door")
                {
                    if (tinyKeyVisible)
                        actors.Add(new DutyFlowActor { GameObjectId = 101UL, DataId = 2004225u, Kind = DutyFlowActorKind.Interactable, Position = key1Pos, IsInteractable = true });
                    if (door1Visible)
                        actors.Add(new DutyFlowActor { GameObjectId = 102UL, DataId = 2004203u, Kind = DutyFlowActorKind.Interactable, Position = door1Pos, IsInteractable = true });
                }
                else if (engine.CurrentNodeId == "gauntlet_room")
                {
                    if (tick is >= 10 and <= 14)
                    {
                        inCombat = true;
                        actors.Add(new DutyFlowActor { GameObjectId = 201UL, DataId = 3364u, Kind = DutyFlowActorKind.Enemy, Position = gauntletPos + new Vector3(2f, 0f, 0f), IsHostile = true, InCombat = true });
                    }
                    else if (tick is >= 18 and <= 21)
                    {
                        // Wave 2 Hybrid Gator spawned 20y away out of combat: script should approach it.
                        actors.Add(new DutyFlowActor { GameObjectId = 202UL, DataId = 3376u, Kind = DutyFlowActorKind.Enemy, Position = gauntletPos + new Vector3(20f, 0f, 0f), IsHostile = true });
                    }
                    else if (tick is >= 22 and <= 25)
                    {
                        inCombat = true;
                        actors.Add(new DutyFlowActor { GameObjectId = 202UL, DataId = 3376u, Kind = DutyFlowActorKind.Enemy, Position = gauntletPos + new Vector3(3f, 0f, 0f), IsHostile = true, InCombat = true });
                    }
                }
                else if (engine.CurrentNodeId == "key2_and_door")
                {
                    if (fingerVisible)
                        actors.Add(new DutyFlowActor { GameObjectId = 301UL, DataId = 2004226u, Kind = DutyFlowActorKind.Interactable, Position = key2Pos, IsInteractable = true });
                    if (door2Visible)
                        actors.Add(new DutyFlowActor { GameObjectId = 302UL, DataId = 2004224u, Kind = DutyFlowActorKind.Interactable, Position = key2Pos + new Vector3(5f, 0f, 0f), IsInteractable = true });
                }

                var step = engine.Tick(new DutyFlowContext
                {
                    NowSec = nowSec,
                    TerritoryId = 1062u,
                    InDuty = true,
                    IsDutyStarted = true,
                    InCombat = inCombat,
                    PlayerRole = DutyFlowRoleCategory.Melee,
                    PlayerGameObjectId = 1UL,
                    PlayerPosition = playerPos,
                    NearbyActors = actors.ToArray()
                });

                if (engine.CurrentNodeId == "gauntlet_room" && step.MoveRequest.IsActive && step.MoveRequest.TargetPosition.X > gauntletPos.X + 15f)
                    sawGatorApproach = true;

                if (step.NodeId == "done")
                    break;

                if (step.MoveRequest.IsActive)
                    playerPos = step.MoveRequest.TargetPosition;
            }

            Assert.Equal("done", engine.CurrentNodeId);
            Assert.Equal([2004225u, 2004203u, 2004226u, 2004224u], interacted);
            Assert.True(sawGatorApproach, "Expected Snowcloak gauntlet script to approach distant Hybrid Gator wave.");

            // Wipe-recovery run: doors/keys already absent should skip cleanly without failing.
            interacted.Clear();
            engine.Stop();
            Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, door1Pos, nowSec: 100f).IsValid);
            nowSec = 100f;
            playerPos = door1Pos;
            for (var tick = 0; tick < 80; tick++)
            {
                nowSec += 0.5f;
                var step = engine.Tick(new DutyFlowContext
                {
                    NowSec = nowSec,
                    TerritoryId = 1062u,
                    InDuty = true,
                    IsDutyStarted = true,
                    PlayerRole = DutyFlowRoleCategory.Melee,
                    PlayerGameObjectId = 1UL,
                    PlayerPosition = playerPos,
                    NearbyActors = ReadOnlyMemory<DutyFlowActor>.Empty
                });

                if (step.NodeId == "done")
                    break;
                if (step.MoveRequest.IsActive)
                    playerPos = step.MoveRequest.TargetPosition;
            }

            Assert.Equal("done", engine.CurrentNodeId);
            Assert.Empty(interacted);
            host.UnloadAll();
        }
        finally
        {
            TryDeleteDirectory(tempCacheDir);
        }
    }
}

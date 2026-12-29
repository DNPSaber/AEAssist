using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// ex73（永暗歼殛战，Territory 1296）与 P0 场地边界/裂谷夹取回归测试：
/// 覆盖 Roslyn 编译、DirectorUpdate 恢复场地、监狱有界场地与单体直线 AOE、
/// 无情收割 4 波与双矩形防误删、单次 SoulReaping 42s 延迟保活、MassMacabre 10 塔与裂谷分侧，
/// 以及 BossArenaGate 同场地缩圈/裂谷连续性和 ArenaBounds 贯穿洞推出。
/// </summary>
public sealed class Ex73EncounterScriptRegressionTests
{
    private const uint TerritoryEx73 = 1296u;
    private const uint AidSoulReaping = 44556u;
    private const uint AidRelentlessReaping = 44564u;
    private const uint AidAetherblightRect1 = 44608u;
    private const uint AidAetherblightCircle = 45183u;
    private const uint AidMutedStruggle = 44578u;
    private const uint AidChokingGraspTb = 44587u;
    private const uint AidChillingFingers = 44589u;
    private const uint AidChokingGraspHealer = 44590u;
    private const uint AidMassMacabre = 44595u;
    private const uint IconAetherblightCircle = 604u;
    private const uint IconAetherblightDonut = 605u;
    private const uint IconAetherblightRectDouble = 606u;
    private const uint IconAetherblightRectSingle = 607u;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadEx73Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex73_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "ex73", "scripts", "Ex73EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex73 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 忽略临时目录清理瞬态错误。
        }
    }

    [Fact]
    public void Ex73DirectorUpdate_RestoresDefaultRectArenaOnParam1One()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

            var shrink = new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = 10f };
            module.DispatchDirectorUpdate(in shrink);
            Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
            Assert.Equal(9f, module.CurrentBounds.HalfWidthOrRadius);

            var restore = new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x1u, ObservedAtSec = 40f };
            module.DispatchDirectorUpdate(in restore);
            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
            Assert.Equal(18f, module.CurrentBounds.HalfWidthOrRadius);
            Assert.Equal(15f, module.CurrentBounds.HalfLength);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73Prisons_EmitsBoundedIslandArenaAndSelfTargetedLineAoeHazards()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            var entities = new[]
            {
                new EntitySnapshot(2001UL, 0x4910u, CombatEntityCategory.Hostile, new Vector3(100f, -150f, -100f), 1.5f, 0f,
                    false, true, AidMutedStruggle, 2_000L, true, true, false, true, 50_000u, 50_000u, 0u, 0u, playerId),
                new EntitySnapshot(2002UL, 0x4911u, CombatEntityCategory.Hostile, new Vector3(102f, -150f, -100f), 1.5f, 0f,
                    false, true, AidChokingGraspTb, 2_000L, true, true, false, true, 50_000u, 50_000u, 0u, 0u, playerId),
                new EntitySnapshot(2003UL, 0x4912u, CombatEntityCategory.Hostile, new Vector3(98f, -150f, -100f), 1.5f, 0f,
                    false, true, AidChillingFingers, 2_000L, true, true, false, true, 50_000u, 50_000u, 0u, 0u, playerId),
                new EntitySnapshot(2004UL, 0x4913u, CombatEntityCategory.Hostile, new Vector3(100f, -150f, -98f), 1.5f, 0f,
                    false, true, AidChokingGraspHealer, 2_000L, true, true, false, true, 50_000u, 50_000u, 0u, 0u, playerId),
            };
            var castEvents = new[]
            {
                new CombatEvent(CombatEventKind.CastStarted, 2001UL, AidMutedStruggle, 1_000L, 1, 1, TargetObjectId: playerId),
                new CombatEvent(CombatEventKind.CastStarted, 2002UL, AidChokingGraspTb, 1_000L, 1, 2, TargetObjectId: playerId),
                new CombatEvent(CombatEventKind.CastStarted, 2003UL, AidChillingFingers, 1_000L, 1, 3, TargetObjectId: playerId),
                new CombatEvent(CombatEventKind.CastStarted, 2004UL, AidChokingGraspHealer, 1_000L, 1, 4, TargetObjectId: playerId),
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(playerId, JobId.BlackMage, 100, new Vector3(100f, -150f, -100f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Entities = entities,
                Events = new CombatEventBatch(980L, 1_000L, new EventLoss(EventLossKind.Complete, null), castEvents)
            };

            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(sink.HasArenaBounds);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(9.5f, sink.ArenaBounds.Param1);
            Assert.True(sink.Hazards.Length >= 4, $"Expected 4 prison line AOE hazards targeting self, got {sink.Hazards.Length}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73Aetherblight_Survives42sSingleSoulReapingDelay_AndDoubleRectDoesNotPopNextWave()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 85f), FacingRad = 0f, IsHostile = true };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };

            // 1. 单次 SoulReaping 挂起 42.8s：期间不误报激活威胁，真读条到达时立即激活。
            var soulCast = new ActorCastInfo { ActionId = AidSoulReaping, EndSec = 4f };
            module.DispatchCastStarted(in boss, in soulCast, 0f);
            module.DispatchEventIcon(in boss, IconAetherblightCircle, boss.EntityId, 4f);

            var earlyFrame = frame with { Header = new CombatFrameHeader(20_000L, TerritoryEx73, 1UL) };
            var earlyWorld = tracker.ProcessFrame(in earlyFrame, module);
            var earlySink = new EncounterMechanicSink();
            earlySink.BeginFrame(earlyWorld.NowSec);
            module.Update(in earlyWorld);
            module.Emit(in earlyWorld, earlySink);
            Assert.Equal(0, earlySink.Hazards.Length);

            var lateCast = new ActorCastInfo { ActionId = AidAetherblightCircle, LocationXZ = new Vector2(100f, 85f), EndSec = 48.0f };
            module.DispatchCastStarted(in boss, in lateCast, 46.8f);
            var lateFrame = frame with { Header = new CombatFrameHeader(47_000L, TerritoryEx73, 1UL) };
            var lateWorld = tracker.ProcessFrame(in lateFrame, module);
            var lateSink = new EncounterMechanicSink();
            lateSink.BeginFrame(lateWorld.NowSec);
            module.Update(in lateWorld);
            module.Emit(in lateWorld, lateSink);
            Assert.True(lateSink.Hazards.Length >= 1);

            var finishCircle = new ActorCastInfo { ActionId = AidAetherblightCircle, LocationXZ = new Vector2(100f, 85f), EndSec = 48.0f };
            module.DispatchCastFinished(in boss, in finishCircle, 48.0f);

            // 2. Relentless Reaping 4 波 + ModelState 旋转 + 双矩形两次完成不得误删下一波。
            var rrCast = new ActorCastInfo { ActionId = AidRelentlessReaping, EndSec = 52f };
            module.DispatchCastStarted(in boss, in rrCast, 50f);
            module.DispatchEventIcon(in boss, IconAetherblightRectDouble, boss.EntityId, 52f);
            module.DispatchEventIcon(in boss, IconAetherblightCircle, boss.EntityId, 55f);
            module.DispatchEventIcon(in boss, IconAetherblightDonut, boss.EntityId, 58f);
            module.DispatchEventIcon(in boss, IconAetherblightRectSingle, boss.EntityId, 61f);
            module.DispatchActorModelStateChanged(in boss, 0, 21, 62f); // rotIndex=0, DoubleRect first

            var finishRectWest = new ActorCastInfo { ActionId = AidAetherblightRect1, LocationXZ = new Vector2(88f, 85f), EndSec = 74.4f };
            var finishRectEast = new ActorCastInfo { ActionId = AidAetherblightRect1, LocationXZ = new Vector2(112f, 85f), EndSec = 74.4f };
            module.DispatchCastFinished(in boss, in finishRectWest, 74.4f);
            module.DispatchCastFinished(in boss, in finishRectEast, 74.4f);

            var afterDoubleFrame = frame with { Header = new CombatFrameHeader(75_000L, TerritoryEx73, 1UL) };
            var afterDoubleWorld = tracker.ProcessFrame(in afterDoubleFrame, module);
            var afterDoubleSink = new EncounterMechanicSink();
            afterDoubleSink.BeginFrame(afterDoubleWorld.NowSec);
            module.Update(in afterDoubleWorld);
            module.Emit(in afterDoubleWorld, afterDoubleSink);
            Assert.True(afterDoubleSink.Hazards.Length >= 1, "Second wave (Circle) must survive both Rect1 finishes.");
            Assert.Equal(HazardKind.Circle, afterDoubleSink.Hazards[0].Kind);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73MassMacabre_TracksCenterTowersClearsOn08000400_AndPartitionsBySplitArenaSide()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, IsHostile = true };

            var startCast = new ActorCastInfo { ActionId = AidMassMacabre, EndSec = 10f };
            module.DispatchCastStarted(in boss, in startCast, 5f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1C, State = 0x00020001u, ObservedAtSec = 6f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x21, State = 0x00020001u, ObservedAtSec = 6f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1A, State = 0x00020001u, ObservedAtSec = 6f }); // West (91,88)
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1B, State = 0x00020001u, ObservedAtSec = 6f }); // East (109,88)
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00020001u, ObservedAtSec = 8f }); // Split arena

            // 清除中间 0x1C / 0x21 塔（实测终态 0x08000400u）。
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1C, State = 0x08000400u, ObservedAtSec = 9f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x21, State = 0x08000400u, ObservedAtSec = 9f });

            var westFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(90f, 0f, 100f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };
            var world = tracker.ProcessFrame(in westFrame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(sink.SlotAssignments.Length > 0);
            var assignment = sink.SlotAssignments[0];
            Assert.True(assignment.SlotCount > 0);
            for (var i = 0; i < assignment.SlotCount; i++)
                Assert.True(assignment.Slots[i].AnchorXZ.X < 100f, $"West-side player must not receive East tower {assignment.Slots[i].AnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void BossArenaGate_PreservesBoundedArenaOnSameArenaShrinkAndSplit()
    {
        var gate = new BossArenaGate();
        var rect = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f);
        var shrinkCircle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 9f);
        var splitArena = ArenaBoundsSpec.CustomDiff(new Vector2(100f, 100f), 18f, 15f, new Vector2(100f, 100f), 6f, 15f).ToArenaBounds();

        var boss = new EntitySnapshot(100UL, 1u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 85f), 4f, 0f,
            false, false, null, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = TerritoryEx73, InBossBattle = true },
            Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 112f), 0f,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
            Entities = new[] { boss }
        };

        gate.Observe(in frame);
        Assert.True(gate.Allows(in rect, new Vector2(100f, 112f)));

        // 大十字缩圆：玩家暂处 (100,112)（signed = -3.0y），必须保持有界场地让求解器带回圆内。
        Assert.True(gate.Allows(in shrinkCircle, new Vector2(100f, 112f)));

        // 裂谷切开：玩家暂处中央裂谷 (100,100)（signed = -6.0y），必须保持有界场地让求解器带回东西半场。
        Assert.True(gate.Allows(in splitArena, new Vector2(100f, 100f)));

        // 切换到远处完全不同的房间（中心偏移 > 25y）：仍须门控拒绝。
        var farRoom = ArenaBounds.CreateCircle(new Vector2(200f, 200f), 10f);
        Assert.False(gate.Allows(in farRoom, new Vector2(100f, 100f)));
    }

    [Fact]
    public void ArenaBounds_ClampInsideComposite_PushesOutOfSpanningChasmOntoWalkableFloor()
    {
        var splitArena = ArenaBoundsSpec.CustomDiff(new Vector2(100f, 100f), 18f, 15f, new Vector2(100f, 100f), 6f, 15f).ToArenaBounds();

        foreach (var chasmPt in new[] { new Vector2(100f, 112f), new Vector2(100f, 88f), new Vector2(100f, 100f), new Vector2(99f, 113f), new Vector2(101f, 87f) })
        {
            var clamped = splitArena.ClampInside(chasmPt, applyPlayerInset: true, extraMargin: 0f);
            Assert.True(splitArena.SignedDistanceInside(clamped, applyPlayerInset: false, extraMargin: 0f) >= 0f,
                $"Chasm point {chasmPt} clamped to {clamped} which is still outside walkable floor.");
            Assert.True(clamped.X <= 94f || clamped.X >= 106f,
                $"Chasm point {chasmPt} clamped to {clamped} inside central chasm X in (94,106).");
        }
    }

    [Fact]
    public void EncounterHost_EmitsStaticDefaultArenaWhileScriptUnavailable()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ae4_default_arena_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(tempRoot, "global", "duties"));
            File.WriteAllText(Path.Combine(tempRoot, "global", "duties", "manifest.json"), JsonSerializer.Serialize(new DutyManifest
            {
                DutiesFile = "global/duties/metadata.json",
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = "test_arena",
                        TerritoryId = 7777u,
                        HasCustomScript = false
                    }
                ]
            }, MechanicsJsonContext.Default.DutyManifest));
            File.WriteAllText(Path.Combine(tempRoot, "global", "duties", "metadata.json"), JsonSerializer.Serialize(new DutiesMetadataDocument
            {
                Duties =
                [
                    new DutyMetadataEntry
                    {
                        DutyKey = "test_arena",
                        TerritoryId = 7777u,
                        Name = "Test Arena",
                        DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Rect, CenterX = 100f, CenterZ = 100f, HalfWidthOrRadius = 18f, HalfLength = 15f }
                    }
                ]
            }, MechanicsJsonContext.Default.DutiesMetadataDocument));

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = tempRoot;
            using var host = new EncounterHost(config);

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, 7777u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 7777u },
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };

            var sink = new EncounterMechanicSink();
            sink.BeginFrame(1f);
            var ranScript = host.EvaluateFrame(in frame, 1f, runtimeSessionId: 1L, sink);
            Assert.False(ranScript);
            Assert.Equal("test_arena", host.ActiveDutyKey);
            Assert.True(sink.HasArenaBounds, $"Expected default arena bounds; loaded={host.LoadedDutyCount}, key={host.ActiveDutyKey}");
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(18f, sink.ArenaBounds.Param1);
            Assert.Equal(15f, sink.ArenaBounds.Param2);

            var grid = new DynamicFloorGrid();
            var collision = new MockMemApiCollision { IsAvailable = true };
            collision.SetArenaFloor(ArenaBounds.CreateRect(Vector2.Zero, 40f, 40f));
            var validator = new ArenaPhysicsValidator();
            var pipeline = new EncounterPerceptionPipeline(
                config, host, new AutoHazardSensor(new MockMemApiData()),
                dynamicFloorSampler: new DynamicFloorSampler(collision, grid),
                arenaPhysicsValidator: validator);
            for (var i = 0; i < 100; i++)
            {
                var otherRoom = frame with
                {
                    Header = new CombatFrameHeader(2_000L + i * 100L, 7777u, 1UL),
                    Encounter = frame.Encounter with { InBossBattle = true, InCombat = true },
                    Player = frame.Player with { PositionYalms = Vector3.Zero }
                };
                pipeline.EnsurePerceivedForFrame(in otherRoom);
            }
            Assert.True(grid.HasCompletedInitialScan);
            Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(Vector2.Zero));
            Assert.True(pipeline.ArenaGate.IsBossEngaged);
            Assert.False(pipeline.LastArenaGateAllows);
            Assert.Equal(0, validator.MismatchCount);
        }
        finally
        {
            TryDeleteTempDir(tempRoot);
        }
    }
}

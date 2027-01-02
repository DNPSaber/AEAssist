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

    private static void AttachEx73Strategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex73", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex73", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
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

    [Fact]
    public void Ex73BlueShockwave_IgnoresSelfTargeted44592And44594_AndPromotesForNonTankOutsideCone()
    {
        // 复现 T1296 0180/0183 日志：44592 CastStarted 与 44594 ActionEffect 均以 Boss 自身为目标。
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong mtId = 1002UL;
            const ulong otId = 1003UL;
            const ulong bossId = 2001UL;
            const uint aidBlueVisual1 = 44592u;
            const uint aidBlueVisual2 = 44594u;
            const uint aidBlueHit = 44593u;

            // Boss 暂未选中坦克时，44592 自选目标不得产生朝正南的退化扇形。
            var bossNoTarget = new EntitySnapshot(bossId, 0x490Bu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 20f, 0f,
                false, true, aidBlueVisual1, 6_700L, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, bossId);
            var mtParty = new PartyMemberSnapshot(2, mtId, JobId.Warrior, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(82.8f, 0f, 85.6f)
            };
            var otParty = new PartyMemberSnapshot(3, otId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(117.5f, 0f, 86.0f)
            };

            var f0 = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(playerId, JobId.Astrologian, 100, new Vector3(105.8f, 0f, 110.1f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Entities = new[] { bossNoTarget },
                Party = new[] { mtParty, otParty },
                Events = new CombatEventBatch(9_980L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.CastStarted, bossId, aidBlueVisual1, 10_000L, 1, 1, TargetObjectId: bossId) })
            };
            var w0 = tracker.ProcessFrame(in f0, module);
            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);
            Assert.Equal(0, s0.Hazards.Length);

            // 第一段命中后 44594 再次自选目标且 Boss 切换仇恨至 OT：必须追踪 OT 而非覆盖回 Boss。
            // EncounterWorldTracker 以首帧为 0s 原点（w0.NowSec=0s, w1.NowSec=10.1s）。
            var hit1Actor = new EncounterActor { EntityId = 9001UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var hit1Cast = new ActorCastInfo { ActionId = aidBlueHit, TargetEntityId = mtId };
            module.DispatchEventCast(in hit1Actor, in hit1Cast, w0.NowSec + 7.0f);

            var bossActor = new EncounterActor { EntityId = bossId, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), TargetId = otId, IsHostile = true };
            var visual2Cast = new ActorCastInfo { ActionId = aidBlueVisual2, TargetEntityId = bossId };
            module.DispatchEventCast(in bossActor, in visual2Cast, w0.NowSec + 10.0f);

            var bossOnOt = new EntitySnapshot(bossId, 0x490Bu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 20f, 0f,
                false, false, null, null, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, otId);
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(20_100L, TerritoryEx73, 2UL),
                Player = f0.Player,
                Entities = new[] { bossOnOt },
                Party = new[] { mtParty, otParty }
            };
            var w1 = tracker.ProcessFrame(in f1, module);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            Assert.Equal(1, s1.Hazards.Length);
            var cone = s1.Hazards[0];
            Assert.Equal(HazardKind.Cone, cone.Kind);
            Assert.Equal(otId, cone.OwnerEntityId);

            // 经 CooperativeHazardResolver 解析：即便非坦克在扇形外侧 (105.8,110.1)，进入撤离窗后也必须导出为确定性障碍。
            var kin = new AllyKinematicsTracker();
            AllySnapshot[] allies =
            [
                new() { EntityId = mtId, Position = new Vector2(82.8f, 85.6f), Role = JobRole.Tank },
                new() { EntityId = otId, Position = new Vector2(117.5f, 86.0f), Role = JobRole.Tank }
            ];
            kin.Update(allies, new Vector2(100f, 78f), w1.NowSec - 0.2f);
            kin.Update(allies, new Vector2(100f, 78f), w1.NowSec);
            Span<HazardPrimitive> resolved = new HazardPrimitive[8];
            Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
            var coop = new CooperativeHazardResolver().Resolve(
                s1.Hazards, kin, SrdResolverOptions.Default, new Vector2(105.8f, 110.1f), 6f, w1.NowSec, 0.25f, resolved, visuals);
            Assert.Equal(1, coop.ResolvedHazardCount);
            Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73Prisons_ActiveTeleporterRoutesFromIsland0ToFirstPortalNotEastEdge()
    {
        // 复现 T1296 0181 t=291.72s / 0183 t=296.11s：6 号监狱 pos=(-100,100)，传送激活后必须指向首跳传送门 (-100,92.6) 而非东缘 (-91,100)。
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong playerId = 1001UL;
            var prisonPos = new Vector2(-100f, 100f);
            var playerPos = new Vector3(-102.13f, -357f, 100.08f);

            module.DispatchMapEffect(new MapEffectEvent { Index = 6, State = 0x00020001u, ObservedAtSec = 291.7f });

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(291_720L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(playerId, JobId.Astrologian, 100, playerPos, 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };
            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.Equal(4, sink.PlatformIslands.Length);
            Assert.Equal(3, sink.Affordances.Length);
            Assert.True(sink.HasGoal);
            Assert.Equal((byte)4, sink.Goal.RequiredIslandIdPlusOne);

            // 通过 TacticalPipelineKernel 端到端验证首段目标落到首跳传送门 (-100, 92.6)。
            var slot = new TacticalInputSlot();
            slot.Clear();
            slot.Epoch = 1UL;
            slot.NowSec = world.NowSec;
            slot.SolveOriginTimeSec = world.NowSec;
            slot.HasExplicitSolveOrigin = true;
            slot.SelfPositionXZ = new Vector2(playerPos.X, playerPos.Z);
            slot.ExtrapolatedSelfXZ = new Vector2(playerPos.X, playerPos.Z);
            slot.MoveSpeedYalmsPerSec = 6f;
            slot.TraversalState = new TraversalStateSnapshot { CurrentIslandId = 0, ElevationY = playerPos.Y };
            slot.ArenaSummary = new TacticalArenaSummary { Arena = sink.PlatformIslands[0].Bounds.ToArenaBounds() };
            slot.SolverConfig = SolverConfig.Default;
            slot.LatencyBudget = LatencyBudgetModel.Default;
            slot.Goal = sink.Goal;
            slot.PlatformIslandCount = sink.PlatformIslands.Length;
            slot.AffordanceCount = sink.Affordances.Length;
            for (var i = 0; i < sink.PlatformIslands.Length; i++)
                slot.PlatformIslands[i] = sink.PlatformIslands[i];
            for (var i = 0; i < sink.Affordances.Length; i++)
                slot.Affordances[i] = sink.Affordances[i];

            var kernel = new TacticalPipelineKernel(new StopwatchComputeClock());
            var plan = new CommittedTrajectoryPlan();
            var cancel = default(SolveCancellationToken);
            kernel.Solve(slot, plan, ref cancel);

            Assert.True(plan.IsValid);
            var firstPortal = prisonPos + new Vector2(0f, -7.4f);
            Assert.True(Vector2.Distance(plan.NextWaypointXZ, firstPortal) <= 2.1f,
                $"Expected first prison waypoint near portal {firstPortal}, got {plan.NextWaypointXZ}.");
            Assert.True(Vector2.Distance(plan.NextWaypointXZ, new Vector2(-91f, 100f)) > 5f,
                $"Waypoint {plan.NextWaypointXZ} regressed toward east edge (-91,100).");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73ShortCasts_ExistentialDreadAndAetherblightSurviveServerDelay_AndRect2UsesActionId45185()
    {
        // 复现 0180 t=39.99..41.01s (44555) 与 0182 t=520.09..521.10s (45185)：700ms 短读条服务端晚 ~0.30s 结算。
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 500UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var basePlayer = new PlayerSnapshot(1UL, JobId.Astrologian, 100, new Vector3(106.4f, 0f, 100.7f), 0f,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false);

            // 先推进首帧建立 EncounterWorldTracker 0s 时间原点（39_000ms -> 0s）。
            var originFrame = new CombatFrame { Header = new CombatFrameHeader(39_000L, TerritoryEx73, 1UL), Player = basePlayer };
            _ = tracker.ProcessFrame(in originFrame, module);

            var dreadStart = new ActorCastInfo { ActionId = 44555u, LocationXZ = new Vector2(93.98f, 84.98f), EndSec = 1.69f };
            var rect2Start = new ActorCastInfo { ActionId = 45185u, LocationXZ = new Vector2(99.99f, 77.99f), EndSec = 1.69f };
            module.DispatchCastStarted(in boss, in dreadStart, 0.99f);
            module.DispatchCastStarted(in boss, in rect2Start, 0.99f);

            // cast.EndSec 之后 +0.30s（1.99s）仍须保持活跃，不得被 CooperativeHazardResolver 提前丢弃。
            var lateFrame = new CombatFrame { Header = new CombatFrameHeader(40_990L, TerritoryEx73, 2UL), Player = basePlayer };
            var world = tracker.ProcessFrame(in lateFrame, module);
            Assert.Equal(1.99f, world.NowSec, precision: 2);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            var hasDread = false;
            var hasRect2With45185 = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].ActionId == 44555u && sink.Hazards[i].EndSec > world.NowSec + 0.01f)
                    hasDread = true;
                if (sink.Hazards[i].ActionId == 45185u && sink.Hazards[i].EndSec > world.NowSec + 0.01f)
                    hasRect2With45185 = true;
            }
            Assert.True(hasDread, "ExistentialDread (44555) must remain active past cast.EndSec+0.3s.");
            Assert.True(hasRect2With45185, "AetherblightRect2 (45185) must remain active past cast.EndSec+0.3s and report ActionId 45185.");

            // OnCastFinished 到达后立即清理。
            module.DispatchCastFinished(in boss, in dreadStart, 2.04f);
            module.DispatchCastFinished(in boss, in rect2Start, 2.04f);
            var doneFrame = lateFrame with { Header = new CombatFrameHeader(41_050L, TerritoryEx73, 3UL) };
            var doneWorld = tracker.ProcessFrame(in doneFrame, module);
            var doneSink = new EncounterMechanicSink();
            doneSink.BeginFrame(doneWorld.NowSec);
            module.Update(in doneWorld);
            module.Emit(in doneWorld, doneSink);
            Assert.Equal(0, doneSink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_GrandCrossProximity_TracksTwoPerpendicularOrbsAndEmitsSafeCornerAnchor()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const uint aidProx = 44570u;
            var orbN = new EncounterActor { EntityId = 3001UL, DataId = 0x4949u, PositionYalms = new Vector3(100f, 0f, 88f), IsHostile = true };
            var orbW = new EncounterActor { EntityId = 3002UL, DataId = 0x4949u, PositionYalms = new Vector3(88f, 0f, 100f), IsHostile = true };

            var castN = new ActorCastInfo { ActionId = aidProx, LocationXZ = new Vector2(100f, 88f), HasLocation = true, RotationRad = 0f, EndSec = 5.0f };
            var castW = new ActorCastInfo { ActionId = aidProx, LocationXZ = new Vector2(88f, 100f), HasLocation = true, RotationRad = MathF.PI * 0.5f, EndSec = 5.0f };
            module.DispatchCastStarted(in orbN, in castN, 0f);
            module.DispatchCastStarted(in orbW, in castW, 0f);

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
            };
            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            // Must emit BOTH half-circle proximity exclusions (not overwrite 1st with 2nd) and a safe SE corner anchor inside r=9y.
            Assert.Equal(2, sink.Hazards.Length);
            Assert.All(sink.Hazards.ToArray(), h =>
            {
                Assert.Equal(HazardKind.Rect, h.Kind);
                Assert.True(h.Param1 >= 13.0f, $"Expected half-circle exclusion length >= 13y, got {h.Param1}.");
                Assert.Equal(30f, h.Param2);
            });
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.PointAnchor, sink.Goal.Kind);
            Assert.True(sink.Goal.TargetPosition.X > 103.5f && sink.Goal.TargetPosition.Y > 103.5f,
                $"Expected safe corner anchor in SE quadrant opposite N+W orbs, got {sink.Goal.TargetPosition}.");
            Assert.True(Vector2.Distance(sink.Goal.TargetPosition, new Vector2(100f, 100f)) <= 8.5f);

            // Finishing orbN removes only orbN; orbW remains active.
            module.DispatchCastFinished(in orbN, in castN, 5.0f);
            var f2 = frame with { Header = new CombatFrameHeader(5_200L, TerritoryEx73, 2UL) };
            var w2 = tracker.ProcessFrame(in f2, module);
            var s2 = new EncounterMechanicSink();
            s2.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, s2);
            Assert.Equal(1, s2.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_HeadmarkerAndTetherOwnership_AndMutedStruggleLength40()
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
                    false, true, AidMutedStruggle, 4_000L, true, true, false, true, 50_000u, 50_000u, 0u, 0u, playerId)
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(playerId, JobId.BlackMage, 100, new Vector3(100f, -150f, -100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false),
                Entities = entities,
                Events = new CombatEventBatch(980L, 1_000L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.CastStarted, 2001UL, AidMutedStruggle, 1_000L, 1, 1, TargetObjectId: playerId) })
            };
            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            // P0: All 4 previously unowned headmarkers registered.
            var ownedHms = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(612u, ownedHms);
            Assert.Contains(381u, ownedHms);
            Assert.Contains(218u, ownedHms);
            Assert.Contains(615u, ownedHms);

            // P2: All 7 owned tethers registered.
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();
            foreach (var tid in new[] { 102u, 343u, 344u, 347u, 348u, 349u, 350u })
                Assert.Contains(tid, ownedTethers);

            // P1: AidMutedStruggle (44578) rect length must be 40f (not 24f).
            Assert.Contains(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && MathF.Abs(h.Param1 - 40f) < 0.01f && MathF.Abs(h.Param2 - 3f) < 0.01f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_ShockwaveComponent_Gates17sFourthSeasonAndSwitchesPartnerPreset()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            var tracker = new EncounterWorldTracker();

            const uint aidTheFourthSeason = 45168u;
            const ulong selfId = 1007UL; // D3
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            PartyMemberSnapshot[] party =
            [
                new(0, 1001UL, JobId.Warrior, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT, PositionYalms = new Vector3(95f, 0f, 92f) },
                new(1, 1002UL, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST, PositionYalms = new Vector3(105f, 0f, 92f) },
                new(2, 1003UL, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H1, PositionYalms = new Vector3(90f, 0f, 105f) },
                new(3, 1004UL, JobId.Scholar, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2, PositionYalms = new Vector3(110f, 0f, 105f) },
                new(6, selfId, JobId.Bard, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, ResolvedPartyPosition = PartyPosition.D3, PositionYalms = new Vector3(100f, 0f, 100f) }
            ];

            var baseFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D3
                },
                Entities = new[]
                {
                    new EntitySnapshot(500UL, 0x490Bu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 10f, 0f,
                        false, false, null, null, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, 1001UL) { IsBoss = true }
                },
                Party = party
            };
            _ = tracker.ProcessFrame(in baseFrame, module);

            // The Fourth Season resolves at t = 8.0 + 9.8 = 17.8s.
            var fourthCast = new ActorCastInfo { ActionId = aidTheFourthSeason, EndSec = 8.0f };
            module.DispatchCastStarted(in boss, in fourthCast, 0f);

            // At t=10.0s (< 17.8 - 4.0 = 13.8s): must emit ZERO goals and ZERO hazards so Relentless Reaping dodges are unobstructed.
            var fEarly = baseFrame with { Header = new CombatFrameHeader(11_000L, TerritoryEx73, 2UL) };
            var wEarly = tracker.ProcessFrame(in fEarly, module);
            var sEarly = new EncounterMechanicSink();
            sEarly.BeginFrame(wEarly.NowSec);
            module.Update(in wEarly);
            module.Emit(in wEarly, sEarly);
            Assert.False(sEarly.HasGoal);
            Assert.Equal(0, sEarly.Hazards.Length);

            // At t=14.5s (>= 18.25 - 4.0 = 14.25s): emits soft stack goal on H1 (support_melee default) and delayed-snapshot opposite cones.
            var fLate = baseFrame with { Header = new CombatFrameHeader(15_500L, TerritoryEx73, 3UL) };
            var wLate = tracker.ProcessFrame(in fLate, module);
            var sLate = new EncounterMechanicSink();
            sLate.BeginFrame(wLate.NowSec);
            module.Update(in wLate);
            module.Emit(in wLate, sLate);
            Assert.True(sLate.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sLate.LastGoalHintKind);
            Assert.Equal(1003UL, sLate.ActiveStackGoalTargetId); // H1 paired with D3 under support_melee
            Assert.Equal(3, sLate.Hazards.Length);
            Assert.All(sLate.Hazards.ToArray(), h => Assert.True(h.StartSec >= 17.70f, $"Cone StartSec {h.StartSec} must use delayed snapshot (end-0.5s)."));

            // At t=16.5s (>= 18.25 - 2.6 = 15.65s, after Wave 3): stack goal becomes mandatory and stays active through 18.05s.
            var fResolve = baseFrame with { Header = new CombatFrameHeader(17_500L, TerritoryEx73, 4UL) };
            var wResolve = tracker.ProcessFrame(in fResolve, module);
            var sResolve = new EncounterMechanicSink();
            sResolve.BeginFrame(wResolve.NowSec);
            module.Update(in wResolve);
            module.Emit(in wResolve, sResolve);
            Assert.True(sResolve.HasGoal);
            Assert.True(sResolve.GoalIsMandatory);
            Assert.Equal(1003UL, sResolve.ActiveStackGoalTargetId);

            // cn_moogle also uses support_melee (MT+D1, ST+D2, H1+D3, H2+D4), matching CN PF logs.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sCn = new EncounterMechanicSink();
            sCn.BeginFrame(wLate.NowSec);
            module.Emit(in wLate, sCn);
            Assert.True(sCn.HasGoal);
            Assert.Equal(1003UL, sCn.ActiveStackGoalTargetId);

            // Explicit clock_adjacent option still pairs D3 with MT (1001UL).
            module.ApplyStrategySelection(new DutyStrategySelection
            {
                StrategyId = "default",
                OptionOverrides = new Dictionary<string, string> { ["shockwave.pairs"] = "clock_adjacent" }
            });
            var sAdj = new EncounterMechanicSink();
            sAdj.BeginFrame(wLate.NowSec);
            module.Emit(in wLate, sAdj);
            Assert.True(sAdj.HasGoal);
            Assert.Equal(1001UL, sAdj.ActiveStackGoalTargetId);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_SmiteOfGloomAndGrandCrossSpread_EmitSelfOwnedDynamicDelayedAnd4WaySlots()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong selfId = 1001UL;
            const uint aidSmiteVisual = 44601u;
            const uint aidSmite = 44602u;
            const uint aidShock = 44573u;
            const uint aidGcSpread = 44572u;
            const uint iconGc = 611u;
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D4
                },
                Party = new[]
                {
                    new PartyMemberSnapshot(0, selfId, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { ResolvedPartyPosition = PartyPosition.D4, PositionYalms = new Vector3(100f, 0f, 100f) },
                    new PartyMemberSnapshot(1, 1002UL, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { ResolvedPartyPosition = PartyPosition.H1, PositionYalms = new Vector3(92f, 0f, 100f) }
                }
            };
            _ = tracker.ProcessFrame(in frame, module);

            // 1. Smite of Gloom emits SelfOwnedDynamic on self + delayed snapshot StartSec = end - 0.5s.
            var smiteCast = new ActorCastInfo { ActionId = aidSmiteVisual, EndSec = 7.0f };
            module.DispatchCastStarted(in boss, in smiteCast, 0f);
            var fSmite = frame with { Header = new CombatFrameHeader(2_000L, TerritoryEx73, 2UL) };
            var wSmite = tracker.ProcessFrame(in fSmite, module);
            var sSmite = new EncounterMechanicSink();
            sSmite.BeginFrame(wSmite.NowSec);
            module.Update(in wSmite);
            module.Emit(in wSmite, sSmite);

            Assert.Contains(sSmite.Hazards.ToArray(), h => h.Certainty == HazardCertainty.SelfOwnedDynamic && h.OwnerEntityId == selfId && h.Param1 == 10f && h.StartSec >= 6.45f);
            Assert.Contains(sSmite.Hazards.ToArray(), h => h.Certainty == HazardCertainty.AllyOwnedDynamic && h.OwnerEntityId == 1002UL && h.StartSec >= 6.45f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = aidSmite }, 7.0f);

            // 2. GrandCross: 4 cardinal Shock towers + HM 611 on self -> emits 4 intercardinal spread slots AND SelfOwnedDynamic spread circle.
            module.DispatchEventIcon(in boss, iconGc, selfId, 8.0f);
            var towerPositions = new[] { new Vector2(100f, 94f), new Vector2(106f, 100f), new Vector2(100f, 106f), new Vector2(94f, 100f) };
            for (var i = 0; i < 4; i++)
            {
                var tActor = new EncounterActor { EntityId = 4000UL + (ulong)i, PositionYalms = new Vector3(towerPositions[i].X, 0f, towerPositions[i].Y), IsHostile = true };
                module.DispatchCastStarted(in tActor, new ActorCastInfo { ActionId = aidShock, LocationXZ = towerPositions[i], HasLocation = true, EndSec = 14.0f }, 8.5f);
            }
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidGcSpread, TargetEntityId = selfId, EndSec = 14.0f }, 9.0f);

            var fGc = frame with { Header = new CombatFrameHeader(11_000L, TerritoryEx73, 3UL) };
            var wGc = tracker.ProcessFrame(in fGc, module);
            var sGc = new EncounterMechanicSink();
            sGc.BeginFrame(wGc.NowSec);
            module.Update(in wGc);
            module.Emit(in wGc, sGc);

            Assert.Contains(sGc.Hazards.ToArray(), h => h.Certainty == HazardCertainty.SelfOwnedDynamic && h.OwnerEntityId == selfId && h.Param1 == 3f && h.StartSec >= 13.45f);
            var spreadSlotSpec = sGc.SlotAssignments.ToArray().Single(s => s.RuleId == aidGcSpread);
            Assert.Equal(4, spreadSlotSpec.SlotCount);
            for (var q = 0; q < 4; q++)
            {
                var rel = spreadSlotSpec.Slots[q].AnchorXZ - new Vector2(100f, 100f);
                // Intercardinal slots have |dx| ~= |dz| > 4.5y and sit inside the 9y circle.
                Assert.True(MathF.Abs(rel.X) > 4.5f && MathF.Abs(rel.Y) > 4.5f,
                    $"Expected intercardinal spread slot opposite cardinal towers, got {spreadSlotSpec.Slots[q].AnchorXZ}.");
                Assert.True(rel.Length() <= 8.5f);
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_StrategiesAndWaymarks_AreValidAndWireMassMacabrePriority()
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex73", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex73", "waymarks.json");
        Assert.True(File.Exists(stratPath));
        Assert.True(File.Exists(wmPath));

        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        Assert.Equal("ex73", stratDoc!.DutyKey);
        Assert.Equal("ex73", wmDoc!.DutyKey);
        Assert.Equal(1062u, wmDoc.MapId);
        Assert.Equal(3, stratDoc.Strategies.Count);
        Assert.Equal(3, wmDoc.Presets.Count);

        foreach (var id in new[] { "default", "game8", "cn_moogle" })
        {
            var profile = stratDoc.Strategies.Single(s => s.StrategyId == id);
            Assert.Equal(8, profile.RolePriorityOrder.Distinct().Count());
            var preset = wmDoc.Presets.Single(p => p.StrategyId == id);
            Assert.Equal(1062u, preset.MapId);
            foreach (var key in new[] { "A", "B", "C", "D", "1", "2", "3", "4" })
            {
                Assert.True(preset.Marks.TryGetValue(key, out var mark));
                var dist = Vector2.Distance(new Vector2(mark.X, mark.Z), new Vector2(100f, 100f));
                Assert.True(dist <= 8.5f, $"Waymark {key} in {id} must fit inside Grand Cross r=9y circle ({dist:F2}y).");
            }
        }

        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, IsHostile = true };

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "Moogle" });
            Assert.Equal("cn_moogle", module.ActiveStrategy.StrategyId);
            Assert.True(module.ActiveStrategy.HasChoreographyCues);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidMassMacabre, EndSec = 10f }, 5f);
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(6_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
            };
            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Emit(in world, sink);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var mm = sink.SlotAssignments[0];
            Assert.Equal(2, mm.SlotCount);
            // Under cn_moogle lp_split on unsplit arena, north center tower (100,94) binds Group1 and south (100,106) binds Group2.
            Assert.Equal(PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D3, mm.Slots[0].AllowedPositions);
            Assert.Equal(PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.D4, mm.Slots[1].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_FearOfDeathHands_NoGhostRespawnAfter44552AndGatedDuring44551()
    {
        // Symptom (a)+(b): AnimState1==1 on IcyHands1 after 44552 previously re-spawned ghost 44552 rects during ColdGrip.
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong selfId = 1001UL;
            const ulong allyId = 1002UL;
            const ulong handId = 3001UL;
            const uint oidIcyHands1 = 0x490Cu;
            const uint aidFodCircle = 44551u;
            const uint aidGraspBait = 44552u;

            var handEntity = new EntitySnapshot(handId, oidIcyHands1, CombatEntityCategory.Hostile, new Vector3(104f, 0f, 90f), 1f, 0f,
                false, false, null, null, false, true, false, true, 100u, 100u, 0u, 0u, null)
            {
                AnimState1 = 1
            };
            PartyMemberSnapshot[] party =
            [
                new(0, selfId, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { PositionYalms = new Vector3(105f, 0f, 88.5f) },
                new(1, allyId, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { PositionYalms = new Vector3(95f, 0f, 95f) }
            ];
            var baseFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(28_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.BlackMage, 100, new Vector3(105f, 0f, 88.5f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false),
                Entities = new[] { handEntity },
                Party = party
            };

            // 1. Hand created + 44551 circle active: must emit ONLY 44551 circle, ZERO premature 44552 bait rects.
            var w0 = tracker.ProcessFrame(in baseFrame, module);
            var handActor = new EncounterActor { EntityId = handId, DataId = oidIcyHands1, PositionYalms = new Vector3(104f, 0f, 90f), AnimState1 = 1 };
            module.DispatchCastStarted(in handActor, new ActorCastInfo { ActionId = aidFodCircle, LocationXZ = new Vector2(104f, 90f), HasLocation = true, EndSec = w0.NowSec + 3.0f }, w0.NowSec);

            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);
            Assert.Contains(s0.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 3f) < 0.01f);
            Assert.DoesNotContain(s0.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);

            // 2. 44551 finishes + PAT 4562 activates bait: 44552 rect emits cleanly.
            var f1 = baseFrame with { Header = new CombatFrameHeader(31_500L, TerritoryEx73, 2UL) };
            var w1 = tracker.ProcessFrame(in f1, module);
            module.DispatchCastFinished(in handActor, new ActorCastInfo { ActionId = aidFodCircle }, w1.NowSec);
            module.DispatchActorPlayActionTimeline(in handActor, 4562, w1.NowSec);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);
            Assert.Contains(s1.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Certainty == HazardCertainty.SelfOwnedDynamic);

            // 3. 44552 resolves at t+6.2s, hand lingers with AnimState1==1 during ColdGrip: must emit ZERO ghost 44552 rects.
            module.DispatchEventCast(in handActor, new ActorCastInfo { ActionId = aidGraspBait }, w1.NowSec + 2.2f);
            module.DispatchActorPlayActionTimeline(in handActor, 4574, w1.NowSec + 4.0f);
            for (var step = 0; step < 3; step++)
            {
                var fAfter = baseFrame with { Header = new CombatFrameHeader(36_500L + (step * 1_500L), TerritoryEx73, (ulong)(3 + step)) };
                var wAfter = tracker.ProcessFrame(in fAfter, module);
                var sAfter = new EncounterMechanicSink();
                sAfter.BeginFrame(wAfter.NowSec);
                module.Update(in wAfter);
                module.Emit(in wAfter, sAfter);
                Assert.Equal(0, sAfter.Hazards.Length);
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_ColdGripExistentialDread_PrePositionsOnSafeEdgeWithoutZDrift()
    {
        // Symptom (b): ColdGrip (44612) + 44553 (West safe) must pre-stage smoothly near X=95.2 holding player Z,
        // with accurate ExistentialDread timing and zero origin bias distortion.
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var helperW = new EncounterActor { EntityId = 501UL, DataId = 9020u, PositionYalms = new Vector3(88f, 0f, 85f), IsHostile = true };
            var helperE = new EncounterActor { EntityId = 502UL, DataId = 9020u, PositionYalms = new Vector3(112f, 0f, 85f), IsHostile = true };

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(34_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.RedMage, 100, new Vector3(102f, 0f, 94.5f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
            };
            var w0 = tracker.ProcessFrame(in frame, module);

            module.DispatchCastStarted(in helperW, new ActorCastInfo { ActionId = 44612u, LocationXZ = new Vector2(88f, 85f), HasLocation = true, EndSec = w0.NowSec + 5.7f }, w0.NowSec);
            module.DispatchCastStarted(in helperE, new ActorCastInfo { ActionId = 44612u, LocationXZ = new Vector2(112f, 85f), HasLocation = true, EndSec = w0.NowSec + 5.7f }, w0.NowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 44553u, LocationXZ = new Vector2(100f, 78f), HasLocation = true, EndSec = w0.NowSec + 5.7f }, w0.NowSec);

            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);

            Assert.Equal(2, s0.Hazards.Length);
            Assert.Equal(1, s0.FutureHazards.Length);
            Assert.Equal(106f, s0.FutureHazards[0].Origin.X, precision: 2); // exact 100+6, no +1 bias distortion
            Assert.True(s0.FutureHazards[0].EndSec <= w0.NowSec + 7.65f, $"Expected ExistentialDread EndSec near +7.55s, got {s0.FutureHazards[0].EndSec}.");
            Assert.True(s0.HasGoal);
            Assert.False(s0.GoalIsMandatory);
            Assert.Equal(95.2f, s0.Goal.TargetPosition.X, precision: 1);
            Assert.Equal(94.5f, s0.Goal.TargetPosition.Y, precision: 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_AetherblightDonutToCirclePreStages_AndShockwaveKeepsPartnerWhenAllyPositionUnresolved()
    {
        // Symptom (c): RelentlessReaping Donut->Circle pre-stages near r=14.8y; Shockwave 44559 targets healers;
        // Shockwave 44560 keeps D2 paired with ST even when another support's PartyPosition is None.
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            var tracker = new EncounterWorldTracker();

            const ulong selfId = 1006UL; // D2
            const ulong stId = 1002UL;
            const ulong h2Id = 1004UL;
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            PartyMemberSnapshot[] party =
            [
                new(0, 1001UL, JobId.Warrior, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT, PositionYalms = new Vector3(88f, 0f, 95f) },
                new(1, stId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST, PositionYalms = new Vector3(112f, 0f, 95f) },
                new(2, 1003UL, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.None, PositionYalms = new Vector3(93f, 0f, 98f) },
                new(3, h2Id, JobId.Scholar, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2, PositionYalms = new Vector3(106f, 0f, 94f) },
                new(5, selfId, JobId.RedMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D2, PositionYalms = new Vector3(105.5f, 0f, 93.5f) }
            ];
            var baseFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.RedMage, 100, new Vector3(105.5f, 0f, 93.5f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D2
                },
                Entities = new[]
                {
                    new EntitySnapshot(500UL, 0x490Bu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 10f, 0f,
                        false, false, null, null, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, 1001UL) { IsBoss = true }
                },
                Party = party
            };
            var w0 = tracker.ProcessFrame(in baseFrame, module);

            // 1. Donut (In) followed by Circle (Out) -> emits soft pre-stage anchor near r=14.8y from (100,78).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidRelentlessReaping, EndSec = w0.NowSec + 10f }, w0.NowSec);
            module.DispatchEventIcon(in boss, IconAetherblightDonut, boss.EntityId, w0.NowSec + 1f);
            module.DispatchEventIcon(in boss, IconAetherblightCircle, boss.EntityId, w0.NowSec + 2f);
            module.DispatchEventIcon(in boss, IconAetherblightRectSingle, boss.EntityId, w0.NowSec + 3f);
            module.DispatchEventIcon(in boss, IconAetherblightRectDouble, boss.EntityId, w0.NowSec + 4f);
            module.DispatchActorModelStateChanged(in boss, 0, 21, w0.NowSec + 5f); // Donut first, Circle second

            var fWave1 = baseFrame with { Header = new CombatFrameHeader(15_000L, TerritoryEx73, 2UL) };
            var wWave1 = tracker.ProcessFrame(in fWave1, module);
            var sWave1 = new EncounterMechanicSink();
            sWave1.BeginFrame(wWave1.NowSec);
            module.Update(in wWave1);
            module.Emit(in wWave1, sWave1);
            Assert.True(sWave1.HasGoal);
            Assert.False(sWave1.GoalIsMandatory);
            var distFromBoss = Vector2.Distance(sWave1.Goal.TargetPosition, new Vector2(100f, 78f));
            Assert.InRange(distFromBoss, 13.5f, 16.0f);

            // 2. FourfoldBlight (44558) with H1=PartyPosition.None and player much closer to H2 (106,94) than ST (112,95):
            // D2 must STILL pair with ST (1002UL), never picking nearby H2 (1004UL).
            module.ResetRun();
            var fSw = baseFrame with { Header = new CombatFrameHeader(20_000L, TerritoryEx73, 3UL) };
            var wSw = tracker.ProcessFrame(in fSw, module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 44558u, EndSec = wSw.NowSec + 4.7f }, wSw.NowSec);
            var fSwLate = baseFrame with { Header = new CombatFrameHeader(25_500L, TerritoryEx73, 4UL) };
            var wSwLate = tracker.ProcessFrame(in fSwLate, module);
            var sSw = new EncounterMechanicSink();
            sSw.BeginFrame(wSwLate.NowSec);
            module.Update(in wSwLate);
            module.Emit(in wSwLate, sSw);
            Assert.True(sSw.HasGoal);
            Assert.Equal(stId, sSw.ActiveStackGoalTargetId);

            // 3. TwofoldBlight (44557) targets Healers (H2=1004UL for Group2 D2), not Tanks.
            module.ResetRun();
            var fLp = baseFrame with { Header = new CombatFrameHeader(30_000L, TerritoryEx73, 5UL) };
            var wLp = tracker.ProcessFrame(in fLp, module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 44557u, EndSec = wLp.NowSec + 4.7f }, wLp.NowSec);
            var fLpLate = baseFrame with { Header = new CombatFrameHeader(35_500L, TerritoryEx73, 6UL) };
            var wLpLate = tracker.ProcessFrame(in fLpLate, module);
            var sLp = new EncounterMechanicSink();
            sLp.BeginFrame(wLpLate.NowSec);
            module.Update(in wLpLate);
            module.Emit(in wLpLate, sLp);
            Assert.True(sLp.HasGoal);
            Assert.Equal(h2Id, sLp.ActiveStackGoalTargetId);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_BlueShockwave_AnticipatesStHit2BeforeProvokeAndSolverClearsBothTanks()
    {
        // Symptom (d): Reproduces F3 #2 (MT=(83,85.6), ST=(117.3,86.0), D2=(106.5,94.3)):
        // Hit 1 emits ST future cone; right after Hit 1 lands (before late Provoke), ST's cone activates immediately
        // alongside MT's cone, and solver moves D2 into the center safe wedge clearing BOTH cones.
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong selfId = 1001UL;
            const ulong mtId = 1002UL;
            const ulong stId = 1003UL;
            const ulong bossId = 2001UL;
            var mtPos = new Vector3(83.0f, 0f, 85.6f);
            var stPos = new Vector3(117.3f, 0f, 86.0f);
            var selfPos = new Vector3(106.5f, 0f, 94.3f);

            var bossOnMt = new EntitySnapshot(bossId, 0x490Bu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 78f), 20f, 0f,
                false, true, 44592u, 6_700L, true, true, false, true, 50_000_000u, 50_000_000u, 0u, 0u, mtId);
            PartyMemberSnapshot[] party =
            [
                new(0, selfId, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, PositionYalms = selfPos },
                new(1, mtId, JobId.Warrior, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = mtPos },
                new(2, stId, JobId.Paladin, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = stPos }
            ];

            var f0 = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.BlackMage, 100, selfPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false),
                Entities = new[] { bossOnMt },
                Party = party,
                Events = new CombatEventBatch(9_980L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.CastStarted, bossId, 44592u, 10_000L, 1, 1, TargetObjectId: bossId) })
            };
            var w0 = tracker.ProcessFrame(in f0, module);
            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);
            Assert.Equal(1, s0.Hazards.Length);
            Assert.Equal(mtId, s0.Hazards[0].OwnerEntityId);
            Assert.Equal(1, s0.FutureHazards.Length);
            Assert.Equal(stId, s0.FutureHazards[0].OwnerEntityId);

            // Hit 1 lands on MT at t+7.2s; boss STILL targets MT (ST has not provoked yet).
            var hit1Actor = new EncounterActor { EntityId = 9001UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            module.DispatchEventCast(in hit1Actor, new ActorCastInfo { ActionId = 44593u, TargetEntityId = mtId }, w0.NowSec + 7.2f);

            var f1 = f0 with
            {
                Header = new CombatFrameHeader(19_500L, TerritoryEx73, 2UL), // 2.3s into Hit 2 window (1.8s before Hit 2)
                Events = new CombatEventBatch(19_480L, 19_500L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };
            var w1 = tracker.ProcessFrame(in f1, module);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            Assert.Equal(2, s1.Hazards.Length);
            Assert.Contains(s1.Hazards.ToArray(), h => h.OwnerEntityId == stId && h.Kind == HazardKind.Cone);
            Assert.Contains(s1.Hazards.ToArray(), h => h.OwnerEntityId == mtId && h.Kind == HazardKind.Cone);

            // Resolve through CooperativeHazardResolver + HybridAvoidanceSolver: D2 must move cleanly into safe center wedge.
            var kin = new AllyKinematicsTracker();
            AllySnapshot[] allies =
            [
                new() { EntityId = mtId, Position = new Vector2(mtPos.X, mtPos.Z), Role = JobRole.Tank },
                new() { EntityId = stId, Position = new Vector2(stPos.X, stPos.Z), Role = JobRole.Tank }
            ];
            kin.Update(allies, new Vector2(100f, 78f), w1.NowSec - 0.2f);
            kin.Update(allies, new Vector2(100f, 78f), w1.NowSec);
            var resolved = new HazardPrimitive[8];
            Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
            var coop = new CooperativeHazardResolver().Resolve(
                s1.Hazards, kin, SrdResolverOptions.Default, new Vector2(selfPos.X, selfPos.Z), 6f, w1.NowSec, 0.25f, resolved, visuals);
            Assert.Equal(2, coop.ResolvedHazardCount);

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f));
            var goal = GoalSpec.None();
            var playerState = new SolverPlayerState
            {
                Position = new Vector2(selfPos.X, selfPos.Z),
                MoveSpeedYalmsPerSec = 6f
            };
            var cfg = SolverConfig.Default;
            var res = solver.Solve(
                ws,
                in domain,
                resolved.AsSpan(0, coop.ResolvedHazardCount),
                in goal,
                in playerState,
                w1.NowSec,
                in cfg);
            Assert.True(res.Tier != SolveTier.Unavoidable, $"Expected safe center wedge outside both MT and ST cones, got tier={res.Tier} target={res.TargetPoint}.");
            // Verify target clears both 50-degree tank cones from boss (100, 78).
            var bossXZ = new Vector2(100f, 78f);
            var targetAng = MathF.Atan2(res.TargetPoint.X - bossXZ.X, res.TargetPoint.Y - bossXZ.Y);
            var mtAng = MathF.Atan2(mtPos.X - bossXZ.X, mtPos.Z - bossXZ.Y);
            var stAng = MathF.Atan2(stPos.X - bossXZ.X, stPos.Z - bossXZ.Y);
            Assert.True(MathF.Abs(MechanicsMath.WrapAngleRad(targetAng - stAng)) > 50f * (MathF.PI / 180f),
                $"Target {res.TargetPoint} still inside ST 50-deg cone.");
            Assert.True(MathF.Abs(MechanicsMath.WrapAngleRad(targetAng - mtAng)) > 50f * (MathF.PI / 180f),
                $"Target {res.TargetPoint} walked into MT 50-deg cone.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_MementoMoriLightDark_DirectsNonTankToLightSideAndDefersSmiteOfGloom()
    {
        // Symptom (e): 44565 = Light West / Dark East; 44566 = Light East / Dark West.
        // Non-tanks go to Light side, Tanks go to Dark side; SmiteOfGloom stays inactive until split finishes.
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };

            var d2Frame = new CombatFrame
            {
                Header = new CombatFrameHeader(47_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1001UL, JobId.RedMage, 100, new Vector3(110f, 0f, 92f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D2
                },
                Party = new[]
                {
                    new PartyMemberSnapshot(0, 1001UL, JobId.RedMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, PositionYalms = new Vector3(110f, 0f, 92f) },
                    new PartyMemberSnapshot(1, 1002UL, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(88f, 0f, 92f) },
                    new PartyMemberSnapshot(2, 1003UL, JobId.Paladin, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(114f, 0f, 88f) }
                }
            };

            // 1. 44565 (Light West / Dark East): D2 goes West (<94), zero premature SmiteOfGloom circles.
            var w0 = tracker.ProcessFrame(in d2Frame, module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 44565u, LocationXZ = new Vector2(100f, 78f), HasLocation = true, EndSec = w0.NowSec + 4.7f }, w0.NowSec);
            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);
            Assert.True(s0.HasGoal);
            Assert.True(s0.GoalIsMandatory);
            Assert.True(s0.Goal.TargetPosition.X < 94f, $"D2 must go to Light West side on 44565, got {s0.Goal.TargetPosition}.");
            Assert.DoesNotContain(s0.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && h.Param1 == 10f);

            // Tank on 44565 goes to Dark East (>106).
            var tankFrame = d2Frame with
            {
                Header = new CombatFrameHeader(47_500L, TerritoryEx73, 2UL),
                Player = new PlayerSnapshot(1003UL, JobId.Paladin, 100, new Vector3(90f, 0f, 92f), 0f, 300_000u, 300_000u, 10_000u, 10_000u, true, false)
                {
                    Role = JobRole.Tank,
                    PartyPosition = PartyPosition.ST
                }
            };
            var wTank = tracker.ProcessFrame(in tankFrame, module);
            var sTank = new EncounterMechanicSink();
            sTank.BeginFrame(wTank.NowSec);
            module.Update(in wTank);
            module.Emit(in wTank, sTank);
            Assert.True(sTank.HasGoal);
            Assert.True(sTank.Goal.TargetPosition.X > 106f, $"Tank must go to Dark East side on 44565, got {sTank.Goal.TargetPosition}.");

            // 2. After 44565 finishes splitting, SmiteOfGloom activates and ignores allies across the chasm.
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 44565u }, w0.NowSec + 4.7f);
            var d2WestFrame = d2Frame with
            {
                Header = new CombatFrameHeader(52_500L, TerritoryEx73, 3UL),
                Player = d2Frame.Player with { PositionYalms = new Vector3(90f, 0f, 92f) }
            };
            var wSplit = tracker.ProcessFrame(in d2WestFrame, module);
            var sSplit = new EncounterMechanicSink();
            sSplit.BeginFrame(wSplit.NowSec);
            module.Update(in wSplit);
            module.Emit(in wSplit, sSplit);
            Assert.Contains(sSplit.Hazards.ToArray(), h => h.OwnerEntityId == 1002UL && h.Param1 == 10f); // same-side healer
            Assert.DoesNotContain(sSplit.Hazards.ToArray(), h => h.OwnerEntityId == 1003UL && h.Param1 == 10f); // opposite-side tank filtered

            // 3. 44566 (Light East / Dark West): D2 goes East (>106).
            module.ResetRun();
            var w44566 = tracker.ProcessFrame(in d2WestFrame, module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 44566u, LocationXZ = new Vector2(100f, 78f), HasLocation = true, EndSec = w44566.NowSec + 4.7f }, w44566.NowSec);
            var s44566 = new EncounterMechanicSink();
            s44566.BeginFrame(w44566.NowSec);
            module.Update(in w44566);
            module.Emit(in w44566, s44566);
            Assert.True(s44566.HasGoal);
            Assert.True(s44566.Goal.TargetPosition.X > 106f, $"D2 must go to Light East side on 44566, got {s44566.Goal.TargetPosition}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_GrandCross_YellowPuddlesAndTetherLasers_AvoidsBothBeamsAndUsesClockSlots()
    {
        // Symptom (f)+(h): Reproduces F2 t=144.87s Tether 343+344 + 44571 puddles; both lasers within 4.5s are emitted
        // as active hazards with calibrated offsets (+44.3/-150.5) & 2.85y half-width; Shock tower forbidden hazards are delayed.
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            var tracker = new EncounterWorldTracker();

            const ulong selfId = 1006UL; // D2
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(145_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.BlackMage, 100, new Vector3(101.0f, 0f, 98.1f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D2
                },
                Party = new[]
                {
                    new PartyMemberSnapshot(0, 1001UL, JobId.Warrior, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT },
                    new PartyMemberSnapshot(1, 1002UL, JobId.Paladin, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST },
                    new PartyMemberSnapshot(2, 1003UL, JobId.WhiteMage, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H1 },
                    new PartyMemberSnapshot(3, 1004UL, JobId.Scholar, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2 },
                    new PartyMemberSnapshot(4, 1005UL, JobId.Samurai, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D1 },
                    new PartyMemberSnapshot(5, selfId, JobId.BlackMage, 100, 186_000u, 186_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D2 },
                    new PartyMemberSnapshot(6, 1007UL, JobId.Bard, 100, 190_000u, 190_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, ResolvedPartyPosition = PartyPosition.D3 },
                    new PartyMemberSnapshot(7, 1008UL, JobId.RedMage, 100, 186_000u, 186_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D4 }
                }
            };
            var w0 = tracker.ProcessFrame(in frame, module);

            // Shrink arena to Grand Cross r=9y circle and spawn both tethered orbs (F2 t=144.87s).
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = w0.NowSec });
            var orb343 = new EncounterActor { EntityId = 3001UL, DataId = 0x4949u, PositionYalms = new Vector3(104.6f, 0f, 88.9f), IsHostile = true };
            var orb344 = new EncounterActor { EntityId = 3002UL, DataId = 0x4914u, PositionYalms = new Vector3(110.6f, 0f, 105.7f), IsHostile = true };
            module.DispatchTethered(in orb343, new ActorTetherEvent { TargetEntityId = 3011UL, TetherId = 343u }, w0.NowSec);
            module.DispatchTethered(in orb344, new ActorTetherEvent { TargetEntityId = 3012UL, TetherId = 344u }, w0.NowSec);

            // At t+3.0s (yellow puddles active, both lasers within 4.35s): BOTH lasers are submitted as active hazards.
            var fMid = frame with { Header = new CombatFrameHeader(148_000L, TerritoryEx73, 2UL) };
            var wMid = tracker.ProcessFrame(in fMid, module);
            var sMid = new EncounterMechanicSink();
            sMid.BeginFrame(wMid.NowSec);
            module.Update(in wMid);
            module.Emit(in wMid, sMid);
            var rects = sMid.Hazards.ToArray().Where(h => h.Kind == HazardKind.Rect).ToArray();
            Assert.Equal(2, rects.Length);
            Assert.All(rects, r => Assert.Equal(2.85f, r.Param2, precision: 2));

            // 4 DPS receive HM 611 (forbidden from towers -> spread slots); 4 Supports soak cardinal Shock towers.
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, IsHostile = true };
            foreach (var dpsId in new[] { 1005UL, selfId, 1007UL, 1008UL })
                module.DispatchEventIcon(in boss, 611u, dpsId, wMid.NowSec);
            var towerPositions = new[] { new Vector2(100f, 94.5f), new Vector2(105.5f, 100f), new Vector2(100f, 105.5f), new Vector2(94.5f, 100f) };
            for (var i = 0; i < 4; i++)
            {
                var tActor = new EncounterActor { EntityId = 4000UL + (ulong)i, PositionYalms = new Vector3(towerPositions[i].X, 0f, towerPositions[i].Y), IsHostile = true };
                module.DispatchCastStarted(in tActor, new ActorCastInfo { ActionId = 44573u, LocationXZ = towerPositions[i], HasLocation = true, EndSec = wMid.NowSec + 4.7f }, wMid.NowSec);
            }
            var sTowers = new EncounterMechanicSink();
            sTowers.BeginFrame(wMid.NowSec);
            module.Update(in wMid);
            module.Emit(in wMid, sTowers);

            // Forbidden-player Shock tower circles must use delayed snapshot (StartSec >= EndSec - 0.55f).
            var shockCircles = sTowers.Hazards.ToArray().Where(h => h.Kind == HazardKind.Circle && h.Param1 == 3f).ToArray();
            Assert.Equal(4, shockCircles.Length);
            Assert.All(shockCircles, c => Assert.True(c.StartSec >= c.EndSec - 0.55f, $"Shock tower circle StartSec {c.StartSec} must be delayed."));

            // Spread slots (for the 4 DPS) must assign 4 distinct DPS PreferredPositions (D1/D2/D3/D4), not Supports!
            var spreadSpec = sTowers.SlotAssignments.ToArray().Single(s => s.RuleId == 44572u);
            var spreadPrefs = Enumerable.Range(0, spreadSpec.SlotCount).Select(i => spreadSpec.Slots[i].PreferredPosition).ToArray();
            Assert.Equal(4, spreadPrefs.Distinct().Count());
            Assert.All(spreadPrefs, p => Assert.True(p is PartyPosition.D1 or PartyPosition.D2 or PartyPosition.D3 or PartyPosition.D4,
                $"Expected DPS preferred position on DPS spread slot, got {p}."));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_FiveRingInvitation_WaitsOutsideBlackHandBeforeEnteringCenterDonut()
    {
        // Symptom (g): Reproduces F4 t=399.64s where player at (88.4, 107.3) previously walked straight into
        // Invitation (44818, Z in [95,105], finishes t+2.92s) trying to reach Donut #3 (44600 at (100,100), finishes t+5.02s).
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            var handActor = new EncounterActor { EntityId = 3001UL, DataId = 9020u, PositionYalms = new Vector3(82f, 0f, 100f), IsHostile = true };
            var donutActor = new EncounterActor { EntityId = 3002UL, DataId = 18864u, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            var playerPos = new Vector3(88.4f, 0f, 107.3f);

            var fOrigin = new CombatFrame
            {
                Header = new CombatFrameHeader(397_500L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
            };
            var wOrigin = tracker.ProcessFrame(in fOrigin, module);

            // t=397.52s: Invitation (44818) starts (dur=4.7s -> cast.EndSec = +4.72s, script EndSec = +5.07s).
            module.DispatchCastStarted(in handActor, new ActorCastInfo
            {
                ActionId = 44818u,
                LocationXZ = new Vector2(82f, 100f),
                HasLocation = true,
                RotationRad = MathF.PI * 0.5f,
                EndSec = wOrigin.NowSec + 4.72f
            }, wOrigin.NowSec + 0.02f);
            // t=397.69s: Donut #3 (44600) starts at (100,100) (dur=6.7s -> EndSec = +6.89s).
            module.DispatchCastStarted(in donutActor, new ActorCastInfo
            {
                ActionId = 44600u,
                LocationXZ = new Vector2(100f, 100f),
                HasLocation = true,
                EndSec = wOrigin.NowSec + 6.89f
            }, wOrigin.NowSec + 0.19f);

            // Evaluate at t=399.64s (Donut #2 just ended; Invitation is active in 1.4s; Donut #3 resolves 2.1s AFTER Invitation).
            var fCheck = fOrigin with { Header = new CombatFrameHeader(399_640L, TerritoryEx73, 2UL) };
            var wCheck = tracker.ProcessFrame(in fCheck, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(wCheck.NowSec);
            module.Update(in wCheck);
            module.Emit(in wCheck, sink);

            Assert.Equal(2, sink.Hazards.Length);
            var invHazard = sink.Hazards.ToArray().Single(h => h.Kind == HazardKind.Rect);
            var donutHazard = sink.Hazards.ToArray().Single(h => h.Kind == HazardKind.Donut);
            // Critical invariant: Invitation ends strictly BEFORE Donut #3's StartSec (no artificial time-overlap!).
            Assert.True(invHazard.EndSec < donutHazard.StartSec,
                $"Invitation EndSec {invHazard.EndSec:F2} must precede Donut #3 StartSec {donutHazard.StartSec:F2}.");

            // End-to-end solver verification via TacticalPipelineKernel at t=401.20s (when hand is about to grab!).
            var fGrab = fOrigin with { Header = new CombatFrameHeader(401_200L, TerritoryEx73, 3UL) };
            var wGrab = tracker.ProcessFrame(in fGrab, module);
            var sinkGrab = new EncounterMechanicSink();
            sinkGrab.BeginFrame(wGrab.NowSec);
            module.Update(in wGrab);
            module.Emit(in wGrab, sinkGrab);

            var slot = new TacticalInputSlot();
            slot.Clear();
            slot.Epoch = 1UL;
            slot.NowSec = wGrab.NowSec;
            slot.SolveOriginTimeSec = wGrab.NowSec;
            slot.HasExplicitSolveOrigin = true;
            slot.SelfPositionXZ = new Vector2(playerPos.X, playerPos.Z);
            slot.ExtrapolatedSelfXZ = new Vector2(playerPos.X, playerPos.Z);
            slot.MoveSpeedYalmsPerSec = 6f;
            slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f) };
            slot.SolverConfig = SolverConfig.Default;
            slot.LatencyBudget = LatencyBudgetModel.Default;
            slot.HazardCount = sinkGrab.Hazards.Length;
            for (var i = 0; i < sinkGrab.Hazards.Length; i++)
                slot.Hazards[i] = sinkGrab.Hazards[i];

            var kernel = new TacticalPipelineKernel(new StopwatchComputeClock());
            var plan = new CommittedTrajectoryPlan();
            var cancel = default(SolveCancellationToken);
            kernel.Solve(slot, plan, ref cancel);

            Assert.True(plan.IsValid);
            // Immediate waypoint must wait OUTSIDE the black hand band Z in [95, 105] (i.e. Z >= 105.0f).
            Assert.True(plan.NextWaypointXZ.Y >= 105.0f,
                $"Expected solver to wait south of black hand (Z >= 105), got waypoint {plan.NextWaypointXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue369_MassMacabre_StagesCenterTowersFirstAndPartitionsUnsplitByLightParty()
    {
        // Symptom (h): Spawning all 10 MassMacabre towers must first assign ONLY the 2 center 4-man towers;
        // once center towers clear, unsplit arena filters to the player's LP side (no cross-arena ping-pong).
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var tracker = new EncounterWorldTracker();
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, IsHostile = true };

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidMassMacabre, EndSec = 10f }, 5f);
            for (byte idx = 0x1A; idx <= 0x23; idx++)
                module.DispatchMapEffect(new MapEffectEvent { Index = idx, State = 0x00020001u, ObservedAtSec = 6f });

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(7_000L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.RedMage, 100, new Vector3(101f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D2
                }
            };
            var w0 = tracker.ProcessFrame(in frame, module);
            var s0 = new EncounterMechanicSink();
            s0.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, s0);

            Assert.Single(s0.SlotAssignments.ToArray());
            var stage1 = s0.SlotAssignments[0];
            Assert.Equal(2, stage1.SlotCount);
            Assert.Equal(new Vector2(100f, 94f), stage1.Slots[0].AnchorXZ);
            Assert.Equal(new Vector2(100f, 106f), stage1.Slots[1].AnchorXZ);

            // Clear both center towers: D2 (Group2) on unsplit arena must receive ONLY the 4 East-side towers.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1C, State = 0x00080004u, ObservedAtSec = 8f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x21, State = 0x00080004u, ObservedAtSec = 8f });
            var f1 = frame with { Header = new CombatFrameHeader(9_000L, TerritoryEx73, 2UL) };
            var w1 = tracker.ProcessFrame(in f1, module);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            Assert.Single(s1.SlotAssignments.ToArray());
            var stage2 = s1.SlotAssignments[0];
            Assert.Equal(4, stage2.SlotCount);
            for (var i = 0; i < stage2.SlotCount; i++)
                Assert.True(stage2.Slots[i].AnchorXZ.X > 100f, $"Group2 D2 must receive East towers, got {stage2.Slots[i].AnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue434_GrandCrossWave2_PreservesTowerForbiddenAcrossEmptyUpdateAndSpreadFallback()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            const uint aidShock = 44573u;
            const uint aidGcSpread = 44572u;
            const uint iconGc = 611u;
            const ulong selfId = 1008UL; // D4
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var dpsIds = new[] { 1005UL, 1006UL, 1007UL, selfId };
            var towerPositions = new[] { new Vector2(100f, 94.5f), new Vector2(105.5f, 100f), new Vector2(100f, 105.5f), new Vector2(94.5f, 100f) };

            CombatFrame MakeFrame(long ms, ulong seq) => new()
            {
                Header = new CombatFrameHeader(ms, TerritoryEx73, seq),
                Player = new PlayerSnapshot(selfId, JobId.BlackMage, 100, new Vector3(96.3f, 0f, 104.6f), 0f, 186_000u, 186_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D4
                },
                Party = new[]
                {
                    new PartyMemberSnapshot(0, 1001UL, JobId.Warrior, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT },
                    new PartyMemberSnapshot(1, 1002UL, JobId.Paladin, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST },
                    new PartyMemberSnapshot(2, 1003UL, JobId.WhiteMage, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H1 },
                    new PartyMemberSnapshot(3, 1004UL, JobId.Scholar, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2 },
                    new PartyMemberSnapshot(4, 1005UL, JobId.Samurai, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D1 },
                    new PartyMemberSnapshot(5, 1006UL, JobId.Dragoon, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D2 },
                    new PartyMemberSnapshot(6, 1007UL, JobId.Bard, 100, 190_000u, 190_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, ResolvedPartyPosition = PartyPosition.D3 },
                    new PartyMemberSnapshot(7, selfId, JobId.BlackMage, 100, 186_000u, 186_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D4 }
                }
            };

            // 场景 1：波 2 无黄圈（_circleCount == 0），HM 611 早于 44573/44572 15ms 到达并经历一次空 Update。
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            var tracker = new EncounterWorldTracker();
            var f0 = MakeFrame(160_000L, 1UL);
            var w0 = tracker.ProcessFrame(in f0, module);
            foreach (var id in dpsIds)
                module.DispatchEventIcon(in boss, iconGc, id, w0.NowSec);
            module.Update(in w0);

            var f1 = MakeFrame(160_015L, 2UL);
            var w1 = tracker.ProcessFrame(in f1, module);
            for (var i = 0; i < 4; i++)
            {
                var tActor = new EncounterActor { EntityId = 4100UL + (ulong)i, PositionYalms = new Vector3(towerPositions[i].X, 0f, towerPositions[i].Y), IsHostile = true };
                module.DispatchCastStarted(in tActor, new ActorCastInfo { ActionId = aidShock, LocationXZ = towerPositions[i], HasLocation = true, EndSec = w1.NowSec + 4.7f }, w1.NowSec);
            }
            foreach (var id in dpsIds)
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidGcSpread, TargetEntityId = id, EndSec = w1.NowSec + 4.7f }, w1.NowSec);

            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            var expectedTowerMask = PartyBitMask.FromSlot(0).With(1).With(2).With(3);
            var expectedSpreadMask = PartyBitMask.FromSlot(4).With(5).With(6).With(7);
            var shockSpec1 = s1.SlotAssignments.ToArray().Single(s => s.RuleId == aidShock);
            var spreadSpec1 = s1.SlotAssignments.ToArray().Single(s => s.RuleId == aidGcSpread);
            Assert.Equal(expectedTowerMask, shockSpec1.AllowedPartyMask);
            Assert.NotEqual(PartyBitMask.All8, shockSpec1.AllowedPartyMask);
            Assert.Equal(4, spreadSpec1.SlotCount);
            Assert.Equal(expectedSpreadMask, spreadSpec1.AllowedPartyMask);
            Assert.True(spreadSpec1.IsSingleSoakerTowerSet);

            // 场景 2：漏发 HM 611 时，仍可从活跃 44572 读条目标恢复 towerForbidden 与分散槽位。
            module.ResetRun();
            var f2 = MakeFrame(170_000L, 3UL);
            var w2 = tracker.ProcessFrame(in f2, module);
            for (var i = 0; i < 4; i++)
            {
                var tActor = new EncounterActor { EntityId = 4200UL + (ulong)i, PositionYalms = new Vector3(towerPositions[i].X, 0f, towerPositions[i].Y), IsHostile = true };
                module.DispatchCastStarted(in tActor, new ActorCastInfo { ActionId = aidShock, LocationXZ = towerPositions[i], HasLocation = true, EndSec = w2.NowSec + 4.7f }, w2.NowSec);
            }
            foreach (var id in dpsIds)
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidGcSpread, TargetEntityId = id, EndSec = w2.NowSec + 4.7f }, w2.NowSec);

            var s2 = new EncounterMechanicSink();
            s2.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, s2);

            var shockSpec2 = s2.SlotAssignments.ToArray().Single(s => s.RuleId == aidShock);
            var spreadSpec2 = s2.SlotAssignments.ToArray().Single(s => s.RuleId == aidGcSpread);
            Assert.Equal(expectedTowerMask, shockSpec2.AllowedPartyMask);
            Assert.Equal(4, spreadSpec2.SlotCount);
            Assert.Equal(expectedSpreadMask, spreadSpec2.AllowedPartyMask);
            Assert.True(spreadSpec2.IsSingleSoakerTowerSet);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue434_GrandCrossSpread_RebindsToOpenCornerWhenCommittedSlotOccupiedAndUnreachable()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            const uint aidShock = 44573u;
            const uint aidGcSpread = 44572u;
            const uint iconGc = 611u;
            const ulong selfId = 1008UL; // D4
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx73Strategies(module);
            var tracker = new EncounterWorldTracker();

            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var towerPositions = new[] { new Vector2(100f, 94.5f), new Vector2(105.5f, 100f), new Vector2(100f, 105.5f), new Vector2(94.5f, 100f) };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(149_200L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.BlackMage, 100, new Vector3(96.3f, 0f, 104.6f), 0f, 186_000u, 186_000u, 10_000u, 10_000u, true, false)
                {
                    PartyPosition = PartyPosition.D4
                },
                Party = new[]
                {
                    new PartyMemberSnapshot(0, 1001UL, JobId.Warrior, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.MT },
                    new PartyMemberSnapshot(1, 1002UL, JobId.Paladin, 100, 300_000u, 300_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, ResolvedPartyPosition = PartyPosition.ST },
                    new PartyMemberSnapshot(2, 1003UL, JobId.WhiteMage, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H1 },
                    new PartyMemberSnapshot(3, 1004UL, JobId.Scholar, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2 },
                    new PartyMemberSnapshot(4, 1005UL, JobId.Samurai, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D1 },
                    new PartyMemberSnapshot(5, 1006UL, JobId.Dragoon, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, ResolvedPartyPosition = PartyPosition.D2 },
                    new PartyMemberSnapshot(6, 1007UL, JobId.Bard, 100, 190_000u, 190_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, ResolvedPartyPosition = PartyPosition.D3 },
                    new PartyMemberSnapshot(7, selfId, JobId.BlackMage, 100, 186_000u, 186_000u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, ResolvedPartyPosition = PartyPosition.D4 }
                }
            };
            var w0 = tracker.ProcessFrame(in frame, module);
            const float resolveAt = 154.07f;
            foreach (var id in new[] { 1005UL, 1006UL, 1007UL, selfId })
                module.DispatchEventIcon(in boss, iconGc, id, w0.NowSec);
            for (var i = 0; i < 4; i++)
            {
                var tActor = new EncounterActor { EntityId = 4300UL + (ulong)i, PositionYalms = new Vector3(towerPositions[i].X, 0f, towerPositions[i].Y), IsHostile = true };
                module.DispatchCastStarted(in tActor, new ActorCastInfo { ActionId = aidShock, LocationXZ = towerPositions[i], HasLocation = true, EndSec = resolveAt }, w0.NowSec);
            }

            var sink = new EncounterMechanicSink();
            sink.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink);
            var spreadSpec = sink.SlotAssignments.ToArray().Single(s => s.RuleId == aidGcSpread);
            Assert.True(spreadSpec.IsSingleSoakerTowerSet);

            // 模拟 0182 波 1：初始 t=149.2s 队友尚在东侧 (106.8, 97.3)，D4 拿到偏好角 NE；
            // 随后 NE 被队友稳占，NW 与 SW 各有队友，SE 空闲；在 t=152.1s 时 D4 位于 SW (96.3, 104.6)，距 NE 不可达、距 SE 可达。
            var initialMembers = new[]
            {
                new SlotMemberState { EntityId = 1005UL, PartySlotIndex = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = new Vector2(106.8f, 97.3f), IsAlive = true, MoveSpeedYalmsPerSec = 6f },
                new SlotMemberState { EntityId = 1006UL, PartySlotIndex = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionXZ = new Vector2(94.9f, 94.9f), IsAlive = true, MoveSpeedYalmsPerSec = 6f },
                new SlotMemberState { EntityId = 1007UL, PartySlotIndex = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionXZ = new Vector2(94.9f, 105.1f), IsAlive = true, MoveSpeedYalmsPerSec = 6f },
                new SlotMemberState { EntityId = selfId, PartySlotIndex = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionXZ = new Vector2(96.3f, 104.6f), IsAlive = true, MoveSpeedYalmsPerSec = 6f, IsSelf = true }
            };
            var members = new[]
            {
                initialMembers[0] with { PositionXZ = new Vector2(104.9f, 94.8f) },
                initialMembers[1],
                initialMembers[2],
                initialMembers[3]
            };
            var solver = new CombinatorialSlotSolver();
            var initial = solver.Solve(in spreadSpec, DutyStrategyRuntime.Default, initialMembers, 149.2f);
            Assert.True(initial.SelfAnchorXZ.X > 102f && initial.SelfAnchorXZ.Y < 98f,
                $"Expected initial NE anchor for D4, got {initial.SelfAnchorXZ}.");

            SlotSolveResult final = default;
            for (var t = 150.5f; t <= 152.15f; t += 0.4f)
                final = solver.Solve(in spreadSpec, DutyStrategyRuntime.Default, members, t);

            Assert.True(final.SelfAnchorXZ.X > 102f && final.SelfAnchorXZ.Y > 102f,
                $"Expected D4 to rebind from occupied unreachable NE to open reachable SE, got {final.SelfAnchorXZ} (reason={final.RebindReason}).");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue497_GrandCross_HoldsCenterUntilWave2PuddleLocksAtOpenAndEnd()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            const uint aidBait = 44571u;
            const uint aidProx = 44570u;
            const ulong selfId = 1001UL;
            var center = new Vector2(100f, 100f);
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var centerFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(145_200L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.Machinist, 100, new Vector3(99.7f, 0f, 99.3f), 0f, 180_000u, 180_000u, 10_000u, 10_000u, true, false)
            };

            // Scenario A: Opening wave (Tether 343+344 + Wave 1 bait 44571 at 145.16s).
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var wOpen = tracker.ProcessFrame(in centerFrame, module);
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = wOpen.NowSec });
            var orb343 = new EncounterActor { EntityId = 3001UL, DataId = 0x4949u, PositionYalms = new Vector3(104.6f, 0f, 88.9f), IsHostile = true };
            var orb344 = new EncounterActor { EntityId = 3002UL, DataId = 0x4914u, PositionYalms = new Vector3(110.6f, 0f, 105.7f), IsHostile = true };
            module.DispatchTethered(in orb343, new ActorTetherEvent { TargetEntityId = 3011UL, TetherId = 343u }, wOpen.NowSec - 0.21f);
            module.DispatchTethered(in orb344, new ActorTetherEvent { TargetEntityId = 3012UL, TetherId = 344u }, wOpen.NowSec - 0.21f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidBait, LocationXZ = center, HasLocation = true, EndSec = wOpen.NowSec + 2.99f }, wOpen.NowSec - 0.04f);

            var sinkW1 = new EncounterMechanicSink();
            sinkW1.BeginFrame(wOpen.NowSec);
            module.Update(in wOpen);
            module.Emit(in wOpen, sinkW1);
            // Before Wave 2 locks, neither Wave 1 puddle nor predicted lasers should be emitted as active Hazards.
            Assert.Empty(sinkW1.Hazards.ToArray());
            Assert.NotEmpty(sinkW1.FutureHazards.ToArray());

            // Wave 2 locks (+2.03s later): both waves and predicted lasers must immediately promote to active Hazards.
            var fW2 = centerFrame with { Header = new CombatFrameHeader(147_200L, TerritoryEx73, 2UL) };
            var wW2 = tracker.ProcessFrame(in fW2, module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidBait, LocationXZ = center, HasLocation = true, EndSec = wW2.NowSec + 2.99f }, wW2.NowSec);
            var sinkW2 = new EncounterMechanicSink();
            sinkW2.BeginFrame(wW2.NowSec);
            module.Update(in wW2);
            module.Emit(in wW2, sinkW2);
            Assert.Contains(sinkW2.Hazards.ToArray(), h => h.Kind == HazardKind.Circle);
            Assert.Contains(sinkW2.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);

            // Scenario B: Closing wave (Wave 1 bait at 169.38s + two proximity orbs at 170.11s).
            module.ResetRun();
            var trackerB = new EncounterWorldTracker();
            var fEnd1 = centerFrame with { Header = new CombatFrameHeader(170_500L, TerritoryEx73, 1UL) };
            var wEnd1 = trackerB.ProcessFrame(in fEnd1, module);
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = wEnd1.NowSec });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidBait, LocationXZ = center, HasLocation = true, EndSec = wEnd1.NowSec + 1.86f }, wEnd1.NowSec - 1.12f);
            var orbN = new EncounterActor { EntityId = 3011UL, DataId = 0x4949u, PositionYalms = new Vector3(100f, 0f, 88f), IsHostile = true };
            var orbW = new EncounterActor { EntityId = 3012UL, DataId = 0x4949u, PositionYalms = new Vector3(88f, 0f, 100f), IsHostile = true };
            module.DispatchCastStarted(in orbN, new ActorCastInfo { ActionId = aidProx, LocationXZ = new Vector2(100f, 88f), HasLocation = true, RotationRad = 0f, EndSec = wEnd1.NowSec + 3.56f }, wEnd1.NowSec - 0.39f);
            module.DispatchCastStarted(in orbW, new ActorCastInfo { ActionId = aidProx, LocationXZ = new Vector2(88f, 100f), HasLocation = true, RotationRad = MathF.PI * 0.5f, EndSec = wEnd1.NowSec + 3.56f }, wEnd1.NowSec - 0.39f);

            var sinkEnd1 = new EncounterMechanicSink();
            sinkEnd1.BeginFrame(wEnd1.NowSec);
            module.Update(in wEnd1);
            module.Emit(in wEnd1, sinkEnd1);
            Assert.Empty(sinkEnd1.Hazards.ToArray());
            Assert.False(sinkEnd1.HasGoal);

            // Once Wave 2 bait locks at 171.39s, proximity hazards + SE safeCorner Goal activate immediately.
            var fEnd2 = centerFrame with { Header = new CombatFrameHeader(171_400L, TerritoryEx73, 2UL) };
            var wEnd2 = trackerB.ProcessFrame(in fEnd2, module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aidBait, LocationXZ = center, HasLocation = true, EndSec = wEnd2.NowSec + 2.98f }, wEnd2.NowSec);
            var sinkEnd2 = new EncounterMechanicSink();
            sinkEnd2.BeginFrame(wEnd2.NowSec);
            module.Update(in wEnd2);
            module.Emit(in wEnd2, sinkEnd2);
            Assert.True(sinkEnd2.HasGoal);
            Assert.True(sinkEnd2.Goal.TargetPosition.X > 103.5f && sinkEnd2.Goal.TargetPosition.Y > 103.5f);
            Assert.Contains(sinkEnd2.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Param2 == 30f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue497_CircleOfLives_PrePositionsBesideCenterInvitationBeforeHandClears()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var handActor = new EncounterActor { EntityId = 3001UL, DataId = 9020u, PositionYalms = new Vector3(82f, 0f, 100f), IsHostile = true };
            var donutActor = new EncounterActor { EntityId = 3002UL, DataId = 18864u, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

            // South-side player (111.9, 108.4): must pre-position at (100, 105.85) strictly south of Z=105.
            var southPos = new Vector3(111.9f, 0f, 108.4f);
            var trackerSouth = new EncounterWorldTracker();
            var fOrigin = new CombatFrame
            {
                Header = new CombatFrameHeader(404_670L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Machinist, 100, southPos, 0f, 180_000u, 180_000u, 10_000u, 10_000u, true, false)
            };
            var wOrigin = trackerSouth.ProcessFrame(in fOrigin, module);
            module.DispatchCastStarted(in handActor, new ActorCastInfo
            {
                ActionId = 44818u, LocationXZ = new Vector2(82f, 100f), HasLocation = true, RotationRad = MathF.PI * 0.5f, EndSec = wOrigin.NowSec + 4.7f
            }, wOrigin.NowSec);
            module.DispatchCastStarted(in donutActor, new ActorCastInfo
            {
                ActionId = 44600u, LocationXZ = new Vector2(100f, 100f), HasLocation = true, EndSec = wOrigin.NowSec + 7.2f
            }, wOrigin.NowSec + 0.27f);

            var fCheck = fOrigin with { Header = new CombatFrameHeader(407_200L, TerritoryEx73, 2UL) };
            var wCheck = trackerSouth.ProcessFrame(in fCheck, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(wCheck.NowSec);
            module.Update(in wCheck);
            module.Emit(in wCheck, sink);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.PointAnchor, sink.Goal.Kind);
            Assert.InRange(sink.Goal.TargetPosition.X, 99.5f, 100.5f);
            Assert.InRange(sink.Goal.TargetPosition.Y, 105.5f, 106.2f);

            // End-to-end solver must actively move west toward (100, 105.85) while staying outside the hand band Z >= 105.0.
            var slot = new TacticalInputSlot();
            slot.Clear();
            slot.Epoch = 1UL;
            slot.NowSec = wCheck.NowSec;
            slot.SolveOriginTimeSec = wCheck.NowSec;
            slot.HasExplicitSolveOrigin = true;
            slot.SelfPositionXZ = new Vector2(southPos.X, southPos.Z);
            slot.ExtrapolatedSelfXZ = new Vector2(southPos.X, southPos.Z);
            slot.MoveSpeedYalmsPerSec = 6f;
            slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f) };
            slot.SolverConfig = SolverConfig.Default;
            slot.LatencyBudget = LatencyBudgetModel.Default;
            slot.HazardCount = sink.Hazards.Length;
            for (var i = 0; i < sink.Hazards.Length; i++)
                slot.Hazards[i] = sink.Hazards[i];
            slot.Goal = sink.Goal;

            var kernel = new TacticalPipelineKernel(new StopwatchComputeClock());
            var plan = new CommittedTrajectoryPlan();
            var cancel = default(SolveCancellationToken);
            kernel.Solve(slot, plan, ref cancel);
            Assert.True(plan.IsValid);
            Assert.True(plan.NextWaypointXZ.X < southPos.X - 1.0f,
                $"Expected solver to pre-position west toward (100, 105.85) from {southPos}, got {plan.NextWaypointXZ}.");
            Assert.True(plan.NextWaypointXZ.Y >= 105.0f,
                $"Expected solver to stay strictly south of Invitation hand (Z >= 105), got {plan.NextWaypointXZ}.");

            // North-side player (111.9, 91.5): must pre-position at (100, 94.15) strictly north of Z=95.
            var fNorth = fCheck with
            {
                Header = new CombatFrameHeader(407_300L, TerritoryEx73, 3UL),
                Player = fCheck.Player with { PositionYalms = new Vector3(111.9f, 0f, 91.5f) }
            };
            var wNorth = trackerSouth.ProcessFrame(in fNorth, module);
            var sinkNorth = new EncounterMechanicSink();
            sinkNorth.BeginFrame(wNorth.NowSec);
            module.Update(in wNorth);
            module.Emit(in wNorth, sinkNorth);
            Assert.True(sinkNorth.HasGoal);
            Assert.InRange(sinkNorth.Goal.TargetPosition.Y, 93.8f, 94.5f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue497_MassMacabre_HoldsFirstCenterTowerDuringMementoMoriCastUntilResolvedOr22sLeft()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            const uint aidMemento = 44565u;
            const uint sidMagicVuln = 2941u;
            const ulong selfId = 1001UL;
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var playerActor = new EncounterActor { EntityId = selfId, PartySlot = 0, PositionYalms = new Vector3(100f, 0f, 106f) };
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            var f0 = new CombatFrame
            {
                Header = new CombatFrameHeader(448_500L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(selfId, JobId.Machinist, 100, new Vector3(98.6f, 0f, 103.9f), 0f, 180_000u, 180_000u, 10_000u, 10_000u, true, false)
            };
            var w0 = tracker.ProcessFrame(in f0, module);

            // Exact log sequence: 44595 -> 10 MapEffect(0x00020001) -> 44565 cast (EndSec = +5.0s).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidMassMacabre, EndSec = w0.NowSec + 4.0f }, w0.NowSec);
            for (byte idx = 0x1A; idx <= 0x23; idx++)
                module.DispatchMapEffect(new MapEffectEvent { Index = idx, State = 0x00020001u, ObservedAtSec = w0.NowSec + 5.05f });

            var mementoStartSec = w0.NowSec + 6.1f;
            var mementoEndSec = mementoStartSec + 5.0f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = aidMemento, LocationXZ = new Vector2(100f, 78f), HasLocation = true, RotationRad = 0f, EndSec = mementoEndSec
            }, mementoStartSec);

            // At t = mementoStart + 0.6s (4.4s before split, player has NOT received MagicVuln yet):
            // 1) Center towers must keep anchored EndSec strictly before mementoEndSec (NOT overwritten to +23s);
            // 2) MementoMori split rect must stay in FutureHazards so player holds the center 4-man tower.
            var fHold = f0 with { Header = new CombatFrameHeader(455_200L, TerritoryEx73, 2UL) };
            var wHold = tracker.ProcessFrame(in fHold, module);
            var sinkHold = new EncounterMechanicSink();
            sinkHold.BeginFrame(wHold.NowSec);
            module.Update(in wHold);
            module.Emit(in wHold, sinkHold);

            Assert.Single(sinkHold.SlotAssignments.ToArray());
            Assert.True(sinkHold.SlotAssignments[0].ResolveAtSec < mementoEndSec,
                $"Center tower ResolveAtSec {sinkHold.SlotAssignments[0].ResolveAtSec:F2} must precede MementoMori EndSec {mementoEndSec:F2}.");
            Assert.DoesNotContain(sinkHold.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Param2 == 6f);
            Assert.Contains(sinkHold.FutureHazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Param2 == 6f);

            // Once player receives MagicVuln (tower resolved), MementoMori rect immediately promotes to active Hazard.
            module.DispatchStatusGain(in playerActor, new ActorStatusEvent { StatusId = sidMagicVuln, RemainingSec = 10f }, wHold.NowSec + 0.1f);
            var fResolved = f0 with { Header = new CombatFrameHeader(455_500L, TerritoryEx73, 3UL) };
            var wResolved = tracker.ProcessFrame(in fResolved, module);
            var sinkResolved = new EncounterMechanicSink();
            sinkResolved.BeginFrame(wResolved.NowSec);
            module.Update(in wResolved);
            module.Emit(in wResolved, sinkResolved);
            Assert.Contains(sinkResolved.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Param2 == 6f);

            // Also verify the <= 2.2s hard safety escape hatch when player has NOT received MagicVuln.
            module.DispatchStatusLose(in playerActor, new ActorStatusEvent { StatusId = sidMagicVuln }, wResolved.NowSec + 0.1f);
            var fLate = f0 with { Header = new CombatFrameHeader(457_500L, TerritoryEx73, 4UL) };
            var wLate = tracker.ProcessFrame(in fLate, module);
            var sinkLate = new EncounterMechanicSink();
            sinkLate.BeginFrame(wLate.NowSec);
            module.Update(in wLate);
            module.Emit(in wLate, sinkLate);
            Assert.Contains(sinkLate.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Param2 == 6f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex73_Issue497_MassMacabre_UnresolvedNorthTowerReemitNeverRevivesAfterSplitOrMerge()
    {
        using var loaded = LoadEx73Script(out var cacheDir);
        try
        {
            const uint aidMemento = 44565u;
            var boss = new EncounterActor { EntityId = 500UL, DataId = 0x490Bu, PositionYalms = new Vector3(100f, 0f, 78f), IsHostile = true };
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            var westFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(448_500L, TerritoryEx73, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Machinist, 100, new Vector3(92f, 0f, 103f), 0f, 180_000u, 180_000u, 10_000u, 10_000u, true, false)
            };
            var w0 = tracker.ProcessFrame(in westFrame, module);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidMassMacabre, EndSec = w0.NowSec + 4.0f }, w0.NowSec);
            for (byte idx = 0x1A; idx <= 0x23; idx++)
                module.DispatchMapEffect(new MapEffectEvent { Index = idx, State = 0x00020001u, ObservedAtSec = w0.NowSec + 5.0f });

            // Arena splits before north tower 0x1C resolves, then server re-emits 0x1C state=0x00020001.
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = aidMemento, EndSec = w0.NowSec + 11.0f }, w0.NowSec + 11.0f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00020001u, ObservedAtSec = w0.NowSec + 11.0f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1C, State = 0x00020001u, ObservedAtSec = w0.NowSec + 11.5f });

            // While split: west-side player must KEEP receiving west edge tower assignments (NOT blanked out by revived 0x1C).
            var fSplit = westFrame with { Header = new CombatFrameHeader(460_500L, TerritoryEx73, 2UL) };
            var wSplit = tracker.ProcessFrame(in fSplit, module);
            var sinkSplit = new EncounterMechanicSink();
            sinkSplit.BeginFrame(wSplit.NowSec);
            module.Update(in wSplit);
            module.Emit(in wSplit, sinkSplit);

            Assert.Single(sinkSplit.SlotAssignments.ToArray());
            var splitAssign = sinkSplit.SlotAssignments[0];
            Assert.True(splitAssign.SlotCount > 0);
            for (var i = 0; i < splitAssign.SlotCount; i++)
                Assert.True(splitAssign.Slots[i].AnchorXZ.X < 100f, $"Split west player received unexpected tower {splitAssign.Slots[i].AnchorXZ}.");

            // Arena merges (0x18 0x00080004), then server re-emits 0x1C again: must NEVER revive north tower (100, 94)!
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00080004u, ObservedAtSec = wSplit.NowSec + 2.0f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1C, State = 0x00020001u, ObservedAtSec = wSplit.NowSec + 2.2f });

            var fMerged = westFrame with { Header = new CombatFrameHeader(463_000L, TerritoryEx73, 3UL) };
            var wMerged = tracker.ProcessFrame(in fMerged, module);
            var sinkMerged = new EncounterMechanicSink();
            sinkMerged.BeginFrame(wMerged.NowSec);
            module.Update(in wMerged);
            module.Emit(in wMerged, sinkMerged);

            Assert.Single(sinkMerged.SlotAssignments.ToArray());
            var mergedAssign = sinkMerged.SlotAssignments[0];
            Assert.True(mergedAssign.SlotCount > 0);
            for (var i = 0; i < mergedAssign.SlotCount; i++)
            {
                var anchor = mergedAssign.Slots[i].AnchorXZ;
                Assert.False(Vector2.DistanceSquared(anchor, new Vector2(100f, 94f)) <= 1f,
                    "North 4-man tower (100, 94) must never revive after arena split/merge.");
                Assert.False(Vector2.DistanceSquared(anchor, new Vector2(100f, 106f)) <= 1f,
                    "South 4-man tower (100, 106) must never revive after arena split/merge.");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}

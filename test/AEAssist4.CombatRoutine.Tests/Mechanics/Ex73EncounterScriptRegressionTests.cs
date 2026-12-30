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
                if (sink.HazardMeta[i].ActionId == 44555u && sink.Hazards[i].EndSec > world.NowSec + 0.01f)
                    hasDread = true;
                if (sink.HazardMeta[i].ActionId == 45185u && sink.Hazards[i].EndSec > world.NowSec + 0.01f)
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

            // At t=14.5s (>= 13.8s): emits stack goal on H1 (support_melee default) and delayed-snapshot opposite cones.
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
            Assert.All(sLate.Hazards.ToArray(), h => Assert.True(h.StartSec >= 17.25f, $"Cone StartSec {h.StartSec} must use delayed snapshot (end-0.5s)."));

            // Switch to cn_moogle (clock_adjacent): D3 pairs with MT (1001UL).
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sCn = new EncounterMechanicSink();
            sCn.BeginFrame(wLate.NowSec);
            module.Emit(in wLate, sCn);
            Assert.True(sCn.HasGoal);
            Assert.Equal(1001UL, sCn.ActiveStackGoalTargetId);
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
}

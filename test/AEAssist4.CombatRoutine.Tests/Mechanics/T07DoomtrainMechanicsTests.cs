using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior and regression tests for Hell on Rails Normal (t07doomtrain, Territory 1307).
/// Covers three-bucket ownership, Cars 1-6 dynamic ArenaBounds switching, Windpipe draw-in safe walls,
/// Derailment Siege shared tower (45649, Omen 558), Lightning Burst tankbuster (Icon 343 / 45661)
/// with anonymous-helper ActionEffect clearing, and reset hygiene.
/// </summary>
public sealed class T07DoomtrainMechanicsTests
{
    private const uint TerritoryT07 = 1307u;
    private const uint OidBoss = 0x4A30u;

    private const uint AidLightningExpress = 45618u;
    private const uint AidUnlimitedExpressVisual = 45623u;
    private const uint AidUnlimitedExpress = 45624u;
    private const uint AidThunderousBreath = 45635u;
    private const uint AidRunawayTrainVisual = 45638u;
    private const uint AidShockwave = 45647u;
    private const uint AidDerailmentSiegeShell = 45648u;
    private const uint AidDerailmentSiegeTower = 45649u;
    private const uint AidLightningBurstShell = 45660u;
    private const uint AidLightningBurst = 45661u;
    private const uint AidWindpipeDrawIn = 45667u;

    // Omen-backed actions intentionally left to AutoHazardSensor.
    private const uint AidBlastpipe = 45627u;
    private const uint AidElectray1 = 45629u;
    private const uint AidElectray2 = 45630u;
    private const uint AidHeadlight = 45637u;
    private const uint AidAetherSurge = 45643u;
    private const uint AidDerail = 45654u;
    private const uint AidHailOfThunder = 45659u;

    private const uint IconLightningBurst = 343u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000200UL;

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

    private static EncounterScriptLoadResult LoadT07Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t07_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t07doomtrain", "scripts", "T07doomtrainEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t07doomtrain script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
        }
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = false,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 5f : 0.5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Pictomancer, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(105f, 0f, 95f)
            }
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT07, frameIdx++),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Pictomancer, 100, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
                100_000u, 100_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            {
                Role = JobRole.MagicDps
            },
            Entities = entities,
            Party = party,
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversBlindSpotsAndLeavesOmenCastsToAutoSensor()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 85f), isTargetable: true)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedOwnedActions =
            [
                AidLightningExpress,
                AidUnlimitedExpressVisual,
                AidUnlimitedExpress,
                AidThunderousBreath,
                AidRunawayTrainVisual,
                AidShockwave,
                AidDerailmentSiegeShell,
                AidDerailmentSiegeTower,
                AidLightningBurstShell,
                AidLightningBurst,
                AidWindpipeDrawIn
            ];
            foreach (var aid in expectedOwnedActions)
                Assert.Contains(aid, ownedActions);

            Assert.Contains(IconLightningBurst, ownedIcons);
            Assert.Empty(ownedTethers);

            uint[] expectedAutoSensed =
            [
                AidBlastpipe,
                AidElectray1,
                AidElectray2,
                AidHeadlight,
                AidAetherSurge,
                AidDerail,
                AidHailOfThunder
            ];
            foreach (var aid in expectedAutoSensed)
                Assert.DoesNotContain(aid, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CarBoundsAndWindpipe_SwitchArenaForCars1To6AndProvideCar2And5SafeWalls()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 85f), isTargetable: true)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(10f, sink.ArenaBounds.Param1);
            Assert.Equal(15f, sink.ArenaBounds.Param2);

            // Moving to Car 2 updates ArenaBounds center to (100, 150) and activates 2 safe walls on Windpipe.
            var car2Entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 135f), isTargetable: true,
                    isCasting: true, castActionId: AidWindpipeDrawIn, castRemainingMs: 7_000L, castTotalMs: 7_000L,
                    castLocation: new Vector3(100f, 0f, 135f))
            };
            var windStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidWindpipeDrawIn, 10_000L, 1, 1UL)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 150f), car2Entities, windStart);
            Assert.Equal(new Vector2(100f, 150f), sink.ArenaBounds.Center);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(-20f, sink.Knockbacks[0].DistanceYalms);
            Assert.Equal(2, sink.Knockbacks[0].SafeWallCount);

            // Moving to Car 5 updates ArenaBounds center to (100, 300) and switches to 1 safe wall.
            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 300f), car2Entities, []);
            Assert.Equal(new Vector2(100f, 300f), sink.ArenaBounds.Center);
            Assert.Equal(1, sink.Knockbacks[0].SafeWallCount);

            // Moving to Car 6 updates ArenaBounds center to (100, 350).
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(100f, 350f), entities, []);
            Assert.Equal(new Vector2(100f, 350f), sink.ArenaBounds.Center);

            // ResetRun restores Car 1 bounds and clears Windpipe override.
            module.ResetRun();
            Step(module, tracker, sink, 13_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DerailmentSiegeTower_EmitsMandatorySoakDiskGoalAndClearsOnCastFinished()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var towerPos = new Vector3(100f, 0f, 240f);

            var baseEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 235f), isTargetable: true)
            };
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 250f), baseEntities, []);

            var castingEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 235f), isTargetable: true),
                MakeNpc(HelperEntityId, 0u, towerPos, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidDerailmentSiegeTower, castRemainingMs: 10_000L, castTotalMs: 10_000L,
                    castLocation: towerPos)
            };
            var castStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidDerailmentSiegeTower, 20_100L, 1, 1UL)
                {
                    EffectPositionYalms = towerPos
                }
            };
            Step(module, tracker, sink, 20_100L, ref frameIdx, new Vector2(100f, 250f), castingEntities, castStart);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(100f, 240f), sink.Goal.TargetPosition);
            Assert.Equal(GoalSpec.ComputeSafeSoakRadius(5f), sink.Goal.MaxRangeYalms, precision: 3);
            Assert.True(sink.GoalIsMandatory);

            var castFinish = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, HelperEntityId, AidDerailmentSiegeTower, 30_100L, 2, 2UL)
            };
            Step(module, tracker, sink, 30_100L, ref frameIdx, new Vector2(100f, 250f), baseEntities, castFinish);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LightningBurstTankbuster_EmitsDelayedSpreadCircleAndClearsOnHelperActionEffect()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 85f), isTargetable: true),
                MakeNpc(TankAllyId, 0u, new Vector3(105f, 0f, 95f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 105f), entities, []);

            var markerEvents = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, TankAllyId, IconLightningBurst, 40_100L, 1, 1UL, TargetObjectId: TankAllyId)
            };
            Step(module, tracker, sink, 40_100L, ref frameIdx, new Vector2(100f, 105f), entities, markerEvents);

            Assert.Equal(1, sink.Hazards.Length);
            var h = sink.Hazards[0];
            Assert.Equal(HazardKind.Circle, h.Kind);
            Assert.Equal(5f, h.Param1);
            Assert.Equal(new Vector2(105f, 95f), h.Origin);
            Assert.Equal(AidLightningBurst, sink.HazardMeta[0].ActionId);
            Assert.True(h.StartSec >= h.EndSec - 0.5f, $"Expected delayed snapshot, got StartSec={h.StartSec}, EndSec={h.EndSec}");
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            // Resolved by anonymous helper entity (different from PrimaryBoss) -> must still clear cleanly.
            var resolveEvents = new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, HelperEntityId, AidLightningBurst, 45_700L, 2, 2UL, TargetObjectId: TankAllyId)
            };
            Step(module, tracker, sink, 45_700L, ref frameIdx, new Vector2(100f, 105f), entities, resolveEvents);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

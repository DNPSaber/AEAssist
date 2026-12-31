using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior and regression tests for Anabaseios: The Tenth Circle Normal (p10npandaemonium, Territory 1149).
/// Covers multi-platform bounded ArenaBounds (replacing Unbounded), three-bucket ownership (actions/icons/tethers),
/// Silkspit spread (Icon 462 / 33370), Touchdown 20y circle (11s), Soul Grasp shared tankbuster (Icon 467 / 33401),
/// Crumble towers (33375), and reset hygiene.
/// </summary>
public sealed class P10NPandaemoniumMechanicsTests
{
    private const uint TerritoryP10N = 1149u;
    private const uint OidBoss = 0x3F19u;

    private const uint AidSilkspitAoe = 33370u;
    private const uint AidCrumbleTower = 33375u;
    private const uint AidCannonDonut = 33380u;
    private const uint AidTouchdownAoe = 33385u;
    private const uint AidHarrowingHellCast = 33386u;
    private const uint AidHarrowingHellKb = 33391u;
    private const uint AidMeltdownShell = 33398u;
    private const uint AidMeltdownHelper = 34722u;
    private const uint AidMeltdownLineStack = 33399u;
    private const uint AidSoulGraspShell = 33400u;
    private const uint AidSoulGraspHit = 33401u;
    private const uint AidUltima = 33403u;

    // Omen-backed casts intentionally left to AutoHazardSensor.
    private const uint AidEntanglingWeb10 = 33371u;
    private const uint AidEntanglingWeb5 = 33372u;
    private const uint AidImprisonment = 33378u;
    private const uint AidPandaemoniacRay = 33382u;
    private const uint AidDividingWings = 33393u;
    private const uint AidWickedStep1 = 33395u;
    private const uint AidWickedStep2 = 33396u;

    private const uint IconSilkspit = 462u;
    private const uint IconSoulGraspTb = 467u;

    private const uint TetherSilkspitWeb = 57u;
    private const uint TetherPillarWeb = 226u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;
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

    private static EncounterScriptLoadResult LoadP10NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p10n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p10npandaemonium", "scripts", "P10npandaemoniumEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p10npandaemonium script compile failed: {loaded.ErrorSummary}");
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
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 5f : 0.5f,
        FacingRadians: 0f,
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
            new(0, LocalPlayerId, JobId.Pictomancer, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            },
            new(1, Ally1Id, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(106f, 0f, 100f)
            }
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP10N, frameIdx++),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Pictomancer, 90, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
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
    public void MultiPlatformArenaAndOwnership_BoundedAndCoversAllThreeBuckets()
    {
        using var loaded = LoadP10NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            // Initially bridges are not built: Main/West/East are inside, void bridge slots and poison gaps are outside.
            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, 100f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(75f, 85f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(125f, 85f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(83f, 92.5f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(117f, 92.5f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(83f, 105f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(117f, 105f)));
            Assert.Equal(3, sink.PlatformIslands.Length);
            Assert.Empty(sink.Affordances.ToArray());

            // MapEffect 0x02 (Right Bridge) & 0x03 (Left Bridge) with 0x00020001u open both bridges and 4 affordances.
            var openBridges = new CombatEvent[]
            {
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 2_000L, 1, 1, AuxiliaryValue: 0x02u),
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 2_000L, 2, 2, AuxiliaryValue: 0x03u)
            };
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 100f), entities, openBridges);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(83f, 92.5f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(117f, 92.5f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(83f, 105f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(117f, 105f)));
            Assert.Equal(3, sink.PlatformIslands.Length);
            Assert.Equal(4, sink.Affordances.Length);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidSilkspitAoe, AidCrumbleTower, AidCannonDonut, AidTouchdownAoe,
                AidHarrowingHellCast, AidHarrowingHellKb, AidMeltdownShell,
                AidMeltdownHelper, AidMeltdownLineStack, AidSoulGraspShell, AidSoulGraspHit, AidUltima
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            Assert.Contains(IconSilkspit, ownedIcons);
            Assert.Contains(IconSoulGraspTb, ownedIcons);
            Assert.Contains(TetherSilkspitWeb, ownedTethers);
            Assert.Contains(TetherPillarWeb, ownedTethers);

            uint[] expectedAutoSensed =
            [
                AidEntanglingWeb10, AidEntanglingWeb5, AidImprisonment,
                AidPandaemoniacRay, AidDividingWings, AidWickedStep1, AidWickedStep2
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
    public void SilkspitSpread_TracksHeadmarker462AndClearsOnActionEffect33370()
    {
        using var loaded = LoadP10NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(96f, 100f), entities, []);

            var markerEvents = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, Ally1Id, IconSilkspit, 10_100L, 1, 1UL, TargetObjectId: Ally1Id)
            };
            Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(96f, 100f), entities, markerEvents);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(7f, sink.Hazards[0].Param1);
            Assert.Equal(new Vector2(106f, 100f), sink.Hazards[0].Origin);
            Assert.True(sink.Hazards[0].EndSec - sink.Hazards[0].StartSec <= 0.5f);

            // Must still be active at +8.0s (proves 10.1s duration instead of generic 5s sensor expiry).
            Step(module, tracker, sink, 18_100L, ref frameIdx, new Vector2(96f, 100f), entities, []);
            Assert.Equal(1, sink.Hazards.Length);

            var resolveEvents = new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, HelperEntityId, AidSilkspitAoe, 20_200L, 2, 2UL, TargetObjectId: Ally1Id)
            };
            Step(module, tracker, sink, 20_200L, ref frameIdx, new Vector2(96f, 100f), entities, resolveEvents);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TouchdownAndCannonDonut_EmitAccurateGeometryAndDelayedSnapshots()
    {
        using var loaded = LoadP10NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            var baseEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true)
            };
            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);

            var touchdownEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidTouchdownAoe, castRemainingMs: 11_000L, castTotalMs: 11_000L, castLocation: center)
            };
            var tdStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidTouchdownAoe, 30_100L, 1, 1UL) { EffectPositionYalms = center }
            };
            Step(module, tracker, sink, 30_100L, ref frameIdx, new Vector2(75f, 85f), touchdownEntities, tdStart);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(20f, sink.Hazards[0].Param1);
            Assert.Equal(AidTouchdownAoe, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            var tdEnd = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, HelperEntityId, AidTouchdownAoe, 41_100L, 2, 2UL)
            };
            Step(module, tracker, sink, 41_100L, ref frameIdx, new Vector2(75f, 85f), baseEntities, tdEnd);
            Assert.Equal(0, sink.Hazards.Length);

            // Cannon donut: outer=7, inner=3.
            var donutEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidCannonDonut, castRemainingMs: 4_000L, castTotalMs: 4_000L, castLocation: center)
            };
            var donutStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidCannonDonut, 42_000L, 3, 3UL) { EffectPositionYalms = center }
            };
            Step(module, tracker, sink, 42_000L, ref frameIdx, new Vector2(100f, 100f), donutEntities, donutStart);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(7f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].Param2);
            Assert.Equal(AidCannonDonut, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            Step(module, tracker, sink, 43_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SoulGraspSharedTankbusterAndCrumbleTower_EmitAndClearCleanly()
    {
        using var loaded = LoadP10NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var towerPos = new Vector3(92f, 0f, 92f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            // Soul Grasp (HM 467 -> 33401 hits at +5.8..+10.5s). Must still be active at +8.0s.
            var tbStart = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, Ally1Id, IconSoulGraspTb, 50_100L, 1, 1UL, TargetObjectId: Ally1Id)
            };
            Step(module, tracker, sink, 50_100L, ref frameIdx, new Vector2(100f, 100f), entities, tbStart);
            Assert.Contains(Ally1Id, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 58_100L, ref frameIdx, new Vector2(100f, 100f), entities, []);
            Assert.Contains(Ally1Id, sink.LiveTankBusterTargetIds.ToArray());

            // Crumble tower (33375, radius 2y -> safe soak radius computed by sink).
            var towerEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 65f), isTargetable: true),
                MakeNpc(HelperEntityId, 0u, towerPos, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidCrumbleTower, castRemainingMs: 6_700L, castTotalMs: 6_700L, castLocation: towerPos)
            };
            var towerStart = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HelperEntityId, AidCrumbleTower, 59_000L, 2, 2UL) { EffectPositionYalms = towerPos }
            };
            Step(module, tracker, sink, 59_000L, ref frameIdx, new Vector2(100f, 100f), towerEntities, towerStart);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(92f, 92f), sink.Goal.TargetPosition);
            Assert.Equal(GoalSpec.ComputeSafeSoakRadius(2f), sink.Goal.MaxRangeYalms, precision: 3);

            var towerEnd = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, HelperEntityId, AidCrumbleTower, 65_700L, 3, 3UL)
            };
            Step(module, tracker, sink, 65_700L, ref frameIdx, new Vector2(100f, 100f), entities, towerEnd);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

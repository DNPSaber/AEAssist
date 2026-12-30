using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior and regression tests for Asphodelos: The Third Circle Normal (p3nphoinix, Territory 1006).
/// Covers three-bucket ownership (all 6 headmarkers 139/218/268-271), Brightened Fire ordered resolve (28381),
/// Heat of Condemnation tankbuster (Icon 218 / 26291), Darkened Fireplume spread suppression (Icon 139 / 26269),
/// Sunbird add priority, and reset hygiene.
/// </summary>
public sealed class P3NPhoinixMechanicsTests
{
    private const uint TerritoryP3N = 1006u;
    private const uint OidBoss = 0x353Bu;
    private const uint OidSunbird = 0x353Eu;

    private const uint AidDarkFireplumeSpread = 26269u;
    private const uint AidFlamesOfUndeathHit = 26274u;
    private const uint AidFirestormsOfAsphodelos = 26275u;
    private const uint AidDeadRebirth = 26281u;
    private const uint AidTrailSpread = 26288u;
    private const uint AidCondemnationShell = 26290u;
    private const uint AidCondemnationTb = 26291u;
    private const uint AidScorchedExaltation = 26296u;
    private const uint AidDarkenedFireEnrage = 28379u;
    private const uint AidBrightenedFireHit = 28381u;
    private const uint AidDeadRebirthAlt = 28382u;

    // Omen-backed casts intentionally left to AutoHazardSensor.
    private const uint AidFireplume15 = 26263u;
    private const uint AidFireplume10 = 26265u;
    private const uint AidBrandTileOmen = 26271u;
    private const uint AidFrontCleave = 26279u;
    private const uint AidBackCleave = 26280u;
    private const uint AidEyeOfTheFierce = 26283u;
    private const uint AidTrailLine = 26287u;
    private const uint AidRightWing = 26292u;
    private const uint AidLeftWing = 26293u;
    private const uint AidHeatJet = 26295u;
    private const uint AidBrandCrossOmen = 28034u;

    private const uint IconDarkFireplumeSpread = 139u;
    private const uint IconCondemnationTb = 218u;
    private const uint IconBrightenedFire1 = 268u;
    private const uint IconBrightenedFire2 = 269u;
    private const uint IconBrightenedFire3 = 270u;
    private const uint IconBrightenedFire4 = 271u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;
    private const ulong Ally2Id = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000200UL;
    private const ulong SunbirdEntityId = 0x40000300UL;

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

    private static EncounterScriptLoadResult LoadP3NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p3n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p3nphoinix", "scripts", "P3nphoinixEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p3nphoinix script compile failed: {loaded.ErrorSummary}");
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
        ulong? castTargetId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 4f : 0.5f,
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
        CurrentTargetObjectId: castTargetId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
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
            new(1, Ally1Id, JobId.Warrior, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(106f, 0f, 100f)
            },
            new(2, Ally2Id, JobId.Sage, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(94f, 0f, 100f)
            }
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP3N, frameIdx++),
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
    public void RegisterOwnedIds_CoversAllSixHeadmarkersAndLeavesOmenCastsToAutoSensor()
    {
        using var loaded = LoadP3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedOwnedActions =
            [
                AidDarkFireplumeSpread, AidFlamesOfUndeathHit, AidFirestormsOfAsphodelos,
                AidDeadRebirth, AidTrailSpread, AidCondemnationShell, AidCondemnationTb,
                AidScorchedExaltation, AidDarkenedFireEnrage, AidBrightenedFireHit, AidDeadRebirthAlt
            ];
            foreach (var aid in expectedOwnedActions)
                Assert.Contains(aid, ownedActions);

            uint[] expectedIcons =
            [
                IconDarkFireplumeSpread, IconCondemnationTb,
                IconBrightenedFire1, IconBrightenedFire2, IconBrightenedFire3, IconBrightenedFire4
            ];
            foreach (var iconId in expectedIcons)
                Assert.Contains(iconId, ownedIcons);

            Assert.Empty(ownedTethers);

            uint[] expectedAutoSensed =
            [
                AidFireplume15, AidFireplume10, AidBrandTileOmen, AidFrontCleave,
                AidBackCleave, AidEyeOfTheFierce, AidTrailLine, AidRightWing,
                AidLeftWing, AidHeatJet, AidBrandCrossOmen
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
    public void BrightenedFireOrders_EmitStaggered7yHazardsAndClearEachOnActionEffect()
    {
        using var loaded = LoadP3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
                MakeNpc(Ally2Id, 0u, new Vector3(94f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            var markers = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, Ally1Id, IconBrightenedFire1, 10_100L, 1, 1UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.Headmarker, Ally2Id, IconBrightenedFire4, 10_100L, 2, 2UL, TargetObjectId: Ally2Id)
            };
            Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(100f, 108f), entities, markers);

            Assert.Equal(2, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(7f, sink.Hazards[0].Param1);
            Assert.Equal(AidBrightenedFireHit, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);
            // Order 4 resolves roughly 3.2s after order 1.
            Assert.True(sink.Hazards[1].EndSec > sink.Hazards[0].EndSec + 2.5f);

            // Clearing order 1 leaves order 4 active.
            var hit1 = new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossEntityId, AidBrightenedFireHit, 15_600L, 3, 3UL, TargetObjectId: Ally1Id)
            };
            Step(module, tracker, sink, 15_600L, ref frameIdx, new Vector2(100f, 108f), entities, hit1);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(new Vector2(94f, 100f), sink.Hazards[0].Origin);

            // Clearing order 4 leaves zero hazards.
            var hit4 = new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossEntityId, AidBrightenedFireHit, 18_800L, 4, 4UL, TargetObjectId: Ally2Id)
            };
            Step(module, tracker, sink, 18_800L, ref frameIdx, new Vector2(100f, 108f), entities, hit4);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DarkFireplumeSpreadAndCondemnationTb_EmitWithHitboxCompensationAndClearCleanly()
    {
        using var loaded = LoadP3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var baseEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 108f), baseEntities, []);

            // Darkened Fireplume spread (6f + 0.5f player hitbox = 6.5f) with CastFinished clear.
            var spreadEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(HelperEntityId, 0u, new Vector3(100f, 0f, 100f), category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidDarkFireplumeSpread, castRemainingMs: 5_000L, castTotalMs: 5_000L, castTargetId: Ally1Id),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            var spreadStart = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, Ally1Id, IconDarkFireplumeSpread, 20_100L, 1, 1UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.CastStarted, HelperEntityId, AidDarkFireplumeSpread, 20_100L, 2, 2UL, TargetObjectId: Ally1Id)
            };
            Step(module, tracker, sink, 20_100L, ref frameIdx, new Vector2(100f, 108f), spreadEntities, spreadStart);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidDarkFireplumeSpread, sink.HazardMeta[0].ActionId);

            var spreadEnd = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, HelperEntityId, AidDarkFireplumeSpread, 25_100L, 3, 3UL)
            };
            Step(module, tracker, sink, 25_100L, ref frameIdx, new Vector2(100f, 108f), baseEntities, spreadEnd);
            Assert.Equal(0, sink.Hazards.Length);

            // Heat of Condemnation tankbuster (Icon 218 -> 26291, 6.0s).
            var tbStart = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, Ally1Id, IconCondemnationTb, 30_000L, 4, 4UL, TargetObjectId: Ally1Id)
            };
            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 108f), baseEntities, tbStart);
            Assert.Contains(Ally1Id, sink.LiveTankBusterTargetIds.ToArray());

            module.ResetRun();
            Step(module, tracker, sink, 31_000L, ref frameIdx, new Vector2(100f, 108f), baseEntities, []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.DoesNotContain(Ally1Id, sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SunbirdAdd_EmitsPriorityTargetDirective()
    {
        using var loaded = LoadP3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(SunbirdEntityId, OidSunbird, new Vector3(108f, 0f, 100f), isTargetable: true)
            };
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            Assert.True(sink.PriorityTargets.Length > 0);
            Assert.Equal(SunbirdEntityId, sink.PriorityTargets[0].EntityId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

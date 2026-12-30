using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Gate: Sepulture Normal (e04titan, Territory 852).
/// Covers three-bucket ownership (incl. Seismic Wave 16627u, shells, Fault Zone wide helper 16643u, and Bomb tether 12u),
/// strict isolation from E4S-only IDs, explicit Lumina durations on SimpleAoe rules, Stonecrusher TankBuster (16633u),
/// Geocrush knockback (16630u), Seismic Wave LoS shelter behind Massive Boulder (0x298E), and ResetRun cleanup.
/// </summary>
public sealed class E04TitanMechanicsTests
{
    private const uint TerritoryE4N = 852u;
    private const uint OidBoss = 0x298Cu;
    private const uint OidBombBoulder = 0x298Du;
    private const uint OidMassiveBoulder = 0x298Eu;

    private const uint AidWeightOfTheLand = 16619u;
    private const uint AidBombExplosion = 16621u;
    private const uint AidEvilEarth = 16623u;
    private const uint AidAftershockFast = 16624u;
    private const uint AidCrumblingDown = 16626u;
    private const uint AidSeismicWave = 16627u;
    private const uint AidMegaBombExplosion = 16629u;
    private const uint AidGeocrush = 16630u;
    private const uint AidVoiceOfTheLand = 16631u;
    private const uint AidStonecrusher = 16633u;
    private const uint AidMegalithLandslideA = 16635u;
    private const uint AidMegalithLandslideB = 16636u;
    private const uint AidLandslideCross = 16638u;
    private const uint AidLeftwardLandslide = 16639u;
    private const uint AidRightwardLandslide = 16640u;
    private const uint AidFaultZoneCharge = 16642u;
    private const uint AidFaultZoneWide = 16643u;
    private const uint AidMagnitude5 = 16644u;
    private const uint AidAftershockSlow = 16820u;
    private const uint AidEarthenFury = 17382u;

    private const uint AidE4SCrumblingDown = 16655u;
    private const uint AidE4SStonecrusher = 16662u;
    private const uint AidE4SUplift = 16675u;

    private const uint TetherBombLink = 12u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong BombEntityId = 0x40000201UL;
    private const ulong BoulderEntityId = 0x40000301UL;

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

    private static EncounterScriptLoadResult LoadE4NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e4n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e04titan", "scripts", "E04titanEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e04titan script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Samurai,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 120_000u,
        MaxHp: 120_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.MeleeDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float hitboxRadius = 3f,
        bool isTargetable = true,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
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
        CombatEvent[] events,
        Vector2? tankPosXZ = null)
    {
        var tankPos = tankPosXZ ?? new Vector2(100f, 92f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE4N, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Samurai, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, TankAllyId, JobId.Gunbreaker, 80, 180_000u, 180_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
                }
            },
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
    public void RegisterOwnedIds_CoversAllBucketsAndExcludesE4S()
    {
        using var loaded = LoadE4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f),
                [MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f)], []);

            // Arena verified from planmap.lgb (40x40) and FFLogs envelope.
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            Assert.Contains(AidWeightOfTheLand, ownedActions);
            Assert.Contains(AidBombExplosion, ownedActions);
            Assert.Contains(AidEvilEarth, ownedActions);
            Assert.Contains(AidAftershockFast, ownedActions);
            Assert.Contains(AidCrumblingDown, ownedActions);
            Assert.Contains(AidSeismicWave, ownedActions);
            Assert.Contains(AidMegaBombExplosion, ownedActions);
            Assert.Contains(AidGeocrush, ownedActions);
            Assert.Contains(AidVoiceOfTheLand, ownedActions);
            Assert.Contains(AidStonecrusher, ownedActions);
            Assert.Contains(AidMegalithLandslideA, ownedActions);
            Assert.Contains(AidMegalithLandslideB, ownedActions);
            Assert.Contains(AidLandslideCross, ownedActions);
            Assert.Contains(AidLeftwardLandslide, ownedActions);
            Assert.Contains(AidRightwardLandslide, ownedActions);
            Assert.Contains(AidFaultZoneCharge, ownedActions);
            Assert.Contains(AidFaultZoneWide, ownedActions);
            Assert.Contains(AidMagnitude5, ownedActions);
            Assert.Contains(AidAftershockSlow, ownedActions);
            Assert.Contains(AidEarthenFury, ownedActions);
            Assert.Contains(16618u, ownedActions);
            Assert.Contains(16622u, ownedActions);
            Assert.Contains(16632u, ownedActions);
            Assert.Contains(16641u, ownedActions);
            Assert.Contains(16705u, ownedActions);

            Assert.Contains(TetherBombLink, ownedTethers);

            // E4S savage-only IDs must never appear.
            Assert.DoesNotContain(AidE4SCrumblingDown, ownedActions);
            Assert.DoesNotContain(AidE4SStonecrusher, ownedActions);
            Assert.DoesNotContain(AidE4SUplift, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitDurations_MegaBomb6s_Magnitude5Donut6s_AftershockSlow5s()
    {
        using var loaded = LoadE4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var megaEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f),
                MakeNpc(BombEntityId, OidBombBoulder, new Vector3(90f, 0f, 110f), hitboxRadius: 1f, isTargetable: false,
                    isCasting: true, castActionId: AidMegaBombExplosion, castRemainingMs: 6_000L, castTotalMs: 6_000L,
                    castLocation: new Vector3(90f, 0f, 110f))
            };
            var nowMega = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(105f, 100f), megaEntities,
                [new CombatEvent(CombatEventKind.CastStarted, BombEntityId, AidMegaBombExplosion, 10_000L, 3, 1UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(22f, sink.Hazards[0].Param1);
            Assert.Equal(AidMegaBombExplosion, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - nowMega, 5.8f, 6.2f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // Magnitude 5.0 Donut (40/5, 6.0s).
            var donutEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(105f, 0f, 115f), hitboxRadius: 5f,
                    isCasting: true, castActionId: AidMagnitude5, castRemainingMs: 6_000L, castTotalMs: 6_000L,
                    castLocation: new Vector3(105f, 0f, 115f))
            };
            var nowDonut = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(105f, 115f), donutEntities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BombEntityId, AidMegaBombExplosion, 16_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMagnitude5, 20_000L, 3, 3UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(40f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - nowDonut, 5.8f, 6.2f);

            // Aftershock slow (5.0s, 10x5).
            var idle = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f) };
            var nowAfter = Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 105f), idle,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMagnitude5, 26_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAftershockSlow, 30_000L, 3, 5UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.InRange(sink.Hazards[0].EndSec - nowAfter, 4.8f, 5.2f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Stonecrusher_EmitsTankBusterHintAndClearsOnEventCast()
    {
        using var loaded = LoadE4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f,
                    isCasting: true, castActionId: AidStonecrusher, castRemainingMs: 5_000L, castTotalMs: 5_000L)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStonecrusher, 10_000L, 3, 1UL, TargetObjectId: TankAllyId)],
                tankPosXZ: new Vector2(100f, 90f));

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5f, sink.Hazards[0].Param1);
            Assert.Equal(AidStonecrusher, sink.HazardMeta[0].ActionId);
            Assert.True(sink.LiveTankBusterTargetIds.Length >= 1);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.True(float.IsFinite(sink.NextTankBusterInSec.Value));

            var idle = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f) };
            Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(100f, 106f), idle,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidStonecrusher, 15_000L, 3, 2UL, TargetObjectId: TankAllyId)],
                tankPosXZ: new Vector2(100f, 90f));
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SeismicWave_EmitsLineOfSightShelterBehindMassiveBoulder_AndGeocrushKnockbackClears()
    {
        using var loaded = LoadE4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f,
                    isCasting: true, castActionId: AidSeismicWave, castRemainingMs: 4_000L, castTotalMs: 4_000L),
                MakeNpc(BoulderEntityId, OidMassiveBoulder, new Vector3(110f, 0f, 100f), hitboxRadius: 2.5f, isTargetable: false, isHostile: false)
            };
            var nowSeismic = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSeismicWave, 10_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.LineOfSight, sink.Hazards[0].Kind);
            Assert.Equal(AidSeismicWave, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - nowSeismic, 3.8f, 4.2f);

            // CastFinished clears LoS hazard.
            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f),
                MakeNpc(BoulderEntityId, OidMassiveBoulder, new Vector3(110f, 0f, 100f), hitboxRadius: 2.5f, isTargetable: false, isHostile: false)
            };
            Step(module, tracker, sink, 14_000L, ref frameIdx, new Vector2(100f, 106f), idle,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidSeismicWave, 14_000L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Geocrush radial knockback (20y) + ResetRun cleanup.
            var kbEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(97f, 0f, 93f), hitboxRadius: 5f,
                    isCasting: true, castActionId: AidGeocrush, castRemainingMs: 4_000L, castTotalMs: 4_000L)
            };
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), kbEntities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGeocrush, 20_000L, 3, 3UL)]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(20f, sink.Knockbacks[0].DistanceYalms);

            // Bomb tether 12u spawns zero spurious hazards.
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(100f, 100f),
                [
                    MakeNpc(BossEntityId, OidBoss, new Vector3(97f, 0f, 93f), hitboxRadius: 5f),
                    MakeNpc(BombEntityId, OidBombBoulder, new Vector3(90f, 0f, 110f), hitboxRadius: 1f, isTargetable: false)
                ],
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherBombLink, 20_500L, 5, 4UL, TargetObjectId: BombEntityId)]);
            Assert.Equal(0, sink.Hazards.Length);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 21_000L, ref frameIdx, new Vector2(100f, 100f), idle, []);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RaidwideHints_RegisterEarthenFuryAndVoiceOfTheLand()
    {
        using var loaded = LoadE4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 95f), hitboxRadius: 5f,
                    isCasting: true, castActionId: AidVoiceOfTheLand, castRemainingMs: 4_000L, castTotalMs: 4_000L)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVoiceOfTheLand, 10_000L, 3, 1UL)]);

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            var known = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidVoiceOfTheLand, known);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

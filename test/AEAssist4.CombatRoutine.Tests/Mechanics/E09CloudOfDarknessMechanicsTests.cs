using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Promise: Umbra Normal (e09cloudofdarkness, Territory 942).
/// Covers three-bucket ownership, explicit Lumina cast durations, headmarker 230 / Zero-Form line tankbuster (21995),
/// headmarker 12 and tethers 1/17/18/43 ownership, Waste Away knockback (21982), Stygian Tendrils voidzone (12377),
/// raidwide resolve ID hints (20821->20825, 21997->23320), and strict E9S / auto-sensed Omen exclusions.
/// </summary>
public sealed class E09CloudOfDarknessMechanicsTests
{
    private const uint TerritoryE9N = 942u;
    private const uint OidBoss = 0x3056u;              // 12374 Cloud of Darkness
    private const uint OidClone = 0x3057u;             // 12375 Clone of Darkness
    private const uint OidHyperchargedCloud = 0x3058u; // 12376 Hypercharged Cloud
    private const uint OidStygianTendrils = 0x3059u;   // 12377 Stygian Tendrils
    private const uint OidStygianArbor = 0x305Au;      // 12378 Stygian Arbor

    private const uint AidObscureWoods = 20386u;
    private const uint AidEmptyPlane = 20422u;
    private const uint AidDelugeOfDarkness = 20821u;
    private const uint AidDelugeOfDarknessResolve = 20825u;
    private const uint AidArtOfDarknessA = 21027u;
    private const uint AidArtOfDarknessB = 21028u;
    private const uint AidEarthShatteringOmen = 21029u;
    private const uint AidZeroFormClone = 21979u;
    private const uint AidAntiAirParticleBeam = 21980u;
    private const uint AidWasteAway = 21982u;
    private const uint AidWideAnglePhaserWarning = 21984u;
    private const uint AidWideAnglePhaser = 21985u;
    private const uint AidBadVibrations = 21990u;
    private const uint AidEvilSeed = 21991u;
    private const uint AidParticleConcentration = 21992u;
    private const uint AidParticleBeamTower = 21993u;
    private const uint AidZeroFormTankbuster = 21995u;
    private const uint AidGroundRazingBeam = 21997u;
    private const uint AidWideAngleParticleBeam = 23295u;
    private const uint AidMireOfDespairOmen = 23303u;
    private const uint AidGroundRazingBeamResolve = 23320u;

    private const uint IconTendrilsPrey = 12u;
    private const uint IconZeroFormTankbuster = 230u;

    private const uint TetherBossLink = 1u;
    private const uint TetherTendrilsInitial = 17u;
    private const uint TetherTendrilsActive = 18u;
    private const uint TetherTendrilsPull = 43u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyTankId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;
    private const ulong CloneEntityId = 1073753260UL;
    private const ulong VoidzoneEntityId = 1073753299UL;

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

    private static EncounterScriptLoadResult LoadE9NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e9n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e09cloudofdarkness", "scripts", "E09cloudofdarknessEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e09cloudofdarkness script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Bard,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 110_000u,
        MaxHp: 110_000u,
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
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        float facingRadians = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRadians,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE9N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndExcludesE9SAndAutoSensedOmenActions()
    {
        using var loaded = LoadE9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 110f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidObscureWoods, AidEmptyPlane, AidDelugeOfDarkness, AidGroundRazingBeam,
                AidArtOfDarknessA, AidArtOfDarknessB, AidZeroFormClone, AidAntiAirParticleBeam,
                AidWasteAway, AidWideAnglePhaserWarning, AidWideAnglePhaser, AidBadVibrations,
                AidEvilSeed, AidZeroFormTankbuster, AidWideAngleParticleBeam,
                AidParticleConcentration, AidParticleBeamTower,
                20786u, 21294u, 21295u, 21296u, 21986u, 21987u, 21988u, 21989u, 22769u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen-telegraphed actions must remain unowned for AutoHazardSensor.
            Assert.DoesNotContain(AidEarthShatteringOmen, ownedActions);
            Assert.DoesNotContain(AidMireOfDespairOmen, ownedActions);

            // Instant raidwide resolve IDs are emitted via KnownRaidwideActionIds, not OwnedActionIds.
            Assert.DoesNotContain(AidDelugeOfDarknessResolve, ownedActions);
            Assert.DoesNotContain(AidGroundRazingBeamResolve, ownedActions);

            // E9S savage-only IDs and unused variant IDs must never be owned by E9N.
            uint[] excludedIds =
            [
                21981u, 21983u, 21994u, 21996u,
                21998u, 21999u, 22000u, 22001u, 22010u, 22011u, 22017u, 22026u,
                22029u, 22034u, 22039u, 22044u, 22045u, 22049u, 22050u, 22052u, 22053u,
                23296u, 23297u, 23321u
            ];
            foreach (var aid in excludedIds)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconTendrilsPrey, ownedIcons);
            Assert.Contains(IconZeroFormTankbuster, ownedIcons);

            Assert.Contains(TetherBossLink, ownedTethers);
            Assert.Contains(TetherTendrilsInitial, ownedTethers);
            Assert.Contains(TetherTendrilsActive, ownedTethers);
            Assert.Contains(TetherTendrilsPull, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndClearOnCastFinished()
    {
        using var loaded = LoadE9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Wide-Angle Phaser (21985, Omen=0, 7.6s cone 45/1.134) must NOT truncate to 4.0s.
            var phaserEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(HelperId, OidBoss, center, isCasting: true, castActionId: AidWideAnglePhaser, castRemainingMs: 7_300L, castTotalMs: 7_300L, castLocation: center)
            };
            var phaserNow = Step(module, tracker, sink, 150_210L, ref frameIdx, new Vector2(100f, 112f), phaserEntities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidWideAnglePhaser, 150_210L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(45f, sink.Hazards[0].Param1);
            Assert.Equal(1.134f, sink.Hazards[0].Param2, precision: 3);
            Assert.Equal(AidWideAnglePhaser, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - phaserNow >= 7.0f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            Step(module, tracker, sink, 157_770L, ref frameIdx, new Vector2(100f, 112f), phaserEntities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidWideAnglePhaser, 157_770L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Bad Vibrations (21990, 8.0s cone 22/1.571), Evil Seed (21991, 7.5s circle 4), and Zero-Form Clone (21979, 5.0s rect 60/4).
            module.ResetRun();
            tracker.Reset();
            var clonePos = new Vector3(82f, 0f, 100f);
            var arborPos = new Vector3(114f, 0f, 100f);
            var seedPos = new Vector3(106f, 0f, 106f);
            var multiEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(HelperId, OidStygianArbor, arborPos, isCasting: true, castActionId: AidBadVibrations, castRemainingMs: 7_700L, castTotalMs: 7_700L, castLocation: arborPos),
                MakeNpc(HelperId + 1UL, OidBoss, seedPos, isCasting: true, castActionId: AidEvilSeed, castRemainingMs: 7_200L, castTotalMs: 7_200L, castLocation: seedPos),
                MakeNpc(CloneEntityId, OidClone, clonePos, isCasting: true, castActionId: AidZeroFormClone, castRemainingMs: 4_700L, castTotalMs: 4_700L, castLocation: clonePos)
            };
            var multiNow = Step(module, tracker, sink, 172_100L, ref frameIdx, new Vector2(100f, 112f), multiEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBadVibrations, 172_100L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidEvilSeed, 172_100L, 3, 4UL),
                new CombatEvent(CombatEventKind.CastStarted, CloneEntityId, AidZeroFormClone, 172_100L, 3, 5UL)
            ]);

            Assert.Equal(3, sink.Hazards.Length);
            var seenVibrations = false;
            var seenSeed = false;
            var seenClone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                if (aid == AidBadVibrations)
                {
                    seenVibrations = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(22f, sink.Hazards[i].Param1);
                    Assert.True(sink.Hazards[i].EndSec - multiNow >= 7.5f);
                }
                else if (aid == AidEvilSeed)
                {
                    seenSeed = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(4f, sink.Hazards[i].Param1);
                    Assert.True(sink.Hazards[i].EndSec - multiNow >= 7.0f);
                }
                else if (aid == AidZeroFormClone)
                {
                    seenClone = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(60f, sink.Hazards[i].Param1);
                    Assert.Equal(4f, sink.Hazards[i].Param2);
                    Assert.True(sink.Hazards[i].EndSec - multiNow >= 4.5f);
                }
            }
            Assert.True(seenVibrations && seenSeed && seenClone);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ZeroFormTankbuster_PairsHeadmarker230WithLineHazardAndClearsCleanly()
    {
        using var loaded = LoadE9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var tankPos = new Vector3(100f, 0f, 88f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(AllyTankId, 0u, tankPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 80, 110_000u, 110_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(100f, 0f, 112f) },
                new(1, AllyTankId, JobId.Gunbreaker, 80, 145_000u, 145_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = tankPos }
            };

            // Simultaneous HM 230 + BC 21995 deduplicates into a single 60x4 line tankbuster hazard.
            var nowSec = Step(module, tracker, sink, 40_620L, ref frameIdx, new Vector2(100f, 112f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyTankId, IconZeroFormTankbuster, 40_620L, 4, 1UL, TargetObjectId: AllyTankId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidZeroFormTankbuster, 40_620L, 3, 2UL, TargetObjectId: AllyTankId)
            ], party: party);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(4f, sink.Hazards[0].Param2);
            Assert.Equal(AidZeroFormTankbuster, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - nowSec >= 4.0f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);
            Assert.Contains(AllyTankId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 44_900L, ref frameIdx, new Vector2(100f, 112f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidZeroFormTankbuster, 44_900L, 3, 3UL, TargetObjectId: AllyTankId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.DoesNotContain(AllyTankId, sink.LiveTankBusterTargetIds.ToArray());

            // Icon-first ordering resolves caster via IconSourceDataId (OidBoss) and clears on ActionEffect.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 200_230L, ref frameIdx, new Vector2(100f, 112f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyTankId, IconZeroFormTankbuster, 200_230L, 4, 4UL, TargetObjectId: AllyTankId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Contains(AllyTankId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 204_500L, ref frameIdx, new Vector2(100f, 112f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidZeroFormTankbuster, 204_500L, 3, 5UL, TargetObjectId: AllyTankId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void WasteAwayKnockback_StygianTendrilsVoidzone_AndRaidwideResolveHints()
    {
        using var loaded = LoadE9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Waste Away radial knockback (21982, 12y).
            var kbEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(HelperId, OidBoss, center, isCasting: true, castActionId: AidWasteAway, castRemainingMs: 4_900L, castTotalMs: 4_900L, castLocation: center)
            };
            Step(module, tracker, sink, 118_890L, ref frameIdx, new Vector2(105f, 100f), kbEntities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidWasteAway, 118_890L, 3, 1UL)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(12f, sink.Knockbacks[0].DistanceYalms);

            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 124_060L, ref frameIdx, new Vector2(105f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperId, AidWasteAway, 124_060L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWasteAway, 124_070L, 3, 3UL)
            ]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Stygian Tendrils (12377 / 0x3059) persistent voidzone (4y, StartSec == nowSec) clears on ResetRun.
            module.ResetRun();
            tracker.Reset();
            var bramblePos = new Vector3(110f, 0f, 100f);
            var withBramble = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(VoidzoneEntityId, OidStygianTendrils, bramblePos)
            };
            var vzNow = Step(module, tracker, sink, 130_000L, ref frameIdx, new Vector2(100f, 100f), withBramble, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(4f, sink.Hazards[0].Param1);
            Assert.Equal(vzNow, sink.Hazards[0].StartSec, precision: 3);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 131_000L, ref frameIdx, new Vector2(100f, 100f), idle, []);
            Assert.Equal(0, sink.Hazards.Length);

            // Raidwide warning casts sync both cast ID and instant resolve ID into KnownRaidwideActionIds.
            Step(module, tracker, sink, 186_020L, ref frameIdx, new Vector2(100f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDelugeOfDarkness, 186_020L, 3, 4UL),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGroundRazingBeam, 186_020L, 3, 5UL)
            ]);
            var knownRaidwides = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidDelugeOfDarkness, knownRaidwides);
            Assert.Contains(AidDelugeOfDarknessResolve, knownRaidwides);
            Assert.Contains(AidGroundRazingBeam, knownRaidwides);
            Assert.Contains(AidGroundRazingBeamResolve, knownRaidwides);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

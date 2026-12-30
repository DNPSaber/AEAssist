using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Verse: Iconoclasm Normal (e07theidolofdarkness, Territory 904).
/// Covers three-bucket ownership (incl. Mitigation 19531u and portal tether 113u, excl. leaked E7S 19602u and Omen=1 19533u/19541u),
/// Attack Maneuver donut duration (11.0s), ColorBeam polarity filtering (2238/2239), Unshadowed Stake helper-entity EventCast clear (37u/19537u/19507u),
/// Forced Teleport (2240-2243, 15y), Stack (19540u/HM 62), and Spread (20093u/HM 101).
/// </summary>
public sealed class E07TheIdolOfDarknessMechanicsTests
{
    private const uint TerritoryE7N = 904u;
    private const uint OidBoss = 0x2D2Du;
    private const uint OidLightBird = 0x2D2Eu;
    private const uint OidDarkBird = 0x2E0Au;
    private const uint OidAddLeft = 0x2D30u;
    private const uint OidAddRight = 0x2D31u;

    private const uint AidSilverTorrentFast = 19490u;
    private const uint AidDarkTorrentFast = 19491u;
    private const uint AidUnshadowedStakeResolve = 19507u;
    private const uint AidSilverTorrentLong = 19516u;
    private const uint AidDarkTorrentLong = 19517u;
    private const uint AidSilverTorrentPortal = 19518u;
    private const uint AidSilverTorrentInstant = 19520u;
    private const uint AidDarkTorrentPortal = 19521u;
    private const uint AidDarkTorrentInstant = 19523u;
    private const uint AidExplosion = 19531u;
    private const uint AidAttackManeuverDonut = 19532u;
    private const uint AidAttackManeuverCircleOmen = 19533u; // Left unowned for AutoHazardSensor
    private const uint AidUnshadowedStakeCast = 19537u;
    private const uint AidEmptyWave = 19538u;
    private const uint AidEmptyFloodBossShell = 19539u;
    private const uint AidWhiteLightHammer = 19540u;
    private const uint AidDarksBladeOmen = 19541u;          // Left unowned for AutoHazardSensor
    private const uint AidLeakedE7SArrow = 19602u;           // Must NOT be owned (0/3 E7N pulls)
    private const uint AidEmptyFloodResolve = 20052u;
    private const uint AidEmptyFloodShellAlt = 20054u;
    private const uint AidSilverTorrentHalf = 20067u;
    private const uint AidWhiteLightArrowShell = 20092u;
    private const uint AidWhiteLightArrow = 20093u;

    private const uint IconStack = 62u;
    private const uint IconSpread = 101u;
    private const uint TetherUnshadowedStake = 37u;
    private const uint TetherPortalLink = 113u;

    private const uint StatusAstralLight = 2238u;
    private const uint StatusUmbralDark = 2239u;
    private const uint StatusForwardWithThee = 2240u;
    private const uint StatusBackWithThee = 2241u;
    private const uint StatusLeftWithThee = 2242u;
    private const uint StatusRightWithThee = 2243u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000199UL; // Dynamic anonymous helper
    private const ulong LightBirdA = 0x40000201UL;
    private const ulong DarkBirdA = 0x40000202UL;
    private const ulong AddLeftEntityId = 0x40000301UL;
    private const ulong AddRightEntityId = 0x40000302UL;
    private const ulong PortalEntityId = 0x40000401UL;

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

    private static EncounterScriptLoadResult LoadE7NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e7n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e07theidolofdarkness", "scripts", "E07theidolofdarknessEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e07theidolofdarkness script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, JobId job = JobId.Dragoon, JobRole role = JobRole.MeleeDps) => new(
        ObjectId: LocalPlayerId,
        JobId: job,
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
        Role = role
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        float hitboxRadius = 2f,
        float facingRad = 0f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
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
        StatusSnapshot[]? statuses = null,
        PartyMemberSnapshot[]? party = null,
        JobId playerJob = JobId.Dragoon,
        JobRole playerRole = JobRole.MeleeDps)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE7N, frameIdx++),
            Player = MakePlayer(playerXZ, playerJob, playerRole),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, playerJob, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = playerRole,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, TankAllyId, JobId.Warrior, 80, 180_000u, 180_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(110f, 0f, 85f)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    private static bool Contains(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    [Fact]
    public void RegisterOwnedIds_CoversThreeBucketsExcludesE7SAndLeavesOmenActionsToSensor()
    {
        using var loaded = LoadE7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 70f), hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            // Arena verified from planmap.lgb LVD_gimmick_02 (19.9x19.9) and FFLogs envelope.
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            // Owned actions: beam set, TB, Mitigation 19531u (manual), donut 19532u, raidwides, stack/spread, shells.
            Assert.True(Contains(sink.EngineOwnedActionIds, AidSilverTorrentFast));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidDarkTorrentFast));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidSilverTorrentLong));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidDarkTorrentLong));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidSilverTorrentPortal));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidDarkTorrentPortal));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidSilverTorrentHalf));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidSilverTorrentInstant));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidDarkTorrentInstant));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidUnshadowedStakeResolve));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidUnshadowedStakeCast));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidExplosion));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidAttackManeuverDonut));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidEmptyWave));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidEmptyFloodBossShell));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidEmptyFloodResolve));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidEmptyFloodShellAlt));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidWhiteLightHammer));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidWhiteLightArrowShell));
            Assert.True(Contains(sink.EngineOwnedActionIds, AidWhiteLightArrow));

            // Owned headmarkers & tethers.
            Assert.True(Contains(sink.EngineOwnedHeadmarkerIds, IconStack));
            Assert.True(Contains(sink.EngineOwnedHeadmarkerIds, IconSpread));
            Assert.True(Contains(sink.EngineOwnedTetherIds, TetherUnshadowedStake));
            Assert.True(Contains(sink.EngineOwnedTetherIds, TetherPortalLink));

            // Leaked E7S action must be absent.
            Assert.False(Contains(sink.EngineOwnedActionIds, AidLeakedE7SArrow));

            // Clean Omen=1 actions must stay unowned for AutoHazardSensor.
            Assert.False(Contains(sink.EngineOwnedActionIds, AidAttackManeuverCircleOmen));
            Assert.False(Contains(sink.EngineOwnedActionIds, AidDarksBladeOmen));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AttackManeuverDonut_UsesExact11SecDurationAndDelayedSnapshot()
    {
        using var loaded = LoadE7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(AddLeftEntityId, OidAddLeft, new Vector3(85f, 0f, 95f), isCasting: true, castActionId: AidAttackManeuverDonut, castRemainingMs: 11_000L, castTotalMs: 11_000L, castLocation: new Vector3(85f, 0f, 95f)),
                MakeNpc(AddRightEntityId, OidAddRight, new Vector3(115f, 0f, 95f))
            };

            var nowSec = Step(
                module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, AddLeftEntityId, AidAttackManeuverDonut, 10_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            var hz = sink.Hazards[0];
            Assert.Equal(HazardKind.Donut, hz.Kind);
            Assert.Equal(20f, hz.Param1); // outer
            Assert.Equal(8f, hz.Param2);  // inner
            Assert.Equal(AidAttackManeuverDonut, sink.HazardMeta[0].ActionId);
            Assert.InRange(hz.EndSec - nowSec, 10.8f, 11.2f);
            Assert.True(hz.StartSec >= hz.EndSec - 0.4f);

            // Clears cleanly on CastFinished.
            var idle = new EntitySnapshot[]
            {
                MakeNpc(AddLeftEntityId, OidAddLeft, new Vector3(85f, 0f, 95f)),
                MakeNpc(AddRightEntityId, OidAddRight, new Vector3(115f, 0f, 95f))
            };
            Step(
                module, tracker, sink, 21_000L, ref frameIdx, new Vector2(100f, 100f), idle,
                [new CombatEvent(CombatEventKind.CastFinished, AddLeftEntityId, AidAttackManeuverDonut, 21_000L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ColorBeams_RespectAstralUmbralPolarityAndClearOnCastFinished()
    {
        using var loaded = LoadE7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Both Light (19516) and Dark (19517) cast simultaneously from Z=75 facing South (+Z -> facingRad=0).
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 70f), hitboxRadius: 6f),
                MakeNpc(LightBirdA, OidLightBird, new Vector3(95f, 0f, 75f), isTargetable: false, isCasting: true, castActionId: AidSilverTorrentLong, castRemainingMs: 7_000L, castTotalMs: 7_000L),
                MakeNpc(DarkBirdA, OidDarkBird, new Vector3(85f, 0f, 75f), isTargetable: false, isCasting: true, castActionId: AidDarkTorrentLong, castRemainingMs: 7_000L, castTotalMs: 7_000L)
            };

            // No polarity debuff -> both beams emit as hazards.
            var nowSec = Step(
                module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, LightBirdA, AidSilverTorrentLong, 10_000L, 3, 1UL),
                    new CombatEvent(CombatEventKind.CastStarted, DarkBirdA, AidDarkTorrentLong, 10_000L, 3, 2UL)
                ]);
            Assert.Equal(2, sink.Hazards.Length);
            Assert.InRange(sink.Hazards[0].EndSec - nowSec, 6.8f, 7.2f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // Astral Light (2238) -> only Light beam (19516) emits; Dark beam (19517) is safe to soak.
            Step(
                module, tracker, sink, 10_500L, ref frameIdx, new Vector2(100f, 100f), entities, [],
                statuses: [new StatusSnapshot(LocalPlayerId, StatusAstralLight, BossEntityId, 30_000L, 0)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidSilverTorrentLong, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(50f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].Param2);

            // Umbral Dark (2239) -> only Dark beam (19517) emits; Light beam (19516) is safe to soak.
            Step(
                module, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 100f), entities, [],
                statuses: [new StatusSnapshot(LocalPlayerId, StatusUmbralDark, BossEntityId, 30_000L, 0)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidDarkTorrentLong, sink.HazardMeta[0].ActionId);

            // Half-length beam (20067, 25y) + CastFinished cleanup.
            var portalEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 70f), hitboxRadius: 6f),
                MakeNpc(LightBirdA, OidLightBird, new Vector3(95f, 0f, 75f), isTargetable: false, isCasting: true, castActionId: AidSilverTorrentHalf, castRemainingMs: 7_000L, castTotalMs: 7_000L)
            };
            Step(
                module, tracker, sink, 17_000L, ref frameIdx, new Vector2(100f, 100f), portalEntities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, LightBirdA, AidSilverTorrentLong, 17_000L, 3, 3UL),
                    new CombatEvent(CombatEventKind.CastFinished, DarkBirdA, AidDarkTorrentLong, 17_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, LightBirdA, AidSilverTorrentHalf, 17_000L, 3, 5UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidSilverTorrentHalf, sink.HazardMeta[0].ActionId);
            Assert.Equal(25f, sink.Hazards[0].Param1);

            Step(
                module, tracker, sink, 24_000L, ref frameIdx, new Vector2(100f, 100f),
                [MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 70f), hitboxRadius: 6f)],
                [new CombatEvent(CombatEventKind.CastFinished, LightBirdA, AidSilverTorrentHalf, 24_000L, 3, 6UL)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void UnshadowedStake_EmitsDynamicRectAndClearsOnAnonymousHelperEventCast()
    {
        using var loaded = LoadE7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 70f), hitboxRadius: 6f),
                MakeNpc(HelperEntityId, 0u, new Vector3(100f, 0f, 70f), category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false)
            };

            // Tether 37u from Boss to TankAllyId + boss cast shell 19537u (5.0s).
            var nowSec = Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherUnshadowedStake, 20_000L, 5, 1UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidUnshadowedStakeCast, 20_050L, 3, 2UL)
                ]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(100f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].Param2);
            Assert.Equal(AidUnshadowedStakeResolve, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - nowSec, 4.7f, 5.2f);
            Assert.True(sink.LiveTankBusterTargetIds.Length >= 1);

            // Resolve ActionEffect(19507u) arrives from dynamic anonymous HelperEntityId (NOT BossEntityId!).
            Step(
                module, tracker, sink, 25_140L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidUnshadowedStakeResolve, 25_140L, 3, 3UL, TargetObjectId: TankAllyId)]);

            Assert.Equal(0, sink.Hazards.Length);

            // Portal link tether 113u does not spawn any spurious hazard.
            Step(
                module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Tether, PortalEntityId, TetherPortalLink, 30_000L, 5, 4UL, TargetObjectId: BossEntityId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StackSpreadAndForcedTeleport_EmitExpectedGeometryAndClearCleanly()
    {
        using var loaded = LoadE7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 70f), hitboxRadius: 6f),
                MakeNpc(HelperEntityId, 0u, new Vector3(100f, 0f, 70f), category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false)
            };

            // Stack 19540u (HM 62, 6y -> StackWithCast goal radius 6 * 0.8 = 4.8f; clears on ActionEffect).
            Step(
                module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconStack, 10_000L, 4, 1UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidWhiteLightHammer, 10_000L, 3, 2UL, TargetObjectId: TankAllyId)
                ]);
            Assert.True(sink.HasGoal);
            Assert.InRange(sink.Goal.MaxRangeYalms, 4.7f, 4.9f);

            Step(
                module, tracker, sink, 15_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidWhiteLightHammer, 15_000L, 3, 3UL, TargetObjectId: TankAllyId)]);
            Assert.False(sink.HasGoal);

            // Spread 20093u (HM 101, 6y + player hitbox 0.5y = 6.5f; clears on CastFinished).
            Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconSpread, 20_000L, 4, 4UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidWhiteLightArrow, 20_000L, 3, 5UL, TargetObjectId: TankAllyId)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6.5f, sink.Hazards[0].Param1);

            Step(
                module, tracker, sink, 28_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidWhiteLightArrow, 28_000L, 3, 6UL, TargetObjectId: TankAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Forced Teleport (2242 Left With Thee -> 15y, stopAtWall=false).
            Step(
                module, tracker, sink, 35_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, StatusLeftWithThee, 35_000L, 6, 7UL, TargetObjectId: LocalPlayerId)],
                statuses: [new StatusSnapshot(LocalPlayerId, StatusLeftWithThee, BossEntityId, 10_000L, 0)]);
            Assert.Equal(1, sink.ForcedMarches.Length);
            Assert.Equal(15f, sink.ForcedMarches[0].DistanceYalms);
            Assert.False(sink.ForcedMarches[0].StopAtWall);

            Step(
                module, tracker, sink, 45_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, StatusLeftWithThee, 45_000L, 6, 8UL, TargetObjectId: LocalPlayerId)]);
            Assert.Equal(0, sink.ForcedMarches.Length);

            // ResetRun clears everything cleanly.
            Step(
                module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, StatusBackWithThee, 50_000L, 6, 9UL, TargetObjectId: LocalPlayerId)],
                statuses: [new StatusSnapshot(LocalPlayerId, StatusBackWithThee, BossEntityId, 10_000L, 0)]);
            Assert.Equal(1, sink.ForcedMarches.Length);
            module.ResetRun();
            Step(module, tracker, sink, 50_100L, ref frameIdx, new Vector2(100f, 100f), entities, []);
            Assert.Equal(0, sink.ForcedMarches.Length);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

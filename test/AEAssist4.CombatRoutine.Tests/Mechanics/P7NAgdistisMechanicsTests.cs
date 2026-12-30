using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Abyssos: The Seventh Circle Normal (p7nagdistis, Territory 1085).
/// Covers three-bucket ownership, headmarkers (311/364), Blades of Attis exaflare (30725/30726),
/// Immortal's Obol (30710) P1->3-island arena transition, and reset hygiene.
/// </summary>
public sealed class P7NAgdistisMechanicsTests
{
    private const uint TerritoryP7N = 1085u;
    private const uint BossDataId = 0x3A28u; // 14888 Agdistis (Normal)
    private const uint HelperDataId = 14889u;

    private const uint AidImmortalsObol = 30710u;
    private const uint AidGlareShort = 30712u;
    private const uint AidGlareLong = 31226u;
    private const uint AidSlamKb = 30717u;
    private const uint AidBladesFirst = 30725u;
    private const uint AidBladesRest = 30726u;
    private const uint AidHolySpread = 30728u;
    private const uint AidAeroTb = 30730u;
    private const uint AidLightOfLife = 30731u;

    private const uint IconHolySpread = 311u;
    private const uint IconAeroTb = 364u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;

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

    private static EncounterScriptLoadResult LoadP7NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p7n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p7nagdistis", "scripts", "P7nagdistisEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p7nagdistis script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Paladin,
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 150_000u,
        MaxHp: 150_000u,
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
        Role = JobRole.Tank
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
        float facingRad = 0f) => new(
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
            Header = new CombatFrameHeader(nowMs, TerritoryP7N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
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
    public void RegisterOwnedIds_CoversActionsAndHeadmarkersAndP1Bounds()
    {
        using var loaded = LoadP7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 10f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            Assert.Contains(AidImmortalsObol, ownedActions);
            Assert.Contains(AidGlareShort, ownedActions);
            Assert.Contains(AidGlareLong, ownedActions);
            Assert.Contains(AidSlamKb, ownedActions);
            Assert.Contains(AidBladesFirst, ownedActions);
            Assert.Contains(AidBladesRest, ownedActions);
            Assert.Contains(AidHolySpread, ownedActions);
            Assert.Contains(AidAeroTb, ownedActions);
            Assert.Contains(AidLightOfLife, ownedActions);

            Assert.Contains(IconHolySpread, ownedIcons);
            Assert.Contains(IconAeroTb, ownedIcons);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static CombatEvent MakeMapEffect(long nowMs, uint index, uint state, uint seq) =>
        new(CombatEventKind.MapEffect, 0UL, state, nowMs, 1, seq, AuxiliaryValue: index);

    [Fact]
    public void MapEffectLifecycle_UnionDuringObol_DynamicBridges_AndRestoresToP1Circle()
    {
        using var loaded = LoadP7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1u;

            var arenaCenter = new Vector2(100f, 100f);
            var outerSouthEdge = new Vector2(100f, 123f);
            var islandNW = new Vector2(85.71058f, 91.75f);
            var islandS = new Vector2(100f, 116.5f);
            var islandNE = new Vector2(114.28942f, 91.75f);
            var bridgeNMid = (islandNW + islandNE) * 0.5f;
            var bridgeWMid = (islandNW + islandS) * 0.5f;
            var bridgeEMid = (islandNE + islandS) * 0.5f;

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 10f)
            };

            // 76.9s: MapEffect(0, 0x00020001) -> TransitionUnion (P1 circle + 3 outer islands, no discrete islands yet).
            Step(module, tracker, sink, 76_900L, ref frameIdx, arenaCenter, entities,
                [MakeMapEffect(76_900L, 0u, 0x00020001u, seq++)]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsPlayer(arenaCenter));
            Assert.True(sink.ArenaBounds.ContainsPlayer(outerSouthEdge));
            Assert.Equal(0, sink.PlatformIslands.Length);
            Assert.Equal(0, sink.Affordances.Length);

            // 72.8s-equivalent: Bough of Attis (30717) must emit a Rect hazard only, with NO 60y knockback.
            EntitySnapshot[] slamEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 10f),
                MakeNpc(HelperId, HelperDataId, new Vector3(100f, 0f, 80f), isCasting: true, castActionId: AidSlamKb, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: new Vector3(100f, 0f, 80f))
            };
            Step(module, tracker, sink, 77_200L, ref frameIdx, outerSouthEdge, slamEntities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidSlamKb, 77_200L, 3, seq++)]);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Contains(sink.Hazards.ToArray(), static h => h.Kind == HazardKind.Rect);
            Step(module, tracker, sink, 82_300L, ref frameIdx, outerSouthEdge, entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidSlamKb, 82_300L, 3, seq++)]);

            // 83.73s: MapEffect(0, 0x00200010) -> SplitIslands with 0 bridges (3 islands, 0 affordances).
            Step(module, tracker, sink, 83_730L, ref frameIdx, islandS, entities,
                [MakeMapEffect(83_730L, 0u, 0x00200010u, seq++)]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sink.ArenaBounds.Kind);
            Assert.False(sink.ArenaBounds.ContainsPlayer(arenaCenter));
            Assert.True(sink.ArenaBounds.ContainsPlayer(islandNW));
            Assert.True(sink.ArenaBounds.ContainsPlayer(islandS));
            Assert.True(sink.ArenaBounds.ContainsPlayer(islandNE));
            Assert.False(sink.ArenaBounds.ContainsPlayer(bridgeNMid));
            Assert.Equal(3, sink.PlatformIslands.Length);
            Assert.Equal(0, sink.Affordances.Length);

            // 89.54s: All 3 bridges raised (index 1, 2, 3 state 0x00020001) -> 6 bidirectional affordances.
            Step(module, tracker, sink, 89_540L, ref frameIdx, islandS, entities,
            [
                MakeMapEffect(89_540L, 1u, 0x00020001u, seq++),
                MakeMapEffect(89_540L, 2u, 0x00020001u, seq++),
                MakeMapEffect(89_540L, 3u, 0x00020001u, seq++)
            ]);
            Assert.True(sink.ArenaBounds.ContainsPlayer(bridgeNMid));
            Assert.True(sink.ArenaBounds.ContainsPlayer(bridgeWMid));
            Assert.True(sink.ArenaBounds.ContainsPlayer(bridgeEMid));
            Assert.False(sink.ArenaBounds.ContainsPlayer(arenaCenter));
            Assert.Equal(3, sink.PlatformIslands.Length);
            Assert.Equal(6, sink.Affordances.Length);

            // 209.15s: MapEffect(0, 0x02000100) -> central platform rising transition union (center walkable again).
            Step(module, tracker, sink, 209_150L, ref frameIdx, islandS, entities,
                [MakeMapEffect(209_150L, 0u, 0x02000100u, seq++)]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsPlayer(arenaCenter));
            Assert.True(sink.ArenaBounds.ContainsPlayer(outerSouthEdge));
            Assert.Equal(0, sink.PlatformIslands.Length);
            Assert.Equal(0, sink.Affordances.Length);

            // 213.69s: MapEffect(0, 0x08000004) + bridges retracted (0x00080004) -> restored P1 20y circle.
            Step(module, tracker, sink, 213_690L, ref frameIdx, arenaCenter, entities,
            [
                MakeMapEffect(213_690L, 0u, 0x08000004u, seq++),
                MakeMapEffect(213_690L, 1u, 0x00080004u, seq++),
                MakeMapEffect(213_690L, 2u, 0x00080004u, seq++),
                MakeMapEffect(213_690L, 3u, 0x00080004u, seq++)
            ]);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsPlayer(arenaCenter));
            Assert.True(sink.ArenaBounds.ContainsPlayer(new Vector2(102f, 83f)));
            Assert.Equal(0, sink.PlatformIslands.Length);
            Assert.Equal(0, sink.Affordances.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ImmortalsObol_TransitionsToThreeIslandArenaAndResetsToCircle()
    {
        using var loaded = LoadP7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 10f)
            };

            Step(module, tracker, sink, 83_800L, ref frameIdx, new Vector2(100f, 116f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidImmortalsObol, 83_800L, 3, 1UL)]);

            // South island center (100, 116.5) must be walkable; empty center (100, 100) must be outside split islands.
            Assert.True(sink.ArenaBounds.ContainsPlayer(new Vector2(100f, 116.5f)));
            Assert.False(sink.ArenaBounds.ContainsPlayer(new Vector2(100f, 100f)));

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 85_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BladesOfAttisExaflare_EmitsHazardAndClearsAfterReset()
    {
        using var loaded = LoadP7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var startPos = new Vector3(95f, 0f, 90f);
            EntitySnapshot[] casting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 10f),
                MakeNpc(HelperId, HelperDataId, startPos, isCasting: true, castActionId: AidBladesFirst, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: startPos)
            };
            Step(module, tracker, sink, 162_300L, ref frameIdx, new Vector2(105f, 100f), casting,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBladesFirst, 162_300L, 3, 1UL)]);

            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(7f, sink.Hazards[0].Param1);
            Assert.Equal(AidBladesFirst, sink.HazardMeta[0].ActionId);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 163_000L, ref frameIdx, new Vector2(105f, 100f), casting, []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers_HolySpreadAndAeroTankbuster_SuppressDuplicatesAndEmitCleanly()
    {
        using var loaded = LoadP7NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(108f, 100f);

            EntitySnapshot[] entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 10f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            };
            PartyMemberSnapshot[] party2 = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new(1, AllyId, JobId.Bard, 90, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            };

            // Hemitheos's Aero III (30730 + Icon 364) on local tank: live TB registered, no self-dodge circle.
            Step(module, tracker, sink, 115_100L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, IconAeroTb, 115_100L, 4, 1UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAeroTb, 115_110L, 3, 2UL, TargetObjectId: LocalPlayerId)
            ], party: party2);
            Assert.Contains(LocalPlayerId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);

            // Hemitheos's Holy (30728 + Icon 311) on ally: single circle (6f + 0.5f hitbox = 6.5f) attributed to 30728.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 31_700L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconHolySpread, 31_700L, 4, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidHolySpread, 31_710L, 3, 4UL, TargetObjectId: AllyId)
            ], party: party2);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidHolySpread, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 37_700L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidHolySpread, 37_700L, 3, 5UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

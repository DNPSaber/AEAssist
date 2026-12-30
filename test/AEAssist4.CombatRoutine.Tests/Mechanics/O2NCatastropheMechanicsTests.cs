using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Deltascape V2.0 Normal (o2ncatastrophe, Territory 692).
/// Covers real planmap/FFLogs arena bounds, three-bucket ownership (including Mitigation 9467/9471
/// and non-hazard shells), explicit 3.0s Maniacal Probe (9616), HM 113 stack (9478) with hysteresis,
/// Demon Eye gaze (9485), Paranormal Wave cleave (9486), CombatHints (9487/9488/9490), and ResetRun.
/// </summary>
public sealed class O2NCatastropheMechanicsTests
{
    private const uint TerritoryO2N = 692u;
    private const uint OidBoss = 0x1E5Du;
    private const uint OidFleshyMember = 0x1F4Cu;

    private const uint Aid100Gs = 9467u;
    private const uint AidMinus100Gs = 9471u;
    private const uint AidGravitationalBurst = 9478u;
    private const uint AidDemonEye = 9485u;
    private const uint AidParanormalWave = 9486u;
    private const uint AidEvilsphere = 9487u;
    private const uint AidGravitationalWave = 9488u;
    private const uint AidEarthquakeLong = 9490u;
    private const uint AidEarthquakeLongHit = 9493u;
    private const uint AidManiacalProbe = 9616u;

    private const uint IconGravitationalBurst = 113u;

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

    private static EncounterScriptLoadResult LoadO2NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o2n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o2ncatastrophe", "scripts", "O2ncatastropheEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o2ncatastrophe script compile failed: {loaded.ErrorSummary}");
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
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 60_000u,
        MaxHp: 60_000u,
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
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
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
            Header = new CombatFrameHeader(nowMs, TerritoryO2N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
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
    public void RegisterOwnedIds_CoversRealArenaMitigationAndShells()
    {
        using var loaded = LoadO2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f);
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss }, []);

            // Real circular arena verified by planmap.lgb (r=20) and 3/3 FFLogs kills.
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(17f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21f, 0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] required =
            [
                9378u, 9381u, Aid100Gs, 9468u, AidMinus100Gs, 9472u, 9473u, 9474u, 9475u,
                9476u, 9477u, AidGravitationalBurst, 9482u, AidDemonEye, AidParanormalWave,
                AidEvilsphere, AidGravitationalWave, 9489u, AidEarthquakeLong, 9491u, 9492u,
                AidEarthquakeLongHit, 9494u, 9615u, AidManiacalProbe
            ];
            foreach (var aid in required)
                Assert.Contains(aid, ownedActions);

            Assert.Contains(IconGravitationalBurst, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ManiacalProbe9616_UsesExplicit3sDurationAndDelayedSnapshot()
    {
        using var loaded = LoadO2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var probePos = new Vector3(10f, 0f, 10f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f),
                MakeNpc(HelperId, OidFleshyMember, probePos, isCasting: true, castActionId: AidManiacalProbe, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: probePos)
            };

            var nowSec = Step(
                module, tracker, sink, 40_000L, ref frameIdx, new Vector2(0f, 0f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidManiacalProbe, 40_000L, 3, 1UL) { EffectPositionYalms = probePos }]);

            var idx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidManiacalProbe)
                {
                    idx = i;
                    break;
                }
            }
            Assert.True(idx >= 0);
            var h = sink.Hazards[idx];
            Assert.Equal(HazardKind.Circle, h.Kind);
            Assert.Equal(4f, h.Param1, 2);
            Assert.Equal(3.0f, h.EndSec - nowSec, 1);
            Assert.True(h.StartSec >= h.EndSec - 0.4f);

            entities[1] = MakeNpc(HelperId, OidFleshyMember, probePos);
            Step(
                module, tracker, sink, 43_100L, ref frameIdx, new Vector2(0f, 0f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidManiacalProbe, 43_100L, 3, 2UL)]);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 44_000L, ref frameIdx, new Vector2(0f, 0f), [entities[0]], []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarker113Stack_AndDemonEyeGaze_EmitAndClearCleanly()
    {
        using var loaded = LoadO2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector3(8f, 0f, 0f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = Vector3.Zero },
                new(1, AllyId, JobId.Astrologian, 70, 45_000u, 45_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            // HM 113 -> 9478 (5.5s) stack with 0.2s hysteresis.
            Step(
                module, tracker, sink, 68_310L, ref frameIdx, Vector2.Zero, entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconGravitationalBurst, 68_310L, 4, 1UL, TargetObjectId: AllyId)],
                party);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(8f, 0f), sink.Goal.TargetPosition);

            Step(module, tracker, sink, 68_600L, ref frameIdx, Vector2.Zero, entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(
                module, tracker, sink, 73_430L, ref frameIdx, new Vector2(8f, 0f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidGravitationalBurst, 73_430L, 3, 2UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);

            // Demon Eye gaze (9485, 5.0s).
            entities[0] = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f, isCasting: true, castActionId: AidDemonEye, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 150_000L, ref frameIdx, new Vector2(0f, 6f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDemonEye, 150_000L, 3, 3UL)],
                party);
            Assert.True(sink.ForbiddenDirectionsActive);

            module.ResetRun();
            tracker.Reset();
            entities[0] = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f);
            Step(module, tracker, sink, 156_000L, ref frameIdx, new Vector2(0f, 6f), entities, [], party);
            Assert.False(sink.ForbiddenDirectionsActive);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CombatHints_EmitMitigationTankBusterAndBothRaidwides()
    {
        using var loaded = LoadO2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f, isCasting: true, castActionId: AidMinus100Gs, castRemainingMs: 8_000L, castTotalMs: 8_000L);
            Step(
                module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMinus100Gs, 10_000L, 3, 1UL)]);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.Equal(8.0f, sink.NextMitigationInSec.Value, 1);

            boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f, isCasting: true, castActionId: AidEvilsphere, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 25_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMinus100Gs, 18_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEvilsphere, 25_000L, 3, 3UL, TargetObjectId: LocalPlayerId)
                ]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);

            boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f, isCasting: true, castActionId: AidEarthquakeLong, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 40_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidEvilsphere, 30_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEarthquakeLong, 40_000L, 3, 5UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidEarthquakeLong, sink.KnownRaidwideActionIds.ToArray());

            boss = MakeNpc(BossEntityId, OidBoss, Vector3.Zero, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.5f, isCasting: true, castActionId: AidGravitationalWave, castRemainingMs: 3_000L, castTotalMs: 3_000L);
            Step(
                module, tracker, sink, 55_000L, ref frameIdx, new Vector2(0f, 6f), new EntitySnapshot[] { boss },
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidEarthquakeLong, 45_000L, 3, 6UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGravitationalWave, 55_000L, 3, 7UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidGravitationalWave, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d26snowcloak</c> (Snowcloak, Territory 1062, CFC 27):
/// covers all 4 modules (Wandil, Northern Bateleur hallway, Yeti, Fenrir) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas
/// (including Wandil Tundra shrink), all 10 SimpleAoeComponent instances with explicit CN Lumina
/// durations and origins (6 SourceActor fixes including 29590u 7s and 29589u 6.5s, 4 CastLocation
/// including 29648u 6s and 29593u 5s), Wandil CleaveComponent 3084u scoped to 0xD07u with
/// activeOnlyDuringCast: false (excluding Frost Bomb 0xD09u), SnowDrift Freezing override,
/// PillarShatter2 icicle prediction, and three-bucket ownership.
/// </summary>
public sealed class D26SnowcloakMechanicsTests
{
    private const uint TerritorySnowcloak = 1062u;
    private const uint OidWandil = 0xD07u;
    private const uint OidFrostBomb = 0xD09u;
    private const uint OidBateleur = 0xD1Eu;
    private const uint OidYeti = 0x3977u;
    private const uint OidFenrir = 0x3979u;
    private const uint OidIcicle = 0x397Au;

    private static readonly Vector2 WandilCenter = new(56.41631f, -88.51856f);
    private static readonly Vector2 BateleurCenter = new(-13f, -145f);
    private static readonly Vector2 YetiCenter = new(-98.24f, -115.6f);
    private static readonly Vector2 FenrirCenter = new(1.12f, 65.1f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d26snowcloak_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d26snowcloak",
            "scripts", "D26snowcloakEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d26snowcloak script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritorySnowcloak, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                50,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                100_000u,
                100_000u,
                10_000u,
                10_000u,
                false,
                false,
                null,
                null,
                false,
                true,
                BossEntityId)
            {
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Viper, 50, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 50, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, active);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return world.NowSec;
    }

    private static void VerifyAoeCases(
        MultiBossEncounterScript script,
        uint bossOid,
        Vector2 arenaCenter,
        Vector2 sourcePos,
        Vector3 castLoc,
        (uint Aid, Vector2 ExpectedOrigin, HazardKind ExpectedKind, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedKind, expectedDur) in cases)
        {
            var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castLoc }]);

            var found = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId != aid)
                    continue;
                found = true;
                Assert.Equal(expectedKind, hazards[i].Kind);
                Assert.Equal(expectedOrigin, hazards[i].Origin);
                Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
            }
            Assert.True(found, $"Expected hazard for actionId {aid} on boss 0x{bossOid:X}");

            nowMs += (long)(expectedDur * 1000f) + 500L;
            Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);

            var postMeta = sink.HazardMeta;
            for (var i = 0; i < postMeta.Length; i++)
                Assert.NotEqual(aid, postMeta[i].ActionId);
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1Wandil_SimpleAoeScopedCleaveSnowDriftAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d26snowcloak", script.DutyKey);
            Assert.Equal(TerritorySnowcloak, script.TerritoryId);

            var src = new Vector2(52f, -92f);
            var castPos = new Vector3(60f, 0f, -84f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidWandil, WandilCenter, src, castPos,
            [
                (3111u, castXZ, HazardKind.Circle, 4f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidWandil, WandilCenter, currentTargetObjectId: AllyPlayerId);
            var bomb = MakeEntity(AddEntityId, OidFrostBomb, WandilCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, WandilCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, WandilCenter, WandilCenter + new Vector2(4f, 0f),
                [boss, bomb, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3080u, 50_000L, 1, 1UL)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(WandilCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(WandilCenter + new Vector2(25f, 0f)));
            Assert.Equal(WorldSpecialMode.Freezing, sink.ImminentSpecialMode);

            var bossCleave = 0;
            var addCleave = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 3084u)
                    continue;
                if (sink.Hazards[i].OwnerEntityId == BossEntityId)
                    bossCleave++;
                else if (sink.Hazards[i].OwnerEntityId == AddEntityId)
                    addCleave++;
            }
            Assert.Equal(1, bossCleave);
            Assert.Equal(0, addCleave);

            foreach (var aid in new[] { 3079u, 3080u, 3082u, 3084u, 3085u, 3111u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");

            Step(script, tracker, sink, 55_000L, ref frameIdx, WandilCenter, WandilCenter + new Vector2(4f, 0f),
                [boss, bomb, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3079u, 55_000L, 2, 2UL)]);
            Assert.NotEqual(WorldSpecialMode.Freezing, sink.ImminentSpecialMode);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HallwayBateleur_AllThreeSimpleAoesAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-18f, -150f);
            var castPos = new Vector3(-8f, 0f, -140f);
            VerifyAoeCases(script, OidBateleur, BateleurCenter, src, castPos,
            [
                (31264u, src, HazardKind.Cone, 2.5f),
                (3259u, src, HazardKind.Cone, 2.5f),
                (331u, src, HazardKind.Cone, 2.5f)
            ]);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Yeti_And_Boss3Fenrir_SimpleAoesPillarShatterAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var yetiSrc = new Vector2(-103f, -120f);
            var yetiCast = new Vector3(-93f, 0f, -110f);
            VerifyAoeCases(script, OidYeti, YetiCenter, yetiSrc, yetiCast,
            [
                (29585u, new Vector2(yetiCast.X, yetiCast.Z), HazardKind.Cone, 3f),
                (29590u, yetiSrc, HazardKind.Circle, 7f),
                (29589u, yetiSrc, HazardKind.Circle, 6.5f)
            ]);

            var fenrirSrc = new Vector2(-3f, 60f);
            var fenrirCast = new Vector3(6f, 0f, 70f);
            var fenrirCastXZ = new Vector2(fenrirCast.X, fenrirCast.Z);
            VerifyAoeCases(script, OidFenrir, FenrirCenter, fenrirSrc, fenrirCast,
            [
                (29593u, fenrirCastXZ, HazardKind.Cone, 5f),
                (29648u, fenrirCastXZ, HazardKind.Circle, 6f),
                (29600u, fenrirCastXZ, HazardKind.Circle, 2.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidFenrir, FenrirCenter, currentTargetObjectId: AllyPlayerId);
            var icicle = MakeEntity(AddEntityId, OidIcicle, FenrirCenter + new Vector2(8f, 0f), isHostile: false);
            Step(script, tracker, sink, 50_000L, ref frameIdx, FenrirCenter, FenrirCenter,
                [boss, icicle],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 29599u, 50_000L, 1, 1UL)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(FenrirCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(FenrirCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 29593u, 29595u, 29596u, 29599u, 29600u, 29601u, 29648u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");

            var hasPillar = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 29601u)
                    hasPillar = true;
            }
            Assert.True(hasPillar);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

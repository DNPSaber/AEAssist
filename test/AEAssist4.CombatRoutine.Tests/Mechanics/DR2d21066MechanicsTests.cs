using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_r2d2_1066</c> (The Vault, Territory 1066, CFC 34):
/// covers all 3 bosses (Ser Adelphel, Ser Grinnaux, Ser Charibert) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 9 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor/CastLocation origins,
/// all 3 instant CleaveComponent instances (4125u, 4133u, 2188u) scoped to their boss OIDs with
/// activeOnlyDuringCast: false, CastFinished cleanup, and three-bucket ownership.
/// </summary>
public sealed class DR2d21066MechanicsTests
{
    private const uint TerritoryVault = 1066u;
    private const uint OidAdelphel = 0x1051u;
    private const uint OidGrinnaux = 0x1054u;
    private const uint OidCharibert = 0x1056u;
    private const uint OidUnrelatedAdd = 0x9999u;

    private static readonly Vector2 AdelphelCenter = new(0f, -100f);
    private static readonly Vector2 GrinnauxCenter = new(0f, 72f);
    private static readonly Vector2 CharibertCenter = new(0f, 4.1f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d_r2d2_1066_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_r2d2_1066", "scripts", "DR2d21066EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_r2d2_1066 script compile failed: {loaded.ErrorSummary}");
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
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 2.5f,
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
            Header = new CombatFrameHeader(nowMs, TerritoryVault, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                57,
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
                new(0, SelfPlayerId, JobId.Viper, 57, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 57, 140_000u, 140_000u, 10_000u, 10_000u, false)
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
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur, HazardKind ExpectedKind, float ExpectedParam1, float? ExpectedParam2)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur, expectedKind, expectedParam1, expectedParam2) in cases)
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
                Assert.Equal(BossEntityId, hazards[i].OwnerEntityId);
                Assert.Equal(expectedParam1, hazards[i].Param1, precision: 2);
                if (expectedParam2.HasValue)
                    Assert.Equal(expectedParam2.Value, hazards[i].Param2, precision: 2);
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

    private static void VerifyScopedCleaves(
        MultiBossEncounterScript script,
        uint bossOid,
        Vector2 arenaCenter,
        (uint Aid, float Param1, float Param2)[] expectedCleaves)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, arenaCenter, currentTargetObjectId: AllyPlayerId);
        var add = MakeEntity(AddEntityId, OidUnrelatedAdd, arenaCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter + new Vector2(0f, 5f), category: CombatEntityCategory.PartyMember, isHostile: false);

        Step(script, tracker, sink, 20_000L, ref frameIdx, arenaCenter + new Vector2(-4f, 0f), arenaCenter + new Vector2(0f, 5f),
            [boss, add, ally],
            []);

        foreach (var (aid, param1, param2) in expectedCleaves)
        {
            var count = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != aid)
                    continue;
                count++;
                Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                Assert.Equal(param1, sink.Hazards[i].Param1, precision: 2);
                Assert.Equal(param2, sink.Hazards[i].Param2, precision: 2);
                Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
            }
            Assert.Equal(1, count);
        }

        // Unrelated add targeting ally and even casting the cleave action IDs must not emit hazards.
        var trackerAdd = new EncounterWorldTracker();
        var sinkAdd = new EncounterMechanicSink();
        ulong addFrameIdx = 1UL;
        var bossNoTarget = MakeEntity(BossEntityId, bossOid, arenaCenter, currentTargetObjectId: null);
        var castEvents = new CombatEvent[expectedCleaves.Length];
        for (var i = 0; i < expectedCleaves.Length; i++)
            castEvents[i] = new CombatEvent(CombatEventKind.CastStarted, AddEntityId, expectedCleaves[i].Aid, 25_000L, (ushort)(i + 1), (ulong)(i + 1));

        Step(script, trackerAdd, sinkAdd, 25_000L, ref addFrameIdx, arenaCenter + new Vector2(-4f, 0f), arenaCenter + new Vector2(0f, 5f),
            [bossNoTarget, add, ally],
            castEvents);

        foreach (var (aid, _, _) in expectedCleaves)
        {
            for (var i = 0; i < sinkAdd.HazardMeta.Length; i++)
                Assert.NotEqual(aid, sinkAdd.HazardMeta[i].ActionId);
        }
    }

    [Fact]
    public void Boss1Adelphel_SimpleAoeScopedCleaveAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_r2d2_1066", script.DutyKey);
            Assert.Equal(TerritoryVault, script.TerritoryId);

            var src = new Vector2(-5f, -105f);
            var castPos = new Vector3(6f, 0f, -94f);
            VerifyAoeCases(script, OidAdelphel, AdelphelCenter, src, castPos,
            [
                (1099u, new Vector2(castPos.X, castPos.Z), 2.5f, HazardKind.Circle, 5f, null)
            ]);
            VerifyScopedCleaves(script, OidAdelphel, AdelphelCenter, [(4125u, 10.2f, 0.785f)]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidAdelphel, AdelphelCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, AdelphelCenter, AdelphelCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(AdelphelCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(AdelphelCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 1099u, 4125u, 4126u, 4127u, 4130u, 4131u, 4132u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 32u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Grinnaux_SimpleAoesScopedCleavesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-5f, 67f);
            var castPos = new Vector3(6f, 0f, 78f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidGrinnaux, GrinnauxCenter, src, castPos,
            [
                (4134u, src, 3f, HazardKind.Rect, 47.2f, 4f),
                (4139u, castXZ, 3f, HazardKind.DonutSector, 17.5f, 12.5f),
                (4138u, castXZ, 3f, HazardKind.DonutSector, 12.5f, 7.5f),
                (4137u, castXZ, 3f, HazardKind.DonutSector, 7.5f, 2.5f),
                (1135u, castXZ, 2.5f, HazardKind.Rect, 30.5f, 1f)
            ]);
            VerifyScopedCleaves(script, OidGrinnaux, GrinnauxCenter,
            [
                (4133u, 6.5f, 0.785f),
                (2188u, 10.2f, 0.785f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidGrinnaux, GrinnauxCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, GrinnauxCenter, GrinnauxCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(GrinnauxCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(GrinnauxCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 1135u, 2188u, 4133u, 4134u, 4135u, 4137u, 4138u, 4139u, 4140u, 4980u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Charibert_SimpleAoesAndThreeBucketOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-5f, -1f);
            var castPos = new Vector3(7f, 0f, 10f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidCharibert, CharibertCenter, src, castPos,
            [
                (4146u, castXZ, 3f, HazardKind.Circle, 5f, null),
                (4152u, src, 3f, HazardKind.Rect, 40f, 2f),
                (4153u, src, 3f, HazardKind.Rect, 40f, 2f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidCharibert, CharibertCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, CharibertCenter, CharibertCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(CharibertCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(CharibertCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 4146u, 4148u, 4149u, 4151u, 4152u, 4153u, 4154u, 4155u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 9u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

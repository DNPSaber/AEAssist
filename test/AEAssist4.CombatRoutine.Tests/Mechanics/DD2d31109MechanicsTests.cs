using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_d2d3_1109</c> (The Great Gubal Library, Territory 1109, CFC 31):
/// covers all 3 bosses (Demon Tome, Byblos, The Everliving Bibliotaph) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// three-bucket ownership, all 9 SimpleAoeComponent explicit CN Lumina durations and SourceActor origins
/// for ta=false/range=0 casts (including 4818u 8s, 4165u 2.5s, 3528u donut outer=25/inner=12),
/// Byblos BaitAway 4163u (4s) and PageTearCleaveComponent 4159u (enemyOids + invuln 325u suppression),
/// Bibliotaph CleaveComponent 3532u (enemyOids: [0xE84u]), and VoidSparkBaitComponent 23u/3526u.
/// </summary>
public sealed class DD2d31109MechanicsTests
{
    private const uint TerritoryGubalNormal = 1109u;
    private const uint OidDemonTome = 0xE82u;
    private const uint OidByblos = 0xE83u;
    private const uint OidBibliotaph = 0xE84u;
    private const uint OidLibraryAdd = 0xE85u;

    private static readonly Vector2 TomeCenter = new(0f, 0f);
    private static readonly Vector2 ByblosCenter = new(177.78f, 27.11f);
    private static readonly Vector2 BiblioCenter = new(377.8f, -59.7f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d_d2d3_1109_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_d2d3_1109", "scripts",
            "DD2d31109EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_d2d3_1109 script compile failed: {loaded.ErrorSummary}");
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
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryGubalNormal, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                59,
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
                new(0, SelfPlayerId, JobId.Viper, 59, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 59, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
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
        (uint Aid, HazardKind Kind, Vector2 ExpectedOrigin, float ExpectedDur, float ExpectedP1, float ExpectedP2)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedKind, expectedOrigin, expectedDur, expectedP1, expectedP2) in cases)
        {
            var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++)
                {
                    EffectPositionYalms = castLoc
                }]);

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
                Assert.Equal(expectedP1, hazards[i].Param1, precision: 2);
                if (expectedP2 > 0f)
                    Assert.Equal(expectedP2, hazards[i].Param2, precision: 2);
            }
            Assert.True(found, $"Expected hazard for actionId {aid} on boss 0x{bossOid:X}");

            nowMs += (long)(expectedDur * 1000f) + 500L;
            Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);

            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(aid, sink.HazardMeta[i].ActionId);

            nowMs += 1_000L;
        }
    }

    [Fact]
    public void AllThreeBosses_ExposeBoundedArenasAndThreeBucketOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_d2d3_1109", script.DutyKey);
            Assert.Equal(TerritoryGubalNormal, script.TerritoryId);

            // Boss 1: Demon Tome
            var tracker1 = new EncounterWorldTracker();
            var sink1 = new EncounterMechanicSink();
            ulong frameIdx1 = 1UL;
            Step(script, tracker1, sink1, 10_000L, ref frameIdx1, TomeCenter, TomeCenter,
                [MakeEntity(BossEntityId, OidDemonTome, TomeCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Rect, sink1.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink1.ArenaBounds.Param1);
            Assert.Equal(9.5f, sink1.ArenaBounds.Param2);
            uint[] b1Actions = [3519u, 3520u, 3521u, 3961u, 3989u, 4818u];
            for (var i = 0; i < b1Actions.Length; i++)
                Assert.True(ContainsId(sink1.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");

            // Boss 2: Byblos
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            ulong frameIdx2 = 1UL;
            Step(script, tracker2, sink2, 20_000L, ref frameIdx2, ByblosCenter, ByblosCenter,
                [MakeEntity(BossEntityId, OidByblos, ByblosCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink2.ArenaBounds.Kind);
            Assert.Equal(ByblosCenter, sink2.ArenaBounds.Center);
            Assert.Equal(24.18f, sink2.ArenaBounds.Param1, precision: 2);
            uint[] b2Actions = [4159u, 4163u, 4165u, 5058u];
            for (var i = 0; i < b2Actions.Length; i++)
                Assert.True(ContainsId(sink2.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
            Assert.True(ContainsId(sink2.EngineOwnedTetherIds, 3u));

            // Boss 3: Everliving Bibliotaph
            var tracker3 = new EncounterWorldTracker();
            var sink3 = new EncounterMechanicSink();
            ulong frameIdx3 = 1UL;
            Step(script, tracker3, sink3, 30_000L, ref frameIdx3, BiblioCenter, BiblioCenter,
                [MakeEntity(BossEntityId, OidBibliotaph, BiblioCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink3.ArenaBounds.Kind);
            Assert.Equal(BiblioCenter, sink3.ArenaBounds.Center);
            Assert.Equal(24.5f, sink3.ArenaBounds.Param1);
            uint[] b3Actions = [3524u, 3526u, 3528u, 3529u, 3531u, 3532u, 3535u, 3780u];
            for (var i = 0; i < b3Actions.Length; i++)
                Assert.True(ContainsId(sink3.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 23u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllThreeBosses_AllNineSimpleAoeCasts_UseLuminaDurationsAndCorrectOrigins()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var b1Source = TomeCenter + new Vector2(2f, -1f);
            var b1CastLoc = TomeCenter + new Vector2(-9f, 5f);
            VerifyAoeCases(script, OidDemonTome, TomeCenter, b1Source, new Vector3(b1CastLoc.X, 0f, b1CastLoc.Y),
            [
                (4818u, HazardKind.Rect, b1Source, 8f, 20.5f, 11f),
                (3521u, HazardKind.Rect, b1Source, 3f, 57.84f, 3.5f),
                (3520u, HazardKind.Rect, b1Source, 3f, 57.84f, 4f)
            ]);

            var b2Source = ByblosCenter + new Vector2(3f, -2f);
            var b2CastLoc = ByblosCenter + new Vector2(-8f, 9f);
            VerifyAoeCases(script, OidByblos, ByblosCenter, b2Source, new Vector3(b2CastLoc.X, 0f, b2CastLoc.Y),
            [
                (5058u, HazardKind.Rect, b2Source, 4f, 24.2f, 1.5f),
                (4165u, HazardKind.Cone, b2Source, 2.5f, 12f, 0.785f)
            ]);

            var b3Source = BiblioCenter + new Vector2(-4f, 3f);
            var b3CastLoc = BiblioCenter + new Vector2(7f, -6f);
            VerifyAoeCases(script, OidBibliotaph, BiblioCenter, b3Source, new Vector3(b3CastLoc.X, 0f, b3CastLoc.Y),
            [
                (3531u, HazardKind.Rect, b3Source, 3f, 41f, 2f),
                (3535u, HazardKind.Circle, b3CastLoc, 3f, 5f, 0f),
                (3529u, HazardKind.Circle, b3Source, 4f, 15f, 0f),
                // Donut HazardPrimitive stores outerRadius in Param1 (25f) and innerRadius in Param2 (12f).
                (3528u, HazardKind.Donut, b3CastLoc, 3f, 25f, 12f)
            ]);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_ByblosCleaveAndBaitAway_ScopeOidAndRespectInvulnerability()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var allyPos = ByblosCenter + new Vector2(0f, 5f);
            var boss = MakeEntity(BossEntityId, OidByblos, ByblosCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidLibraryAdd, ByblosCenter + new Vector2(-8f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            // Auto-attack cleave 4159u must emit only from Boss 2 (0xE83u), never from add (0xE85u).
            Step(script, tracker, sink, 10_000L, ref frameIdx, ByblosCenter, allyPos, [boss, add, ally], []);
            var cleaveCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 4159u)
                    continue;
                cleaveCount++;
                Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                Assert.Equal(8f, sink.Hazards[i].Param1);
                Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
            }
            Assert.Equal(1, cleaveCount);

            // Invincible status (325u) on Byblos must suppress Page Tear cleave.
            Step(script, tracker, sink, 11_000L, ref frameIdx, ByblosCenter, allyPos,
                [boss, add, ally], [],
                statuses: [new StatusSnapshot(BossEntityId, 325u, BossEntityId, 10_000, 0)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(4159u, sink.HazardMeta[i].ActionId);

            // BaitAway 4163u uses explicit 4s Lumina fallback duration and clears on CastFinished.
            var t0 = Step(script, tracker, sink, 12_000L, ref frameIdx, ByblosCenter, allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 4163u, 12_000L, seq++, 1UL, TargetObjectId: AllyPlayerId)]);
            var foundBait = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 4163u)
                    continue;
                foundBait = true;
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(20f, sink.Hazards[i].Param1);
                Assert.Equal(4f, sink.Hazards[i].Param2);
                Assert.Equal(t0 + 4f, sink.Hazards[i].EndSec, precision: 2);
            }
            Assert.True(foundBait, "Expected BaitAway hazard for 4163u.");

            Step(script, tracker, sink, 16_200L, ref frameIdx, ByblosCenter, allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 4163u, 16_200L, seq++, 2UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(4163u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Cleave3532ScopesToBossOidAndVoidSparkBaitClearsOnActionEffect()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var allyPos = BiblioCenter + new Vector2(5f, 0f);
            var boss = MakeEntity(BossEntityId, OidBibliotaph, BiblioCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidLibraryAdd, BiblioCenter + new Vector2(-6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, BiblioCenter, allyPos,
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 23u, 10_000L, seq++, 1UL, TargetObjectId: SelfPlayerId)]);

            var cleaveCount = 0;
            var foundBait = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 3532u)
                {
                    cleaveCount++;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(7.5f, sink.Hazards[i].Param1);
                    Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
                }
                else if (sink.HazardMeta[i].ActionId == 3526u)
                {
                    foundBait = true;
                    Assert.Equal(BiblioCenter, sink.Hazards[i].Origin);
                    Assert.Equal(22.5f, sink.Hazards[i].Param1);
                    Assert.Equal(t0 + 5.1f, sink.Hazards[i].EndSec, precision: 2);
                }
            }
            Assert.Equal(1, cleaveCount);
            Assert.True(foundBait, "Expected Void Spark bait (3526u) hazard.");

            Step(script, tracker, sink, 11_000L, ref frameIdx, BiblioCenter, allyPos,
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3526u, 11_000L, seq++, 2UL, TargetObjectId: SelfPlayerId)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(3526u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

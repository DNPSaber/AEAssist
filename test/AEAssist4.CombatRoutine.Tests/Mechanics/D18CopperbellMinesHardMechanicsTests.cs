using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d18copperbell_mines_hard</c>
/// (Copperbell Mines (Hard), Territory 349, CFC 18):
/// covers all 3 bosses (Hecatoncheir Mastermind, Gogmagolem, Ouranos) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas
/// (including B1 Composite cutout), all 10 SimpleAoeComponent instances with explicit CN Lumina
/// durations and origins (7 SourceActor fixes including 1680u 10s and 1682u 1s, 3 CastLocation),
/// all 3 CleaveComponent instances scoped to boss OIDs with activeOnlyDuringCast: false (989u on
/// B1/B3 and 1681u on B2 excluding adds), SandPillar projection (1689u), three-bucket ownership,
/// and strict ID isolation from normal mode (d_w1d1_1038, T1038/C3).
/// </summary>
public sealed class D18CopperbellMinesHardMechanicsTests
{
    private const uint TerritoryCopperbellHard = 349u;
    private const uint OidMastermind = 0x947u;
    private const uint OidGogmagolem = 0x94Du;
    private const uint OidBiggy = 0x94Eu;
    private const uint OidOuranos = 0x952u;
    private const uint OidWormAdd = 0x953u;

    private static readonly Vector2 MastermindCenter = new(80.5f, -70.5f);
    private static readonly Vector2 GogmagolemCenter = new(27.5f, 110.25f);
    private static readonly Vector2 OuranosCenter = new(-95f, 12f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

    // Sample action IDs from normal mode d_w1d1_1038 (T1038/C3) that must never leak here.
    private static readonly uint[] NormalModeForbiddenActionIds =
    [
        28751u, 28752u, 28753u, 28754u, 28755u, 28756u, 28757u, 28758u, 28759u, 28760u, 28761u, 28762u
    ];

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d18copperbell_hard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d18copperbell_mines_hard",
            "scripts", "D18copperbellMinesHardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d18copperbell_mines_hard script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryCopperbellHard, frameIdx++),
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

    private static int CountCleaveHazards(EncounterMechanicSink sink, uint cleaveActionId, ulong ownerEntityId)
    {
        var count = 0;
        var hazards = sink.Hazards;
        var meta = sink.HazardMeta;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (meta[i].ActionId == cleaveActionId && hazards[i].OwnerEntityId == ownerEntityId)
                count++;
        }
        return count;
    }

    private static void AssertNoNormalModeLeakage(EncounterMechanicSink sink)
    {
        foreach (var normalAid in NormalModeForbiddenActionIds)
            Assert.False(ContainsId(sink.EngineOwnedActionIds, normalAid), $"Normal-mode actionId {normalAid} leaked into Hard script");
    }

    [Fact]
    public void Boss1Mastermind_SimpleAoesScopedCleaveAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d18copperbell_mines_hard", script.DutyKey);
            Assert.Equal(TerritoryCopperbellHard, script.TerritoryId);

            var src = new Vector2(76f, -75f);
            var castPos = new Vector3(86f, 0f, -65f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidMastermind, MastermindCenter, src, castPos,
            [
                (720u, castXZ, HazardKind.Cone, 2.5f),
                (1680u, src, HazardKind.Circle, 10f),
                (1679u, castXZ, HazardKind.Circle, 3.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidMastermind, MastermindCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidWormAdd, MastermindCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, MastermindCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, MastermindCenter, MastermindCenter + new Vector2(4f, 0f),
                [boss, add, ally], []);

            Assert.Equal(ArenaBoundsKind.Composite, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(MastermindCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(MastermindCenter + new Vector2(30f, 0f)));
            Assert.Equal(1, CountCleaveHazards(sink, 989u, BossEntityId));
            Assert.Equal(0, CountCleaveHazards(sink, 989u, AddEntityId));

            foreach (var aid in new[] { 720u, 989u, 1679u, 1680u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            AssertNoNormalModeLeakage(sink);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Gogmagolem_AllFiveSimpleAoesScopedCleaveAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(22f, 105f);
            var castPos = new Vector3(33f, 0f, 115f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidGogmagolem, GogmagolemCenter, src, castPos,
            [
                (1693u, src, HazardKind.Circle, 2f),
                (1684u, src, HazardKind.Circle, 4f),
                (1683u, castXZ, HazardKind.Circle, 2.5f),
                (1682u, src, HazardKind.Circle, 1f),
                (399u, src, HazardKind.Cone, 2.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidGogmagolem, GogmagolemCenter, currentTargetObjectId: AllyPlayerId);
            var biggy = MakeEntity(AddEntityId, OidBiggy, GogmagolemCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, GogmagolemCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, GogmagolemCenter, GogmagolemCenter + new Vector2(4f, 0f),
                [boss, biggy, ally], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(GogmagolemCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(GogmagolemCenter + new Vector2(30f, 0f)));
            Assert.Equal(1, CountCleaveHazards(sink, 1681u, BossEntityId));
            Assert.Equal(0, CountCleaveHazards(sink, 1681u, AddEntityId));

            foreach (var aid in new[] { 399u, 1681u, 1682u, 1683u, 1684u, 1693u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            AssertNoNormalModeLeakage(sink);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Ouranos_SimpleAoesScopedCleaveSandPillarAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-100f, 7f);
            var castPos = new Vector3(-90f, 0f, 17f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidOuranos, OuranosCenter, src, castPos,
            [
                (1687u, castXZ, HazardKind.Circle, 2f),
                (1686u, src, HazardKind.Circle, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidOuranos, OuranosCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidWormAdd, OuranosCenter + new Vector2(8f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, OuranosCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, OuranosCenter, OuranosCenter + new Vector2(4f, 0f),
                [boss, add, ally], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(OuranosCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(OuranosCenter + new Vector2(40f, 0f)));
            Assert.Equal(1, CountCleaveHazards(sink, 989u, BossEntityId));
            Assert.Equal(0, CountCleaveHazards(sink, 989u, AddEntityId));

            foreach (var aid in new[] { 989u, 1686u, 1687u, 1688u, 1689u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            AssertNoNormalModeLeakage(sink);

            // SandPillar (1689u) projects the next impact point from two sequential hits.
            Step(script, tracker, sink, 51_000L, ref frameIdx, OuranosCenter, OuranosCenter + new Vector2(4f, 0f),
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, AddEntityId, 1689u, 51_000L, 1, 1UL) { EffectPositionYalms = new Vector3(-90f, 0f, 12f) }]);
            Step(script, tracker, sink, 51_600L, ref frameIdx, OuranosCenter, OuranosCenter + new Vector2(4f, 0f),
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, AddEntityId, 1689u, 51_600L, 2, 2UL) { EffectPositionYalms = new Vector3(-86f, 0f, 12f) }]);

            var projected = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 1689u)
                {
                    projected = true;
                    Assert.Equal(new Vector2(-82f, 12f), sink.Hazards[i].Origin);
                }
            }
            Assert.True(projected);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

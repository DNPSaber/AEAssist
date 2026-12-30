using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d09cutters_cry</c> (Cutter's Cry Duty Support rework, Territory 1303, CFC 12):
/// covers all 3 bosses (Myrmidon Princess, Giant Tunnel Worm, Chimera) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 7 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor/CastLocation origins,
/// Boss 3 instant CleaveComponent (44241u) scoped to 0x4900u with activeOnlyDuringCast: false,
/// SandPillar/Cacophony mechanics, CastFinished cleanup, and three-bucket ownership.
/// </summary>
public sealed class D09CuttersCryMechanicsTests
{
    private const uint TerritoryCuttersCry = 1303u;
    private const uint OidPrincess = 0x48FBu;
    private const uint OidWorm = 0x48FFu;
    private const uint OidChimera = 0x4900u;
    private const uint OidOrb = 0x4901u;
    private const uint OidUnrelatedAdd = 0x9999u;

    private static readonly Vector2 PrincessCenter = new(-27.2f, 201.5f);
    private static readonly Vector2 WormCenter = new(-143.5f, 155.0f);
    private static readonly Vector2 ChimeraCenter = new(-179.5f, -208.1f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;
    private const ulong OrbEntityId = 0x4000_0300UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d09cutters_cry_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d09cutters_cry", "scripts", "D09cuttersCryEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d09cutters_cry script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryCuttersCry, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                40,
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
                new(0, SelfPlayerId, JobId.Viper, 40, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 40, 140_000u, 140_000u, 10_000u, 10_000u, false)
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

    [Fact]
    public void Boss1Princess_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d09cutters_cry", script.DutyKey);
            Assert.Equal(TerritoryCuttersCry, script.TerritoryId);

            var src = new Vector2(-33f, 196f);
            var castPos = new Vector3(-20f, 0f, 208f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidPrincess, PrincessCenter, src, castPos,
            [
                (44229u, src, 2.5f, HazardKind.Cone, 9f, null),
                (44227u, castXZ, 3f, HazardKind.Circle, 5f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidPrincess, PrincessCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, PrincessCenter, PrincessCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(PrincessCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(PrincessCenter + new Vector2(35f, 0f)));
            foreach (var aid in new[] { 44227u, 44228u, 44229u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2GiantTunnelWorm_ArenaAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidWorm, WormCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, WormCenter, WormCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(WormCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(WormCenter + new Vector2(40f, 0f)));
            foreach (var aid in new[] { 44232u, 44233u, 44234u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Chimera_SimpleAoesScopedCleaveCacophonyAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-185f, -214f);
            var castPos = new Vector3(-173f, 0f, -202f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidChimera, ChimeraCenter, src, castPos,
            [
                (44245u, castXZ, 3f, HazardKind.Circle, 5f, null),
                (44238u, castXZ, 4.5f, HazardKind.Donut, 30f, 8f),
                (44237u, src, 3f, HazardKind.Circle, 9.7f, null),
                (44242u, src, 2f, HazardKind.Cone, 9.7f, null),
                (44243u, src, 2f, HazardKind.Cone, 9.7f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidChimera, ChimeraCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidUnrelatedAdd, ChimeraCenter + new Vector2(8f, 0f), currentTargetObjectId: AllyPlayerId);
            var orb = MakeEntity(OrbEntityId, OidOrb, ChimeraCenter + new Vector2(-8f, 0f), isTargetable: false);
            var ally = MakeEntity(AllyPlayerId, 0u, ChimeraCenter + new Vector2(0f, 5f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 20_000L, ref frameIdx, ChimeraCenter + new Vector2(-4f, 0f), ChimeraCenter + new Vector2(0f, 5f),
                [boss, add, orb, ally],
                []);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ChimeraCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ChimeraCenter + new Vector2(40f, 0f)));

            var cleaveCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 44241u)
                    continue;
                cleaveCount++;
                Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                Assert.Equal(9.7f, sink.Hazards[i].Param1, precision: 2);
                Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
            }
            Assert.Equal(1, cleaveCount);

            // Unrelated add targeting ally must not emit the scoped 44241u cleave.
            var trackerAdd = new EncounterWorldTracker();
            var sinkAdd = new EncounterMechanicSink();
            ulong addFrameIdx = 1UL;
            var bossNoTarget = MakeEntity(BossEntityId, OidChimera, ChimeraCenter, currentTargetObjectId: null);
            Step(script, trackerAdd, sinkAdd, 25_000L, ref addFrameIdx, ChimeraCenter + new Vector2(-4f, 0f), ChimeraCenter + new Vector2(0f, 5f),
                [bossNoTarget, add, ally],
                []);
            for (var i = 0; i < sinkAdd.HazardMeta.Length; i++)
                Assert.NotEqual(44241u, sinkAdd.HazardMeta[i].ActionId);

            foreach (var aid in new[] { 44237u, 44238u, 44240u, 44241u, 44242u, 44243u, 44245u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 23u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_d2d1_1064</c> (Sohm Al, Territory 1064, CFC 37):
/// covers all 3 bosses (Raskovnik, Myath, Tioman) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 8 SimpleAoeComponent instances with explicit CN Lumina durations and origins (4 SourceActor
/// fixes and 4 CastLocation), all 3 CleaveComponent instances scoped to boss OIDs with
/// activeOnlyDuringCast: false (3793u, 4994u with ThirdLegForward event forwarding and stack
/// suppression, 3811u), StackWithCast 3809u ActionEffect clearing, MeteorImpact 4999u/4997u,
/// and three-bucket ownership.
/// </summary>
public sealed class DD2d11064MechanicsTests
{
    private const uint TerritorySohmAl = 1064u;
    private const uint OidRaskovnik = 0xE8Fu;
    private const uint OidHornetAdd = 0x13C2u;
    private const uint OidMyath = 0xE91u;
    private const uint OidChymeAdd = 0xE92u;
    private const uint OidTioman = 0xE96u;
    private const uint OidWingAdd = 0x10B4u;

    private static readonly Vector2 RaskovnikCenter = new(-126.73f, 169.6f);
    private static readonly Vector2 MyathCenter = new(158.44f, -94.26f);
    private static readonly Vector2 TiomanCenter = new(-104f, -395f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d_d2d1_1064_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_d2d1_1064",
            "scripts", "DD2d11064EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_d2d1_1064 script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritorySohmAl, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                53,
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
                new(0, SelfPlayerId, JobId.Viper, 53, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 53, 140_000u, 140_000u, 10_000u, 10_000u, false)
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

    [Fact]
    public void Boss1Raskovnik_SimpleAoesScopedCleaveAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_d2d1_1064", script.DutyKey);
            Assert.Equal(TerritorySohmAl, script.TerritoryId);

            var src = new Vector2(-131f, 165f);
            var castPos = new Vector3(-121f, 0f, 175f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidRaskovnik, RaskovnikCenter, src, castPos,
            [
                (5010u, src, HazardKind.Circle, 3f),
                (3799u, castXZ, HazardKind.Circle, 3.5f),
                (3797u, src, HazardKind.Rect, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidRaskovnik, RaskovnikCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidHornetAdd, RaskovnikCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, RaskovnikCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, RaskovnikCenter, RaskovnikCenter + new Vector2(4f, 0f),
                [boss, add, ally], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(RaskovnikCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(RaskovnikCenter + new Vector2(30f, 0f)));
            Assert.Equal(1, CountCleaveHazards(sink, 3793u, BossEntityId));
            Assert.Equal(0, CountCleaveHazards(sink, 3793u, AddEntityId));

            foreach (var aid in new[] { 3793u, 3797u, 3798u, 3799u, 5009u, 5010u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 46u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Myath_SimpleAoeScopedCleaveStackSuppressionAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(153f, -99f);
            var castPos = new Vector3(163f, 0f, -89f);
            VerifyAoeCases(script, OidMyath, MyathCenter, src, castPos,
            [
                (3804u, src, HazardKind.Cone, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidMyath, MyathCenter, currentTargetObjectId: AllyPlayerId);
            var add = MakeEntity(AddEntityId, OidChymeAdd, MyathCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, MyathCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, MyathCenter, MyathCenter + new Vector2(4f, 0f),
                [boss, add, ally], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(MyathCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(MyathCenter + new Vector2(40f, 0f)));
            Assert.Equal(1, CountCleaveHazards(sink, 4994u, BossEntityId));
            Assert.Equal(0, CountCleaveHazards(sink, 4994u, AddEntityId));

            foreach (var aid in new[] { 3804u, 3808u, 3809u, 3810u, 4994u, 4995u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");

            // Mad Dash stack (3809u) must suppress 4994u cleave until ActionEffect clears the stack.
            Step(script, tracker, sink, 51_000L, ref frameIdx, MyathCenter, MyathCenter + new Vector2(4f, 0f),
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 3809u, 51_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(AllyPlayerId, sink.ActiveStackGoalTargetId);
            Assert.Equal(0, CountCleaveHazards(sink, 4994u, BossEntityId));

            Step(script, tracker, sink, 55_700L, ref frameIdx, MyathCenter, MyathCenter + new Vector2(4f, 0f),
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 3809u, 55_700L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(AllyPlayerId, sink.ActiveStackGoalTargetId);
            Assert.Equal(0, CountCleaveHazards(sink, 4994u, BossEntityId));

            Step(script, tracker, sink, 55_800L, ref frameIdx, MyathCenter, MyathCenter + new Vector2(4f, 0f),
                [boss, add, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 3809u, 55_800L, 3, 3UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(0UL, sink.ActiveStackGoalTargetId);
            Assert.Equal(1, CountCleaveHazards(sink, 4994u, BossEntityId));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Tioman_SimpleAoesScopedCleaveMeteorImpactAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-109f, -400f);
            var castPos = new Vector3(-99f, 0f, -390f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidTioman, TiomanCenter, src, castPos,
            [
                (3818u, castXZ, HazardKind.Circle, 3f),
                (3816u, castXZ, HazardKind.Circle, 3f),
                (3819u, src, HazardKind.Rect, 2f),
                (3813u, castXZ, HazardKind.Circle, 2f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidTioman, TiomanCenter, currentTargetObjectId: AllyPlayerId);
            var wing = MakeEntity(AddEntityId, OidWingAdd, TiomanCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, TiomanCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, TiomanCenter, TiomanCenter + new Vector2(4f, 0f),
                [boss, wing, ally], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(TiomanCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(TiomanCenter + new Vector2(35f, 0f)));
            Assert.Equal(1, CountCleaveHazards(sink, 3811u, BossEntityId));
            Assert.Equal(0, CountCleaveHazards(sink, 3811u, AddEntityId));

            foreach (var aid in new[] { 3811u, 3812u, 3813u, 3816u, 3817u, 3818u, 3819u, 4997u, 4999u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            foreach (var hm in new[] { 7u, 10u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing B3 owned headmarker {hm}");

            Step(script, tracker, sink, 51_000L, ref frameIdx, TiomanCenter, TiomanCenter + new Vector2(4f, 0f),
                [boss, wing, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 4999u, 51_000L, 1, 1UL) { EffectPositionYalms = new Vector3(-90f, 0f, -380f) }]);
            var hasMeteor = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 4997u)
                    hasMeteor = true;
            }
            Assert.True(hasMeteor);

            Step(script, tracker, sink, 54_500L, ref frameIdx, TiomanCenter, TiomanCenter + new Vector2(4f, 0f),
                [boss, wing, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 4997u, 54_500L, 2, 2UL)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(4997u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

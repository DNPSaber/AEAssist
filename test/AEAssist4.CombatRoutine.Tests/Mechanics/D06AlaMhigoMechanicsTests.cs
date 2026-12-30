using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d06ala_mhigo</c> (Ala Mhigo, Territory 1146, CFC 247):
/// covers all 3 bosses (Magitek Scorpion, Aulus mal Asina, Zenos yae Galvus) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 10 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor origins
/// for all ta=false/range=0 casts (8276u, 8283u, 8289u, 8290u, 8294u, 9607u, 9398u, 8300u, 8299u),
/// custom components, Raidwide hints, and three-bucket ownership.
/// Note: Boss 2 MindJackComponent behavior is additionally covered by <see cref="AlaMhigoMindJackTests"/>.
/// </summary>
public sealed class D06AlaMhigoMechanicsTests
{
    private const uint TerritoryAlaMhigo = 1146u;
    private const uint OidScorpion = 0x1BA4u;
    private const uint OidTarget = 0x1BA5u;
    private const uint OidAulus = 0x1BA6u;
    private const uint OidZenos = 0x1BAAu;
    private const uint OidZenosVoidzone = 0x1EA1A1u;

    private static readonly Vector2 ScorpionCenter = new(-191f, 72f);
    private static readonly Vector2 AulusCenter = new(250f, -70f);
    private static readonly Vector2 ZenosCenter = new(250f, -353f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0201UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d06alamhigo_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d06ala_mhigo", "scripts", "D06alaMhigoEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d06ala_mhigo script compile failed: {loaded.ErrorSummary}");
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

    private static bool HasHazard(EncounterMechanicSink sink, uint actionId)
    {
        var meta = sink.HazardMeta;
        for (var i = 0; i < meta.Length; i++)
        {
            if (meta[i].ActionId == actionId)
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
            Header = new CombatFrameHeader(nowMs, TerritoryAlaMhigo, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                70,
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
                new(0, SelfPlayerId, JobId.Viper, 70, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 70, 140_000u, 140_000u, 10_000u, 10_000u, false)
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
        (uint Aid, HazardKind ExpectedKind, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedKind, expectedOrigin, expectedDur) in cases)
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

            Assert.False(HasHazard(sink, aid), $"Hazard {aid} should clear on CastFinished");
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1MagitekScorpion_ArenaTargetSearchTailLaserAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d06ala_mhigo", script.DutyKey);
            Assert.Equal(TerritoryAlaMhigo, script.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidScorpion, ScorpionCenter, currentTargetObjectId: AllyPlayerId);
            var targetActor = MakeEntity(AddEntityId, OidTarget, ScorpionCenter + new Vector2(5f, 0f), isHostile: false);

            Step(script, tracker, sink, 10_000L, ref frameIdx, ScorpionCenter, ScorpionCenter,
                [boss, targetActor],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8269u, 10_000L, seq++, evId++)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(ScorpionCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ScorpionCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(HasHazard(sink, 8262u));
            foreach (var aid in new[] { 8262u, 8263u, 8265u, 8266u, 8267u, 8268u, 8269u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");

            // TailLaser (8265u) emits rect and clears after 12 repeat ActionEffect hits (8267u).
            Step(script, tracker, sink, 12_000L, ref frameIdx, ScorpionCenter, ScorpionCenter,
                [boss],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8265u, 12_000L, seq++, evId++) { EffectPositionYalms = new Vector3(ScorpionCenter.X, 0f, ScorpionCenter.Y) }]);
            Assert.True(HasHazard(sink, 8265u));

            var clears = new CombatEvent[12];
            for (var i = 0; i < 12; i++)
                clears[i] = new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8267u, 14_000L + i, seq++, evId++);
            Step(script, tracker, sink, 14_020L, ref frameIdx, ScorpionCenter, ScorpionCenter, [boss], clears);
            Assert.False(HasHazard(sink, 8265u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Aulus_SimpleAoesOriginsSpreadAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(245f, -75f);
            var castPos = new Vector3(257f, 0f, -63f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            // 8276u and 8283u have ta=false && range==0 -> SourceActor; 8282u has ta=true -> CastLocation.
            VerifyAoeCases(script, OidAulus, AulusCenter, src, castPos,
            [
                (8276u, HazardKind.Rect, src, 3f),
                (8283u, HazardKind.Donut, src, 3f),
                (8282u, HazardKind.Circle, castXZ, 3.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidAulus, AulusCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, AulusCenter + new Vector2(7f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, AulusCenter, AulusCenter + new Vector2(7f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8271u, 50_000L, seq++, evId++)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(AulusCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(AulusCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            foreach (var aid in new[] { 8271u, 8276u, 8282u, 8283u, 8286u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 45u), "Missing B2 owned tether 45u");

            var tSpread = Step(script, tracker, sink, 55_000L, ref frameIdx, AulusCenter, AulusCenter + new Vector2(7f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8286u, 55_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            var foundSpread = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 8286u)
                {
                    foundSpread = true;
                    Assert.Equal(AllyPlayerId, hazards[i].OwnerEntityId);
                    Assert.Equal(tSpread + 5f, hazards[i].EndSec, precision: 2);
                }
            }
            Assert.True(foundSpread, "Expected spread hazard for 8286u");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Zenos_SimpleAoesOriginsSwellSwordBaitAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(245f, -358f);
            var castPos = new Vector3(257f, 0f, -346f);
            // All 7 SimpleAoeComponent casts have ta=false && range==0 -> SourceActor origin.
            VerifyAoeCases(script, OidZenos, ZenosCenter, src, castPos,
            [
                (8289u, HazardKind.Cone, src, 1.7f),
                (8290u, HazardKind.Cone, src, 2.1f),
                (8294u, HazardKind.Circle, src, 6f),
                (9607u, HazardKind.Circle, src, 8f),
                (9398u, HazardKind.Circle, src, 3.5f),
                (8300u, HazardKind.Circle, src, 3f),
                (8299u, HazardKind.Cone, src, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidZenos, ZenosCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ZenosCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);
            var vz = MakeEntity(AddEntityId, OidZenosVoidzone, ZenosCenter, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8301u, 50_000L, seq++, evId++)]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ZenosCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ZenosCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            foreach (var aid in new[] { 8288u, 8289u, 8290u, 8293u, 9606u, 8294u, 9607u, 8296u, 9608u, 8297u, 9609u, 9398u, 8300u, 8299u, 8301u, 8304u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 41u), "Missing B3 owned tether 41u");

            // Art of the Swell (8293u) emits radial knockback + center goal.
            Step(script, tracker, sink, 55_000L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8293u, 55_000L, seq++, evId++)]);
            Assert.True(sink.Knockbacks.Length > 0);
            Assert.True(sink.HasGoal);
            Step(script, tracker, sink, 61_500L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 8293u, 61_500L, seq++, evId++)]);

            // Art of the Sword (8296u -> 8297u ActionEffect clear).
            Step(script, tracker, sink, 63_000L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 8296u, 63_000L, seq++, evId++)]);
            Assert.True(HasHazard(sink, 8296u));
            Step(script, tracker, sink, 68_500L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8297u, 68_500L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 8296u));

            // Lightless Spark baitaway (tether 41u to AllyPlayerId -> cone hazard -> cleared by 8299u ActionEffect).
            Step(script, tracker, sink, 70_000L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, 41u, 70_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 8299u));
            Step(script, tracker, sink, 73_000L, ref frameIdx, ZenosCenter, ZenosCenter + new Vector2(8f, 0f),
                [boss, ally, vz],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 8299u, 73_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 8299u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

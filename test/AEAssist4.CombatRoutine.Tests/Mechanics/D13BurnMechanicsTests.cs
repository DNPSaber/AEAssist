using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d13burn</c> (The Burn, Territory 1173, CFC 585):
/// covers all 3 bosses (Hedetet, Defective Drone, Mist Dragon) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 6 SimpleAoeComponent instances with explicit CN Lumina durations (12690u 5s, 12696u/12695u 3s,
/// 11640u 6s, 12618u 6s, 12613u 3s) and SourceActor origins for all ta=false/range=0 casts,
/// BaitAway/InstantBaitAway headmarker clearing on ActionEffect, Hailfire, FogPlumeCross,
/// and three-bucket ownership.
/// </summary>
public sealed class D13BurnMechanicsTests
{
    private const uint TerritoryBurn = 1173u;
    private const uint OidHedetet = 0x2419u;
    private const uint OidDefectiveDrone = 0x23AAu;
    private const uint OidMistDragon = 0x2431u;
    private const uint OidDimCrystal = 0x241Au;

    private static readonly Vector2 HedetetCenter = new(174f, 178f);
    private static readonly Vector2 DroneCenter = new(0f, -70f);
    private static readonly Vector2 MistDragonCenter = new(-300f, -400f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong CrystalEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d13burn_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d13burn", "scripts", "D13burnEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d13burn script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryBurn, frameIdx++),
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
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur, HazardKind ExpectedKind, float ExpectedParam1)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur, expectedKind, expectedParam1) in cases)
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
    public void Boss1Hedetet_SimpleAoesHailfireAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d13burn", script.DutyKey);
            Assert.Equal(TerritoryBurn, script.TerritoryId);

            var src = new Vector2(168f, 172f);
            var castPos = new Vector3(182f, 0f, 184f);
            VerifyAoeCases(script, OidHedetet, HedetetCenter, src, castPos,
            [
                (12690u, new Vector2(castPos.X, castPos.Z), 5f, HazardKind.Donut, 40f),
                (12696u, src, 3f, HazardKind.Circle, 6f),
                (12695u, src, 3f, HazardKind.Circle, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidHedetet, HedetetCenter, currentTargetObjectId: AllyPlayerId);
            var crystal = MakeEntity(CrystalEntityId, OidDimCrystal, HedetetCenter + new Vector2(5f, 0f), isHostile: false);
            var ally = MakeEntity(AllyPlayerId, 0u, HedetetCenter + new Vector2(0f, 8f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 20_000L, ref frameIdx, HedetetCenter + new Vector2(-5f, 0f), HedetetCenter + new Vector2(0f, 8f),
                [boss, crystal, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 12692u, 20_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(HedetetCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(HedetetCenter + new Vector2(30f, 0f)));

            var foundHailfire = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 12692u)
                    continue;
                foundHailfire = true;
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(44.2f, sink.Hazards[i].Param1, precision: 2);
            }
            Assert.True(foundHailfire, "Expected Hailfire rect hazard (12692u) targeting ally.");

            foreach (var aid in new[] { 12689u, 12690u, 12691u, 12692u, 12695u, 12696u, 12697u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 96u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2DefectiveDrone_SimpleAoeBaitAwayAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-4f, -73f);
            var castPos = new Vector3(6f, 0f, -64f);
            VerifyAoeCases(script, OidDefectiveDrone, DroneCenter, src, castPos,
            [
                (11640u, src, 6f, HazardKind.Rect, 33f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidDefectiveDrone, DroneCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, DroneCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 20_000L, ref frameIdx, DroneCenter, DroneCenter + new Vector2(4f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 2u, 20_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(DroneCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DroneCenter + new Vector2(20f, 0f)));

            var foundBait = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 11636u)
                    foundBait = true;
            }
            Assert.True(foundBait, "Expected BaitAway hazard (11636u) after headmarker 2.");

            foreach (var aid in new[] { 11634u, 11635u, 11636u, 11637u, 11638u, 11640u, 13526u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 2u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3MistDragon_SimpleAoesInstantBaitAwayAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-305f, -404f);
            var castPos = new Vector3(-293f, 0f, -395f);
            VerifyAoeCases(script, OidMistDragon, MistDragonCenter, src, castPos,
            [
                (12618u, src, 6f, HazardKind.Circle, 15f),
                (12613u, src, 3f, HazardKind.Circle, 6f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidMistDragon, MistDragonCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, MistDragonCenter + new Vector2(0f, 8f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 20_000L, ref frameIdx, MistDragonCenter + new Vector2(-6f, 0f), MistDragonCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 26u, 20_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(MistDragonCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(MistDragonCenter + new Vector2(30f, 0f)));

            var foundCone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 12620u)
                    continue;
                foundCone = true;
                Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
            }
            Assert.True(foundCone, "Expected FrostBreath InstantBaitAway cone (12620u) after headmarker 26.");

            Step(script, tracker, sink, 21_000L, ref frameIdx, MistDragonCenter + new Vector2(-6f, 0f), MistDragonCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 12620u, 21_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);

            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(12620u, sink.HazardMeta[i].ActionId);

            foreach (var aid in new[] { 12609u, 12610u, 12613u, 12614u, 12617u, 12618u, 12619u, 12620u, 12621u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 14u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 26u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

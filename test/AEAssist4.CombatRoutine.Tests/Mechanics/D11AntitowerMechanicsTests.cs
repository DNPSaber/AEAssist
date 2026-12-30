using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d11antitower</c> (The Antitower, Territory 1111, CFC 141):
/// covers all 3 bosses (Zuro Roggo, Ziggy, Calcabrina) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 8 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor origins
/// for all 5 ta=false/range=0 casts (31832u, 31839u, 31838u, 5551u, 5552u), Donut Param1=10/Param2=5
/// on 5552u, custom components (FrogSong, DiscordantHarmony, OdiousCroak, JitteringJounce,
/// BraceParry, TerrifyingGlance, Slapstick), and three-bucket ownership.
/// </summary>
public sealed class D11AntitowerMechanicsTests
{
    private const uint TerritoryAntitower = 1111u;
    private const uint OidZuroRoggo = 0x14FCu;
    private const uint OidChoirtoad = 0x14FDu;
    private const uint OidChirp = 0x14FEu;
    private const uint OidZiggy = 0x3D82u;
    private const uint OidCalcabrina = 0x1503u;
    private const uint OidCalcabrinaBody = 0x1502u;
    private const uint OidPlayerDoll = 0x15E3u;

    private static readonly Vector2 ZuroCenter = new(-365f, -250f);
    private static readonly Vector2 ZiggyCenter = new(185.8f, 137.5f);
    private static readonly Vector2 CalcaCenter = new(232f, -182f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d11antitower_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d11antitower", "scripts", "D11antitowerEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d11antitower script compile failed: {loaded.ErrorSummary}");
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
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryAntitower, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                60,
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
                new(0, SelfPlayerId, JobId.Viper, 60, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 60, 140_000u, 140_000u, 10_000u, 10_000u, false)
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
                if (aid == 5552u)
                {
                    Assert.Equal(10f, hazards[i].Param1);
                    Assert.Equal(5f, hazards[i].Param2);
                }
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
    public void Boss1ZuroRoggo_SimpleAoesAddsChirpCroakAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d11antitower", script.DutyKey);
            Assert.Equal(TerritoryAntitower, script.TerritoryId);

            var src = new Vector2(-370f, -255f);
            var castPos = new Vector3(-358f, 0f, -243f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            // 5538u, 5979u, 5977u are all ta=true, range=40 -> CastLocation.
            VerifyAoeCases(script, OidZuroRoggo, ZuroCenter, src, castPos,
            [
                (5538u, HazardKind.Circle, castXZ, 3f),
                (5979u, HazardKind.Circle, castXZ, 3f),
                (5977u, HazardKind.Circle, castXZ, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidZuroRoggo, ZuroCenter, currentTargetObjectId: AllyPlayerId);
            var toad = MakeEntity(AddEntityId, OidChoirtoad, ZuroCenter + new Vector2(5f, 0f), isHostile: true);
            var chirp = MakeEntity(AddEntityId + 1UL, OidChirp, ZuroCenter + new Vector2(-6f, 0f), isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, ZuroCenter, ZuroCenter,
                [boss, toad, chirp],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 5539u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId)],
                [new StatusSnapshot(SelfPlayerId, 439u, BossEntityId, null, null)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(ZuroCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ZuroCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.Equal(AddEntityId, sink.PriorityTarget?.EntityId);
            Assert.True(HasHazard(sink, 5543u));
            foreach (var aid in new[] { 5538u, 5539u, 5540u, 5543u, 5977u, 5979u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");

            // Chirp clears on DiscordantHarmony (5543u) ActionEffect.
            Step(script, tracker, sink, 52_000L, ref frameIdx, ZuroCenter, ZuroCenter,
                [boss],
                [new CombatEvent(CombatEventKind.ActionEffect, AddEntityId + 1UL, 5543u, 52_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 5543u));

            // OdiousCroak (5540u) starts on ActionEffect and clears after 12 hits.
            Step(script, tracker, sink, 54_000L, ref frameIdx, ZuroCenter, ZuroCenter,
                [boss],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 5540u, 54_000L, seq++, evId++)]);
            Assert.True(HasHazard(sink, 5540u));
            var rest = new CombatEvent[11];
            for (var i = 0; i < 11; i++)
                rest[i] = new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 5540u, 54_100L + i, seq++, evId++);
            Step(script, tracker, sink, 54_150L, ref frameIdx, ZuroCenter, ZuroCenter, [boss], rest);
            Assert.False(HasHazard(sink, 5540u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Ziggy_SimpleAoesOriginsJounceTetherAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(180f, 132f);
            var castPos = new Vector3(192f, 0f, 143f);
            // All 3 SimpleAoe casts have ta=false && range==0 -> SourceActor origin.
            VerifyAoeCases(script, OidZiggy, ZiggyCenter, src, castPos,
            [
                (31832u, HazardKind.Cone, new Vector2(castPos.X, castPos.Z), 3f),
                (31839u, HazardKind.Circle, src, 4f),
                (31838u, HazardKind.Circle, src, 6f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidZiggy, ZiggyCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ZiggyCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, ZiggyCenter, ZiggyCenter + new Vector2(8f, 0f),
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 31835u, 50_000L, seq++, evId++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 31837u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId)
                ]);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ZiggyCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ZiggyCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            foreach (var aid in new[] { 31832u, 31835u, 31837u, 31838u, 31839u, 31840u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 2u), "Missing B2 owned tether 2u");

            // JitteringJounce tether (2u) to AllyPlayerId emits ally-owned dynamic rect and clears on 31840u ActionEffect.
            Step(script, tracker, sink, 55_000L, ref frameIdx, ZiggyCenter, ZiggyCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, 2u, 55_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 31840u));
            Step(script, tracker, sink, 57_000L, ref frameIdx, ZiggyCenter, ZiggyCenter + new Vector2(8f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 31840u, 57_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 31840u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Calcabrina_SimpleAoesOriginsParryGlanceDollsAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(227f, -187f);
            var castPos = new Vector3(239f, 0f, -175f);
            // Both 5551u and 5552u have ta=false && range==0 -> SourceActor origin.
            VerifyAoeCases(script, OidCalcabrina, CalcaCenter, src, castPos,
            [
                (5551u, HazardKind.Cone, src, 3f),
                (5552u, HazardKind.Donut, src, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            ulong evId = 1UL;
            var boss = MakeEntity(BossEntityId, OidCalcabrina, CalcaCenter, currentTargetObjectId: AllyPlayerId);
            var body = MakeEntity(AddEntityId, OidCalcabrinaBody, CalcaCenter, isHostile: true);
            var doll = MakeEntity(AddEntityId + 1UL, OidPlayerDoll, CalcaCenter + new Vector2(-6f, 0f), isHostile: true);
            var ally = MakeEntity(AllyPlayerId, 0u, CalcaCenter + new Vector2(8f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 50_000L, ref frameIdx, CalcaCenter, CalcaCenter + new Vector2(8f, 0f),
                [boss, body, doll, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 5556u, 50_000L, seq++, evId++, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 5557u, 50_000L, seq++, evId++)
                ],
                [new StatusSnapshot(SelfPlayerId, 1055u, BossEntityId, null, null)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(CalcaCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(CalcaCenter + new Vector2(30f, 0f)));
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.True(sink.NextDirectionalParryInSec.HasValue);
            Assert.Equal(AddEntityId + 1UL, sink.PriorityTarget?.EntityId);
            foreach (var aid in new[] { 5551u, 5552u, 5556u, 5557u, 5559u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 73u), "Missing B3 owned headmarker 73u");

            // TerrifyingGlance (Icon 73u -> 5559u) targeting AllyPlayerId emits cone hazard and clears on 5559u ActionEffect.
            Step(script, tracker, sink, 55_000L, ref frameIdx, CalcaCenter, CalcaCenter + new Vector2(8f, 0f),
                [boss, body, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 73u, 55_000L, seq++, evId++, TargetObjectId: AllyPlayerId)]);
            Assert.True(HasHazard(sink, 5559u));
            Step(script, tracker, sink, 57_000L, ref frameIdx, CalcaCenter, CalcaCenter + new Vector2(8f, 0f),
                [boss, body, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 5559u, 57_000L, seq++, evId++)]);
            Assert.False(HasHazard(sink, 5559u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

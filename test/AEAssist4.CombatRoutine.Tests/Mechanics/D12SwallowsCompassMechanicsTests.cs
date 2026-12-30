using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d12swallows_compass</c> (The Swallow's Compass, Territory 768, CFC 536):
/// covers all 4 registered encounter modules (Otengu, Daidarabotchi, Qitian Dasheng, River Hikagiri) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 13 SimpleAoeComponent instances with explicit CN Lumina durations and SourceActor/CastLocation origins,
/// CastFinished cleanup, Mirage/TheLongEnd/BothEndsOut mechanics, and three-bucket ownership.
/// </summary>
public sealed class D12SwallowsCompassMechanicsTests
{
    private const uint TerritorySwallowsCompass = 768u;
    private const uint OidOtengu = 0x21D6u;
    private const uint OidDaidarabotchi = 0x21D8u;
    private const uint OidQitianDasheng = 0x21D9u;
    private const uint OidShadowOfTheSage = 0x21DAu;
    private const uint OidRiverHikagiri = 0x222Au;

    private static readonly Vector2 OtenguCenter = new(-240f, 0f);
    private static readonly Vector2 DaidarabotchiCenter = new(25.82f, 314.5f);
    private static readonly Vector2 QitianCenter = new(15f, -245f);
    private static readonly Vector2 HallwayCenter = new(219.82f, 53.38f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d12swallows_compass_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d12swallows_compass", "scripts", "D12swallowsCompassEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d12swallows_compass script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritorySwallowsCompass, frameIdx++),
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
    public void Boss1Otengu_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d12swallows_compass", script.DutyKey);
            Assert.Equal(TerritorySwallowsCompass, script.TerritoryId);

            var src = new Vector2(-245f, -5f);
            var castPos = new Vector3(-232f, 0f, 7f);
            VerifyAoeCases(script, OidOtengu, OtenguCenter, src, castPos,
            [
                (11160u, src, 6f, HazardKind.Circle, 6f, null),
                (11158u, src, 3f, HazardKind.Rect, 62.7f, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidOtengu, OtenguCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, OtenguCenter, OtenguCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(OtenguCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(OtenguCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 11156u, 11157u, 11158u, 11159u, 11160u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Daidarabotchi_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(20f, 310f);
            var castPos = new Vector3(32f, 0f, 320f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidDaidarabotchi, DaidarabotchiCenter, src, castPos,
            [
                (11165u, castXZ, 4.5f, HazardKind.Rect, 40.5f, 10f),
                (11166u, castXZ, 4.5f, HazardKind.Rect, 40.5f, 10f),
                (11168u, src, 3f, HazardKind.Cone, 40.5f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidDaidarabotchi, DaidarabotchiCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, DaidarabotchiCenter, DaidarabotchiCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(DaidarabotchiCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DaidarabotchiCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 11165u, 11166u, 11168u, 11169u, 11170u, 11171u, 11172u, 11173u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 1u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 135u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3QitianDasheng_SimpleAoesAndThreeBucketOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(10f, -250f);
            var castPos = new Vector3(22f, 0f, -238f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidQitianDasheng, QitianCenter, src, castPos,
            [
                (11188u, castXZ, 3f, HazardKind.Circle, 4f, null),
                (11177u, src, 6f, HazardKind.Donut, 40f, 6f),
                (11183u, src, 7f, HazardKind.Donut, 40f, 6f),
                (11176u, src, 6f, HazardKind.Circle, 8f, null),
                (11182u, src, 7f, HazardKind.Circle, 8f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidQitianDasheng, QitianCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, QitianCenter, QitianCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(QitianCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(QitianCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[]
                     {
                         11174u, 11175u, 11176u, 11177u, 11178u, 11179u,
                         11181u, 11182u, 11183u, 11184u, 11185u, 11188u, 11527u, 11528u
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            }
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 41u));

            // Verify live-FFLogs Shadow of the Sage (0x21DA) twin tether 41 knockback and 11181 cleanup.
            const ulong shadowAId = 0x4000_0201UL;
            const ulong shadowBId = 0x4000_0202UL;
            var shadowA = MakeEntity(shadowAId, OidShadowOfTheSage, QitianCenter + new Vector2(-8f, 0f), currentTargetObjectId: SelfPlayerId);
            var shadowB = MakeEntity(shadowBId, OidShadowOfTheSage, QitianCenter + new Vector2(8f, 0f), currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 60_000L, ref frameIdx, QitianCenter + new Vector2(0f, 5f), QitianCenter + new Vector2(0f, -5f),
                [shadowA, shadowB],
                [
                    new CombatEvent(CombatEventKind.Tether, shadowAId, 41u, 60_000L, 1, 1UL, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.Tether, shadowBId, 41u, 60_000L, 2, 2UL, TargetObjectId: AllyPlayerId)
                ]);
            Assert.True(sink.Knockbacks.Length >= 1, "Expected Shadow of the Sage (0x21DA) tether 41 knockback override");

            Step(script, tracker, sink, 65_100L, ref frameIdx, QitianCenter + new Vector2(0f, 5f), QitianCenter + new Vector2(0f, -5f),
                [shadowA, shadowB],
                [
                    new CombatEvent(CombatEventKind.ActionEffect, shadowAId, 11181u, 65_100L, 3, 3UL),
                    new CombatEvent(CombatEventKind.ActionEffect, shadowBId, 11181u, 65_100L, 4, 4UL)
                ]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HallwayRiverHikagiri_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(218f, 50f);
            var castPos = new Vector3(223f, 0f, 62f);
            VerifyAoeCases(script, OidRiverHikagiri, HallwayCenter, src, castPos,
            [
                (11381u, new Vector2(castPos.X, castPos.Z), 4f, HazardKind.Donut, 60f, 8f),
                (11380u, src, 3f, HazardKind.Circle, 6.45f, null),
                (11378u, src, 3f, HazardKind.Cone, 16.55f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var mob = MakeEntity(BossEntityId, OidRiverHikagiri, HallwayCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, HallwayCenter, HallwayCenter, [mob], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(HallwayCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(HallwayCenter + new Vector2(20f, 0f)));
            foreach (var aid in new[] { 11270u, 11378u, 11380u, 11381u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing Hallway owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

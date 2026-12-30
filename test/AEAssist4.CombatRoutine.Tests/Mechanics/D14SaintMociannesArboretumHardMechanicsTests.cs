using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d14saint_mociannes_arboretum_hard</c>
/// (Saint Mocianne's Arboretum (Hard), Territory 788, CFC 584):
/// covers all 3 bosses (Nullchu, Lakhamu, Tokkapchi) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 8 SimpleAoeComponent instances with explicit CN Lumina / FFLogs durations and origins
/// (including 7 SourceActor fixes and 12604u 8s CastLocation), StackWithCast 11850u suppressing
/// headmarker 62u and clearing on ActionEffect, Quagmire 139u / 12601u, three-bucket ownership,
/// and strict ID isolation from normal mode (d09saintmociannesarboretum, T511/C41).
/// </summary>
public sealed class D14SaintMociannesArboretumHardMechanicsTests
{
    private const uint TerritoryArboretumHard = 788u;
    private const uint OidNullchu = 0x242Fu;
    private const uint OidLakhamu = 0x2429u;
    private const uint OidTokkapchi = 0x242Bu;

    private static readonly Vector2 NullchuCenter = new(0f, -82.15f);
    private static readonly Vector2 LakhamuCenter = new(86.51f, -84.29f);
    private static readonly Vector2 TokkapchiCenter = new(352.63f, -350.73f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

    // Sample action IDs exclusively from normal mode d09saintmociannesarboretum (T511/C41).
    private static readonly uint[] NormalModeForbiddenActionIds =
    [
        417u, 4526u, 4532u, 4701u, 5237u, 5240u, 5243u, 5333u, 5350u, 5352u, 5355u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d14saint_hard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d14saint_mociannes_arboretum_hard",
            "scripts", "D14saintMociannesArboretumHardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d14saint_mociannes_arboretum_hard script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryArboretumHard, frameIdx++),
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

    private static void AssertNoNormalModeLeakage(EncounterMechanicSink sink)
    {
        foreach (var normalAid in NormalModeForbiddenActionIds)
            Assert.False(ContainsId(sink.EngineOwnedActionIds, normalAid), $"Normal-mode actionId {normalAid} leaked into Hard script");
    }

    [Fact]
    public void Boss1Nullchu_SimpleAoeStackHeadmarker62AndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d14saint_mociannes_arboretum_hard", script.DutyKey);
            Assert.Equal(TerritoryArboretumHard, script.TerritoryId);

            var src = new Vector2(-5f, -87f);
            var castPos = new Vector3(6f, 0f, -75f);
            VerifyAoeCases(script, OidNullchu, NullchuCenter, src, castPos,
            [
                (11849u, src, HazardKind.Cone, 3.3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidNullchu, NullchuCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, NullchuCenter + new Vector2(4f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 50_000L, ref frameIdx, NullchuCenter, NullchuCenter + new Vector2(4f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 11850u, 50_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(NullchuCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(NullchuCenter + new Vector2(25f, 0f)));
            Assert.True(sink.IsExpectedSoakActive(t0));
            Assert.Equal(AllyPlayerId, sink.ActiveStackGoalTargetId);

            foreach (var aid in new[] { 11848u, 11849u, 11850u, 11852u, 11853u, 11854u, 11855u, 11856u, 11857u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            foreach (var hm in new[] { 1u, 62u, 141u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing B1 owned headmarker {hm}");
            AssertNoNormalModeLeakage(sink);

            // StackWithCast must remain active through CastFinished and clear on ActionEffect.
            Step(script, tracker, sink, 54_700L, ref frameIdx, NullchuCenter, NullchuCenter + new Vector2(4f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 11850u, 54_700L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(AllyPlayerId, sink.ActiveStackGoalTargetId);

            Step(script, tracker, sink, 54_800L, ref frameIdx, NullchuCenter, NullchuCenter + new Vector2(4f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 11850u, 54_800L, 3, 3UL, TargetObjectId: AllyPlayerId)]);
            Assert.Equal(0UL, sink.ActiveStackGoalTargetId);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Lakhamu_SimpleAoesArenaAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(81f, -89f);
            var castPos = new Vector3(92f, 0f, -78f);
            VerifyAoeCases(script, OidLakhamu, LakhamuCenter, src, castPos,
            [
                (12591u, src, HazardKind.Donut, 2.5f),
                (12590u, src, HazardKind.Circle, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidLakhamu, LakhamuCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, LakhamuCenter, LakhamuCenter, [boss], []);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(LakhamuCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(LakhamuCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 12586u, 12587u, 12588u, 12590u, 12591u, 12593u, 12595u, 12596u, 12607u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 40u));
            AssertNoNormalModeLeakage(sink);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Tokkapchi_AllFiveSimpleAoesQuagmireAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(347f, -356f);
            var castPos = new Vector3(358f, 0f, -344f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidTokkapchi, TokkapchiCenter, src, castPos,
            [
                (13196u, src, HazardKind.Circle, 3f),
                (12576u, src, HazardKind.Circle, 5f),
                (12604u, castXZ, HazardKind.Cone, 8f),
                (12603u, castXZ, HazardKind.Donut, 5f),
                (12602u, src, HazardKind.Circle, 5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidTokkapchi, TokkapchiCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, TokkapchiCenter + new Vector2(5f, 0f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 60_000L, ref frameIdx, TokkapchiCenter, TokkapchiCenter + new Vector2(5f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 139u, 60_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(TokkapchiCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(TokkapchiCenter + new Vector2(25f, 0f)));
            foreach (var aid in new[] { 12576u, 12597u, 12598u, 12601u, 12602u, 12603u, 12604u, 12828u, 13196u, 13197u, 13216u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            AssertNoNormalModeLeakage(sink);

            var hasAllyQuagmire = false;
            var meta = sink.HazardMeta;
            for (var i = 0; i < meta.Length; i++)
            {
                if (meta[i].ActionId == 12601u)
                    hasAllyQuagmire = true;
            }
            Assert.True(hasAllyQuagmire);

            Step(script, tracker, sink, 65_100L, ref frameIdx, TokkapchiCenter, TokkapchiCenter + new Vector2(5f, 0f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 12601u, 65_100L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            var postMeta = sink.HazardMeta;
            for (var i = 0; i < postMeta.Length; i++)
                Assert.NotEqual(12601u, postMeta[i].ActionId);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

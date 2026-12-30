using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d09drowned_city_of_skalla</c> (The Drowned City of Skalla, Territory 1172, CFC 279):
/// covers all 3 bosses (Kelpie, The Old One, Hrodric PoisonTongue) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// three-bucket ownership, all 6 SimpleAoeComponent explicit CN Lumina durations and SourceActor origins
/// for ta=false/range=0 casts (9817u 3.5s, 9815u 4s, 9826u 3s, 9828u/9827u/9825u 5s), HydroPush/BloodyPuddle,
/// Shatterstone ownership, ChaosBaits headmarkers, and Gaze PostCastGraceSec lifecycle.
/// </summary>
public sealed class D09DrownedCityOfSkallaMechanicsTests
{
    private const uint TerritorySkalla = 1172u;
    private const uint OidKelpie = 0x1FABu;
    private const uint OidTheOldOne = 0x1FACu;
    private const uint OidHrodric = 0x1FAEu;

    private static readonly Vector2 KelpieCenter = new(-220f, 4f);
    private static readonly Vector2 OldOneCenter = new(115f, 4f);
    private static readonly Vector2 HrodricCenter = new(479f, 4f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d09skalla_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d09drowned_city_of_skalla", "scripts",
            "D09drownedCityOfSkallaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d09drowned_city_of_skalla script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritorySkalla, frameIdx++),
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
        (uint Aid, HazardKind Kind, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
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
            Assert.Equal("d09drowned_city_of_skalla", script.DutyKey);
            Assert.Equal(TerritorySkalla, script.TerritoryId);

            // Boss 1: Kelpie
            var tracker1 = new EncounterWorldTracker();
            var sink1 = new EncounterMechanicSink();
            ulong frameIdx1 = 1UL;
            Step(script, tracker1, sink1, 10_000L, ref frameIdx1, KelpieCenter, KelpieCenter,
                [MakeEntity(BossEntityId, OidKelpie, KelpieCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Rect, sink1.ArenaBounds.Kind);
            Assert.Equal(KelpieCenter, sink1.ArenaBounds.Center);
            Assert.Equal(14.5f, sink1.ArenaBounds.Param1);
            Assert.Equal(14.5f, sink1.ArenaBounds.Param2);
            uint[] b1Actions = [9755u, 9808u, 9809u, 9810u, 9813u];
            for (var i = 0; i < b1Actions.Length; i++)
                Assert.True(ContainsId(sink1.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 43u));
            Assert.True(ContainsId(sink1.EngineOwnedTetherIds, 3u));

            // Boss 2: The Old One
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            ulong frameIdx2 = 1UL;
            Step(script, tracker2, sink2, 20_000L, ref frameIdx2, OldOneCenter, OldOneCenter,
                [MakeEntity(BossEntityId, OidTheOldOne, OldOneCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink2.ArenaBounds.Kind);
            Assert.Equal(OldOneCenter, sink2.ArenaBounds.Center);
            Assert.Equal(20f, sink2.ArenaBounds.Param1);
            uint[] b2Actions = [9815u, 9817u, 9818u, 9819u, 9823u, 9824u];
            for (var i = 0; i < b2Actions.Length; i++)
                Assert.True(ContainsId(sink2.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");

            // Boss 3: Hrodric PoisonTongue
            var tracker3 = new EncounterWorldTracker();
            var sink3 = new EncounterMechanicSink();
            ulong frameIdx3 = 1UL;
            Step(script, tracker3, sink3, 30_000L, ref frameIdx3, HrodricCenter, HrodricCenter,
                [MakeEntity(BossEntityId, OidHrodric, HrodricCenter, currentTargetObjectId: AllyPlayerId)], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink3.ArenaBounds.Kind);
            Assert.Equal(HrodricCenter, sink3.ArenaBounds.Center);
            Assert.Equal(20f, sink3.ArenaBounds.Param1);
            uint[] b3Actions = [9825u, 9826u, 9827u, 9828u, 9829u, 9831u, 9832u, 9833u];
            for (var i = 0; i < b3Actions.Length; i++)
                Assert.True(ContainsId(sink3.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
            uint[] b3Icons = [28u, 121u, 122u];
            for (var i = 0; i < b3Icons.Length; i++)
                Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, b3Icons[i]), $"Missing B3 icon {b3Icons[i]}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2AndBoss3_AllSixSimpleAoeCasts_UseLuminaDurationsAndCorrectOrigins()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var b2Source = OldOneCenter + new Vector2(3f, -2f);
            var b2CastLoc = OldOneCenter + new Vector2(-10f, 8f);
            VerifyAoeCases(script, OidTheOldOne, OldOneCenter, b2Source, new Vector3(b2CastLoc.X, 0f, b2CastLoc.Y),
            [
                (9817u, HazardKind.Circle, b2Source, 3.5f),
                (9815u, HazardKind.Cone, b2CastLoc, 4f)
            ]);

            var b3Source = HrodricCenter + new Vector2(-4f, 3f);
            var b3CastLoc = HrodricCenter + new Vector2(9f, -7f);
            VerifyAoeCases(script, OidHrodric, HrodricCenter, b3Source, new Vector3(b3CastLoc.X, 0f, b3CastLoc.Y),
            [
                (9826u, HazardKind.Rect, b3CastLoc, 3f),
                (9828u, HazardKind.Circle, b3Source, 5f),
                (9827u, HazardKind.Cone, b3Source, 5f),
                (9825u, HazardKind.Cone, b3Source, 5f)
            ]);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1_BloodyPuddleBait_EmitsAllyCircleAndClearsOnActionEffect()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var allyPos = KelpieCenter + new Vector2(5f, -4f);
            var boss = MakeEntity(BossEntityId, OidKelpie, KelpieCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, KelpieCenter, allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 43u, 10_000L, seq++, 1UL, TargetObjectId: AllyPlayerId)]);

            var found = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 9813u)
                    continue;
                found = true;
                Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                Assert.Equal(4f, sink.Hazards[i].Param1);
                Assert.Equal(allyPos, sink.Hazards[i].Origin);
                Assert.Equal(t0 + 5f, sink.Hazards[i].EndSec, precision: 2);
            }
            Assert.True(found, "Expected Bloody Puddle (9813u) bait hazard on ally.");

            Step(script, tracker, sink, 11_000L, ref frameIdx, KelpieCenter, allyPos,
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 9813u, 11_000L, seq++, 2UL, TargetObjectId: AllyPlayerId)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(9813u, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_GazeAndChaosBaits_RespectGraceWindowAndClearOnCastFinished()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var allyPos = HrodricCenter + new Vector2(4f, 0f);
            var boss = MakeEntity(BossEntityId, OidHrodric, HrodricCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, allyPos, category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 10_000L, ref frameIdx, HrodricCenter, allyPos,
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 9829u, 10_000L, seq++, 1UL),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 121u, 10_000L, seq++, 2UL, TargetObjectId: AllyPlayerId)
                ]);
            Assert.Equal(1, sink.Gazes.Length);
            var foundDonut = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 9831u)
                    continue;
                foundDonut = true;
                Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                Assert.Equal(20f, sink.Hazards[i].Param1);
                Assert.Equal(10f, sink.Hazards[i].Param2);
            }
            Assert.True(foundDonut, "Expected Ring of Chaos (9831u) donut hazard on ally.");

            Step(script, tracker, sink, 11_000L, ref frameIdx, HrodricCenter, allyPos,
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 9829u, 11_000L, seq++, 3UL),
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 9831u, 11_000L, seq++, 4UL, TargetObjectId: AllyPlayerId)
                ]);
            // Gaze retains a 0.25s PostCastGraceSec window on CastFinished and clears once past grace.
            Assert.Equal(1, sink.Gazes.Length);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(9831u, sink.HazardMeta[i].ActionId);

            Step(script, tracker, sink, 12_000L, ref frameIdx, HrodricCenter, allyPos, [boss, ally], []);
            Assert.Equal(0, sink.Gazes.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

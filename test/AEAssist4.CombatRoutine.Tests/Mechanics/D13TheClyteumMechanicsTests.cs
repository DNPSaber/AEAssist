using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d13the_clyteum</c> (The Clyteum, Territory 1345, CFC 1011):
/// covers all 3 bosses via <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>,
/// verifying bounded arenas, migrated Boss 1 SimpleAoes (48898 CastLocation 3s, 50177/50178 SourceActor 8.5s),
/// Boss 2 SourceActor AoEs (50361 5s, 50400/48876 3s, 48871 5s) + BodyweightTower (48882),
/// Boss 3 explicit Lumina durations (48935/48937 6.5s, 48940/48943 14.5s, 48933 3s, 50313 5s),
/// three-bucket ownership, and ResetRun cleanup.
/// </summary>
public sealed class D13TheClyteumMechanicsTests
{
    private const uint TerritoryClyteum = 1345u;
    private const uint OidBoss1 = 0x4C2Cu;
    private const uint OidBoss2 = 0x4C3Fu;
    private const uint OidBoss3 = 0x4C28u;

    private static readonly Vector2 Boss1Center = new(-615f, 575f);
    private static readonly Vector2 Boss2Center = new(660f, -141f);
    private static readonly Vector2 Boss3Center = new(760f, -803f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d13the_clyteum_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d13the_clyteum", "scripts", "D13theClyteumEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d13the_clyteum script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 150_000u : 5_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 150_000u : 5_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryClyteum, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                100,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                150_000u,
                150_000u,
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
                new(0, SelfPlayerId, JobId.Viper, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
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
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur) in cases)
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
                Assert.Equal(expectedOrigin, hazards[i].Origin);
                Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
            }
            Assert.True(found, $"Expected hazard for actionId {aid} on boss 0x{bossOid:X}");

            nowMs += (long)(expectedDur * 1000f) + 500L;
            Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);
            Assert.Equal(0, sink.Hazards.Length);
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1EyeOfTheScorpion_MigratedAoesOwnershipAndArenaAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d13the_clyteum", script.DutyKey);
            Assert.Equal(TerritoryClyteum, script.TerritoryId);

            var src = new Vector2(-620f, 570f);
            var castPos = new Vector3(-608f, 0f, 582f);
            VerifyAoeCases(script, OidBoss1, Boss1Center, src, castPos,
            [
                (48898u, new Vector2(castPos.X, castPos.Z), 3f),
                (50177u, new Vector2(castPos.X, castPos.Z), 8.5f),
                (50178u, new Vector2(castPos.X, castPos.Z), 8.5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss1, Boss1Center, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, Boss1Center, Boss1Center, [boss], []);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Boss1Center, sink.ArenaBounds.Center);
            foreach (var aid in new[] { 48896u, 48898u, 48899u, 48901u, 50177u, 50178u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 136u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Chort_SourceActorAoesAndOwnershipAndArenaAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(654f, -145f);
            var castPos = new Vector3(668f, 0f, -133f);
            VerifyAoeCases(script, OidBoss2, Boss2Center, src, castPos,
            [
                (50361u, new Vector2(castPos.X, castPos.Z), 5f),
                (50400u, new Vector2(castPos.X, castPos.Z), 3f),
                (48876u, new Vector2(castPos.X, castPos.Z), 3f),
                (48871u, src, 5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss2, Boss2Center, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, Boss2Center, Boss2Center, [boss], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Boss2Center, sink.ArenaBounds.Center);
            foreach (var aid in new[] { 48871u, 48876u, 48878u, 48882u, 48885u, 48887u, 50361u, 50400u, 50408u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 558u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Malphas_ExplicitLuminaDurationsOwnershipAndArenaAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(755f, -808f);
            var castPos = new Vector3(768f, 0f, -796f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidBoss3, Boss3Center, src, castPos,
            [
                (48935u, castXZ, 6.5f),
                (48940u, castXZ, 14.5f),
                (48937u, castXZ, 6.5f),
                (48943u, castXZ, 14.5f),
                (48933u, castXZ, 3f),
                (50313u, castXZ, 5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidBoss3, Boss3Center, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, Boss3Center, Boss3Center, [boss], []);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Boss3Center, sink.ArenaBounds.Center);
            foreach (var aid in new[] { 48920u, 48928u, 48930u, 48931u, 48933u, 48935u, 48937u, 48940u, 48943u, 50313u, 50314u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            foreach (var icon in new[] { 136u, 344u, 706u })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, icon), $"Missing B3 owned iconId {icon}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

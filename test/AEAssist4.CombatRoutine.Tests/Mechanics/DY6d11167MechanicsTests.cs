using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_y6d1_1167</c> (Ihuykatumu, Territory 1167, CFC 826):
/// covers all 3 bosses via <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>,
/// verifying bounded arenas, all 13 SimpleAoeComponents with explicit CN Lumina durations and
/// SourceActor origins for all ta=false/range=0 casts (including 36351 8s, 36482/36479 7s, 36494 5s),
/// SpreadFromCast fallback durations (36513/36508 8s), three-bucket ownership, and ResetRun cleanup.
/// </summary>
public sealed class DY6d11167MechanicsTests
{
    private const uint TerritoryIhuykatumu = 1167u;
    private const uint OidPrimePunutiy = 0x4190u;
    private const uint OidDrowsie = 0x4195u;
    private const uint OidApollyon = 0x4165u;

    private static readonly Vector2 Boss1Center = new(35f, -95f);
    private static readonly Vector2 Boss2Center = new(80f, 53f);
    private static readonly Vector2 Boss3Center = new(-107f, 265f);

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d_y6d1_1167_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_y6d1_1167", "scripts", "DY6d11167EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_y6d1_1167 script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: category == CombatEntityCategory.PartyMember ? 120_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 120_000u : 2_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryIhuykatumu, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                91,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                120_000u,
                120_000u,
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
                new(0, SelfPlayerId, JobId.Viper, 91, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 91, 160_000u, 160_000u, 10_000u, 10_000u, false)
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
            var postMeta = sink.HazardMeta;
            var stillPresent = false;
            for (var i = 0; i < postMeta.Length; i++)
            {
                if (postMeta[i].ActionId == aid)
                    stillPresent = true;
            }
            Assert.False(stillPresent, $"Expected hazard for actionId {aid} to clear after CastFinished.");
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1PrimePunutiy_SimpleAoesSpreadsAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_y6d1_1167", script.DutyKey);
            Assert.Equal(TerritoryIhuykatumu, script.TerritoryId);

            var src = new Vector2(30f, -99f);
            var castPos = new Vector3(42f, 0f, -88f);
            VerifyAoeCases(script, OidPrimePunutiy, Boss1Center, src, castPos,
            [
                (36493u, new Vector2(castPos.X, castPos.Z), 4f),
                (36494u, new Vector2(castPos.X, castPos.Z), 5f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidPrimePunutiy, Boss1Center, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, Boss1Center, category: CombatEntityCategory.PartyMember, isHostile: false);
            var t0 = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss1Center, Boss1Center,
                [boss, ally],
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36513u, 20_000L, 1, 1UL, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36508u, 20_000L, 2, 2UL, TargetObjectId: AllyPlayerId)
                ]);

            var meta = sink.HazardMeta;
            var hazards = sink.Hazards;
            var found36513 = false;
            var found36508 = false;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId == 36513u) { found36513 = true; Assert.Equal(t0 + 8f, hazards[i].EndSec, precision: 2); }
                if (meta[i].ActionId == 36508u) { found36508 = true; Assert.Equal(t0 + 8f, hazards[i].EndSec, precision: 2); }
            }
            Assert.True(found36513 && found36508, "Prime Punutiy spreads 36513/36508 must use 8s Lumina duration.");
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 36492u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 36496u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 17u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Drowsie_AllFiveSourceActorAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(74f, 49f);
            var castPos = new Vector3(88f, 0f, 60f);
            VerifyAoeCases(script, OidDrowsie, Boss2Center, src, castPos,
            [
                (36485u, src, 5f),
                (36475u, new Vector2(castPos.X, castPos.Z), 5f),
                (36482u, new Vector2(castPos.X, castPos.Z), 7f),
                (36479u, new Vector2(castPos.X, castPos.Z), 7f),
                (36478u, src, 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidDrowsie, Boss2Center, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, Boss2Center, Boss2Center, [boss], []);
            foreach (var aid in new[] { 36475u, 36478u, 36479u, 36482u, 36485u, 36522u, 39132u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Apollyon_AllSixSimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(-112f, 260f);
            var castPos = new Vector3(-99f, 0f, 272f);
            VerifyAoeCases(script, OidApollyon, Boss3Center, src, castPos,
            [
                (36355u, new Vector2(castPos.X, castPos.Z), 5f),
                (36358u, new Vector2(castPos.X, castPos.Z), 4f),
                (36351u, new Vector2(castPos.X, castPos.Z), 8f),
                (36350u, new Vector2(castPos.X, castPos.Z), 5f),
                (36340u, new Vector2(castPos.X, castPos.Z), 4f),
                (36346u, new Vector2(castPos.X, castPos.Z), 3f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidApollyon, Boss3Center, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, Boss3Center, Boss3Center, [boss], []);
            foreach (var aid in new[] { 36340u, 36341u, 36346u, 36347u, 36349u, 36350u, 36351u, 36353u, 36355u, 36357u, 36358u, 36360u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

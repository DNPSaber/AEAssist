using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for reworked d_s1d2_1041 (Brayflox's Longstop, Territory 1041 / CFC 8):
/// all 4 bosses bounded (zero Unbounded), all 10 SimpleAoe durations (incl. 9.0s 28658u, 5.0s 28657u,
/// 0.5s 985u, 2.5s 448u, 3.5s 982u) and SourceActor origins verified against CN Lumina,
/// both cleaves restricted to their boss OIDs, ResetRun cleanup, and zero d22brayfloxslongstophard leaks.
/// </summary>
public sealed class DS1d21041MechanicsTests
{
    private const uint TerritoryBrayflox = 1041u;

    private const uint OidPelican = 0x1A7u;
    private const uint OidInfernoDrake = 0x3DEu;
    private const uint OidTempestBiast = 0x3DFu;
    private const uint OidHellbender = 0x1ABu;
    private const uint OidQueerBubble = 0x428u;
    private const uint OidAiatar = 0x38C5u;

    private const uint AidPelicanCone1 = 505u;
    private const uint AidPelicanCone2 = 506u;
    private const uint AidPelicanCone3 = 508u;
    private const uint AidDrakeCleave = 984u;
    private const uint AidDrakeCone = 985u;
    private const uint AidHellbenderTouchdown = 564u;
    private const uint AidHellbenderCleave = 980u;
    private const uint AidHellbenderCircle = 982u;
    private const uint AidHellbenderCone = 448u;
    private const uint AidHellbenderBreath = 29618u;
    private const uint AidAiatarSlime = 28657u;
    private const uint AidAiatarBurst = 28658u;
    private const uint AidAiatarTankBuster = 28659u;
    private const uint AidAiatarBreath = 28660u;

    // Hard mode (d22brayfloxslongstophard, Territory 362 / CFC 20) IDs that must never leak.
    private static readonly uint[] HardModeActionIds = [1918u, 1921u, 1923u, 1924u, 1930u, 1931u, 1939u, 1940u, 2182u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;
    private static ulong _eventSeq = 1UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_1041_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_s1d2_1041", "scripts", "DS1d21041EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Brayflox script compile failed: {loaded.ErrorSummary}");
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

    private static CombatEvent MakeEvent(CombatEventKind kind, long nowMs, ulong actorId, ulong targetId, uint actionId, ushort ordinal, Vector3? effectPos = null) =>
        new(kind, actorId, actionId, nowMs, ordinal, _eventSeq++, targetId) { EffectPositionYalms = effectPos };

    private static CombatFrame BuildFrame(long nowMs, ref ulong frameIdx, Vector2 playerXZ, EntitySnapshot[] entities, CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(1, SelfPlayerId, JobId.Paladin, 32, 4_000u, 4_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(2, AllyPlayerId, JobId.WhiteMage, 32, 3_000u, 3_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 5f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 32,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            4_000u, 4_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryBrayflox, frameIdx++),
            player,
            new CurrentTargetSnapshot(BossEntityId),
            party,
            entities,
            Array.Empty<StatusSnapshot>(),
            null,
            Array.Empty<ActionStateSnapshot>(),
            default,
            default,
            batch,
            default,
            default,
            default);
    }

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule activeModule)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, entities, events);
        activeModule = script.SyncActiveBoss(in frame)!;
        Assert.NotNull(activeModule);
        var world = tracker.ProcessFrame(in frame, activeModule);
        sink.BeginFrame(world.NowSec);
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        return world.NowSec;
    }

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, Vector2 xz, ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 2f, 0f,
            false, false, null, null,
            true, true, false, true, 50_000u, 50_000u, 10_000u, 10_000u, targetId);

    [Fact]
    public void AllFourBosses_HaveBoundedArenas_AndNoHardModeLeaks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(4, multi.BossStageCount);
            Assert.Equal(TerritoryBrayflox, multi.TerritoryId);

            (uint oid, Vector2 center, ArenaShape shape)[] bosses =
            [
                (OidPelican, new Vector2(113.89f, -14.455f), ArenaShape.Circle),
                (OidInfernoDrake, new Vector2(-7.15f, -86.065f), ArenaShape.Circle),
                (OidHellbender, new Vector2(-111.88f, -33.945f), ArenaShape.Circle),
                (OidAiatar, new Vector2(-26f, -236f), ArenaShape.CustomDiff),
            ];

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var nowMs = 1_000L;
            foreach (var b in bosses)
            {
                multi.ResetRun();
                tracker.Reset();
                Step(multi, tracker, sink, nowMs, ref frameIdx, b.center, [MakeEnemy(BossEntityId, b.oid, b.center)], Array.Empty<CombatEvent>(), out var active);
                Assert.NotEqual(ArenaShape.Unbounded, active.DefaultBounds.Shape);
                Assert.Equal(b.shape, active.DefaultBounds.Shape);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(b.center));
                foreach (var bad in HardModeActionIds)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"d22 hard-mode action {bad} must not leak into d_s1d2_1041");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllFourBosses_ExplicitDurationsSourceActorAndScopedCleaves()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Pelican 505u (3.0s SourceActor).
            var b1Pos = new Vector2(113.89f, -14.455f);
            var b1 = MakeEnemy(BossEntityId, OidPelican, b1Pos, targetId: AllyPlayerId);
            var evPel = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidPelicanCone1, 0, new Vector3(120f, 0f, -5f));
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, b1Pos, [b1], [evPel], out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPelicanCone1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPelicanCone2));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPelicanCone3));
            var foundPel = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidPelicanCone1)
                {
                    foundPel = true;
                    Assert.Equal(b1Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b1Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundPel, "505u must emit at SourceActor with 3.0s duration");

            // Boss 2: Inferno Drake 985u (0.5s SourceActor), 984u cleave restricted to 0x3DEu.
            multi.ResetRun();
            tracker.Reset();
            var b2Pos = new Vector2(-7.15f, -86.065f);
            var b2 = MakeEnemy(BossEntityId, OidInfernoDrake, b2Pos, targetId: AllyPlayerId);
            var biast = MakeEnemy(AddEntityId, OidTempestBiast, new Vector2(0f, -80f), targetId: AllyPlayerId);
            var evCone = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, BossEntityId, AidDrakeCone, 0, new Vector3(5f, 0f, -75f));
            nowSec = Step(multi, tracker, sink, 3_000L, ref frameIdx, b2Pos, [b2, biast], [evCone], out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDrakeCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDrakeCone));
            var foundCone = false;
            var bossCleave = 0;
            var addCleave = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidDrakeCone)
                {
                    foundCone = true;
                    Assert.Equal(b2Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b2Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 0.2f, 0.8f);
                }
                else if (aid == AidDrakeCleave)
                {
                    if (sink.Hazards[i].OwnerEntityId == BossEntityId)
                    {
                        Assert.InRange(Vector2.Distance(sink.Hazards[i].Origin, b2Pos), 0f, 0.5f);
                        bossCleave++;
                    }
                    else
                    {
                        addCleave++;
                    }
                }
            }
            Assert.True(foundCone, "985u must emit at SourceActor with 0.5s duration");
            Assert.Equal(1, bossCleave);
            Assert.Equal(0, addCleave);

            // Boss 3: Hellbender 448u (2.5s SA), 982u (3.5s SA), 980u cleave restricted to 0x1ABu, Touchdown 564u owned.
            multi.ResetRun();
            tracker.Reset();
            var b3Pos = new Vector2(-111.88f, -33.945f);
            var b3 = MakeEnemy(BossEntityId, OidHellbender, b3Pos, targetId: AllyPlayerId);
            var bubble = MakeEnemy(AddEntityId, OidQueerBubble, new Vector2(-104f, -30f), targetId: AllyPlayerId);
            var ev448 = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidHellbenderCone, 0, new Vector3(-99f, 0f, -20f));
            var ev982 = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidHellbenderCircle, 1, new Vector3(-99f, 0f, -20f));
            nowSec = Step(multi, tracker, sink, 5_000L, ref frameIdx, b3Pos, [b3, bubble], [ev448, ev982], out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHellbenderBreath));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHellbenderTouchdown));
            var found448 = false;
            var found982 = false;
            var hbBossCleave = 0;
            var hbAddCleave = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidHellbenderCone)
                {
                    found448 = true;
                    Assert.Equal(b3Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.1f, 2.8f);
                }
                else if (aid == AidHellbenderCircle)
                {
                    found982 = true;
                    Assert.Equal(b3Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 3.1f, 3.8f);
                }
                else if (aid == AidHellbenderCleave)
                {
                    if (sink.Hazards[i].OwnerEntityId == BossEntityId)
                    {
                        // 980u (Bogball, CT=2, range=25, er=6) uses originAtTarget: true -> centered on resolvedTarget.PosXZ (AllyPlayerId = b3Pos + (5, 0)).
                        var allyPos = b3Pos + new Vector2(5f, 0f);
                        Assert.InRange(Vector2.Distance(sink.Hazards[i].Origin, allyPos), 0f, 0.5f);
                        hbBossCleave++;
                    }
                    else
                    {
                        hbAddCleave++;
                    }
                }
            }
            Assert.True(found448, "448u must emit at SourceActor with 2.5s duration");
            Assert.True(found982, "982u must emit at SourceActor with 3.5s duration");
            Assert.Equal(1, hbBossCleave);
            Assert.Equal(0, hbAddCleave);

            // Boss 4: Aiatar 28658u (9.0s SA), 28657u (5.0s SA), 28660u (3.0s SA), 28659u TB hint, ResetRun clears.
            multi.ResetRun();
            tracker.Reset();
            var b4Pos = new Vector2(-26f, -236f);
            var b4 = MakeEnemy(BossEntityId, OidAiatar, b4Pos, targetId: AllyPlayerId);
            var evBurst = MakeEvent(CombatEventKind.CastStarted, 7_000L, BossEntityId, BossEntityId, AidAiatarBurst, 0, new Vector3(-12f, 0f, -220f));
            var evSlime = MakeEvent(CombatEventKind.CastStarted, 7_000L, BossEntityId, BossEntityId, AidAiatarSlime, 1, new Vector3(-12f, 0f, -220f));
            nowSec = Step(multi, tracker, sink, 7_000L, ref frameIdx, b4Pos, [b4], [evBurst, evSlime], out var b4Mod);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAiatarBreath));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAiatarTankBuster));
            var foundBurst = false;
            var foundSlime = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidAiatarBurst)
                {
                    foundBurst = true;
                    Assert.Equal(b4Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 8.5f, 9.5f);
                }
                else if (aid == AidAiatarSlime)
                {
                    foundSlime = true;
                    Assert.Equal(b4Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 4.5f, 5.5f);
                }
            }
            Assert.True(foundBurst, "28658u must emit at SourceActor with 9.0s duration");
            Assert.True(foundSlime, "28657u must emit at SourceActor with 5.0s duration");

            b4Mod.ResetRun();
            Step(multi, tracker, sink, 8_000L, ref frameIdx, b4Pos, [b4], Array.Empty<CombatEvent>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

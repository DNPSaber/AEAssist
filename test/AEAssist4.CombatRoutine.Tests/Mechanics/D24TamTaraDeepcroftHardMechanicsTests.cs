using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d24tamtaradeepcrofthard (The Tam-Tara Deepcroft (Hard), Territory 373 / CFC 24):
/// all 3 bosses bounded (zero Unbounded), explicit Lumina durations (3.0s 2397u, 2.5s 2407u/2406u) and
/// SourceActor origins, all 3 cleaves restricted to their boss OIDs, ResetRun cleanup,
/// and strict isolation from normal d_f1d1_1037 (Territory 1037 / CFC 2).
/// </summary>
public sealed class D24TamTaraDeepcroftHardMechanicsTests
{
    private const uint TerritoryTamTaraHard = 373u;

    private const uint OidLiavinne = 0xBEAu;
    private const uint OidSpareBody = 0xBEDu;
    private const uint OidAvere = 0xBF3u;
    private const uint OidCrawlerAdd = 0xBF0u;

    private const uint AidLiavinneCleave = 2389u;
    private const uint AidLiavinneRaidwide = 2393u;
    private const uint AidSpareCleave = 2396u;
    private const uint AidSpareCloud = 2397u;
    private const uint AidSpareRaidwide = 2398u;
    private const uint AidAvereRaidwide = 2402u;
    private const uint AidAvereCleave = 2403u;
    private const uint AidAvereNova = 2406u;
    private const uint AidAvereEye = 2407u;

    // Normal mode (d_f1d1_1037, Territory 1037 / CFC 2) IDs that must never leak.
    private static readonly uint[] NormalModeActionIds = [912u, 987u];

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d24tt_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d24tamtaradeepcrofthard", "scripts", "D24tamtaradeepcrofthardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Tam-Tara Hard script compile failed: {loaded.ErrorSummary}");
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
            new(1, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(2, AllyPlayerId, JobId.WhiteMage, 50, 8_000u, 8_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 6f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 50,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            10_000u, 10_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryTamTaraHard, frameIdx++),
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
            true, true, false, true, 100_000u, 100_000u, 10_000u, 10_000u, targetId);

    [Fact]
    public void AllThreeBosses_HaveBoundedArenas_AndNoNormalModeLeaks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, multi.BossStageCount);
            Assert.Equal(TerritoryTamTaraHard, multi.TerritoryId);

            (uint oid, Vector2 center, ArenaShape shape)[] bosses =
            [
                (OidLiavinne, new Vector2(34f, 91f), ArenaShape.ComplexPolygon),
                (OidSpareBody, new Vector2(88.1f, -41.2f), ArenaShape.Circle),
                (OidAvere, new Vector2(-50.95f, -12.13f), ArenaShape.Circle),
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
                foreach (var bad in NormalModeActionIds)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"Normal d_f1d1_1037 action {bad} must not leak into d24");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllThreeBosses_DurationsOriginsAndScopedCleaves()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Liavinne 2389u cleave restricted to 0xBEAu.
            var b1Pos = new Vector2(34f, 91f);
            var b1 = MakeEnemy(BossEntityId, OidLiavinne, b1Pos, targetId: AllyPlayerId);
            var b1Add = MakeEnemy(AddEntityId, OidCrawlerAdd, new Vector2(40f, 96f), targetId: AllyPlayerId);
            Step(multi, tracker, sink, 1_000L, ref frameIdx, b1Pos, [b1, b1Add], Array.Empty<CombatEvent>(), out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLiavinneCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLiavinneRaidwide));
            var bossCleave = 0;
            var addCleave = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != AidLiavinneCleave)
                    continue;
                if (Vector2.Distance(sink.Hazards[i].Origin, b1Pos) < 0.5f)
                    bossCleave++;
                else
                    addCleave++;
            }
            Assert.Equal(1, bossCleave);
            Assert.Equal(0, addCleave);

            // Boss 2: Spare Body 2397u (3.0s CastLocation), 2396u cleave restricted to 0xBEDu.
            multi.ResetRun();
            tracker.Reset();
            var b2Pos = new Vector2(88.1f, -41.2f);
            var b2 = MakeEnemy(BossEntityId, OidSpareBody, b2Pos, targetId: AllyPlayerId);
            var evCloud = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, BossEntityId, AidSpareCloud, 0, new Vector3(84f, 0f, -38f));
            var nowSec = Step(multi, tracker, sink, 3_000L, ref frameIdx, b2Pos, [b2], [evCloud], out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSpareCloud));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSpareCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSpareRaidwide));
            var foundCloud = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSpareCloud)
                {
                    foundCloud = true;
                    Assert.Equal(84f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(-38f, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundCloud, "2397u must emit at CastLocation with 3.0s duration");

            // Boss 3: Avere Bravearm 2407u (2.5s CL), 2406u (2.5s SA), 2403u cleave only 0xBF3u, ResetRun clears cast AoEs.
            multi.ResetRun();
            tracker.Reset();
            var b3Pos = new Vector2(-50.95f, -12.13f);
            var b3 = MakeEnemy(BossEntityId, OidAvere, b3Pos, targetId: AllyPlayerId);
            var b3Add = MakeEnemy(AddEntityId, OidCrawlerAdd, new Vector2(-44f, -8f), targetId: AllyPlayerId);
            var evEye = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidAvereEye, 0, new Vector3(-54f, 0f, -15f));
            var evNova = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidAvereNova, 1, new Vector3(-30f, 0f, 0f));
            nowSec = Step(multi, tracker, sink, 5_000L, ref frameIdx, b3Pos, [b3, b3Add], [evEye, evNova], out var b3Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAvereRaidwide));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAvereCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAvereNova));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAvereEye));

            var foundEye = false;
            var foundNova = false;
            var b3BossCleave = 0;
            var b3AddCleave = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidAvereEye)
                {
                    foundEye = true;
                    Assert.Equal(-54f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(-15f, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.1f, 2.8f);
                }
                else if (aid == AidAvereNova)
                {
                    foundNova = true;
                    Assert.Equal(b3Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b3Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.1f, 2.8f);
                }
                else if (aid == AidAvereCleave)
                {
                    if (Vector2.Distance(sink.Hazards[i].Origin, b3Pos) < 0.5f)
                        b3BossCleave++;
                    else
                        b3AddCleave++;
                }
            }
            Assert.True(foundEye, "2407u must emit at CastLocation with 2.5s duration");
            Assert.True(foundNova, "2406u must emit at SourceActor with 2.5s duration");
            Assert.Equal(1, b3BossCleave);
            Assert.Equal(0, b3AddCleave);

            b3Mod.ResetRun();
            Step(multi, tracker, sink, 6_000L, ref frameIdx, b3Pos, [b3], Array.Empty<CombatEvent>(), out _);
            // Persistent 2403u cleave re-emits for live boss targeting AllyPlayerId; cast AoEs (2407u/2406u) are cleared.
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(AidAvereCleave, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

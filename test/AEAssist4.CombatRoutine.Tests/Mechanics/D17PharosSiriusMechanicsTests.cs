using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d17pharossirius (Pharos Sirius, Territory 160 / CFC 17):
/// all 4 bosses bounded (zero Unbounded), explicit Lumina cast durations and SourceActor origins,
/// Zu cleave restricted to 0x8F4u, Siren Mitigation IDs (1483u/1486u) explicitly owned,
/// ResetRun cleanup, and strict isolation from d10pharossiriushard (Territory 510).
/// </summary>
public sealed class D17PharosSiriusMechanicsTests
{
    private const uint TerritoryPharos = 160u;

    private const uint OidSymond = 0x8FBu;
    private const uint OidZu = 0x8F4u;
    private const uint OidZuEgg = 0x8F7u;
    private const uint OidTyrant = 0x918u;
    private const uint OidSiren = 0x8EFu;

    private const uint AidSymondSlash = 1502u;
    private const uint AidSymondRain = 1542u;
    private const uint AidSymondSpit = 1499u;
    private const uint AidSymondShot = 1498u;
    private const uint AidZuCleave = 1488u;
    private const uint AidZuStorm = 1494u;
    private const uint AidZuRaidwide1 = 1491u;
    private const uint AidZuRaidwide2 = 1543u;
    private const uint AidTyrantStatic = 1674u;
    private const uint AidTyrantRaidwide = 1672u;
    private const uint AidSirenCleave = 1482u;
    private const uint AidSirenBanished = 1483u;
    private const uint AidSirenDive = 1484u;
    private const uint AidSirenLunatic = 1485u;
    private const uint AidSirenTorment = 1486u;
    private const uint AidSirenDeathSong = 1487u;
    private const uint AidSirenKnock = 1658u;

    // Hard mode (d10pharossiriushard, Territory 510) action IDs that must never leak.
    private static readonly uint[] HardModeActionIds = [5307u, 5309u, 5310u, 5312u, 5314u, 5317u, 5318u, 5319u, 5320u, 5322u, 5323u, 5326u, 5327u, 5329u, 5331u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d17_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d17pharossirius", "scripts", "D17pharossiriusEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Pharos Sirius script compile failed: {loaded.ErrorSummary}");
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
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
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
            new CombatFrameHeader(nowMs, TerritoryPharos, frameIdx++),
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

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, Vector2 xz, uint castActionId = 0u, long castRemainingMs = 0L, Vector3? castLocation = null, ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 2f, 0f,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            true, true, false, true, 100_000u, 100_000u, 10_000u, 10_000u, targetId)
        {
            CastLocation = castLocation
        };

    [Fact]
    public void AllFourBosses_HaveBoundedCircleArenas_AndNoHardModeLeaks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(4, multi.BossStageCount);
            Assert.Equal(TerritoryPharos, multi.TerritoryId);

            (uint oid, Vector2 center, float radius)[] bosses =
            [
                (OidSymond, new Vector2(42f, -56f), 20f),
                (OidZu, Vector2.Zero, 21f),
                (OidTyrant, Vector2.Zero, 21f),
                (OidSiren, Vector2.Zero, 22.5f),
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
                Assert.Equal(ArenaShape.Circle, active.DefaultBounds.Shape);
                Assert.Equal(b.center.X, active.DefaultBounds.CenterXZ.X, 2);
                Assert.Equal(b.center.Y, active.DefaultBounds.CenterXZ.Y, 2);
                Assert.Equal(b.radius, active.DefaultBounds.HalfWidthOrRadius, 2);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(b.center));

                foreach (var bad in HardModeActionIds)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"Hard-mode action {bad} must not leak into d17");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Symond_Zu_Tyrant_And_Siren_ExplicitDurationsOriginsAndOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Symond 1499u (1.0s CastLocation), 1498u (2.2s SourceActor), 1502u KB.
            var b1Pos = new Vector2(42f, -56f);
            var symond = MakeEnemy(BossEntityId, OidSymond, b1Pos, castActionId: AidSymondShot, castRemainingMs: 2_200L, castLocation: new Vector3(50f, 0f, -45f));
            var evShot = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidSymondShot, 0, new Vector3(50f, 0f, -45f));
            var evSpit = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidSymondSpit, 1, new Vector3(44f, 0f, -52f));
            var evSlash = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidSymondSlash, 2);
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, b1Pos, [symond], [evShot, evSpit, evSlash], out var b1Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSymondSlash));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSymondRain));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSymondSpit));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSymondShot));

            var foundShot = false;
            var foundSpit = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSymondShot)
                {
                    foundShot = true;
                    Assert.Equal(b1Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b1Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 1.8f, 2.5f);
                }
                else if (sink.HazardMeta[i].ActionId == AidSymondSpit)
                {
                    foundSpit = true;
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 0.7f, 1.4f);
                }
            }
            Assert.True(foundShot, "1498u must anchor at SourceActor with 2.2s duration");
            Assert.True(foundSpit, "1499u must emit with 1.0s duration");
            Assert.True(sink.Knockbacks.Length > 0);
            b1Mod.ResetRun();

            // Boss 2: Zu 1494u (1.2s), 1488u cleave restricted to 0x8F4u (not egg 0x8F7u).
            multi.ResetRun();
            tracker.Reset();
            var egg = MakeEnemy(AddEntityId, OidZuEgg, new Vector2(5f, 5f), targetId: BossEntityId);
            var zu = MakeEnemy(BossEntityId, OidZu, Vector2.Zero, targetId: AddEntityId);
            var evStorm = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, BossEntityId, AidZuStorm, 0, new Vector3(3f, 0f, 3f));
            nowSec = Step(multi, tracker, sink, 3_000L, ref frameIdx, new Vector2(0f, -10f), [zu, egg], [evStorm], out _);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuStorm));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuRaidwide1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuRaidwide2));
            var foundStorm = false;
            var eggCleaveFound = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidZuStorm)
                {
                    foundStorm = true;
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 0.8f, 1.5f);
                }
                else if (sink.HazardMeta[i].ActionId == AidZuCleave && Vector2.Distance(sink.Hazards[i].Origin, new Vector2(5f, 5f)) < 0.5f)
                {
                    eggCleaveFound = true;
                }
            }
            Assert.True(foundStorm, "1494u Sonic Storm must emit with 1.2s duration");
            Assert.False(eggCleaveFound, "Egg add must not emit Zu's 1488u cleave");

            // Boss 3: Tyrant 1674u (3.0s SourceActor).
            multi.ResetRun();
            tracker.Reset();
            var tyrant = MakeEnemy(BossEntityId, OidTyrant, Vector2.Zero, castActionId: AidTyrantStatic, castRemainingMs: 3_000L, castLocation: new Vector3(10f, 0f, 10f));
            var evStatic = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidTyrantStatic, 0, new Vector3(10f, 0f, 10f));
            nowSec = Step(multi, tracker, sink, 5_000L, ref frameIdx, Vector2.Zero, [tyrant], [evStatic], out _);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTyrantStatic));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTyrantRaidwide));
            var foundStatic = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidTyrantStatic)
                {
                    foundStatic = true;
                    Assert.Equal(0f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(0f, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundStatic, "1674u must emit from SourceActor with 3.0s duration");

            // Boss 4: Siren owns Mitigation IDs 1483u/1486u, 1487u Donut (3.0s SourceActor), and ResetRun clears.
            multi.ResetRun();
            tracker.Reset();
            var siren = MakeEnemy(BossEntityId, OidSiren, Vector2.Zero, castActionId: AidSirenDeathSong, castRemainingMs: 3_000L, castLocation: new Vector3(12f, 0f, 12f));
            var evDeath = MakeEvent(CombatEventKind.CastStarted, 7_000L, BossEntityId, BossEntityId, AidSirenDeathSong, 0, new Vector3(12f, 0f, 12f));
            nowSec = Step(multi, tracker, sink, 7_000L, ref frameIdx, Vector2.Zero, [siren], [evDeath], out var b4Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenBanished));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenDive));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenLunatic));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenTorment));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenDeathSong));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSirenKnock));

            var foundDonut = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSirenDeathSong)
                {
                    foundDonut = true;
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.Equal(30f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(4f, sink.Hazards[i].Param2, 2);
                    Assert.Equal(0f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(0f, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundDonut, "1487u donut must emit from SourceActor with 3.0s duration");

            b4Mod.ResetRun();
            Step(multi, tracker, sink, 8_000L, ref frameIdx, Vector2.Zero, [MakeEnemy(BossEntityId, OidSiren, Vector2.Zero)], Array.Empty<CombatEvent>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

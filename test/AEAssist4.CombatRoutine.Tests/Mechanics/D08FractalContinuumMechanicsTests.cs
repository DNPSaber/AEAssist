using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d08fractalcontinuum (The Fractal Continuum, Territory 430 / CFC 35):
/// all 9 stages bounded and disjoint (zero Unbounded), explicit Lumina durations and SourceActor origins,
/// Boss 1 Phantom Ray / Boss 2 Minotaur (3975u left to AutoHazardSensor, 3972u KB) / Boss 3 The Curator
/// (3981u raidwide, 3985u 3.0s circle, 3977u cleave, Status 723 cleanse), and strict isolation from d11fractalcontinuumhard.
/// </summary>
public sealed class D08FractalContinuumMechanicsTests
{
    private const uint TerritoryFractal = 430u;

    private const uint OidDreadnaught = 0x1020u;
    private const uint OidManikin = 0x101Du;
    private const uint OidPhantomRay = 0x1012u;
    private const uint OidNaga = 0x1023u;
    private const uint OidMinotaur = 0x1013u;
    private const uint OidVioletUnit = 0x1E990Fu;
    private const uint OidEmeraldUnit = 0x1E990Eu;
    private const uint OidCrimsonUnit = 0x1E9910u;
    private const uint OidCurator = 0x1018u;

    private const uint AidDreadSweep = 4556u;
    private const uint AidManikinRect = 1135u;
    private const uint AidManikinCone = 720u;
    private const uint AidPhantomTankBuster = 3962u;
    private const uint AidPhantomCone = 3965u;
    private const uint AidPhantomCircle = 3968u;
    private const uint AidNagaCone = 3027u;
    private const uint AidNagaIce = 2144u;
    private const uint AidNagaThunder = 2145u;
    private const uint AidMinotaurSwing = 3971u;
    private const uint AidMinotaurSwipe = 3969u;
    private const uint AidMinotaurSpin = 3970u;
    private const uint AidMinotaurRoarKb = 3972u;
    private const uint AidMinotaurBigSpinAuto = 3975u;
    private const uint AidCtrlCircle = 3987u;
    private const uint AidCtrlCannon = 3988u;
    private const uint AidEmeraldExhaust = 1427u;
    private const uint AidCrimsonSlice = 2705u;
    private const uint AidCrimsonHand = 2706u;
    private const uint AidCuratorCleave = 3977u;
    private const uint AidCuratorEducator = 3981u;
    private const uint AidCuratorSeed = 3985u;

    private const uint SidAlmagestBomb = 723u;

    // Hard mode (d11fractalcontinuumhard, Territory 743) IDs that must never leak into d08.
    private static readonly uint[] HardModeActionIds = [10130u, 10131u, 10132u, 10133u, 10150u, 10152u, 10157u, 10159u, 10162u, 10173u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0100UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d08_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d08fractalcontinuum", "scripts", "D08fractalcontinuumEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Fractal script compile failed: {loaded.ErrorSummary}");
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

    private static CombatFrame BuildFrame(long nowMs, ref ulong frameIdx, Vector2 playerXZ, EntitySnapshot[] entities, CombatEvent[] events, StatusSnapshot[] statuses)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(1, SelfPlayerId, JobId.Paladin, 60, 20_000u, 20_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 60,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            20_000u, 20_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryFractal, frameIdx++),
            player,
            new CurrentTargetSnapshot(BossEntityId),
            party,
            entities,
            statuses,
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
        StatusSnapshot[] statuses,
        out EncounterModule activeModule)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, entities, events, statuses);
        activeModule = script.SyncActiveBoss(in frame)!;
        Assert.NotNull(activeModule);
        var world = tracker.ProcessFrame(in frame, activeModule);
        sink.BeginFrame(world.NowSec);
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        return world.NowSec;
    }

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, Vector2 xz, uint castActionId = 0u, long castRemainingMs = 0L, Vector3? castLocation = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 2f, 0f,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            true, true, false, true, 100_000u, 100_000u, 10_000u, 10_000u, BossEntityId)
        {
            CastLocation = castLocation
        };

    [Fact]
    public void AllNineStages_AreBounded_AndDisjointFromBossArenas()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(9, multi.BossStageCount);
            Assert.Equal(TerritoryFractal, multi.TerritoryId);

            (Vector2 pos, uint oid, ArenaShape shape, Vector2 mustContain, string label)[] probes =
            [
                (new Vector2(228.8f, 68.5f), OidDreadnaught, ArenaShape.Rect, new Vector2(228.8f, 68.5f), "dreadnaught"),
                (new Vector2(210f, 22f), OidManikin, ArenaShape.Rect, new Vector2(202f, 18.8f), "manikin"),
                (new Vector2(121.86f, 45.37f), OidPhantomRay, ArenaShape.Circle, new Vector2(121.86f, 45.37f), "boss1_phantom_ray"),
                (new Vector2(-340f, 115f), OidNaga, ArenaShape.Rect, new Vector2(-345.9f, 125.6f), "naga"),
                (new Vector2(-160.63f, 91.32f), OidMinotaur, ArenaShape.Circle, new Vector2(-160.63f, 91.32f), "boss2_minotaur"),
                (new Vector2(-2.5f, -196.7f), OidVioletUnit, ArenaShape.Rect, new Vector2(-2.5f, -196.7f), "violet_unit"),
                (new Vector2(125f, -420f), OidEmeraldUnit, ArenaShape.Rect, new Vector2(134.7f, -409.7f), "emerald_east"),
                (new Vector2(-125f, -420f), OidCrimsonUnit, ArenaShape.Rect, new Vector2(-135.4f, -411.4f), "crimson_west"),
                (new Vector2(0f, -350f), OidCurator, ArenaShape.Rect, new Vector2(0f, -350f), "boss3_curator"),
            ];

            ulong frameIdx = 1UL;
            var nowMs = 1_000L;
            foreach (var p in probes)
            {
                multi.ResetRun();
                var emptyFrame = BuildFrame(nowMs, ref frameIdx, p.pos, Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>());
                var active = multi.SyncActiveBoss(in emptyFrame);
                Assert.NotNull(active);
                Assert.NotEqual(ArenaShape.Unbounded, active.DefaultBounds.Shape);
                Assert.Equal(p.shape, active.DefaultBounds.Shape);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(p.mustContain), $"{p.label} must contain {p.mustContain}");

                multi.ResetRun();
                var oidFrame = BuildFrame(nowMs + 50L, ref frameIdx, Vector2.Zero, [MakeEnemy(BossEntityId, p.oid, p.pos)], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>());
                var activeByOid = multi.SyncActiveBoss(in oidFrame);
                Assert.NotNull(activeByOid);
                Assert.NotEqual(ArenaShape.Unbounded, activeByOid.DefaultBounds.Shape);
                nowMs += 200L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1PhantomRay_And_Boss2Minotaur_DurationsOriginsAndNoHardLeak()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Phantom Ray 3965u (3.0s SourceActor cone, not 4.0s CastLocation).
            var b1Pos = new Vector2(121.86f, 45.37f);
            var b1 = MakeEnemy(BossEntityId, OidPhantomRay, b1Pos, castActionId: AidPhantomCone, castRemainingMs: 3_000L, castLocation: new Vector3(135f, 0f, 55f));
            var b1Ev = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidPhantomCone, 0, new Vector3(135f, 0f, 55f));
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, b1Pos, [b1], [b1Ev], Array.Empty<StatusSnapshot>(), out _);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPhantomCone));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPhantomCircle));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPhantomTankBuster));
            foreach (var bad in HardModeActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"Hard-mode action {bad} must not leak");

            var foundCone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidPhantomCone)
                {
                    foundCone = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(b1Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b1Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundCone, "3965u cone must emit from SourceActor with 3.0s duration");

            // Boss 2: Minotaur 3969u (3.0s SourceActor), 3972u KB, 3975u NOT owned (left to AutoHazardSensor).
            multi.ResetRun();
            tracker.Reset();
            var b2Pos = new Vector2(-160.63f, 91.32f);
            var b2 = MakeEnemy(BossEntityId, OidMinotaur, b2Pos, castActionId: AidMinotaurSwipe, castRemainingMs: 3_000L, castLocation: new Vector3(-150f, 0f, 100f));
            var evSwipe = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidMinotaurSwipe, 0);
            var evRoar = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidMinotaurRoarKb, 1);
            nowSec = Step(multi, tracker, sink, 5_000L, ref frameIdx, b2Pos, [b2], [evSwipe, evRoar], Array.Empty<StatusSnapshot>(), out var b2Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMinotaurSwing));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMinotaurSpin));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMinotaurSwipe));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMinotaurRoarKb));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidMinotaurBigSpinAuto), "3975u (Omen 30) should stay on AutoHazardSensor");

            var foundSwipe = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidMinotaurSwipe)
                {
                    foundSwipe = true;
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                    Assert.Equal(b2Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b2Pos.Y, sink.Hazards[i].Origin.Y, 1);
                }
            }
            Assert.True(foundSwipe, "3969u swipe must emit from SourceActor with 3.0s duration");
            Assert.True(sink.Knockbacks.Length > 0);
            Assert.Equal(20f, sink.Knockbacks[0].DistanceYalms, 2);

            b2Mod.ResetRun();
            Step(multi, tracker, sink, 6_000L, ref frameIdx, b2Pos, [MakeEnemy(BossEntityId, OidMinotaur, b2Pos)], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
            Assert.Empty(sink.Knockbacks.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Curator_EducatorRaidwide_SeedDuration_AndTrashExplicitDurations()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Curator (Boss 3): 3981u raidwide hint, 3985u 3.0s circle, 3977u cleave owned.
            var b3Pos = new Vector2(0f, -350f);
            var b3 = MakeEnemy(BossEntityId, OidCurator, b3Pos, castActionId: AidCuratorEducator, castRemainingMs: 6_000L);
            var evEducator = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidCuratorEducator, 0);
            var evSeed = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidCuratorSeed, 1, new Vector3(4f, 0f, -346f));
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, b3Pos, [b3], [evEducator, evSeed], Array.Empty<StatusSnapshot>(), out var b3Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCuratorCleave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCuratorEducator));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCuratorSeed));
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidCuratorEducator));
            Assert.NotNull(sink.NextRaidwideInSec);

            var foundSeed = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidCuratorSeed)
                {
                    foundSeed = true;
                    Assert.Equal(5f, sink.Hazards[i].Param1, 2);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundSeed, "3985u seed circle must emit with 3.0s duration");

            // Check explicit trash/wing action durations: Crimson 2705u (2.5s), Manikin 1135u (2.5s).
            b3Mod.ResetRun();
            multi.ResetRun();
            tracker.Reset();
            var crPos = new Vector2(-125f, -420f);
            var cr = MakeEnemy(BossEntityId, OidCrimsonUnit, crPos, castActionId: AidCrimsonSlice, castRemainingMs: 2_500L);
            var evSlice = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, BossEntityId, AidCrimsonSlice, 0);
            nowSec = Step(multi, tracker, sink, 3_000L, ref frameIdx, crPos, [cr], [evSlice], Array.Empty<StatusSnapshot>(), out _);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCtrlCircle));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCtrlCannon));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCrimsonSlice));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCrimsonHand));
            var foundSlice = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidCrimsonSlice)
                {
                    foundSlice = true;
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.0f, 2.8f);
                }
            }
            Assert.True(foundSlice, "2705u slice must use 2.5s explicit duration");

            // Verify Manikin, Dreadnaught, Naga, and Emerald ownership constants compile & emit.
            multi.ResetRun();
            tracker.Reset();
            var mPos = new Vector2(210f, 22f);
            var mEv = MakeEvent(CombatEventKind.CastStarted, 4_000L, BossEntityId, BossEntityId, AidManikinRect, 0);
            Step(multi, tracker, sink, 4_000L, ref frameIdx, mPos, [MakeEnemy(BossEntityId, OidManikin, mPos)], [mEv], Array.Empty<StatusSnapshot>(), out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidManikinRect));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidManikinCone));

            multi.ResetRun();
            tracker.Reset();
            var dPos = new Vector2(228.8f, 68.5f);
            Step(multi, tracker, sink, 5_000L, ref frameIdx, dPos, [MakeEnemy(BossEntityId, OidDreadnaught, dPos)], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>(), out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDreadSweep));

            multi.ResetRun();
            tracker.Reset();
            var nPos = new Vector2(-340f, 115f);
            Step(multi, tracker, sink, 6_000L, ref frameIdx, nPos, [MakeEnemy(BossEntityId, OidNaga, nPos)], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>(), out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidNagaCone));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidNagaIce));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidNagaThunder));

            multi.ResetRun();
            tracker.Reset();
            var ePos = new Vector2(125f, -420f);
            Step(multi, tracker, sink, 7_000L, ref frameIdx, ePos, [MakeEnemy(BossEntityId, OidEmeraldUnit, ePos)], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>(), out _);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEmeraldExhaust));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

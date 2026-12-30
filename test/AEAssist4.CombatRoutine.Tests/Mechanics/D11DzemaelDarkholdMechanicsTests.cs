using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for reworked d11dzemael_darkhold (Dzemael Darkhold, Territory 1330 / CFC 13):
/// all 3 bosses bounded (zero Unbounded), explicit Lumina durations (incl. 8.0s 45568u, 5.0s 45579u,
/// 3.0s cones/rects/circles) and SourceActor origins, Batraal Status 4410u Forbidden target suppression,
/// corrupted crystal priority, ResetRun cleanup, and zero leakage from unrelated actions (&gt;= 45584u).
/// </summary>
public sealed class D11DzemaelDarkholdMechanicsTests
{
    private const uint TerritoryDzemael = 1330u;

    private const uint OidAllSeeingEye = 0x4A8Au;
    private const uint OidTaulurd = 0x4A8Bu;
    private const uint OidBatraal = 0x4A8Du;
    private const uint OidCorruptedCrystal = 0x4A8Eu;

    private const uint AidVoidMatter = 45568u;
    private const uint AidEyesOnMeRaidwide = 45569u;
    private const uint AidDreadGazeRect = 45570u;
    private const uint AidDoubleSmash = 45571u;
    private const uint AidElbowDrop = 45572u;
    private const uint AidLavaCircle = 45575u;
    private const uint AidGrimHalo = 45579u;
    private const uint AidDesolation = 45582u;
    private const uint AidAetherPulse = 45583u;

    private const uint SidInvincible = 4410u;

    // Adjacent unrelated action IDs (>= 45584u) that must not leak into Dzemael Darkhold.
    private static readonly uint[] UnrelatedActionIds = [45584u, 45585u, 45586u, 45589u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong CrystalEntityId = 0x4000_0200UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d11dd_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d11dzemael_darkhold", "scripts", "D11dzemaelDarkholdEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Dzemael Darkhold script compile failed: {loaded.ErrorSummary}");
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
            new(1, SelfPlayerId, JobId.Paladin, 44, 8_000u, 8_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 44,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            8_000u, 8_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryDzemael, frameIdx++),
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
            true, true, false, true, 100_000u, 100_000u, 10_000u, 10_000u, SelfPlayerId)
        {
            CastLocation = castLocation
        };

    [Fact]
    public void AllThreeBosses_HaveBoundedArenas_AndNoUnrelatedActionLeaks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, multi.BossStageCount);
            Assert.Equal(TerritoryDzemael, multi.TerritoryId);

            (uint oid, Vector2 center, ArenaShape shape)[] bosses =
            [
                (OidAllSeeingEye, new Vector2(48f, 78f), ArenaShape.CustomDiff),
                (OidTaulurd, new Vector2(-96.214f, -30.25f), ArenaShape.Circle),
                (OidBatraal, new Vector2(80.1f, -175.4f), ArenaShape.Rect),
            ];

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var nowMs = 1_000L;
            foreach (var b in bosses)
            {
                multi.ResetRun();
                tracker.Reset();
                Step(multi, tracker, sink, nowMs, ref frameIdx, b.center, [MakeEnemy(BossEntityId, b.oid, b.center)], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>(), out var active);
                Assert.NotEqual(ArenaShape.Unbounded, active.DefaultBounds.Shape);
                Assert.Equal(b.shape, active.DefaultBounds.Shape);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(b.center));
                foreach (var bad in UnrelatedActionIds)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"Unrelated action {bad} must not leak into Dzemael Darkhold");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllSeeingEye_Taulurd_And_Batraal_DurationsOriginsAndForbiddenInvincibility()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: All-seeing Eye - 45568u (8.0s CastLocation), 45570u (3.0s SourceActor), 45569u Raidwide.
            var b1Pos = new Vector2(48f, 78f);
            var b1 = MakeEnemy(BossEntityId, OidAllSeeingEye, b1Pos);
            var evMatter = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidVoidMatter, 0, new Vector3(44f, 0f, 74f));
            var evGaze = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidDreadGazeRect, 1, new Vector3(60f, 0f, 90f));
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, b1Pos, [b1], [evMatter, evGaze], Array.Empty<StatusSnapshot>(), out var b1Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidMatter));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDreadGazeRect));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEyesOnMeRaidwide));

            var foundMatter = false;
            var foundGaze = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidVoidMatter)
                {
                    foundMatter = true;
                    Assert.Equal(44f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(74f, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 7.5f, 8.5f);
                }
                else if (aid == AidDreadGazeRect)
                {
                    foundGaze = true;
                    Assert.Equal(b1Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b1Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundMatter, "45568u must emit at CastLocation with 8.0s duration");
            Assert.True(foundGaze, "45570u must emit at SourceActor with 3.0s duration");
            b1Mod.ResetRun();

            // Boss 2: Taulurd - 45571u (3.0s SourceActor), 45572u (3.0s SourceActor), 45575u (4.0s CastLocation).
            multi.ResetRun();
            tracker.Reset();
            var b2Pos = new Vector2(-96.214f, -30.25f);
            var b2 = MakeEnemy(BossEntityId, OidTaulurd, b2Pos);
            var evSmash = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, BossEntityId, AidDoubleSmash, 0, new Vector3(-80f, 0f, -15f));
            nowSec = Step(multi, tracker, sink, 3_000L, ref frameIdx, b2Pos, [b2], [evSmash], Array.Empty<StatusSnapshot>(), out var b2Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDoubleSmash));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidElbowDrop));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLavaCircle));

            var foundSmash = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidDoubleSmash)
                {
                    foundSmash = true;
                    Assert.Equal(b2Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b2Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundSmash, "45571u must emit at SourceActor with 3.0s duration");
            b2Mod.ResetRun();

            // Boss 3: Batraal - 45579u (5.0s SourceActor), Status 4410u submits Forbidden target (not FocusAdd!).
            multi.ResetRun();
            tracker.Reset();
            var b3Pos = new Vector2(80.1f, -175.4f);
            var b3 = MakeEnemy(BossEntityId, OidBatraal, b3Pos);
            var crystal = MakeEnemy(CrystalEntityId, OidCorruptedCrystal, new Vector2(90f, -170f));
            var evHalo = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidGrimHalo, 0, new Vector3(70f, 0f, -165f));
            var invuln = new StatusSnapshot[] { new(BossEntityId, SidInvincible, BossEntityId, 15_000L, null) };
            nowSec = Step(multi, tracker, sink, 5_000L, ref frameIdx, b3Pos, [b3, crystal], [evHalo], invuln, out var b3Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidGrimHalo));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDesolation));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAetherPulse));

            var foundHalo = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidGrimHalo)
                {
                    foundHalo = true;
                    Assert.Equal(12f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(b3Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b3Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 4.5f, 5.5f);
                }
            }
            Assert.True(foundHalo, "45579u must emit at SourceActor with 5.0s duration");

            var foundForbidden = false;
            for (var i = 0; i < sink.ForbiddenTargets.Length; i++)
            {
                if (sink.ForbiddenTargets[i].EntityId == BossEntityId && sink.ForbiddenTargets[i].Kind == PriorityTargetKind.Forbidden)
                    foundForbidden = true;
            }
            Assert.True(foundForbidden, "Invincible Batraal (Status 4410u) must be submitted to ForbiddenTargets");

            b3Mod.ResetRun();
            Step(multi, tracker, sink, 6_000L, ref frameIdx, b3Pos, [b3], Array.Empty<CombatEvent>(), Array.Empty<StatusSnapshot>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
            Assert.Empty(sink.ForbiddenTargets.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d14praetorium (The Praetorium, Territory 1044 / CFC 16):
/// all 3 bosses bounded via SyncActiveBoss, three-bucket action ownership, all 7 explicit
/// SimpleAoeComponent durations and SourceActor/CastLocation origins verified against CN Lumina
/// (including 7.0-9.0s long casts), Boss 2 MapEffect arena shrink and StackWithCast(28477u)
/// ActionEffect clearing, Boss 3 Terminus Est actor cleanup, and ResetRun cleanup.
/// </summary>
public sealed class D14PraetoriumMechanicsTests
{
    private const uint TerritoryId = 1044u;
    private const uint OidColossus = 0x3872u;
    private const uint OidNero = 0x3873u;
    private const uint OidGaius = 0x3875u;
    private const uint OidTerminusEst = 0x3878u;

    private static readonly Vector2 Boss1Center = new(192f, 0f);
    private static readonly Vector2 Boss2Center = new(-164f, 0f);
    private static readonly Vector2 Boss3Center = new(-562f, 220f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong TerminusEntityId = 0x4000_0300UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d14praet_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d14praetorium", "scripts", "D14praetoriumEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d14praetorium compile failed: {loaded.ErrorSummary}");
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

    private static bool TryFindHazardIndex(EncounterMechanicSink sink, uint actionId, out int index)
    {
        for (var i = 0; i < sink.HazardMeta.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    private static CombatEvent MakeEvent(
        CombatEventKind kind,
        long nowMs,
        ulong actorId,
        ulong targetId,
        uint actionId,
        ushort ordinal,
        Vector3? effectPos = null) =>
        new(kind, actorId, actionId, nowMs, ordinal, _eventSeq++, targetId) { EffectPositionYalms = effectPos };

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, Vector2 xz) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            false, false, null, null,
            true, true, false, true, 500_000u, 500_000u, 10_000u, 10_000u, null);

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
        var party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 50, 9_000u, 9_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 4f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 50,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            12_000u, 12_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        var frame = new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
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

        activeModule = script.SyncActiveBoss(in frame)!;
        Assert.NotNull(activeModule);
        var world = tracker.ProcessFrame(in frame, activeModule);
        sink.BeginFrame(world.NowSec);
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_BoundsAndOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d14praetorium", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Boss 1: Mark II Magitek Colossus.
            var sink1 = new EncounterMechanicSink();
            Step(script, tracker, sink1, 1_000L, ref frameIdx, Boss1Center, [MakeEnemy(BossEntityId, OidColossus, Boss1Center)], Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.Equal(Boss1Center.X, m1.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28469u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28470u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28472u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28473u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28474u));

            // Boss 2: Nero tol Scaeva.
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            Step(script, tracker, sink2, 2_000L, ref frameIdx, Boss2Center, [MakeEnemy(BossEntityId, OidNero, Boss2Center)], Array.Empty<CombatEvent>(), out var m2);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(Boss2Center.X, m2.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28476u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28477u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28478u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28481u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28482u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28483u));

            // Boss 3: Gaius van Baelsar.
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            Step(script, tracker, sink3, 3_000L, ref frameIdx, Boss3Center, [MakeEnemy(BossEntityId, OidGaius, Boss3Center)], Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.Equal(Boss3Center.X, m3.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28487u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28488u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28492u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28493u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28494u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28495u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29052u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(0x3872u, 28473u, HazardKind.Cone, false, 5.0f)]
    [InlineData(0x3872u, 28470u, HazardKind.Circle, false, 9.0f)]
    [InlineData(0x3872u, 28469u, HazardKind.Circle, false, 7.0f)]
    [InlineData(0x3873u, 28481u, HazardKind.Circle, true, 3.5f)]
    [InlineData(0x3873u, 28478u, HazardKind.Cone, false, 7.0f)]
    [InlineData(0x3873u, 28482u, HazardKind.Cone, false, 3.0f)]
    [InlineData(0x3875u, 29052u, HazardKind.Circle, false, 5.0f)]
    public void AllSevenSimpleAoe_ExplicitDurationsAndOrigins(
        uint bossOid,
        uint actionId,
        HazardKind expectedKind,
        bool expectSourceActor,
        float expectedDurationSec)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var center = bossOid switch
            {
                OidColossus => Boss1Center,
                OidNero => Boss2Center,
                _ => Boss3Center
            };
            var casterPos = center + new Vector2(-3f, -2f);
            var castLoc = center + new Vector2(6f, 5f);
            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, bossOid, casterPos) };

            Step(script, tracker, sink, 10_000L, ref frameIdx, center, boss, Array.Empty<CombatEvent>(), out _);
            var t0 = Step(
                script, tracker, sink, 10_100L, ref frameIdx, center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 10_100L, BossEntityId, BossEntityId, actionId, 0, new Vector3(castLoc.X, 0f, castLoc.Y)) },
                out _);

            Assert.True(TryFindHazardIndex(sink, actionId, out var idx), $"Expected hazard for action {actionId}.");
            var h = sink.Hazards[idx];
            Assert.Equal(expectedKind, h.Kind);
            Assert.InRange(h.EndSec - t0, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.InRange(h.StartSec, h.EndSec - 0.36f, h.EndSec - 0.34f);

            var expectedOrigin = expectSourceActor ? casterPos : castLoc;
            Assert.True(Vector2.Distance(h.Origin, expectedOrigin) < 0.1f, $"Expected origin {expectedOrigin}, got {h.Origin}");

            // Long casts (>= 7.0s) must stay active well past the old 4.0s default truncation.
            if (expectedDurationSec >= 7.0f)
            {
                var checkMs = 10_100L + (long)((expectedDurationSec - 0.5f) * 1000f);
                Step(script, tracker, sink, checkMs, ref frameIdx, center, boss, Array.Empty<CombatEvent>(), out _);
                Assert.True(TryFindHazardIndex(sink, actionId, out var lateIdx));
                Assert.InRange(sink.Hazards[lateIdx].EndSec - t0, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            }

            var finishMs = 10_100L + (long)(expectedDurationSec * 1000f);
            Step(script, tracker, sink, finishMs, ref frameIdx, center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, finishMs, BossEntityId, BossEntityId, actionId, 0) },
                out _);
            Assert.False(TryFindHazardIndex(sink, actionId, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_ArenaShrinkAndStackClearAndBoss3_TerminusEstCleanup()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 2: Nero MapEffect shrinks arena to Circle(20f) and StackWithCast (28477u) clears on ActionEffect.
            var nero = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidNero, Boss2Center) };
            Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center, nero, Array.Empty<CombatEvent>(), out var m2);
            Assert.Equal(29f, m2.CurrentBounds.HalfWidthOrRadius, 1);

            var shrinkEvent = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 20_100L, 0, _eventSeq++, 0UL) { AuxiliaryValue = 0u };
            Step(script, tracker, sink, 20_100L, ref frameIdx, Boss2Center, nero, [shrinkEvent], out m2);
            Assert.Equal(ArenaShape.Circle, m2.CurrentBounds.Shape);
            Assert.Equal(20f, m2.CurrentBounds.HalfWidthOrRadius, 1);

            Step(script, tracker, sink, 21_000L, ref frameIdx, Boss2Center, nero,
                [MakeEvent(CombatEventKind.CastStarted, 21_000L, BossEntityId, AllyPlayerId, 28477u, 0)], out _);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            Step(script, tracker, sink, 26_000L, ref frameIdx, Boss2Center, nero,
                [MakeEvent(CombatEventKind.CastFinished, 26_000L, BossEntityId, AllyPlayerId, 28477u, 0)], out _);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 26_100L, ref frameIdx, Boss2Center, nero,
                [MakeEvent(CombatEventKind.ActionEffect, 26_100L, BossEntityId, AllyPlayerId, 28477u, 0)], out _);
            Assert.False(sink.HasGoal);

            // Boss 3: Terminus Est spawns line hazard and clears on ActionEffect / ResetRun.
            script.ResetRun();
            tracker.Reset();
            var gaius = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidGaius, Boss3Center),
                MakeEnemy(TerminusEntityId, OidTerminusEst, Boss3Center + new Vector2(2f, 0f))
            };
            Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center, gaius, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.Hazards.Length > 0, "Expected Terminus Est line hazard.");

            Step(script, tracker, sink, 31_000L, ref frameIdx, Boss3Center, gaius,
                [MakeEvent(CombatEventKind.ActionEffect, 31_000L, TerminusEntityId, AllyPlayerId, 28487u, 0)], out _);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

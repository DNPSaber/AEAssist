using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d15ghimlyt_dark (The Ghimlyt Dark, Territory 1174 / CFC 611):
/// all 5 encounter modules bounded via SyncActiveBoss, three-bucket ownership (actions and
/// headmarkers 167u/168u), all 14 explicit SimpleAoeComponent durations and SourceActor /
/// CastLocation origins verified against CN Lumina (including 7.0s Bombardment 14097u),
/// Boss 1 Magitek Laser stack ActionEffect clearing, and ResetRun cleanup.
/// </summary>
public sealed class D15GhimlytDarkMechanicsTests
{
    private const uint TerritoryId = 1174u;
    private const uint OidMarkIIIB = 0x25DAu;
    private const uint OidPrometheus = 0x2515u;
    private const uint OidSchola = 0x2526u;
    private const uint OidScholaMkII = 0x2528u;
    private const uint OidAnnia = 0x25B0u;

    private static readonly Vector2 Boss1Center = new(-180.569f, 68.523f);
    private static readonly Vector2 Boss2Center = new(134f, -35f);
    private static readonly Vector2 Mid1Center = new(296f, -110f);
    private static readonly Vector2 Mid2Center = new(375.4f, -142.8f);
    private static readonly Vector2 Boss3Center = new(371f, -265f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d15ghimlyt_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d15ghimlyt_dark", "scripts", "D15ghimlytDarkEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d15ghimlyt_dark compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeEnemy(
        ulong id,
        uint dataId,
        Vector2 xz,
        bool isTargetable = true) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            false, false, null, null,
            isTargetable, isTargetable, false, true, 500_000u, 500_000u, 10_000u, 10_000u, null);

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
            new(0, SelfPlayerId, JobId.Paladin, 70, 40_000u, 40_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Scholar, 70, 30_000u, 30_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 4f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 70,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            40_000u, 40_000u, 10_000u, 10_000u,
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
    public void AllFiveStages_BoundsAndThreeBucketOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d15ghimlyt_dark", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(5, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Stage 1: Mark III-B Magitek Colossus (owns HMs 167u/168u + Slash/Stack/Spread/Exhaust).
            var sink1 = new EncounterMechanicSink();
            Step(script, tracker, sink1, 1_000L, ref frameIdx, Boss1Center, [MakeEnemy(BossEntityId, OidMarkIIIB, Boss1Center)], Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.Equal(Boss1Center.X, m1.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 167u));
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 168u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 14191u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 14192u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 14194u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 14196u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 14671u));

            // Stage 2: Prometheus (owns Heat 13400u + 13404/13402/13398/13401/13397).
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            Step(script, tracker, sink2, 2_000L, ref frameIdx, Boss2Center, [MakeEnemy(BossEntityId, OidPrometheus, Boss2Center)], Array.Empty<CombatEvent>(), out var m2);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(Boss2Center.X, m2.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 13400u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 13404u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 13402u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 13398u));

            // Stage 3: Schola Colossus.
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            Step(script, tracker, sink3, 3_000L, ref frameIdx, Mid1Center, [MakeEnemy(BossEntityId, OidSchola, Mid1Center)], Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 14965u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 14468u));

            // Stage 4: Schola Mark II Colossus.
            script.ResetRun();
            tracker.Reset();
            var sink4 = new EncounterMechanicSink();
            Step(script, tracker, sink4, 4_000L, ref frameIdx, Mid2Center, [MakeEnemy(BossEntityId, OidScholaMkII, Mid2Center)], Array.Empty<CombatEvent>(), out var m4);
            Assert.NotEqual(ArenaShape.Unbounded, m4.DefaultBounds.Shape);
            Assert.True(ContainsId(sink4.EngineOwnedActionIds, 14470u));
            Assert.True(ContainsId(sink4.EngineOwnedActionIds, 14472u));
            Assert.True(ContainsId(sink4.EngineOwnedActionIds, 14966u));
            Assert.True(ContainsId(sink4.EngineOwnedActionIds, 14967u));
            Assert.True(ContainsId(sink4.EngineOwnedActionIds, 15042u));

            // Stage 5: Soranus Duo.
            script.ResetRun();
            tracker.Reset();
            var sink5 = new EncounterMechanicSink();
            Step(script, tracker, sink5, 5_000L, ref frameIdx, Boss3Center, [MakeEnemy(BossEntityId, OidAnnia, Boss3Center)], Array.Empty<CombatEvent>(), out var m5);
            Assert.NotEqual(ArenaShape.Unbounded, m5.DefaultBounds.Shape);
            Assert.Equal(Boss3Center.X, m5.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 14097u));
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 14098u));
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 14124u));
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 14126u));
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 14131u));
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 14729u));
            Assert.True(ContainsId(sink5.EngineOwnedActionIds, 15488u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(0x25DAu, 14192u, HazardKind.Rect, false, 3.0f)]
    [InlineData(0x2515u, 13404u, HazardKind.Circle, false, 3.5f)]
    [InlineData(0x2515u, 13402u, HazardKind.Cone, true, 4.5f)]
    [InlineData(0x2515u, 13398u, HazardKind.Cone, false, 4.5f)]
    [InlineData(0x2526u, 14965u, HazardKind.Rect, false, 2.5f)]
    [InlineData(0x2528u, 14967u, HazardKind.Cone, false, 3.0f)]
    [InlineData(0x2528u, 14966u, HazardKind.Rect, false, 2.5f)]
    [InlineData(0x2528u, 15042u, HazardKind.Circle, false, 5.0f)]
    [InlineData(0x25B0u, 14126u, HazardKind.Circle, false, 3.0f)]
    [InlineData(0x25B0u, 14098u, HazardKind.Circle, true, 4.0f)]
    [InlineData(0x25B0u, 14729u, HazardKind.Rect, true, 3.0f)]
    [InlineData(0x25B0u, 14131u, HazardKind.Rect, true, 3.0f)]
    [InlineData(0x25B0u, 14124u, HazardKind.Rect, false, 3.0f)]
    [InlineData(0x25B0u, 14097u, HazardKind.Circle, false, 7.0f)]
    public void AllFourteenSimpleAoe_ExplicitDurationsAndOrigins(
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
                OidMarkIIIB => Boss1Center,
                OidPrometheus => Boss2Center,
                OidSchola => Mid1Center,
                OidScholaMkII => Mid2Center,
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

            // Bombardment (14097u, 7.0s) must stay active past the old 4.0s default truncation.
            if (expectedDurationSec >= 7.0f)
            {
                Step(script, tracker, sink, 16_500L, ref frameIdx, center, boss, Array.Empty<CombatEvent>(), out _);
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
    public void Boss1_StackClearsOnActionEffectAndResetRunClearsState()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidMarkIIIB, Boss1Center) };
            Step(script, tracker, sink, 20_000L, ref frameIdx, Boss1Center, boss, Array.Empty<CombatEvent>(), out _);

            // Magitek Laser stack (14191u) stays active past CastFinished and clears on ActionEffect.
            Step(script, tracker, sink, 20_100L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, AllyPlayerId, 14191u, 0) },
                out _);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            Step(script, tracker, sink, 25_100L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, 25_100L, BossEntityId, AllyPlayerId, 14191u, 0) },
                out _);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 25_200L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 25_200L, BossEntityId, AllyPlayerId, 14191u, 0) },
                out _);
            Assert.False(sink.HasGoal);

            // Spread (14194u) clears on ResetRun.
            Step(script, tracker, sink, 26_000L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 26_000L, BossEntityId, AllyPlayerId, 14194u, 0) },
                out _);
            Assert.True(TryFindHazardIndex(sink, 14194u, out _));

            script.ResetRun();
            tracker.Reset();
            Step(script, tracker, sink, 26_100L, ref frameIdx, Boss1Center, boss, Array.Empty<CombatEvent>(), out _);
            Assert.False(TryFindHazardIndex(sink, 14194u, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d03bardams_mettle (Bardam's Mettle, Territory 1143 / CFC 240):
/// all 3 bosses bounded via SyncActiveBoss, three-bucket ownership (actions, headmarkers
/// 16u/23u/58u/197u, tether 10u), all 12 explicit SimpleAoeComponent durations and
/// SourceActor/CastLocation origins verified against CN Lumina, Boss 1 Rush charge tether,
/// and Boss 2 Tremblor circle/donut transition with ResetRun cleanup.
/// </summary>
public sealed class D03BardamsMettleMechanicsTests
{
    private const uint TerritoryId = 1143u;
    private const uint OidGarula = 0x1A9Eu;
    private const uint OidHunter = 0x1AA5u;
    private const uint OidYol = 0x1AA6u;

    private static readonly Vector2 Boss1Center = new(3.9f, 248.7f);
    private static readonly Vector2 Boss2Center = new(-28.5f, -14.2f);
    private static readonly Vector2 Boss3Center = new(24.0f, -475.7f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d03bardam_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d03bardams_mettle", "scripts", "D03bardamsMettleEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d03bardams_mettle compile failed: {loaded.ErrorSummary}");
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
        bool isTargetable = true,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            false, isCasting, castActionId, castRemainingMs,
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
            new(0, SelfPlayerId, JobId.Paladin, 66, 30_000u, 30_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 66, 22_000u, 22_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 8f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 66,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            30_000u, 30_000u, 10_000u, 10_000u,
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
    public void AllThreeBosses_BoundsAndThreeBucketOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d03bardams_mettle", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Boss 1: Garula (owns tether 10u + 9394u/7932u/7929u/9395u/7927u/7955u).
            var sink1 = new EncounterMechanicSink();
            var boss1 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidGarula, Boss1Center) };
            Step(script, tracker, sink1, 1_000L, ref frameIdx, Boss1Center, boss1, Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.Equal(Boss1Center.X, m1.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(Boss1Center.Y, m1.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 9394u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 7932u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 7929u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 9395u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 7927u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 7955u));
            Assert.True(ContainsId(sink1.EngineOwnedTetherIds, 10u));

            // Boss 2: Hunter of Bardam (owns headmarkers 58u/197u + all trial actions).
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            var boss2 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidHunter, Boss2Center) };
            Step(script, tracker, sink2, 2_000L, ref frameIdx, Boss2Center, boss2, Array.Empty<CombatEvent>(), out var m2);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(Boss2Center.X, m2.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(Boss2Center.Y, m2.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9602u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9591u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9592u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9593u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9594u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9595u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9596u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9597u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9598u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9599u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9600u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 9601u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 7934u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 7937u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 7940u));
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 58u));
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 197u));

            // Boss 3: Yol (owns headmarkers 16u/23u + all Yol actions).
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            var boss3 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidYol, Boss3Center) };
            Step(script, tracker, sink3, 3_000L, ref frameIdx, Boss3Center, boss3, Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.Equal(Boss3Center.X, m3.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(Boss3Center.Y, m3.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7946u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7948u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7949u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7950u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7951u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7953u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 7954u));
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 16u));
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 23u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(0x1A9Eu, 9394u, HazardKind.Circle, true, 3.0f)]
    [InlineData(0x1A9Eu, 7932u, HazardKind.Rect, true, 4.5f)]
    [InlineData(0x1A9Eu, 9395u, HazardKind.Cone, true, 5.5f)]
    [InlineData(0x1A9Eu, 7927u, HazardKind.Cone, true, 2.5f)]
    [InlineData(0x1A9Eu, 7955u, HazardKind.Circle, false, 1.5f)]
    [InlineData(0x1AA5u, 7934u, HazardKind.Circle, false, 4.0f)]
    [InlineData(0x1AA5u, 9600u, HazardKind.Circle, true, 4.0f)]
    [InlineData(0x1AA5u, 9599u, HazardKind.Rect, true, 2.5f)]
    [InlineData(0x1AA5u, 9597u, HazardKind.Circle, false, 4.0f)]
    [InlineData(0x1AA5u, 9598u, HazardKind.Circle, false, 1.5f)]
    [InlineData(0x1AA6u, 7953u, HazardKind.Rect, true, 2.5f)]
    [InlineData(0x1AA6u, 7954u, HazardKind.Circle, false, 2.5f)]
    public void AllTwelveSimpleAoe_ExplicitDurationsAndOrigins(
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
                OidGarula => Boss1Center,
                OidHunter => Boss2Center,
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

            // Heave (9395u, 5.5s) must stay active past the old 4.0s default truncation.
            if (expectedDurationSec >= 5.5f)
            {
                Step(script, tracker, sink, 15_000L, ref frameIdx, center, boss, Array.Empty<CombatEvent>(), out _);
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
    public void Boss1_RushTetherAndBoss2_TremblorSequenceAndResetRun()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1 Rush tether (10u) targeting ally emits line rect toward ally and clears on CastFinished.
            var boss1 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidGarula, Boss1Center) };
            Step(script, tracker, sink, 20_000L, ref frameIdx, Boss1Center, boss1, Array.Empty<CombatEvent>(), out _);
            Step(script, tracker, sink, 20_100L, ref frameIdx, Boss1Center, boss1,
                new CombatEvent[] { MakeEvent(CombatEventKind.Tether, 20_100L, BossEntityId, AllyPlayerId, 10u, 0) },
                out _);
            Assert.True(TryFindHazardIndex(sink, 7929u, out var rushIdx));
            Assert.Equal(HazardKind.Rect, sink.Hazards[rushIdx].Kind);

            Step(script, tracker, sink, 25_000L, ref frameIdx, Boss1Center, boss1,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, 25_000L, BossEntityId, AllyPlayerId, 7929u, 0) },
                out _);
            Assert.False(TryFindHazardIndex(sink, 7929u, out _));

            // Boss 2 Tremblor sequence transitions from 9596u circle to 9595u donut and clears on ResetRun.
            script.ResetRun();
            tracker.Reset();
            var boss2 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidHunter, Boss2Center) };
            Step(script, tracker, sink, 30_000L, ref frameIdx, Boss2Center, boss2, Array.Empty<CombatEvent>(), out _);
            Step(script, tracker, sink, 30_100L, ref frameIdx, Boss2Center, boss2,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 30_100L, BossEntityId, BossEntityId, 9596u, 0, new Vector3(Boss2Center.X, 0f, Boss2Center.Y)) },
                out _);
            Assert.True(TryFindHazardIndex(sink, 9596u, out var cIdx));
            Assert.Equal(HazardKind.Circle, sink.Hazards[cIdx].Kind);

            Step(script, tracker, sink, 34_100L, ref frameIdx, Boss2Center, boss2,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, 34_100L, BossEntityId, BossEntityId, 9596u, 0, new Vector3(Boss2Center.X, 0f, Boss2Center.Y)) },
                out _);
            Assert.True(TryFindHazardIndex(sink, 9595u, out var dIdx));
            Assert.Equal(HazardKind.Donut, sink.Hazards[dIdx].Kind);

            script.ResetRun();
            tracker.Reset();
            Step(script, tracker, sink, 34_200L, ref frameIdx, Boss2Center, boss2, Array.Empty<CombatEvent>(), out _);
            Assert.False(TryFindHazardIndex(sink, 9595u, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

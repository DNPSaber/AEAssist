using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d_d2d2_1065 (The Aery, Territory 1065 / CFC 39):
/// all 3 bosses bounded via SyncActiveBoss, three-bucket ownership (actions and tether 6u),
/// all 10 explicit SimpleAoeComponent durations and SourceActor/CastLocation origins verified
/// against CN Lumina (including 7.0s/8.0s/10.0s long casts and Donut outer/inner ordering),
/// Boss 1 CleaveComponent(3887u) instant scoping to 0xEA6u (excluding Leyak add 0xEA7u),
/// Boss 3 StackWithCast(30224u, 7.0s) ActionEffect clearing, and ResetRun cleanup.
/// </summary>
public sealed class DD2d21065MechanicsTests
{
    private const uint TerritoryId = 1065u;
    private const uint OidRangda = 0xEA6u;
    private const uint OidLeyak = 0xEA7u;
    private const uint OidGyascutus = 0x3970u;
    private const uint OidNidhogg = 0x39CAu;

    private static readonly Vector2 Boss1Center = new(334.75f, -202.76f);
    private static readonly Vector2 Boss2Center = new(11.978f, 67.979f);
    private static readonly Vector2 Boss3Center = new(35f, -267f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d1065_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_d2d2_1065", "scripts", "DD2d21065EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d_d2d2_1065 compile failed: {loaded.ErrorSummary}");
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
        ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            false, false, null, null,
            true, true, false, true, 500_000u, 500_000u, 10_000u, 10_000u, targetId);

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
            new(0, SelfPlayerId, JobId.Paladin, 55, 18_000u, 18_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Scholar, 55, 14_000u, 14_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 4f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 55,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            18_000u, 18_000u, 10_000u, 10_000u,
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
            Assert.Equal("d_d2d2_1065", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Boss 1: Rangda (owns tether 6u + 3887/3889/3890/3891/3893).
            var sink1 = new EncounterMechanicSink();
            Step(script, tracker, sink1, 1_000L, ref frameIdx, Boss1Center, [MakeEnemy(BossEntityId, OidRangda, Boss1Center)], Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.Equal(Boss1Center.X, m1.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 3887u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 3889u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 3890u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 3891u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 3893u));
            Assert.True(ContainsId(sink1.EngineOwnedTetherIds, 6u));

            // Boss 2: Gyascutus.
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            Step(script, tracker, sink2, 2_000L, ref frameIdx, Boss2Center, [MakeEnemy(BossEntityId, OidGyascutus, Boss2Center)], Array.Empty<CombatEvent>(), out var m2);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(Boss2Center.X, m2.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 30181u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 30184u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 30190u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 30191u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 30193u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 31233u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 31234u));

            // Boss 3: Nidhogg.
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            Step(script, tracker, sink3, 3_000L, ref frameIdx, Boss3Center, [MakeEnemy(BossEntityId, OidNidhogg, Boss3Center)], Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.Equal(Boss3Center.X, m3.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30195u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30197u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30198u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30199u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30200u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30202u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30204u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30205u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30206u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30207u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30209u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 30224u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(0xEA6u, 3889u, HazardKind.Donut, true, 7.0f)]
    [InlineData(0xEA6u, 3893u, HazardKind.Circle, false, 3.0f)]
    [InlineData(0x3970u, 30190u, HazardKind.Donut, false, 8.0f)]
    [InlineData(0x3970u, 30184u, HazardKind.Circle, true, 10.0f)]
    [InlineData(0x3970u, 30191u, HazardKind.Circle, true, 4.0f)]
    [InlineData(0x39CAu, 30209u, HazardKind.Rect, false, 4.0f)]
    [InlineData(0x39CAu, 30200u, HazardKind.Circle, false, 4.0f)]
    [InlineData(0x39CAu, 30198u, HazardKind.Rect, false, 5.0f)]
    [InlineData(0x39CAu, 30195u, HazardKind.Rect, false, 3.5f)]
    [InlineData(0x39CAu, 30197u, HazardKind.Rect, false, 3.5f)]
    public void AllTenSimpleAoe_ExplicitDurationsAndOrigins(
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
                OidRangda => Boss1Center,
                OidGyascutus => Boss2Center,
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

            // Verify Donut Param1=outerRadius, Param2=innerRadius ordering.
            if (actionId == 30190u)
            {
                Assert.Equal(20f, h.Param1);
                Assert.Equal(11f, h.Param2);
            }
            else if (actionId == 3889u)
            {
                Assert.Equal(60f, h.Param1);
                Assert.Equal(8f, h.Param2);
            }

            // Long casts (>= 7.0s) must remain active past the old 4.0s default truncation.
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
    public void Boss1_CleaveScopesToRangdaAndBoss3_StackClearsOnActionEffect()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1 instant cleave (3887u) emits for Rangda (0xEA6u) targeting ally, not for Leyak add (0xEA7u).
            var bossOnly = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidRangda, Boss1Center, targetId: AllyPlayerId),
                MakeEnemy(AddEntityId, OidLeyak, Boss1Center + new Vector2(10f, 10f), targetId: AllyPlayerId)
            };
            Step(script, tracker, sink, 20_000L, ref frameIdx, Boss1Center, bossOnly, Array.Empty<CombatEvent>(), out _);
            Assert.True(TryFindHazardIndex(sink, 3887u, out var cleaveIdx));
            Assert.Equal(HazardKind.Cone, sink.Hazards[cleaveIdx].Kind);
            Assert.True(Vector2.Distance(sink.Hazards[cleaveIdx].Origin, Boss1Center) < 0.1f);

            var cleaveCount = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 3887u)
                    cleaveCount++;
            }
            Assert.Equal(1, cleaveCount);

            // Boss 3 StackWithCast (30224u, 7.0s) stays active across CastFinished and clears on ActionEffect.
            script.ResetRun();
            tracker.Reset();
            var boss3 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidNidhogg, Boss3Center) };
            Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center, boss3, Array.Empty<CombatEvent>(), out _);
            Step(script, tracker, sink, 30_100L, ref frameIdx, Boss3Center, boss3,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 30_100L, BossEntityId, AllyPlayerId, 30224u, 0) },
                out _);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            Step(script, tracker, sink, 37_100L, ref frameIdx, Boss3Center, boss3,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, 37_100L, BossEntityId, AllyPlayerId, 30224u, 0) },
                out _);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 37_200L, ref frameIdx, Boss3Center, boss3,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 37_200L, BossEntityId, AllyPlayerId, 30224u, 0) },
                out _);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

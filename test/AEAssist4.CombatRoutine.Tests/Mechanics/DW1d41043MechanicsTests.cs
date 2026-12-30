using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d_w1d4_1043 (Castrum Meridianum, Territory 1043 / CFC 15):
/// all 3 bosses bounded via SyncActiveBoss, three-bucket action ownership, all 15 explicit
/// SimpleAoeComponent durations and SourceActor/CastLocation origins verified against CN Lumina
/// (including 7.0-7.2s long casts and Donut outer/inner ordering), Boss 3 gateWhileCasting
/// suppression, delayed raidwide hints, and ResetRun cleanup.
/// </summary>
public sealed class DW1d41043MechanicsTests
{
    private const uint TerritoryId = 1043u;
    private const uint OidBlackEft = 0x38CAu;
    private const uint OidVanguard = 0x38CDu;
    private const uint OidLivia = 0x38CEu;

    private static readonly Vector2 Boss1Center = new(17.66f, -40.17f);
    private static readonly Vector2 Boss2Center = new(-12.991f, 31.979f);
    private static readonly Vector2 Boss3Center = new(-98f, -33f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d1043_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_w1d4_1043", "scripts", "DW1d41043EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d_w1d4_1043 compile failed: {loaded.ErrorSummary}");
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

    private sealed class RecordingHintSink : IMechanicSink
    {
        public readonly List<CombatHintSpec> Hints = [];

        public void BeginFrame() => Hints.Clear();

        public bool ContainsHint(uint actionId, CombatHintKind kind)
        {
            for (var i = 0; i < Hints.Count; i++)
            {
                if (Hints[i].ActionOrStatusId == actionId && Hints[i].Kind == kind)
                    return true;
            }
            return false;
        }

        public void SubmitHazard(in HazardSpec hazard) { }
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) => Hints.Add(hint);
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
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
        out EncounterModule activeModule,
        RecordingHintSink? hintSink = null)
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
        if (hintSink is not null)
        {
            hintSink.BeginFrame();
            activeModule.Emit(in world, hintSink);
        }
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_BoundsAndOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d_w1d4_1043", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Boss 1: Black Eft.
            var sink1 = new EncounterMechanicSink();
            Step(script, tracker, sink1, 1_000L, ref frameIdx, Boss1Center, [MakeEnemy(BossEntityId, OidBlackEft, Boss1Center)], Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28773u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28775u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 29268u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 29269u));

            // Boss 2: Magitek Vanguard F-1.
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            Step(script, tracker, sink2, 2_000L, ref frameIdx, Boss2Center, [MakeEnemy(BossEntityId, OidVanguard, Boss2Center)], Array.Empty<CombatEvent>(), out var m2);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(Boss2Center.X, m2.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28779u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28781u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28782u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28784u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28785u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 29146u));

            // Boss 3: Livia sas Junius (Composite arena with door cutout).
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            Step(script, tracker, sink3, 3_000L, ref frameIdx, Boss3Center, [MakeEnemy(BossEntityId, OidLivia, Boss3Center)], Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.Equal(Boss3Center.X, m3.CurrentBounds.CenterXZ.X, 1);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28033u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28787u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28790u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28793u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28794u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28797u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 28798u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29163u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29164u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29352u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29353u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 29356u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(0x38CAu, 28775u, HazardKind.Circle, false, 3.0f)]
    [InlineData(0x38CAu, 28773u, HazardKind.Rect, false, 5.0f)]
    [InlineData(0x38CDu, 29146u, HazardKind.Cone, false, 3.0f)]
    [InlineData(0x38CDu, 28784u, HazardKind.Circle, true, 3.0f)]
    [InlineData(0x38CDu, 28782u, HazardKind.Donut, false, 5.0f)]
    [InlineData(0x38CDu, 28781u, HazardKind.Circle, true, 5.0f)]
    [InlineData(0x38CDu, 28779u, HazardKind.Circle, true, 7.0f)]
    [InlineData(0x38CEu, 28793u, HazardKind.Rect, false, 7.2f)]
    [InlineData(0x38CEu, 28787u, HazardKind.Circle, true, 7.0f)]
    [InlineData(0x38CEu, 29163u, HazardKind.Circle, true, 5.0f)]
    [InlineData(0x38CEu, 28794u, HazardKind.Circle, true, 7.2f)]
    [InlineData(0x38CEu, 29356u, HazardKind.Circle, true, 7.0f)]
    [InlineData(0x38CEu, 28790u, HazardKind.Circle, true, 4.0f)]
    [InlineData(0x38CEu, 29164u, HazardKind.Circle, true, 4.0f)]
    [InlineData(0x38CEu, 28797u, HazardKind.Cross, false, 2.5f)]
    public void AllFifteenSimpleAoe_ExplicitDurationsAndOrigins(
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
                OidBlackEft => Boss1Center,
                OidVanguard => Boss2Center,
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
            if (actionId == 28782u)
            {
                Assert.Equal(30f, h.Param1);
                Assert.Equal(12f, h.Param2);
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
    public void Boss3_ArtificialPlasmaBoostRestAndGateSuppressionAndResetRun()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var hintSink = new RecordingHintSink();
            ulong frameIdx = 1UL;

            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidLivia, Boss3Center) };
            Step(script, tracker, sink, 20_000L, ref frameIdx, Boss3Center, boss, Array.Empty<CombatEvent>(), out _, hintSink);

            // While 29163u is casting, 28787u must be gated out.
            Step(script, tracker, sink, 20_100L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[]
                {
                    MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, BossEntityId, 28787u, 0),
                    MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, BossEntityId, 29163u, 0)
                },
                out _, hintSink);
            Assert.True(TryFindHazardIndex(sink, 29163u, out _));
            Assert.False(TryFindHazardIndex(sink, 28787u, out _));

            // Artificial Plasma Boost (29352u) emits 3-hit raidwide follow-up hints for 29353u and clears on ResetRun.
            Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 30_000L, BossEntityId, BossEntityId, 29352u, 0) },
                out _, hintSink);
            Assert.True(hintSink.ContainsHint(29353u, CombatHintKind.Raidwide));

            script.ResetRun();
            tracker.Reset();
            Step(script, tracker, sink, 30_100L, ref frameIdx, Boss3Center, boss, Array.Empty<CombatEvent>(), out _, hintSink);
            Assert.False(hintSink.ContainsHint(29353u, CombatHintKind.Raidwide));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

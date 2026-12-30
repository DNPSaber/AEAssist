using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for t11kaliya (The Final Coil of Bahamut - Turn 2, Territory 194 / CFC 108):
/// bounded arena Circle((0, 0), 22f), complete Normal T11 three-bucket ownership (actions and
/// tethers 28u/29u) with strict isolation from T1-T5, T6-T9, and T12-T13 (2951+), all 5 explicit
/// SimpleAoeComponent durations and SourceActor origins verified against CN Lumina, Forked
/// Lightning (587u) spread hazard, Nanospore pair tether StackOnAlly goal, and ResetRun cleanup.
/// </summary>
public sealed class T11KaliyaMechanicsTests
{
    private const uint TerritoryId = 194u;
    private static readonly Vector2 ArenaCenter = new(0f, 0f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t11kaliya_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t11kaliya", "scripts", "T11kaliyaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"t11kaliya compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeEnemy(ulong id, Vector2 xz) =>
        new(
            id, 0u, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            false, false, null, null,
            true, true, false, true, 500_000u, 500_000u, 10_000u, 10_000u, null);

    private static float Step(
        EncounterModule script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        RecordingHintSink? hintSink = null)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 50, 9_000u, 9_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 12f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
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

        var world = tracker.ProcessFrame(in frame, script);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        if (hintSink is not null)
        {
            hintSink.BeginFrame();
            script.Emit(in world, hintSink);
        }
        return world.NowSec;
    }

    [Fact]
    public void ArenaBoundsOwnershipAndCrossTurnIsolation()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var info = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t11kaliya", info.DutyKey);
            Assert.Equal(TerritoryId, info.TerritoryId);
            Assert.Equal(ArenaShape.Circle, script.DefaultBounds.Shape);
            Assert.Equal(ArenaCenter.X, script.DefaultBounds.CenterXZ.X, 2);
            Assert.Equal(ArenaCenter.Y, script.DefaultBounds.CenterXZ.Y, 2);
            Assert.Equal(22f, script.DefaultBounds.HalfWidthOrRadius, 2);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            Step(script, tracker, sink, 1_000L, ref frameIdx, ArenaCenter, [MakeEnemy(BossEntityId, ArenaCenter)], Array.Empty<CombatEvent>());

            uint[] ownedActions =
            [
                2923u, 2924u, 2925u, 2926u, 2927u, 2928u, 2929u, 2930u, 2931u,
                2934u, 2935u, 2936u, 2937u, 2938u, 2939u, 2940u, 2941u, 2942u,
                2943u, 2945u, 2946u, 2947u, 2948u, 2949u, 2950u
            ];
            for (var i = 0; i < ownedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, ownedActions[i]), $"Missing T11 action {ownedActions[i]}.");
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 28u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 29u));

            // Strict isolation from T1-T5, T6-T9, and T12+ (Revelation 2951u+).
            uint[] foreignIds = [1231u, 1238u, 1949u, 1963u, 1990u, 2008u, 2951u, 2952u, 2955u];
            for (var i = 0; i < foreignIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, foreignIds[i]), $"Foreign ID {foreignIds[i]} must not be owned.");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(2924u, HazardKind.Cone, 3.0f)]
    [InlineData(2925u, HazardKind.Cone, 3.0f)]
    [InlineData(2926u, HazardKind.Cone, 3.0f)]
    [InlineData(2941u, HazardKind.Rect, 3.0f)]
    [InlineData(2942u, HazardKind.Circle, 3.0f)]
    public void AllFiveSimpleAoe_ExplicitLuminaDurationsAndSourceActorOrigin(
        uint actionId,
        HazardKind expectedKind,
        float expectedDurationSec)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var casterPos = ArenaCenter + new Vector2(-3f, -2f);
            var bogusCastLoc = ArenaCenter + new Vector2(8f, 8f);
            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, casterPos) };

            Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter, boss, Array.Empty<CombatEvent>());
            var t0 = Step(
                script, tracker, sink, 10_100L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.CastStarted, 10_100L, BossEntityId, BossEntityId, actionId, 0, new Vector3(bogusCastLoc.X, 0f, bogusCastLoc.Y))]);

            Assert.True(TryFindHazardIndex(sink, actionId, out var idx));
            var h = sink.Hazards[idx];
            Assert.Equal(expectedKind, h.Kind);
            Assert.InRange(h.EndSec - t0, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.True(Vector2.Distance(h.Origin, casterPos) < 0.1f, $"Expected SourceActor {casterPos}, got {h.Origin}");

            var finishMs = 10_100L + (long)(expectedDurationSec * 1000f);
            Step(script, tracker, sink, finishMs, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.CastFinished, finishMs, BossEntityId, BossEntityId, actionId, 0)]);
            Assert.False(TryFindHazardIndex(sink, actionId, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ForkedLightningNanosporeTetherEnrageHintAndResetRun()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var hintSink = new RecordingHintSink();
            ulong frameIdx = 1UL;

            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, ArenaCenter) };
            Step(script, tracker, sink, 20_000L, ref frameIdx, ArenaCenter, boss, Array.Empty<CombatEvent>(), hintSink);

            // Forked Lightning (587u) on ally emits 5y circle hazard for 2950u and clears on StatusRemoved.
            Step(script, tracker, sink, 20_100L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.StatusApplied, 20_100L, BossEntityId, AllyPlayerId, 587u, 0)], hintSink);
            Assert.True(TryFindHazardIndex(sink, 2950u, out var flIdx));
            Assert.Equal(HazardKind.Circle, sink.Hazards[flIdx].Kind);
            Assert.Equal(HazardCertainty.AllyOwnedDynamic, sink.Hazards[flIdx].Certainty);
            Assert.Equal(AllyPlayerId, sink.Hazards[flIdx].OwnerEntityId);

            Step(script, tracker, sink, 21_000L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.StatusRemoved, 21_000L, BossEntityId, AllyPlayerId, 587u, 0)], hintSink);
            Assert.False(TryFindHazardIndex(sink, 2950u, out _));

            // Nanospore pair tether (28u) links SelfPlayerId and AllyPlayerId and clears on 2939u ActionEffect.
            Step(script, tracker, sink, 22_000L, ref frameIdx, ArenaCenter, boss,
                [
                    MakeEvent(CombatEventKind.Tether, 22_000L, SelfPlayerId, BossEntityId, 28u, 0),
                    MakeEvent(CombatEventKind.Tether, 22_000L, AllyPlayerId, BossEntityId, 28u, 0)
                ], hintSink);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            Step(script, tracker, sink, 23_000L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.ActionEffect, 23_000L, BossEntityId, BossEntityId, 2939u, 0)], hintSink);
            Assert.False(sink.HasGoal);

            // Nerve Cloud enrage (2938u) emits Raidwide hint and clears on ResetRun.
            Step(script, tracker, sink, 24_000L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.CastStarted, 24_000L, BossEntityId, BossEntityId, 2938u, 0)], hintSink);
            Assert.True(hintSink.ContainsHint(2938u, CombatHintKind.Raidwide));

            script.ResetRun();
            tracker.Reset();
            Step(script, tracker, sink, 24_100L, ref frameIdx, ArenaCenter, boss, Array.Empty<CombatEvent>(), hintSink);
            Assert.False(hintSink.ContainsHint(2938u, CombatHintKind.Raidwide));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

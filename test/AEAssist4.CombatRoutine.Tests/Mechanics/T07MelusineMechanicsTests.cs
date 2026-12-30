using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for t07melusine (The Second Coil of Bahamut - Turn 2, Territory 356 / CFC 99):
/// bounded arena Circle((-450, 0), 25f), complete Normal T7 action ownership with strict Savage
/// T7S (CFC 103: 2507..2526) isolation, explicit SimpleAoeComponent durations and SourceActor
/// origins, Petrifaction gaze cues, Cursed Voice cone warning, Cursed Shriek raidwide hint,
/// and ResetRun cleanup.
/// </summary>
public sealed class T07MelusineMechanicsTests
{
    private const uint TerritoryId = 356u;
    private static readonly Vector2 ArenaCenter = new(-450f, 0f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t07melusine_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t07melusine", "scripts", "T07melusineEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"t07melusine compile failed: {loaded.ErrorSummary}");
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
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 8f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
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
    public void ArenaBoundsOwnershipAndSavageIsolation()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var info = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t07melusine", info.DutyKey);
            Assert.Equal(TerritoryId, info.TerritoryId);
            Assert.Equal(ArenaShape.Circle, script.DefaultBounds.Shape);
            Assert.Equal(ArenaCenter.X, script.DefaultBounds.CenterXZ.X, 2);
            Assert.Equal(ArenaCenter.Y, script.DefaultBounds.CenterXZ.Y, 2);
            Assert.Equal(25f, script.DefaultBounds.HalfWidthOrRadius, 2);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            Step(script, tracker, sink, 1_000L, ref frameIdx, ArenaCenter, [MakeEnemy(BossEntityId, ArenaCenter)], Array.Empty<CombatEvent>());

            uint[] normalIds =
            [
                1960u, 1961u, 1962u, 1963u, 1964u, 1965u, 1967u, 1968u, 1969u,
                1970u, 1971u, 1972u, 1973u, 1979u, 1981u, 1982u, 1983u,
                2144u, 2145u, 2157u, 2158u
            ];
            for (var i = 0; i < normalIds.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, normalIds[i]), $"Missing normal T7 action {normalIds[i]}.");

            // Strict isolation from Second Coil Savage T7S (CFC 103).
            uint[] savageIds = [2507u, 2510u, 2511u, 2514u, 2516u, 2517u, 2518u, 2519u, 2520u, 2526u];
            for (var i = 0; i < savageIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageIds[i]), $"Savage T7S ID {savageIds[i]} must not be owned.");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(1963u, HazardKind.Circle, 2.5f)]
    [InlineData(1973u, HazardKind.Circle, 2.5f)]
    [InlineData(2144u, HazardKind.Circle, 4.0f)]
    public void SimpleAoe_ExplicitLuminaDurationsAndSourceActorOrigin(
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

            var casterPos = ArenaCenter + new Vector2(-4f, -3f);
            var bogusCastLoc = ArenaCenter + new Vector2(9f, 9f);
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
    public void CursedVoiceCursedShriekPetrifactionAndResetRun()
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

            // Cursed Voice (451u) on ally emits ally-owned cone hazard for 1965u and clears on StatusRemoved.
            Step(script, tracker, sink, 20_100L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.StatusApplied, 20_100L, BossEntityId, AllyPlayerId, 451u, 0)], hintSink);
            Assert.True(TryFindHazardIndex(sink, 1965u, out var voiceIdx));
            Assert.Equal(HazardKind.Cone, sink.Hazards[voiceIdx].Kind);
            Assert.Equal(HazardCertainty.AllyOwnedDynamic, sink.Hazards[voiceIdx].Certainty);
            Assert.Equal(AllyPlayerId, sink.Hazards[voiceIdx].OwnerEntityId);

            Step(script, tracker, sink, 21_000L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.StatusRemoved, 21_000L, BossEntityId, AllyPlayerId, 451u, 0)], hintSink);
            Assert.False(TryFindHazardIndex(sink, 1965u, out _));

            // Cursed Shriek (452u) emits Raidwide hint for 1968u and clears on ResetRun.
            Step(script, tracker, sink, 22_000L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.StatusApplied, 22_000L, BossEntityId, AllyPlayerId, 452u, 0)], hintSink);
            Assert.True(hintSink.ContainsHint(1968u, CombatHintKind.Raidwide));

            // Petrifaction (1969u) emits Gaze cue.
            Step(script, tracker, sink, 23_000L, ref frameIdx, ArenaCenter, boss,
                [MakeEvent(CombatEventKind.CastStarted, 23_000L, BossEntityId, BossEntityId, 1969u, 0)], hintSink);
            Assert.True(sink.Gazes.Length > 0);

            script.ResetRun();
            tracker.Reset();
            Step(script, tracker, sink, 23_100L, ref frameIdx, ArenaCenter, boss, Array.Empty<CombatEvent>(), hintSink);
            Assert.False(hintSink.ContainsHint(1968u, CombatHintKind.Raidwide));
            Assert.Equal(0, sink.Gazes.Length);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

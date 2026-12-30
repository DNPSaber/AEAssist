using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d08temple_of_the_fist (The Temple of the Fist, Territory 663 / CFC 236):
/// all 3 bosses bounded via SyncActiveBoss, three-bucket ownership (including manual Mitigation
/// ActionId 8149u, FFLogs-verified headmarkers 16u/24u/88u/89u, and tether 2u), all 7 explicit
/// SimpleAoeComponent durations and SourceActor/CastLocation origins verified against CN Lumina
/// and FFLogs, Boss 1 spread clearing, Boss 3 delayed raidwide hint and stack ActionEffect clearing,
/// and ResetRun cleanup.
/// </summary>
public sealed class D08TempleOfTheFistMechanicsTests
{
    private const uint TerritoryId = 663u;
    private const uint OidCoeurlSruti = 0x1B53u;
    private const uint OidCoeurlSmriti = 0x1B54u;
    private const uint OidArbuda = 0x1B55u;
    private const uint OidIvon = 0x1B56u;

    private static readonly Vector2 Boss1Center = new(423.15f, 460.90f);
    private static readonly Vector2 Boss2Center = new(-250f, -98f);
    private static readonly Vector2 Boss3Center = new(-250f, -462f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d08temple_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d08temple_of_the_fist", "scripts", "D08templeOfTheFistEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d08temple_of_the_fist compile failed: {loaded.ErrorSummary}");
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
        public readonly List<uint> OwnedActions = [];
        public readonly List<uint> OwnedHeadmarkers = [];
        public readonly List<uint> OwnedTethers = [];

        public void BeginFrame()
        {
            Hints.Clear();
            OwnedActions.Clear();
            OwnedHeadmarkers.Clear();
            OwnedTethers.Clear();
        }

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
        public void RegisterOwnedActionId(uint actionId) => OwnedActions.Add(actionId);
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) => OwnedHeadmarkers.Add(headmarkerId);
        public void RegisterOwnedTetherId(uint tetherId) => OwnedTethers.Add(tetherId);
    }

    private static float StepWithHints(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        RecordingHintSink hintSink,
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
        hintSink.BeginFrame();
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        activeModule.Emit(in world, hintSink);
        return world.NowSec;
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
        bool isDead = false,
        ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            isDead, false, null, null,
            isTargetable, isTargetable, false, true, 500_000u, 500_000u, 10_000u, 10_000u, targetId);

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
    public void AllThreeBosses_BoundsAndThreeBucketOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d08temple_of_the_fist", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Boss 1: Coeurl Sruti & Smriti (owns manual Mitigation 8149u + HM 24u).
            var sink1 = new EncounterMechanicSink();
            var boss1 = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidCoeurlSruti, Boss1Center),
                MakeEnemy(BossEntityId + 1UL, OidCoeurlSmriti, Boss1Center + new Vector2(4f, 0f))
            };
            Step(script, tracker, sink1, 1_000L, ref frameIdx, Boss1Center, boss1, Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.Equal(Boss1Center.X, m1.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(Boss1Center.Y, m1.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8147u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8148u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8149u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8150u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 8152u));
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 24u));

            // Boss 2: Arbuda (owns Hellseal 8161u + HM 88u/89u + 8153u/8157u/8164u).
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            var boss2 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidArbuda, Boss2Center) };
            Step(script, tracker, sink2, 2_000L, ref frameIdx, Boss2Center, boss2, Array.Empty<CombatEvent>(), out var m2);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(Boss2Center.X, m2.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(Boss2Center.Y, m2.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 8153u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 8157u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 8161u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 8164u));
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 88u));
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 89u));

            // Boss 3: Ivon Coeurlfist (owns HM 16u + Tether 2u + all Ivon action IDs).
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            var boss3 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidIvon, Boss3Center) };
            Step(script, tracker, sink3, 3_000L, ref frameIdx, Boss3Center, boss3, Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.Equal(Boss3Center.X, m3.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(Boss3Center.Y, m3.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8165u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8166u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8167u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8171u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8173u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8174u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8175u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 8176u));
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 16u));
            Assert.True(ContainsId(sink3.EngineOwnedTetherIds, 2u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(0x1B53u, 8147u, HazardKind.Circle, true, 4.0f)]
    [InlineData(0x1B53u, 8148u, HazardKind.Cone, true, 4.0f)]
    [InlineData(0x1B55u, 8157u, HazardKind.Cone, true, 4.0f)]
    [InlineData(0x1B55u, 8164u, HazardKind.Circle, false, 3.0f)]
    [InlineData(0x1B56u, 8165u, HazardKind.Cone, true, 2.5f)]
    [InlineData(0x1B56u, 8171u, HazardKind.Rect, true, 3.0f)]
    [InlineData(0x1B56u, 8173u, HazardKind.Circle, true, 4.5f)]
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
                OidCoeurlSruti => Boss1Center,
                OidArbuda => Boss2Center,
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
    public void Boss1_MitigationHintAndSpreadAndResetRun()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var hintSink = new RecordingHintSink();
            ulong frameIdx = 1UL;

            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidCoeurlSruti, Boss1Center) };
            StepWithHints(script, tracker, sink, hintSink, 20_000L, ref frameIdx, Boss1Center, boss, Array.Empty<CombatEvent>(), out _);

            // Basic Instinct (8149u) emits Mitigation hint AND stays owned in EngineOwnedActionIds.
            StepWithHints(script, tracker, sink, hintSink, 20_100L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, BossEntityId, 8149u, 0) },
                out _);
            Assert.True(hintSink.ContainsHint(8149u, CombatHintKind.Mitigation));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8149u));

            // Electrostatic Charge spread (8152u) targeting ally emits hazard with 4.0s duration and clears on CastFinished.
            var t0 = StepWithHints(script, tracker, sink, hintSink, 21_000L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 21_000L, BossEntityId, AllyPlayerId, 8152u, 0) },
                out _);
            Assert.True(TryFindHazardIndex(sink, 8152u, out var spreadIdx));
            Assert.InRange(sink.Hazards[spreadIdx].EndSec - t0, 3.9f, 4.1f);

            StepWithHints(script, tracker, sink, hintSink, 25_000L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, 25_000L, BossEntityId, AllyPlayerId, 8152u, 0) },
                out _);
            Assert.False(TryFindHazardIndex(sink, 8152u, out _));

            // ResetRun clears active combat hints.
            StepWithHints(script, tracker, sink, hintSink, 26_000L, ref frameIdx, Boss1Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 26_000L, BossEntityId, BossEntityId, 8149u, 0) },
                out _);
            Assert.True(hintSink.ContainsHint(8149u, CombatHintKind.Mitigation));
            script.ResetRun();
            tracker.Reset();
            StepWithHints(script, tracker, sink, hintSink, 26_100L, ref frameIdx, Boss1Center, boss, Array.Empty<CombatEvent>(), out _);
            Assert.False(hintSink.ContainsHint(8149u, CombatHintKind.Mitigation));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_StackClearsOnActionEffectAndDelayedHintClearsOnResolve()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var hintSink = new RecordingHintSink();
            ulong frameIdx = 1UL;

            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidIvon, Boss3Center) };
            StepWithHints(script, tracker, sink, hintSink, 30_000L, ref frameIdx, Boss3Center, boss, Array.Empty<CombatEvent>(), out _);

            // StackWithCast (8174u) stays active across CastFinished and clears on ActionEffect.
            StepWithHints(script, tracker, sink, hintSink, 30_100L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 30_100L, BossEntityId, AllyPlayerId, 8174u, 0) },
                out _);
            Assert.True(sink.HasGoal, "Expected stack goal for 8174u.");
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            StepWithHints(script, tracker, sink, hintSink, 35_000L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, 35_000L, BossEntityId, AllyPlayerId, 8174u, 0) },
                out _);
            Assert.True(sink.HasGoal, "StackWithCast must stay active until ActionEffect.");

            StepWithHints(script, tracker, sink, hintSink, 35_100L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 35_100L, BossEntityId, AllyPlayerId, 8174u, 0) },
                out _);
            Assert.False(sink.HasGoal);

            // DelayedCastHintComponent (8175u -> 8176u) emits raidwide hint for 8176u and clears on ActionEffect.
            StepWithHints(script, tracker, sink, hintSink, 40_000L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 40_000L, BossEntityId, BossEntityId, 8175u, 0) },
                out _);
            Assert.True(hintSink.ContainsHint(8176u, CombatHintKind.Raidwide));

            StepWithHints(script, tracker, sink, hintSink, 59_000L, ref frameIdx, Boss3Center, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 59_000L, BossEntityId, BossEntityId, 8176u, 0) },
                out _);
            Assert.False(hintSink.ContainsHint(8176u, CombatHintKind.Raidwide));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>m05ndancinggreen</c> (AAC Cruiserweight M1 Normal, Territory 1256, CFC 1019):
/// verifies three-bucket owned IDs, zero Savage (m5s) ID contamination, Two-Snap / Four-Snap Twist
/// delayed snapshot and opposite-flip lookahead, headmarker bindings (317/376/471),
/// Frogtourage tether (334), and Grooving status (4460) mitigation hint.
/// </summary>
public sealed class M05NDancingGreenMechanicsTests
{
    private const uint TerritoryM5N = 1256u;
    private const uint OidBoss = 0x47B6u;
    private const ulong BossEntityId = 0x40000200UL;
    private const ulong SelfPlayerId = 0x10000011UL;
    private const ulong AllyId = 0x10000012UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m05n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m05ndancinggreen", "scripts", "M05ndancinggreenEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m05ndancinggreen compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
        }
    }

    private static EntitySnapshot MakeBoss() => new(
        BossEntityId, OidBoss, CombatEntityCategory.Hostile,
        new Vector3(100f, 0f, 100f), 4f, 0f,
        false, false, null, null, true, true, false, true,
        10_000_000u, 10_000_000u, 0u, 0u, SelfPlayerId)
    { ObjectKind = EntityObjectKind.BattleNpc };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM5N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 100, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[] { MakeBoss() },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, AllyId, JobId.WhiteMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Healer, PositionYalms = new Vector3(106f, 0f, 100f) }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversAllVerifiedM5NIdsAndExcludesSavageIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                42694u, 42695u, 42696u, 42697u, 42698u,
                42741u, 42742u, 42743u, 42744u, 42745u,
                42750u, 42751u, 42754u, 42755u,
                42772u, 42775u, 42776u, 39900u, 42777u, 42778u,
                42783u, 42784u,
                42198u, 42700u, 42701u, 42702u, 42704u, 42705u, 42706u,
                42201u, 42716u, 42718u, 42720u, 42721u, 42722u, 42723u, 42724u, 42725u
            ];
            foreach (var id in expectedActions)
                Assert.Contains(id, ownedActions);

            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(317u, ownedIcons);
            Assert.Contains(376u, ownedIcons);
            Assert.Contains(471u, ownedIcons);
            Assert.DoesNotContain(601u, ownedIcons); // Unverified semantics intentionally left out.

            Assert.Contains(334u, sink.EngineOwnedTetherIds.ToArray());

            // Must never leak m5s-exclusive action IDs.
            uint[] forbiddenM5S = [42785u, 42786u, 42792u, 42809u, 42834u, 42835u, 42844u, 42846u, 42880u, 42883u, 39901u];
            foreach (var id in forbiddenM5S)
                Assert.DoesNotContain(id, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SnapTwist_EmitsDelayedRectAndOppositeFlipLookahead_ThenReplacesWithFollowUpAndClears()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(95f, 100f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 42704u, 20_000L, 1, 1UL)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 100f)
                }
            ]);

            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(42704u, sink.HazardMeta[0].ActionId);
            Assert.Equal(20f, sink.Hazards[0].Param1);
            Assert.Equal(20f, sink.Hazards[0].Param2);
            // Delayed snapshot: must not activate at nowSec when cast ends ~5s later.
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);
            Assert.True(sink.Hazards[0].StartSec > nowSec + 3.0f);
            // Opposite flip must be predicted in FutureHazards.
            Assert.Single(sink.FutureHazards.ToArray());
            Assert.Equal(HazardKind.Rect, sink.FutureHazards[0].Kind);

            // Follow-up cast 42706 replaces with live 25x25 rect and no extra future flip.
            Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(95f, 100f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 42704u, 25_000L, 1, 2UL),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 42706u, 25_000L, 1, 3UL)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 100f)
                }
            ]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(42706u, sink.HazardMeta[0].ActionId);
            Assert.Equal(25f, sink.Hazards[0].Param1);
            Assert.Equal(25f, sink.Hazards[0].Param2);
            Assert.Empty(sink.FutureHazards.ToArray());

            // Finishing clears cleanly.
            Step(module, tracker, sink, 28_500L, ref frameIdx, new Vector2(95f, 100f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 42706u, 28_500L, 1, 4UL)
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FullBeatStack_And_DeepCutTankbuster_EmitExpectedGoalAndHint()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 60_000L, ref frameIdx, new Vector2(100f, 106f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 42751u, 60_000L, 1, 1UL, TargetObjectId: AllyId)
            ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2); // 6f * 0.8f inner margin

            // StackWithCastComponent clears on ActionEffect (not CastFinished).
            Step(module, tracker, sink, 67_000L, ref frameIdx, new Vector2(100f, 106f),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 42751u, 67_000L, 1, 2UL, TargetObjectId: AllyId)
            ]);
            Assert.False(sink.HasGoal);

            // Deep Cut visual emits tankbuster hint.
            Step(module, tracker, sink, 70_000L, ref frameIdx, new Vector2(100f, 106f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 42694u, 70_000L, 1, 3UL)
            ]);
            Assert.NotNull(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GroovingStatus_EmitsMitigationHintUntilRemoved()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 90_000L, ref frameIdx, new Vector2(100f, 106f),
            [
                new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, 4460u, 90_000L, 1, 1UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 1u)
            ]);
            Assert.NotNull(sink.NextMitigationInSec);

            Step(module, tracker, sink, 95_000L, ref frameIdx, new Vector2(100f, 106f),
            [
                new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, 4460u, 95_000L, 1, 2UL, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Null(sink.NextMitigationInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

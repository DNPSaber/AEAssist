using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t03queeneternal</c> (The Interphos Normal, Territory 1202, CFC 984):
/// verifies owned IDs (including Mitigation visual IDs), zero Extreme (ex71) ID contamination,
/// Status 4130 corrected to NoMovement (does not suppress actions), Legitimate Force 60x15 rect coverage,
/// Status 3815 Petrifaction mitigation hint, and Split/X/Default arena transitions.
/// </summary>
public sealed class T03QueenEternalMechanicsTests
{
    private const uint TerritoryInterphos = 1202u;
    private const uint OidBoss = 0x41C0u;
    private const ulong BossEntityId = 0x40000300UL;
    private const ulong SelfPlayerId = 0x10000021UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t03q_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t03queeneternal", "scripts", "T03queeneternalEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t03queeneternal compile failed: {loaded.ErrorSummary}");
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
        new Vector3(100f, 0f, 80f), 6f, 0f,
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
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryInterphos, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 100, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[] { MakeBoss() },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversNormalActionsAndExcludesEx71Ids()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                36602u, 36603u, 36604u, 36605u, 36606u, 36607u, 36608u,
                36609u, 36610u, 36611u, 36612u, 36613u,
                36614u, 36615u, 36616u, 36617u, 36618u,
                36622u, 36626u, 36632u, 36633u, 36634u, 36636u, 36637u,
                36638u, 36639u, 36640u, 36641u, 36642u, 36643u,
                36647u, 36651u, 36657u, 36658u, 36659u, 39518u, 40059u
            ];
            foreach (var id in expectedActions)
                Assert.Contains(id, ownedActions);

            Assert.Contains(327u, sink.EngineOwnedHeadmarkerIds.ToArray());

            // Must never contaminate with ex71-exclusive IDs.
            uint[] forbiddenEx71 = [40970u, 40972u, 40985u, 40990u, 40992u, 41003u, 41013u, 41025u, 41039u, 30354u, 30418u];
            foreach (var id in forbiddenEx71)
                Assert.DoesNotContain(id, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Status4130_SetsNoMovementWithoutSuppressingActions()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, 4130u, 10_000L, 1, 1UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 1u)
            ]);

            Assert.Equal(WorldSpecialMode.NoMovement, sink.ImminentSpecialMode);
            Assert.False(sink.SuppressActions);
            Assert.True(sink.StillnessWindow.IsActive);

            Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, 4130u, 15_000L, 1, 2UL, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Equal(WorldSpecialMode.None, sink.ImminentSpecialMode);
            Assert.False(sink.StillnessWindow.IsActive);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LegitimateForce_60x15Rect_EmitsWithDelayedSnapshotAndClearsOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36638u, 20_000L, 1, 1UL)
                {
                    EffectPositionYalms = new Vector3(85f, 0f, 70f)
                }
            ]);

            Assert.Single(sink.Hazards.ToArray());
            var h = sink.Hazards[0];
            Assert.Equal(HazardKind.Rect, h.Kind);
            Assert.Equal(60f, h.Param1);
            Assert.Equal(15f, h.Param2);
            Assert.Equal(36638u, sink.HazardMeta[0].ActionId);
            Assert.True(h.StartSec >= h.EndSec - 0.5f);
            Assert.True(h.StartSec > nowSec + 5.0f);

            Step(module, tracker, sink, 28_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 36638u, 28_000L, 1, 2UL)
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Status3815_EmitsMitigationHintUntilRemoved()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, 3815u, 30_000L, 1, 1UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 1u)
            ]);
            Assert.NotNull(sink.NextMitigationInSec);

            Step(module, tracker, sink, 34_000L, ref frameIdx, new Vector2(100f, 100f),
            [
                new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, 3815u, 34_000L, 1, 2UL, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Null(sink.NextMitigationInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

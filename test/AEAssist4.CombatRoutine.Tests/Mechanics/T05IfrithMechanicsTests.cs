using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>t05ifrith</c> (The Bowl of Embers Hard, Territory 292, CFC 59):
/// verifies Unbounded() is replaced by bounded Circle(0,0,19.5), strict isolation from 4p MSQ Ifrit
/// (453-458, 733-734) and EX4-only IDs (1528-1536, 1677), Incinerate (1353) cleave scoped to 0xD1,
/// explicit 3.0s durations for Eruption (1358) and Radiant Plume (1359), Hellfire (1357) Raidwide hint,
/// shell/instant ownership (1354-1356), and ResetRun cleanup.
/// </summary>
public sealed class T05IfrithMechanicsTests
{
    private const uint TerritoryId = 292u;
    private const uint OidIfritHard = 0xD1u;

    private const uint AidIncinerate = 1353u;
    private const uint AidVulcanBurst = 1354u;
    private const uint AidEruptionShell = 1355u;
    private const uint AidRadiantPlumeShell = 1356u;
    private const uint AidHellfire = 1357u;
    private const uint AidEruption = 1358u;
    private const uint AidRadiantPlume = 1359u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t05ifrith_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t05ifrith", "scripts", "T05ifrithEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"t05ifrith script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static void AssertNoCrossDifficultyIds(ReadOnlySpan<uint> ownedActions)
    {
        // 4p MSQ t_w1fa_1045 IDs
        foreach (var id in new[] { 453u, 454u, 457u, 458u, 733u, 734u })
            Assert.False(ContainsId(ownedActions, id), $"Unexpected MSQ Ifrit ActionId {id} in owned actions.");
        // EX4-only IDs (1359 is SE-shared)
        foreach (var id in new[] { 1528u, 1529u, 1530u, 1531u, 1532u, 1534u, 1535u, 1536u, 1677u })
            Assert.False(ContainsId(ownedActions, id), $"Unexpected EX4 Ifrit ActionId {id} in owned actions.");
    }

    private static EntitySnapshot MakeBoss(ulong targetObjectId) => new(
        ObjectId: BossEntityId,
        DataId: OidIfritHard,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: Vector3.Zero,
        HitboxRadiusYalms: 5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 50, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 10_000u, 10_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(0f, 0f, 6f) }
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
    public void ArenaBounds_IsBoundedCircleNotUnbounded_AndOwnershipClean()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-5f, 0f), new EntitySnapshot[] { MakeBoss(Ally1Id) }, Array.Empty<CombatEvent>());

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21f, 0f)));

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidIncinerate));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVulcanBurst));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEruptionShell));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRadiantPlumeShell));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHellfire));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEruption));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRadiantPlume));
            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
            AssertNoCrossDifficultyIds(sink.EngineOwnedActionIds);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void IncinerateCleave_EruptionAndPlume3s_HellfireHint_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeBoss(Ally1Id) };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidEruption, 20_000L, 1, 1UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(8f, 0f, -4f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidRadiantPlume, 20_000L, 2, 2UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(-8f, 0f, 4f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidHellfire, 20_000L, 3, 3UL, TargetObjectId: BossEntityId)
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-5f, 0f), entities, events);

            var hasCleave = false;
            var hasEruption = false;
            var hasPlume = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidIncinerate && h.Kind == HazardKind.Cone)
                {
                    Assert.Equal(15f, h.Param1, 1);
                    hasCleave = true;
                }
                else if (aid == AidEruption && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(8f, h.Param1, 1);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    Assert.Equal(new Vector2(8f, -4f), h.Origin);
                    hasEruption = true;
                }
                else if (aid == AidRadiantPlume && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(8f, h.Param1, 1);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    Assert.Equal(new Vector2(-8f, 4f), h.Origin);
                    hasPlume = true;
                }
            }

            Assert.True(hasCleave);
            Assert.True(hasEruption);
            Assert.True(hasPlume);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidHellfire));

            // Suppress cleave cone when boss targets local player.
            Step(module, tracker, sink, 23_500L, ref frameIdx, new Vector2(-5f, 0f), new EntitySnapshot[] { MakeBoss(SelfPlayerId) }, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);

            module.ResetRun();
            Step(module, tracker, sink, 24_000L, ref frameIdx, new Vector2(-5f, 0f), Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

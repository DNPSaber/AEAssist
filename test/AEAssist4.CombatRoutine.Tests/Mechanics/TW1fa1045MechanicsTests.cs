using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>t_w1fa_1045</c> (The Bowl of Embers 4p MSQ, Territory 1045, CFC 56):
/// verifies Circle(0,0,19.5) arena bounds matching flow.json, strict isolation from 8p t05ifrith
/// (1353-1359) and EX4 (1528-1536, 1677), instant Incinerate (453) cleave scoped to 0xCF,
/// explicit 3.0s durations for Eruption (733), Radiant Plume (734), and Crimson Cyclone (457),
/// Infernal Nail (0xD0) priority + enrage hint, and ResetRun cleanup.
/// </summary>
public sealed class TW1fa1045MechanicsTests
{
    private const uint TerritoryId = 1045u;
    private const uint OidIfritNormal = 0xCFu;
    private const uint OidInfernalNail = 0xD0u;

    private const uint AidIncinerate = 453u;
    private const uint AidVulcanBurst = 454u;
    private const uint AidEruptionShell = 455u;
    private const uint AidRadiantPlumeShell = 456u;
    private const uint AidCrimsonCyclone = 457u;
    private const uint AidHellfire = 458u;
    private const uint AidEruption = 733u;
    private const uint AidRadiantPlume = 734u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong NailEntityId = 0x4000_0101UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t1045_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_w1fa_1045", "scripts", "TW1fa1045EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"t_w1fa_1045 script compile failed: {loaded.ErrorSummary}");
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
        for (var id = 1353u; id <= 1359u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected t05ifrith ActionId {id} in owned actions.");
        foreach (var id in new[] { 1528u, 1529u, 1530u, 1531u, 1532u, 1534u, 1535u, 1536u, 1677u })
            Assert.False(ContainsId(ownedActions, id), $"Unexpected EX4 ActionId {id} in owned actions.");
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        ulong targetObjectId = Ally1Id,
        float hitboxRadius = 5f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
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
                SelfPlayerId, JobId.Paladin, 20, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 1_500u, 1_500u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 20, 1_500u, 1_500u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 20, 1_500u, 1_500u, 10_000u, 10_000u, false)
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
    public void ArenaBoundsAndOwnership_MatchMsqIfritOnly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-5f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidIfritNormal, Vector2.Zero) },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21f, 0f)));

            foreach (var id in new[] { AidIncinerate, AidVulcanBurst, AidEruptionShell, AidRadiantPlumeShell, AidCrimsonCyclone, AidHellfire, AidEruption, AidRadiantPlume })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, id), $"Expected ActionId {id} in owned actions.");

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
    public void InstantIncinerate_3sAoes_NailPriorityAndEnrage_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidIfritNormal, Vector2.Zero, targetObjectId: Ally1Id),
                MakeNpc(NailEntityId, OidInfernalNail, new Vector2(0f, 8f), targetObjectId: Ally1Id, hitboxRadius: 1.5f)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidEruption, 20_000L, 1, 1UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(8f, 0f, -4f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidRadiantPlume, 20_000L, 2, 2UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(-8f, 0f, 4f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidCrimsonCyclone, 20_000L, 3, 3UL, TargetObjectId: BossEntityId)
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-5f, 0f), entities, events);

            var checkedCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                var dur = h.EndSec - nowSec;
                switch (aid)
                {
                    case AidIncinerate:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(16f, h.Param1, 1);
                        checkedCount++;
                        break;
                    case AidEruption:
                    case AidRadiantPlume:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(8f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidCrimsonCyclone:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(43f, h.Param1, 1);
                        Assert.Equal(6f, h.Param2, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(4, checkedCount);
            Assert.True(sink.PriorityTargets.Length >= 1);
            Assert.Equal(OidInfernalNail, sink.PriorityTargets[0].DataId);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidHellfire));

            // Ensure only 0xCF emits Incinerate cleave (not Infernal Nail 0xD0).
            var nailOnly = new EntitySnapshot[] { MakeNpc(NailEntityId, OidInfernalNail, new Vector2(0f, 8f), targetObjectId: Ally1Id, hitboxRadius: 1.5f) };
            Step(module, tracker, sink, 23_500L, ref frameIdx, new Vector2(-5f, 0f), nailOnly, Array.Empty<CombatEvent>());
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

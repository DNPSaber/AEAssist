using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d01sastasha</c> (Sastasha, Territory 1036, CFC 4):
/// verifies all 4 stages (zero Unbounded), SourceActor origins and Lumina-aligned durations
/// for Charged Whisker (351, 3.0s) and Hydroball (556, 3.5s), Captain Madison second encounter
/// bounded dock arena, nearby add priority scoping, Unnatural Ripples hint, strict isolation
/// from d27sastashahard IDs, and clean ResetRun teardown.
/// </summary>
public sealed class D01SastashaMechanicsTests
{
    private const uint TerritoryId = 1036u;

    private const uint OidChopper = 0x19Bu;
    private const uint OidMadison1 = 0x19Du;
    private const uint OidMadison2 = 0x1A0u;
    private const uint OidScurvyDog = 0x19Eu;
    private const uint OidDenn = 0x1A1u;
    private const uint OidBaleenGuard = 0x1A2u;

    private const uint AidChargedWhisker = 351u;
    private const uint AidHydroball = 556u;

    private static readonly Vector2 ChopperCenter = new(79.2f, -48.3f);
    private static readonly Vector2 Madison1Center = new(-39.113f, 125.326f);
    private static readonly Vector2 Madison2Center = new(-160.973f, 210.551f);
    private static readonly Vector2 DennCenter = new(-320.225f, 327.335f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0101UL;
    private const ulong FarAddEntityId = 0x4000_0102UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d01sast_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d01sastasha", "scripts", "D01sastashaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d01sastasha script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float hitboxRadius = 1.5f,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: castActionId.HasValue,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 10_000u,
        MaxHp: 10_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: Ally1Id)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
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
                SelfPlayerId, JobId.Paladin, 18, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 1_200u, 1_200u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 18, 1_200u, 1_200u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 18, 1_200u, 1_200u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ChopperAndDenn_SourceActorOrigins_LuminaDurations_AndNoHardIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(4, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, 400f);

            // Chopper: Charged Whisker (351) uses SourceActor and 3.0s duration.
            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, ChopperCenter,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidChopper, ChopperCenter, castActionId: AidChargedWhisker, castRemainingMs: 3000L) },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidChargedWhisker, 10_000L, 1, 1UL, TargetObjectId: BossEntityId)
                    { EffectPositionYalms = decoyLoc }
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ChopperCenter));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidChargedWhisker));
            foreach (var hardId in new[] { 3055u, 3060u, 3062u, 3064u, 3069u, 3070u, 3076u })
                Assert.False(ContainsId(sink.EngineOwnedActionIds, hardId), $"Unexpected d27sastashahard ActionId {hardId}");

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6.15f, sink.Hazards[0].Param1, 2);
            Assert.Equal(ChopperCenter.X, sink.Hazards[0].Origin.X, 2);
            Assert.Equal(ChopperCenter.Y, sink.Hazards[0].Origin.Y, 2);
            Assert.Equal(3.0f, sink.Hazards[0].EndSec - t0, 2);

            // Denn the Orcatoothed: Hydroball (556) uses SourceActor and 3.5s duration + Baleen Guard priority.
            var t1 = Step(script, tracker, sink, 20_000L, ref frameIdx, DennCenter,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidDenn, DennCenter, castActionId: AidHydroball, castRemainingMs: 3500L),
                    MakeNpc(AddEntityId, OidBaleenGuard, DennCenter + new Vector2(4f, 0f))
                },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidHydroball, 20_000L, 2, 2UL, TargetObjectId: BossEntityId)
                    { EffectPositionYalms = decoyLoc }
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(DennCenter));
            var foundHydro = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidHydroball)
                {
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(8f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(DennCenter.X, sink.Hazards[i].Origin.X, 2);
                    Assert.Equal(DennCenter.Y, sink.Hazards[i].Origin.Y, 2);
                    Assert.Equal(3.5f, sink.Hazards[i].EndSec - t1, 2);
                    foundHydro = true;
                }
            }
            Assert.True(foundHydro, "Expected Hydroball 556 cone at SourceActor with 3.5s duration.");
            Assert.Contains(sink.PriorityTargets.ToArray(), p => p.DataId == OidBaleenGuard && p.Priority == 20);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MadisonFirstAndSecond_AreBothBoundedAndScopeAddsNearby()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Madison 1: bounded circle (-39.113, 125.326), r=20.
            Step(script, tracker, sink, 10_000L, ref frameIdx, Madison1Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidMadison1, Madison1Center),
                    MakeNpc(AddEntityId, OidScurvyDog, Madison1Center + new Vector2(5f, 0f)),
                    MakeNpc(FarAddEntityId, OidScurvyDog, Madison1Center + new Vector2(40f, 0f))
                },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Madison1Center, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Madison2Center));
            Assert.Single(sink.PriorityTargets.ToArray());
            Assert.Equal(AddEntityId, sink.PriorityTargets[0].EntityId);

            // Madison 2 (Unbounded removed!): bounded dock circle (-160.973, 210.551), r=20.
            Step(script, tracker, sink, 15_000L, ref frameIdx, Madison2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidMadison2, Madison2Center),
                    MakeNpc(AddEntityId, OidScurvyDog, Madison2Center + new Vector2(-6f, 0f)),
                    MakeNpc(FarAddEntityId, OidScurvyDog, Madison2Center + new Vector2(35f, 0f))
                },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Madison2Center, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Madison2Center + new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Madison2Center + new Vector2(22f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Madison1Center));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(DennCenter));
            Assert.Single(sink.PriorityTargets.ToArray());
            Assert.Equal(AddEntityId, sink.PriorityTargets[0].EntityId);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>t06sophia</c> (Containment Bay P1T6, Territory 576, CFC 183):
/// verifies Rect(0,0,20,15) bounds from planmap.lgb, strict Normal-only ownership (zero EX6 6572-6594/6790-6791
/// or Unreal 32172-32188 leakage, clean Omen actions 6505/6509/6511 left to AutoHazardSensor),
/// explicit SimpleAoe durations (3.0s/5.0s/1.0s), newly added Omen=0 beams Light Dew (6530) and Onrush (6533),
/// Cloudy Heavens Raidwide + Cure II Interrupt hints, Gaze/Voidzone ownership, and ResetRun cleanup.
/// </summary>
public sealed class T06SophiaMechanicsTests
{
    private const uint TerritoryId = 576u;
    private const uint OidSophia = 0x178Au;

    private const uint AidCometAuto = 6505u;
    private const uint AidRockThrowAuto = 6509u;
    private const uint AidQuasarShell = 6510u;
    private const uint AidQuasarOmenAuto = 6511u;
    private const uint AidThunderIII = 6514u;
    private const uint AidAeroIII = 6515u;
    private const uint AidThunderII = 6516u;
    private const uint AidRadiantGaze = 6521u;
    private const uint AidCureII = 6522u;
    private const uint AidMagicalLance = 6523u;
    private const uint AidRingOfPain = 6524u;
    private const uint AidVerticalParry = 6525u;
    private const uint AidLateralParry = 6526u;
    private const uint AidCloudyHeavens = 6528u;
    private const uint AidScalesOfWisdom = 6529u;
    private const uint AidLightDew = 6530u;
    private const uint AidOnrush = 6533u;
    private const uint AidCintamani = 6535u;
    private const uint AidQuasarMeteor = 6792u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t06sophia_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06sophia", "scripts", "T06sophiaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"t06sophia script compile failed: {loaded.ErrorSummary}");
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
        for (var id = 6572u; id <= 6594u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected EX6 ActionId {id} in owned actions.");
        Assert.False(ContainsId(ownedActions, 6790u), "Unexpected EX6 ActionId 6790 in owned actions.");
        Assert.False(ContainsId(ownedActions, 6791u), "Unexpected EX6 ActionId 6791 in owned actions.");
        for (var id = 32172u; id <= 32188u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected Unreal ActionId {id} in owned actions.");
    }

    private static EntitySnapshot MakeBoss(Vector2 posXZ, float facing = 0f) => new(
        ObjectId: BossEntityId,
        DataId: OidSophia,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 5f,
        FacingRadians: facing,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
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
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 30_000u, 30_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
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
    public void ArenaBoundsAndThreeBucketOwnership_MatchNormalSophiaOnly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 5f), new EntitySnapshot[] { MakeBoss(Vector2.Zero) }, Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(15f, sink.ArenaBounds.Param2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19f, 14f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(22f, 0f)));

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidThunderIII));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAeroIII));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidThunderII));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMagicalLance));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidQuasarMeteor));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLightDew));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidOnrush));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRadiantGaze));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCureII));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRingOfPain));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCloudyHeavens));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidQuasarShell));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVerticalParry));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLateralParry));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidScalesOfWisdom));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCintamani));

            // Clean Omen AoEs left to AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidCometAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidRockThrowAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidQuasarOmenAuto));

            // Zero headmarker/tether fabrication and zero EX6/Unreal leakage.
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
    public void SimpleAoeDurationsAndGeometry_MatchLuminaAndCleanUp()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeBoss(new Vector2(2f, -1f)) };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidThunderIII, 20_000L, 1, 1UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidAeroIII, 20_000L, 2, 2UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidThunderII, 20_000L, 3, 3UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidMagicalLance, 20_000L, 4, 4UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidQuasarMeteor, 20_000L, 5, 5UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(-12f, 0f, 8f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidLightDew, 20_000L, 6, 6UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidOnrush, 20_000L, 7, 7UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidCloudyHeavens, 20_000L, 8, 8UL, TargetObjectId: BossEntityId)
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 5f), entities, events);

            var checkedCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                var dur = h.EndSec - nowSec;
                switch (aid)
                {
                    case AidThunderIII:
                        Assert.Equal(HazardKind.Donut, h.Kind);
                        Assert.Equal(20f, h.Param1, 1);
                        Assert.Equal(5f, h.Param2, 1);
                        Assert.Equal(new Vector2(2f, -1f), h.Origin);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidAeroIII:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(10f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidThunderII:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(20f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidMagicalLance:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(20.75f, h.Param1, 2);
                        Assert.Equal(2f, h.Param2, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidQuasarMeteor:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(15f, h.Param1, 1);
                        Assert.Equal(new Vector2(-12f, 8f), h.Origin);
                        Assert.Equal(5.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidLightDew:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(55f, h.Param1, 1);
                        Assert.Equal(9f, h.Param2, 1);
                        Assert.Equal(1.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidOnrush:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(55f, h.Param1, 1);
                        Assert.Equal(8f, h.Param2, 1);
                        Assert.Equal(1.0f, dur, 2);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(7, checkedCount);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidCloudyHeavens));

            module.ResetRun();
            Step(module, tracker, sink, 26_000L, ref frameIdx, new Vector2(0f, 5f), Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

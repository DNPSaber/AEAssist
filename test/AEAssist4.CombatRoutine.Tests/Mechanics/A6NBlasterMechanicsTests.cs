using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>a6nblaster</c> (Alexander - The Cuff of the Son Normal, Territory 521, CFC 137):
/// verifies all 4 boss stages (Blaster/Brawler/Swindler/Vortexer), arena bounds, strict A6N-only ownership
/// (zero A6S 5617-5642 leakage), explicit SimpleAoe durations (5907 5.0s, 5901 3.0s, 5926 3.0s),
/// Brawler 5911 line cleave, Swindler HM 37 ownership + dual Enumeration HM 64/66 stacks,
/// Vortexer Ultra Flash LoS / HM 67 spread / HM 68 stack / Super Cyclone knockback + raidwide, and ResetRun cleanup.
/// </summary>
public sealed class A6NBlasterMechanicsTests
{
    private const uint TerritoryId = 521u;

    private const uint OidBlaster = 0x15CBu;
    private const uint OidBrawler = 0x15CEu;
    private const uint OidSwindler = 0x15CFu;
    private const uint OidVortexer = 0x15D0u;
    private const uint OidIceBlock = 0x15D1u;

    private const uint AidMinefield = 5901u;
    private const uint AidMirageSystem = 5906u;
    private const uint AidSupercharge = 5907u;
    private const uint AidSingleBuster = 5911u;
    private const uint AidEnumeration = 5918u;
    private const uint AidBioArithmeticks = 5919u;
    private const uint AidUltraFlash = 5922u;
    private const uint AidCrashingWave = 5924u;
    private const uint AidEarthMissile = 5926u;
    private const uint AidIceMissile = 5927u;
    private const uint AidSuperCyclone = 5928u;

    private const uint IconMirage = 8u;
    private const uint IconHeight = 37u;
    private const uint IconEnumerationAlt = 64u;
    private const uint IconEnumeration = 66u;
    private const uint IconIceMissile = 67u;
    private const uint IconCrashingWave = 68u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong IceBlockEntityId = 0x4000_0200UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a6nblaster_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a6nblaster", "scripts", "A6nblasterEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"a6nblaster script compile failed: {loaded.ErrorSummary}");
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

    private static void AssertNoSavageIds(ReadOnlySpan<uint> ownedActions)
    {
        for (var id = 5617u; id <= 5642u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected A6S ActionId {id} in owned actions.");
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        float facing = 0f,
        ulong targetObjectId = Ally1Id,
        bool isHostile = true,
        bool isTargetable = true,
        float hitboxRadius = 2.0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facing,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EncounterModule ActivateStage(
        MultiBossEncounterScript script,
        uint bossDataId,
        Vector2 bossPosXZ,
        Vector2 playerPosXZ)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryId, 1UL),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerPosXZ.X, 0f, playerPosXZ.Y),
                0f, 30_000u, 30_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[] { MakeNpc(BossEntityId, bossDataId, bossPosXZ) },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerPosXZ.X, 0f, playerPosXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(bossPosXZ.X + 4f, 0f, bossPosXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        var module = script.SyncActiveBoss(in frame);
        Assert.NotNull(module);
        return module;
    }

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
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
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 30_000u, 30_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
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
    public void BlasterStage_OwnershipAndExplicitDurations_MatchLumina()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidBlaster, new Vector2(0f, -120f), new Vector2(-5f, -120f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBlaster, new Vector2(0f, -120f)) };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidSupercharge, 20_000L, 1, 1UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidMinefield, 20_000L, 2, 2UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(6f, 0f, -118f) }
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-5f, -120f), new Vector2(5f, -120f), entities, events);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, -120f), sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSupercharge));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMinefield));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMirageSystem));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconMirage));
            AssertNoSavageIds(sink.EngineOwnedActionIds);

            var hasSupercharge = false;
            var hasMinefield = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidSupercharge && h.Kind == HazardKind.Rect)
                {
                    Assert.Equal(72.3f, h.Param1, 1);
                    Assert.Equal(2.5f, h.Param2, 1);
                    Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                    hasSupercharge = true;
                }
                else if (aid == AidMinefield && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(5f, h.Param1, 1);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    hasMinefield = true;
                }
            }
            Assert.True(hasSupercharge);
            Assert.True(hasMinefield);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BrawlerStage_SingleBusterLineCleave_RespectsAllyVsSelfTarget()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidBrawler, new Vector2(0f, -184f), new Vector2(-6f, -184f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var allyTarget = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBrawler, new Vector2(0f, -184f), targetObjectId: Ally1Id) };
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-6f, -184f), new Vector2(6f, -184f), allyTarget, Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, -184f), sink.ArenaBounds.Center);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSingleBuster));
            AssertNoSavageIds(sink.EngineOwnedActionIds);

            var hasRect = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidSingleBuster && h.Kind == HazardKind.Rect)
                {
                    Assert.Equal(70f, h.Param1, 1);
                    Assert.Equal(4f, h.Param2, 1);
                    hasRect = true;
                }
            }
            Assert.True(hasRect);

            // When targeting local player, CleaveComponent suppresses self rect.
            var selfTarget = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBrawler, new Vector2(0f, -184f), targetObjectId: SelfPlayerId) };
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(-6f, -184f), new Vector2(6f, -184f), selfTarget, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SwindlerStage_BoundsHeightOwnership_AndBothEnumerationStacks()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidSwindler, new Vector2(0f, -248f), new Vector2(-5f, -248f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidSwindler, new Vector2(0f, -248f)) };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, BossEntityId, IconHeight, 30_000L, 1, 1UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.Headmarker, BossEntityId, IconEnumerationAlt, 30_000L, 2, 2UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.CastStarted, BossEntityId, AidBioArithmeticks, 30_000L, 3, 3UL, TargetObjectId: BossEntityId)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(-5f, -248f), new Vector2(8f, -248f), entities, events);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -267.38f)));

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconHeight));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconEnumerationAlt));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconEnumeration));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEnumeration));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBioArithmeticks));
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidBioArithmeticks));
            AssertNoSavageIds(sink.EngineOwnedActionIds);

            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(8f, -248f), sink.Goal.TargetPosition);
            Assert.Equal(0, sink.Hazards.Length);

            // Clear HM 64 via 5918 EventCast, then verify HM 66 also stacks.
            Step(module, tracker, sink, 35_200L, ref frameIdx, new Vector2(-5f, -248f), new Vector2(8f, -248f), entities,
                new CombatEvent[] { new(CombatEventKind.ActionEffect, BossEntityId, AidEnumeration, 35_200L, 1, 10UL, TargetObjectId: Ally1Id) });
            Assert.False(sink.HasGoal);

            Step(module, tracker, sink, 36_000L, ref frameIdx, new Vector2(-5f, -248f), new Vector2(-8f, -252f), entities,
                new CombatEvent[] { new(CombatEventKind.Headmarker, BossEntityId, IconEnumeration, 36_000L, 1, 11UL, TargetObjectId: Ally1Id) });
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(-8f, -252f), sink.Goal.TargetPosition);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VortexerStage_EarthMissileDuration_LoS_Knockback_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var module = ActivateStage(script, OidVortexer, new Vector2(0f, -312f), new Vector2(-5f, -312f));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidVortexer, new Vector2(0f, -312f)),
                MakeNpc(IceBlockEntityId, OidIceBlock, new Vector2(8f, -312f), isHostile: false, isTargetable: false, hitboxRadius: 1.5f)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidEarthMissile, 40_000L, 1, 1UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(-10f, 0f, -312f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidUltraFlash, 40_000L, 2, 2UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidSuperCyclone, 40_000L, 3, 3UL, TargetObjectId: BossEntityId)
            };

            var nowSec = Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(-5f, -312f), new Vector2(5f, -312f), entities, events);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(0f, -312f), sink.ArenaBounds.Center);
            Assert.Equal(24f, sink.ArenaBounds.Param1);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEarthMissile));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidUltraFlash));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCrashingWave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidIceMissile));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSuperCyclone));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconIceMissile));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconCrashingWave));
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidSuperCyclone));
            AssertNoSavageIds(sink.EngineOwnedActionIds);

            var hasEarthMissile = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                if (sink.HazardMeta[i].ActionId == AidEarthMissile && h.Kind == HazardKind.Circle)
                {
                    Assert.Equal(5f, h.Param1, 1);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    hasEarthMissile = true;
                }
            }
            Assert.True(hasEarthMissile);
            Assert.True(sink.Knockbacks.Length >= 1);

            script.ResetRun();
            Step(module, tracker, sink, 41_000L, ref frameIdx, new Vector2(-5f, -312f), new Vector2(5f, -312f), Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

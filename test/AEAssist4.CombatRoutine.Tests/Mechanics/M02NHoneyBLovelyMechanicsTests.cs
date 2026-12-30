using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior and regression tests for AAC Light-heavyweight M2 Normal (m02nhoneyblovely, Territory 1227).
/// Covers three-bucket ownership, headmarker conflict suppression (230/317/375/515/517),
/// Tempting Twist donut inner radius (30y/7y), Fracture towers (37240), moving Sweetheart orbs (37244),
/// and exit/reset hygiene.
/// </summary>
public sealed class M02NHoneyBLovelyMechanicsTests
{
    private const uint TerritoryM2N = 1227u;
    private const uint OidBoss = 0x422Au;
    private const uint OidSweetheart = 0x422Cu;

    private const uint AidCallMeHoney = 37220u;
    private const uint AidSweetheartGustShell = 37223u;
    private const uint AidSweetheartGustAoe = 37224u;
    private const uint AidSplashOfVenomAoe = 37231u;
    private const uint AidDropOfVenomAoe = 37232u;
    private const uint AidHoneyBLiveCast = 37234u;
    private const uint AidHoneyBLiveResolve = 39550u;
    private const uint AidFractureTower = 37240u;
    private const uint AidHeartsoreAoe = 37242u;
    private const uint AidHoneyBFinale = 37243u;
    private const uint AidSweetheartTouch = 37244u;
    private const uint AidTemptingTwistAoe1 = 39738u;
    private const uint AidTemptingTwistAoe2 = 39740u;
    private const uint AidHeartsickAoe = 39821u;

    // Omen-backed casts intentionally left to AutoHazardSensor.
    private const uint AidPoisonCloudFracture = 37230u;
    private const uint AidBlowKiss = 37235u;
    private const uint AidHeartStruck4 = 37237u;
    private const uint AidHeartStruck6 = 37238u;
    private const uint AidHeartStruck10 = 37239u;
    private const uint AidBlindingLove1 = 39525u;
    private const uint AidBlindingLove2 = 39526u;
    private const uint AidLoveseeker = 39617u;
    private const uint AidHoneyBeeline1 = 39737u;
    private const uint AidHoneyBeeline2 = 39739u;

    private const uint IconSweetheartGustTb = 230u;
    private const uint IconDropOfVenom = 317u;
    private const uint IconSplashOfVenom = 375u;
    private const uint IconHeartsore = 515u;
    private const uint IconHeartsick = 517u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;
    private const ulong Ally2Id = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000200UL;
    private const ulong OrbEntityId = 0x40000300UL;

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

    private static EncounterScriptLoadResult LoadM2NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m02n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m02nhoneyblovely", "scripts", "M02nhoneyblovelyEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m02nhoneyblovely script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = false,
        bool isHostile = true,
        bool isDead = false,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        ulong? castTargetId = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 4f : 0.5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: castTargetId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var members = party ?? new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            },
            new(1, Ally1Id, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(106f, 0f, 100f)
            },
            new(2, Ally2Id, JobId.Pictomancer, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = new Vector3(94f, 0f, 100f)
            }
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM2N, frameIdx++),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Paladin, 100, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = members,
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
    public void RegisterOwnedIds_CoversBlindSpotsAndHeadmarkers_LeavesOmenCastsToAutoSensor()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true)
            ];
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedOwnedActions =
            [
                AidCallMeHoney,
                AidSweetheartGustShell,
                AidSweetheartGustAoe,
                AidSplashOfVenomAoe,
                AidDropOfVenomAoe,
                AidHoneyBLiveCast,
                AidHoneyBLiveResolve,
                AidFractureTower,
                AidHeartsoreAoe,
                AidHoneyBFinale,
                AidSweetheartTouch,
                AidTemptingTwistAoe1,
                AidTemptingTwistAoe2,
                AidHeartsickAoe
            ];
            foreach (var aid in expectedOwnedActions)
                Assert.Contains(aid, ownedActions);

            uint[] expectedOwnedIcons =
            [
                IconSweetheartGustTb,
                IconDropOfVenom,
                IconSplashOfVenom,
                IconHeartsore,
                IconHeartsick
            ];
            foreach (var iconId in expectedOwnedIcons)
                Assert.Contains(iconId, ownedIcons);

            Assert.Empty(ownedTethers);

            uint[] expectedAutoSensed =
            [
                AidPoisonCloudFracture,
                AidBlowKiss,
                AidHeartStruck4,
                AidHeartStruck6,
                AidHeartStruck10,
                AidBlindingLove1,
                AidBlindingLove2,
                AidLoveseeker,
                AidHoneyBeeline1,
                AidHoneyBeeline2
            ];
            foreach (var aid in expectedAutoSensed)
                Assert.DoesNotContain(aid, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TemptingTwistDonut_EmitsExactInnerRadiusAndDelayedSnapshot()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            EntitySnapshot[] baseEntities =
            [
                MakeNpc(BossEntityId, OidBoss, center, isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false)
            ];
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 105f), baseEntities, []);

            EntitySnapshot[] castingEntities =
            [
                MakeNpc(BossEntityId, OidBoss, center, isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidTemptingTwistAoe1, castRemainingMs: 6_200L, castTotalMs: 6_200L, castLocation: center)
            ];
            CombatEvent[] castStart =
            [
                new(CombatEventKind.CastStarted, HelperEntityId, AidTemptingTwistAoe1, 10_100L, 3, 1UL)
                {
                    EffectPositionYalms = center
                }
            ];
            Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(100f, 105f), castingEntities, castStart);

            Assert.Equal(1, sink.Hazards.Length);
            var donut = sink.Hazards[0];
            Assert.Equal(HazardKind.Donut, donut.Kind);
            Assert.Equal(30f, donut.Param1);
            Assert.Equal(7f, donut.Param2);
            Assert.Equal(AidTemptingTwistAoe1, sink.HazardMeta[0].ActionId);
            Assert.True(donut.StartSec >= donut.EndSec - 0.5f, $"Expected delayed snapshot, got StartSec={donut.StartSec}, EndSec={donut.EndSec}");

            CombatEvent[] castFinish =
            [
                new(CombatEventKind.CastFinished, HelperEntityId, AidTemptingTwistAoe1, 16_300L, 3, 2UL)
            ];
            Step(module, tracker, sink, 16_300L, ref frameIdx, new Vector2(100f, 105f), baseEntities, castFinish);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DropOfVenomStackAndHeartsickStacks_EmitStackGoalsAndClearCleanly()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            EntitySnapshot[] baseEntities =
            [
                MakeNpc(BossEntityId, OidBoss, center, isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
                MakeNpc(Ally2Id, 0u, new Vector3(94f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            ];
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 108f), baseEntities, []);

            // Drop of Venom (37232) on Ally1 -> local player should soak at Ally1 position with radius 6 * 0.8 = 4.8y.
            EntitySnapshot[] dropCastEntities =
            [
                MakeNpc(BossEntityId, OidBoss, center, isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidDropOfVenomAoe, castRemainingMs: 7_000L, castTotalMs: 7_000L, castTargetId: Ally1Id),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
                MakeNpc(Ally2Id, 0u, new Vector3(94f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            ];
            CombatEvent[] dropEvents =
            [
                new(CombatEventKind.Headmarker, Ally1Id, IconDropOfVenom, 20_100L, 1, 1UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.CastStarted, HelperEntityId, AidDropOfVenomAoe, 20_100L, 2, 2UL, TargetObjectId: Ally1Id)
            ];
            Step(module, tracker, sink, 20_100L, ref frameIdx, new Vector2(100f, 108f), dropCastEntities, dropEvents);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(106f, 100f), sink.Goal.TargetPosition);
            Assert.True(MathF.Abs(sink.Goal.MaxRangeYalms - 4.8f) < 0.05f, $"Expected MaxRangeYalms=4.8, got {sink.Goal.MaxRangeYalms}");

            // ActionEffect clears Drop of Venom cleanly.
            CombatEvent[] dropResolve =
            [
                new(CombatEventKind.ActionEffect, HelperEntityId, AidDropOfVenomAoe, 27_100L, 3, 3UL, TargetObjectId: Ally1Id)
            ];
            Step(module, tracker, sink, 27_100L, ref frameIdx, new Vector2(100f, 108f), baseEntities, dropResolve);
            Assert.False(sink.HasGoal);

            // Heartsick (39821) concurrent casts on Ally1 and Ally2 -> emits 2-slot assignment and clears per ActionEffect.
            EntitySnapshot[] hsCastEntities =
            [
                MakeNpc(BossEntityId, OidBoss, center, isTargetable: true),
                MakeNpc(HelperEntityId, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidHeartsickAoe, castRemainingMs: 7_000L, castTotalMs: 7_000L, castTargetId: Ally1Id),
                MakeNpc(HelperEntityId + 1UL, 0u, center, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidHeartsickAoe, castRemainingMs: 7_000L, castTotalMs: 7_000L, castTargetId: Ally2Id),
                MakeNpc(Ally1Id, 0u, new Vector3(106f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
                MakeNpc(Ally2Id, 0u, new Vector3(94f, 0f, 100f), category: CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            ];
            CombatEvent[] hsStart =
            [
                new(CombatEventKind.Headmarker, Ally1Id, IconHeartsick, 30_000L, 1, 4UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.Headmarker, Ally2Id, IconHeartsick, 30_000L, 2, 5UL, TargetObjectId: Ally2Id),
                new(CombatEventKind.CastStarted, HelperEntityId, AidHeartsickAoe, 30_000L, 3, 6UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.CastStarted, HelperEntityId + 1UL, AidHeartsickAoe, 30_000L, 4, 7UL, TargetObjectId: Ally2Id)
            ];
            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 108f), hsCastEntities, hsStart);
            Assert.Equal(1, sink.SlotAssignments.Length);
            Assert.Equal(2, sink.SlotAssignments[0].SlotCount);
            Assert.True(MathF.Abs(sink.SlotAssignments[0].Slots[0].CoreRadiusYalms - 4.8f) < 0.05f);

            CombatEvent[] hsEnd =
            [
                new(CombatEventKind.ActionEffect, HelperEntityId, AidHeartsickAoe, 37_000L, 5, 8UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.ActionEffect, HelperEntityId + 1UL, AidHeartsickAoe, 37_000L, 6, 9UL, TargetObjectId: Ally2Id)
            ];
            Step(module, tracker, sink, 37_000L, ref frameIdx, new Vector2(100f, 108f), baseEntities, hsEnd);
            Assert.Equal(0, sink.SlotAssignments.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FractureTowers_AssignsFourSimultaneousTowersAndClearsEachOnCastFinished()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var p1 = new Vector3(92f, 0f, 92f);
            var p2 = new Vector3(108f, 0f, 92f);
            var p3 = new Vector3(92f, 0f, 108f);
            var p4 = new Vector3(108f, 0f, 108f);

            EntitySnapshot[] baseEntities =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true)
            ];
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);

            EntitySnapshot[] towerEntities =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(HelperEntityId + 1UL, 0u, p1, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidFractureTower, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: p1),
                MakeNpc(HelperEntityId + 2UL, 0u, p2, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidFractureTower, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: p2),
                MakeNpc(HelperEntityId + 3UL, 0u, p3, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidFractureTower, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: p3),
                MakeNpc(HelperEntityId + 4UL, 0u, p4, category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidFractureTower, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: p4)
            ];
            CombatEvent[] spawnFour =
            [
                new(CombatEventKind.CastStarted, HelperEntityId + 1UL, AidFractureTower, 40_100L, 1, 1UL) { EffectPositionYalms = p1 },
                new(CombatEventKind.CastStarted, HelperEntityId + 2UL, AidFractureTower, 40_100L, 2, 2UL) { EffectPositionYalms = p2 },
                new(CombatEventKind.CastStarted, HelperEntityId + 3UL, AidFractureTower, 40_100L, 3, 3UL) { EffectPositionYalms = p3 },
                new(CombatEventKind.CastStarted, HelperEntityId + 4UL, AidFractureTower, 40_100L, 4, 4UL) { EffectPositionYalms = p4 }
            ];
            Step(module, tracker, sink, 40_100L, ref frameIdx, new Vector2(100f, 100f), towerEntities, spawnFour);

            Assert.Equal(1, sink.SlotAssignments.Length);
            Assert.Equal(4, sink.SlotAssignments[0].SlotCount);
            Assert.Equal(4f, sink.SlotAssignments[0].Slots[0].CoreRadiusYalms);

            CombatEvent[] finishAll =
            [
                new(CombatEventKind.CastFinished, HelperEntityId + 1UL, AidFractureTower, 48_100L, 5, 5UL),
                new(CombatEventKind.CastFinished, HelperEntityId + 2UL, AidFractureTower, 48_100L, 6, 6UL),
                new(CombatEventKind.CastFinished, HelperEntityId + 3UL, AidFractureTower, 48_100L, 7, 7UL),
                new(CombatEventKind.CastFinished, HelperEntityId + 4UL, AidFractureTower, 48_100L, 8, 8UL)
            ];
            Step(module, tracker, sink, 48_100L, ref frameIdx, new Vector2(100f, 100f), baseEntities, finishAll);
            Assert.Equal(0, sink.SlotAssignments.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SweetheartOrbs_EmitContinuousCircleInsideArenaAndClearOnDeathOrReset()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] withOrbs =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(OrbEntityId, OidSweetheart, new Vector3(108f, 0f, 100f), isTargetable: false, isHostile: false),
                MakeNpc(OrbEntityId + 1UL, OidSweetheart, new Vector3(140f, 0f, 100f), isTargetable: false, isHostile: false)
            ];
            var nowSec = Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 108f), withOrbs, []);

            Assert.Equal(1, sink.Hazards.Length);
            var orbHazard = sink.Hazards[0];
            Assert.Equal(HazardKind.Circle, orbHazard.Kind);
            Assert.Equal(new Vector2(108f, 100f), orbHazard.Origin);
            Assert.Equal(1.5f, orbHazard.Param1);
            Assert.Equal(nowSec, orbHazard.StartSec);
            Assert.Equal(AidSweetheartTouch, sink.HazardMeta[0].ActionId);

            // Dead orb clears immediately.
            EntitySnapshot[] orbDead =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(OrbEntityId, OidSweetheart, new Vector3(108f, 0f, 100f), isTargetable: false, isHostile: false, isDead: true)
            ];
            Step(module, tracker, sink, 51_000L, ref frameIdx, new Vector2(100f, 108f), orbDead, []);
            Assert.Equal(0, sink.Hazards.Length);

            // ResetRun keeps state clean.
            module.ResetRun();
            EntitySnapshot[] bossOnly =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true)
            ];
            Step(module, tracker, sink, 52_000L, ref frameIdx, new Vector2(100f, 108f), bossOnly, []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.SlotAssignments.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

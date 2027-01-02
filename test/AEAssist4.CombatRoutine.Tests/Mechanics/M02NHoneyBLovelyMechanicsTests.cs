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

    private const uint SidHearts1 = 3917u;
    private const uint SidHearts2 = 3918u;
    private const uint SidHearts3 = 3919u;
    private const uint SidInfatuated = 3920u;
    private const uint TimelineSweetheartActivate = 4563u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;
    private const ulong Ally2Id = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000200UL;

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
        PartyMemberSnapshot[]? party = null,
        StatusSnapshot[]? statuses = null)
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

            Assert.DoesNotContain(AidHoneyBLiveResolve, ownedActions);

            // Casting 37234 must emit both 37234 and resolveActionId 39550 into KnownRaidwideActionIds.
            EntitySnapshot[] liveCastEntities =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true,
                    isCasting: true, castActionId: AidHoneyBLiveCast, castRemainingMs: 6_700L, castTotalMs: 6_700L)
            ];
            CombatEvent[] liveCastEvents =
            [
                new(CombatEventKind.CastStarted, BossEntityId, AidHoneyBLiveCast, 2_000L, 1, 1UL)
            ];
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), liveCastEntities, liveCastEvents);
            var knownRaidwides = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidHoneyBLiveCast, knownRaidwides);
            Assert.Contains(AidHoneyBLiveResolve, knownRaidwides);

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
            Assert.Equal(AidTemptingTwistAoe1, sink.Hazards[0].ActionId);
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
    public void FractureTowers_AssignsFourSimultaneousTowersAndRespectsHeartCounts()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Live log T1227 tower coordinates.
            var p1 = new Vector3(92.21f, 0f, 107.77f);
            var p2 = new Vector3(110.98f, 0f, 99.99f);
            var p3 = new Vector3(107.77f, 0f, 92.21f);
            var p4 = new Vector3(99.99f, 0f, 110.98f);

            var party = new PartyMemberSnapshot[8];
            party[0] = new(0, LocalPlayerId, JobId.Astrologian, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(100f, 0f, 100f)
            };
            for (var s = 1; s < 8; s++)
            {
                party[s] = new((byte)s, Ally1Id + (ulong)s, JobId.Pictomancer, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(100f + s, 0f, 100f)
                };
            }

            // Slots 0..4 have 1 heart (3917), slots 5..6 have 2 hearts (3918), slot 7 has 3 hearts (3919).
            var statuses1HeartSelf = new StatusSnapshot[]
            {
                new(LocalPlayerId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[1].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[2].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[3].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[4].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[5].ObjectId, SidHearts2, BossEntityId, 60_000L, 1),
                new(party[6].ObjectId, SidHearts2, BossEntityId, 60_000L, 1),
                new(party[7].ObjectId, SidHearts3, BossEntityId, 60_000L, 1)
            };

            EntitySnapshot[] baseEntities =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true)
            ];
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, [], party, statuses1HeartSelf);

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
            Step(module, tracker, sink, 40_100L, ref frameIdx, new Vector2(100f, 100f), towerEntities, spawnFour, party, statuses1HeartSelf);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var assignment = sink.SlotAssignments[0];
            Assert.True(assignment.IsSingleSoakerTowerSet);
            Assert.Equal(4, assignment.SlotCount);
            Assert.Equal(4f, assignment.Slots[0].CoreRadiusYalms);
            Assert.False(assignment.Slots[0].ForbiddenPartyMask.Has(0));
            Assert.True(assignment.Slots[0].ForbiddenPartyMask.Has(5));
            Assert.True(assignment.Slots[0].ForbiddenPartyMask.Has(6));
            Assert.True(assignment.Slots[0].ForbiddenPartyMask.Has(7));
            Assert.Equal(0, sink.Hazards.Length);

            // When local player has 2 hearts (3918) while 4 allies have 1 heart, local player must avoid all 4 towers.
            var statuses2HeartSelf = new StatusSnapshot[]
            {
                new(LocalPlayerId, SidHearts2, BossEntityId, 60_000L, 1),
                new(party[1].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[2].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[3].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[4].ObjectId, SidHearts1, BossEntityId, 60_000L, 1),
                new(party[5].ObjectId, SidHearts2, BossEntityId, 60_000L, 1),
                new(party[6].ObjectId, SidInfatuated, BossEntityId, 6_000L, 1),
                new(party[7].ObjectId, SidHearts3, BossEntityId, 60_000L, 1)
            };
            Step(module, tracker, sink, 41_000L, ref frameIdx, new Vector2(100f, 100f), towerEntities, [], party, statuses2HeartSelf);
            Assert.True(sink.SlotAssignments[0].Slots[0].ForbiddenPartyMask.Has(0));
            Assert.Equal(4, sink.Hazards.Length);
            foreach (var h in sink.Hazards)
            {
                Assert.Equal(HazardKind.Circle, h.Kind);
                Assert.Equal(4f, h.Param1);
                Assert.Equal(AidFractureTower, h.ActionId);
            }

            CombatEvent[] finishAll =
            [
                new(CombatEventKind.CastFinished, HelperEntityId + 1UL, AidFractureTower, 48_100L, 5, 5UL),
                new(CombatEventKind.CastFinished, HelperEntityId + 2UL, AidFractureTower, 48_100L, 6, 6UL),
                new(CombatEventKind.CastFinished, HelperEntityId + 3UL, AidFractureTower, 48_100L, 7, 7UL),
                new(CombatEventKind.CastFinished, HelperEntityId + 4UL, AidFractureTower, 48_100L, 8, 8UL)
            ];
            Step(module, tracker, sink, 48_100L, ref frameIdx, new Vector2(100f, 100f), baseEntities, finishAll, party, statuses2HeartSelf);
            Assert.Equal(0, sink.SlotAssignments.Length);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FractureTowers_PartitionsStaggeredSixTowersIntoDistinctStageIndices()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var baseEntities = new[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true)
            };
            Step(module, tracker, sink, 60_000L, ref frameIdx, new Vector2(100f, 100f), baseEntities, []);

            // 6 staggered towers: 2+2+2 separated by 2.0s.
            var positions = new[]
            {
                new Vector3(92f, 0f, 100f),
                new Vector3(108f, 0f, 100f),
                new Vector3(100f, 0f, 92f),
                new Vector3(100f, 0f, 108f),
                new Vector3(94f, 0f, 94f),
                new Vector3(106f, 0f, 106f)
            };
            long[] waveTimesMs = [60_100L, 60_100L, 62_100L, 62_100L, 64_100L, 64_100L];
            var towerEntities = new EntitySnapshot[7];
            towerEntities[0] = baseEntities[0];
            for (var i = 0; i < 6; i++)
            {
                var startEvents = new[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId + 10UL + (ulong)i, AidFractureTower, waveTimesMs[i], 1, (ulong)(i + 1))
                    {
                        EffectPositionYalms = positions[i]
                    }
                };
                towerEntities[i + 1] = MakeNpc(
                    HelperEntityId + 10UL + (ulong)i, 0u, positions[i],
                    category: CombatEntityCategory.Friendly, isHostile: false,
                    isCasting: true, castActionId: AidFractureTower, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: positions[i]);
                Step(module, tracker, sink, waveTimesMs[i], ref frameIdx, new Vector2(100f, 100f), towerEntities.AsSpan(0, i + 2).ToArray(), startEvents);
            }

            Assert.Equal(3, sink.SlotAssignments.Length);
            for (var stage = 0; stage < 3; stage++)
            {
                var wave = sink.SlotAssignments[stage];
                Assert.Equal(stage, wave.StageIndex);
                Assert.Equal(2, wave.SlotCount);
                Assert.True(wave.IsSingleSoakerTowerSet);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SweetheartOrbs_FilterInactive_PredictTrajectory_AvoidSmoothly_AndClearOnConsumeOrStall()
    {
        using var loaded = LoadM2NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            const ulong heartId = 1073779957UL;
            const float heartRot = -2.094f;
            var dir = MechanicsMath.DirectionFromFacing(heartRot);

            // 1) Pre-spawned idle orb at center and teleport to edge emit ZERO hazards.
            EntitySnapshot[] idleCenter =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(heartId, OidSweetheart, new Vector3(100f, 0f, 100f), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            Step(module, tracker, sink, 70_000L, ref frameIdx, new Vector2(95f, 97f), idleCenter, []);
            Assert.Equal(0, sink.Hazards.Length);

            EntitySnapshot[] idleReposition =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(heartId, OidSweetheart, new Vector3(118f, 0f, 100f), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            Step(module, tracker, sink, 70_500L, ref frameIdx, new Vector2(95f, 97f), idleReposition, []);
            Assert.Equal(0, sink.Hazards.Length);

            // 2) PlayActionTimeline 4563 at (100,100), rot=-2.094 emits stationary spawn circle + forward capsule.
            EntitySnapshot[] activated =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(heartId, OidSweetheart, new Vector3(100f, 0f, 100f), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            CombatEvent[] patEvent =
            [
                new(CombatEventKind.PlayActionTimeline, heartId, TimelineSweetheartActivate, 114_636L, 1, 10UL)
            ];
            Step(module, tracker, sink, 114_636L, ref frameIdx, new Vector2(95.236f, 97.642f), activated, patEvent);
            Assert.Equal(2, sink.Hazards.Length);
            Assert.Contains(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 1.85f) < 0.01f && !h.IsMovingOrRotating);
            Assert.Contains(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Capsule && MathF.Abs(h.Param1 - 1.85f) < 0.01f);

            // 3) Moving at 1.5 y/s emits moving Circle with LinearVelocity + forward Capsule.
            var startPos = new Vector2(100f, 100f) + (dir * 2.5f);
            var curPos = startPos + (dir * 0.75f);
            EntitySnapshot[] moved1 =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(heartId, OidSweetheart, new Vector3(startPos.X, 0f, startPos.Y), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            Step(module, tracker, sink, 117_000L, ref frameIdx, new Vector2(95.236f, 97.642f), moved1, []);
            EntitySnapshot[] moved2 =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(heartId, OidSweetheart, new Vector3(curPos.X, 0f, curPos.Y), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            var moveNowSec = Step(module, tracker, sink, 117_500L, ref frameIdx, new Vector2(95.236f, 97.642f), moved2, []);
            Assert.Equal(2, sink.Hazards.Length);
            var movingCircle = Assert.Single(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Circle);
            Assert.True(movingCircle.IsMovingOrRotating);
            Assert.True(MathF.Abs(movingCircle.Param1 - 1.85f) < 0.01f);
            var expectedVel = dir * 1.5f;
            Assert.True(Vector2.Distance(movingCircle.LinearVelocity, expectedVel) < 0.25f,
                $"Expected vel {expectedVel}, got {movingCircle.LinearVelocity}");
            var capsule = Assert.Single(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Capsule);
            Assert.True(Vector2.Distance(capsule.SecondaryPoint, curPos + (movingCircle.LinearVelocity * 3.0f)) < 0.05f);

            // 4) Reproduce live log encounter 1.0s before contact: player at (95.236, 97.642) vs approaching heart.
            const ulong approachId = 1073779958UL;
            var hitPos = new Vector2(96.865f, 98.191f);
            var approachPos = hitPos - (dir * 1.5f);
            var approachPrevPos = approachPos - (dir * 0.75f);
            EntitySnapshot[] approachPrev =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(approachId, OidSweetheart, new Vector3(approachPrevPos.X, 0f, approachPrevPos.Y), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            Step(module, tracker, sink, 118_000L, ref frameIdx, new Vector2(95.236f, 97.642f), approachPrev,
                [new CombatEvent(CombatEventKind.PlayActionTimeline, approachId, TimelineSweetheartActivate, 118_000L, 1, 20UL)]);
            EntitySnapshot[] approachNow =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(approachId, OidSweetheart, new Vector3(approachPos.X, 0f, approachPos.Y), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            var solverNowSec = Step(module, tracker, sink, 118_500L, ref frameIdx, new Vector2(95.236f, 97.642f), approachNow, []);
            Assert.Equal(2, sink.Hazards.Length);
            var solver = new HybridAvoidanceSolver();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var player = SolverPlayerState.Standing(new Vector2(95.236f, 97.642f), 6f);
            var goalNone = GoalSpec.None();
            var solved = solver.Solve(
                new SolverWorkspace(), in domain, sink.Hazards, in goalNone,
                in player, solverNowSec, SolverConfig.Default);
            Assert.NotEqual(SolveTier.Unavoidable, solved.Tier);
            Assert.True(solved.NeedsMove, "Solver must sidestep the approaching Sweetheart trajectory.");
            foreach (var hz in sink.Hazards)
            {
                if (hz.IsMovingOrRotating)
                {
                    for (var dt = 0f; dt <= 3.0f; dt += 0.25f)
                        Assert.True(hz.AtTime(solverNowSec + dt).SignedDistance(solved.TargetPoint) >= 0f,
                            $"Target {solved.TargetPoint} hit moving {hz.Kind} at dt={dt:F2}s.");
                }
                else
                {
                    Assert.True(hz.SignedDistance(solved.TargetPoint) >= 0f,
                        $"Target {solved.TargetPoint} landed inside {hz.Kind}.");
                }
            }

            // 5) ActionEffect 37244 immediately removes the active orb even while it remains alive and parked at (96.52, 97.99).
            EntitySnapshot[] consumedParked =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(approachId, OidSweetheart, new Vector3(96.52f, 0f, 97.99f), isTargetable: false, isHostile: false, facingRad: heartRot)
            ];
            CombatEvent[] touchCast =
            [
                new(CombatEventKind.ActionEffect, approachId, AidSweetheartTouch, 118_600L, 1, 11UL, TargetObjectId: LocalPlayerId)
            ];
            Step(module, tracker, sink, 118_600L, ref frameIdx, new Vector2(95.236f, 97.642f), consumedParked, touchCast);
            Assert.Equal(0, sink.Hazards.Length);
            Step(module, tracker, sink, 119_550L, ref frameIdx, new Vector2(95.236f, 97.642f), consumedParked, []);
            Assert.Equal(0, sink.Hazards.Length);

            // 6) Fallback stall retirement (> 0.85s without movement) clears unconsumed orb.
            const ulong stallId = 1073779960UL;
            EntitySnapshot[] stall1 =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(stallId, OidSweetheart, new Vector3(104f, 0f, 100f), isTargetable: false, isHostile: false, facingRad: 0f)
            ];
            Step(module, tracker, sink, 121_000L, ref frameIdx, new Vector2(95f, 97f), stall1,
                [new CombatEvent(CombatEventKind.PlayActionTimeline, stallId, TimelineSweetheartActivate, 121_000L, 1, 12UL)]);
            EntitySnapshot[] stall2 =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(stallId, OidSweetheart, new Vector3(104f, 0f, 100.75f), isTargetable: false, isHostile: false, facingRad: 0f)
            ];
            Step(module, tracker, sink, 121_500L, ref frameIdx, new Vector2(95f, 97f), stall2, []);
            Assert.Equal(2, sink.Hazards.Length);
            Step(module, tracker, sink, 122_400L, ref frameIdx, new Vector2(95f, 97f), stall2, []);
            Assert.Equal(0, sink.Hazards.Length);

            // 7) Honey B. Finale (37243) clears any active orb immediately.
            const ulong finaleId = 1073779961UL;
            EntitySnapshot[] finaleOrb =
            [
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), isTargetable: true),
                MakeNpc(finaleId, OidSweetheart, new Vector3(105f, 0f, 100f), isTargetable: false, isHostile: false, facingRad: 0f)
            ];
            Step(module, tracker, sink, 123_000L, ref frameIdx, new Vector2(95f, 97f), finaleOrb,
                [new CombatEvent(CombatEventKind.PlayActionTimeline, finaleId, TimelineSweetheartActivate, 123_000L, 1, 13UL)]);
            Assert.Equal(2, sink.Hazards.Length);
            Step(module, tracker, sink, 123_100L, ref frameIdx, new Vector2(95f, 97f), finaleOrb,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidHoneyBFinale, 123_100L, 1, 14UL)]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.SlotAssignments.Length);

            // Avoid unused warning on moveNowSec while confirming monotonicity.
            Assert.True(solverNowSec > moveNowSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

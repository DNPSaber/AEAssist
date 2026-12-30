using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Promise: Eternity Normal (e12edenspromise, Territory 945).
/// Covers three-bucket ownership (HM 40/96/218, tethers 17 and 140-145), AutoHazardSensor exclusions
/// (22660 and universal stack HM 62), E12S exclusion, explicit Lumina durations, Shiva Thin Ice (911),
/// stack/spread casts (22631-22633/22640), adds knockbacks (22665/22667), Earth Shaker bait (22661),
/// CombatHints, and clean teardown/ResetRun.
/// </summary>
public sealed class E12EdensPromiseMechanicsTests
{
    private const uint TerritoryE12N = 945u;
    private const uint OidBoss = 0x308Du;
    private const uint OidLissomSculpture = 0x3091u;
    private const uint OidChiseledSculpture = 0x3092u;
    private const uint OidBeastlySculpture = 0x3093u;

    private const uint AidTempCurrentStored = 20013u;
    private const uint AidFlameflowStored = 20014u;
    private const uint AidFierceTempestStored = 20015u;
    private const uint AidJudgmentJoltStored = 20016u;
    private const uint AidTempCurrent = 22620u;
    private const uint AidFlameflow = 22621u;
    private const uint AidFierceTempest = 22622u;
    private const uint AidJudgmentJolt = 22623u;
    private const uint AidDiamondDust = 22628u;
    private const uint AidShivaCenterIce = 22630u;
    private const uint AidIcicleFirst = 22631u;
    private const uint AidDriftIceStack = 22632u;
    private const uint AidIcicleSecond = 22633u;
    private const uint AidEarthenFury = 22634u;
    private const uint AidBombExplosionSmall = 22637u;
    private const uint AidBombExplosionLarge = 22639u;
    private const uint AidWeightOfEarthStack = 22640u;
    private const uint AidMaleficium = 22642u;
    private const uint AidFormlessJudgment = 22643u;
    private const uint AidRapturousReachLeft = 22647u;
    private const uint AidRapturousReachRight = 22648u;
    private const uint AidParadiseLost = 22655u;
    private const uint AidObliterationOmen = 22660u;
    private const uint AidEarthShaker = 22661u;
    private const uint AidPalmOfPartingKb = 22665u;
    private const uint AidLaserEyeKb = 22667u;

    private const uint IconEarthShaker = 40u;
    private const uint IconUniversalStack = 62u;
    private const uint IconIcicleSpread = 96u;
    private const uint IconFormlessJudgment = 218u;

    private const uint TetherAdds = 17u;
    private const uint StatusThinIce = 911u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;

    private static readonly Vector2 Phase1Center = new(71.305f, -23.178f);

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

    private static EncounterScriptLoadResult LoadE12NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e12n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e12edenspromise", "scripts", "E12edenspromiseEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e12edenspromise script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Paladin,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 120_000u,
        MaxHp: 120_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.Tank
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        float facingRad = 0f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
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
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE12N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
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
    public void RegisterOwnedIds_CoversThreeBuckets_LeavesOmenAndStack62_AndExcludesE12S()
    {
        using var loaded = LoadE12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(Phase1Center.X, 0f, Phase1Center.Y), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, Phase1Center, entities, []);

            // Phase 1 arena center matches planmap.lgb LVD_maprange_01.
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Phase1Center.X, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(Phase1Center.Y, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] requiredActions =
            [
                20012u, AidTempCurrentStored, AidFlameflowStored, AidFierceTempestStored, AidJudgmentJoltStored,
                AidTempCurrent, AidFlameflow, AidFierceTempest, AidJudgmentJolt,
                AidDiamondDust, 22629u, AidShivaCenterIce, AidIcicleFirst, AidDriftIceStack, AidIcicleSecond,
                AidEarthenFury, 22635u, 22636u, AidBombExplosionSmall, 22638u, AidBombExplosionLarge, AidWeightOfEarthStack,
                AidMaleficium, AidFormlessJudgment, 22644u, 22645u, 22646u,
                AidRapturousReachLeft, AidRapturousReachRight, AidParadiseLost, AidEarthShaker,
                AidPalmOfPartingKb, AidLaserEyeKb
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen action 22660 stays unowned for AutoHazardSensor.
            Assert.DoesNotContain(AidObliterationOmen, ownedActions);

            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(IconEarthShaker, ownedIcons);
            Assert.Contains(IconIcicleSpread, ownedIcons);
            Assert.Contains(IconFormlessJudgment, ownedIcons);
            Assert.DoesNotContain(IconUniversalStack, ownedIcons);

            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(TetherAdds, ownedTethers);
            for (var tid = 140u; tid <= 145u; tid++)
                Assert.Contains(tid, ownedTethers);

            // E12S savage-only IDs must never be owned.
            uint[] e12sIds = [22668u, 22670u, 22671u, 22672u, 22673u, 22678u, 22680u, 22685u, 22687u, 22690u, 22696u, 22697u, 22704u, 22710u];
            foreach (var badId in e12sIds)
                Assert.DoesNotContain(badId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDelayedSnapshots()
    {
        using var loaded = LoadE12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(0f, 0f, -75f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(HelperId, 0u, center, isCasting: true, castActionId: AidShivaCenterIce, castRemainingMs: 6_000L, castTotalMs: 6_000L, castLocation: center),
                MakeNpc(HelperId + 1UL, 0u, center, isCasting: true, castActionId: AidBombExplosionLarge, castRemainingMs: 6_000L, castTotalMs: 6_000L, castLocation: center),
                MakeNpc(HelperId + 2UL, 0u, center, isCasting: true, castActionId: AidRapturousReachLeft, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: center),
                MakeNpc(HelperId + 3UL, 0u, center, isCasting: true, castActionId: AidTempCurrent, castRemainingMs: 7_000L, castTotalMs: 7_000L, castLocation: center),
                MakeNpc(HelperId + 4UL, 0u, center, isCasting: true, castActionId: AidFierceTempest, castRemainingMs: 7_000L, castTotalMs: 7_000L, castLocation: center)
            };

            var nowSec = Step(
                module, tracker, sink, 430_000L, ref frameIdx, new Vector2(0f, -75f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidShivaCenterIce, 430_000L, 3, 1UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidBombExplosionLarge, 430_000L, 3, 2UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidRapturousReachLeft, 430_000L, 3, 3UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 3UL, AidTempCurrent, 430_000L, 3, 4UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 4UL, AidFierceTempest, 430_000L, 3, 5UL) { EffectPositionYalms = center }
                ]);

            void AssertHazard(uint aid, HazardKind kind, float expectedDuration, float expectedParam1, float expectedParam2 = 0f)
            {
                var found = -1;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        found = i;
                        break;
                    }
                }
                Assert.True(found >= 0, $"Missing hazard for action {aid}");
                var h = sink.Hazards[found];
                Assert.Equal(kind, h.Kind);
                Assert.Equal(expectedParam1, h.Param1, 2);
                Assert.Equal(expectedParam2, h.Param2, 2);
                Assert.Equal(expectedDuration, h.EndSec - nowSec, 1);
                Assert.True(h.StartSec >= h.EndSec - 0.4f, $"Delayed snapshot violated for {aid}: start={h.StartSec} end={h.EndSec}");
            }

            AssertHazard(AidShivaCenterIce, HazardKind.Circle, 6.0f, 20f);
            AssertHazard(AidBombExplosionLarge, HazardKind.Circle, 6.0f, 22f);
            AssertHazard(AidRapturousReachLeft, HazardKind.Cone, 5.0f, 40f, 1.833f);
            AssertHazard(AidTempCurrent, HazardKind.Rect, 7.0f, 40f, 40f);
            AssertHazard(AidFierceTempest, HazardKind.Cone, 7.0f, 40f, 0.393f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShivaStacksSpreads_AndThinIce911_EmitAndClearCleanly()
    {
        using var loaded = LoadE12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(0f, 0f, -75f);
            var allyPos = new Vector3(6f, 0f, -75f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = center },
                new(1, AllyId, JobId.WhiteMage, 80, 90_000u, 90_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            // Thin Ice (911) activates ThinIce immobility/sliding constraint.
            var thinIce = new StatusSnapshot[] { new(LocalPlayerId, StatusThinIce, BossEntityId, 15_000L, 1) };
            Step(
                module, tracker, sink, 436_870L, ref frameIdx, new Vector2(0f, -75f), entities,
                [
                    new CombatEvent(CombatEventKind.StatusApplied, LocalPlayerId, StatusThinIce, 436_870L, 4, 1UL, TargetObjectId: LocalPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, IconIcicleSpread, 436_870L, 4, 2UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidIcicleFirst, 436_870L, 3, 3UL, TargetObjectId: AllyId)
                ],
                party, thinIce);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(5.5f, sink.Hazards[0].Param1, 2); // 5.0f + player hitbox 0.5f

            // CastFinished clears spread 22631; start stack 22632 (5.0s) and verify 0.2s hysteresis.
            Step(
                module, tracker, sink, 442_910L, ref frameIdx, new Vector2(0f, -75f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidIcicleFirst, 441_850L, 3, 4UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDriftIceStack, 442_910L, 3, 5UL, TargetObjectId: AllyId)
                ],
                party);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(6f, -75f), sink.Goal.TargetPosition);

            Step(module, tracker, sink, 443_200L, ref frameIdx, new Vector2(0f, -75f), entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(
                module, tracker, sink, 447_900L, ref frameIdx, new Vector2(6f, -75f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDriftIceStack, 447_900L, 3, 6UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AddsKnockbacks_EarthShakerFromSculpture_AndCombatHints()
    {
        using var loaded = LoadE12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var lissomPos = new Vector3(35.3f, 0f, 48.5f);
            var chiseledPos = new Vector3(-29.1f, 0f, 59.6f);
            var beastlyPos = new Vector3(-71.3f, 0f, -23.2f);
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(0f, 0f, -75f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(HelperId, OidChiseledSculpture, chiseledPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, isCasting: true, castActionId: AidPalmOfPartingKb, castRemainingMs: 5_500L, castTotalMs: 5_500L, castLocation: chiseledPos),
                MakeNpc(HelperId + 1UL, OidBeastlySculpture, beastlyPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true),
                MakeNpc(HelperId + 2UL, OidLissomSculpture, lissomPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true)
            };

            // Directional knockback (22665, 15y).
            Step(
                module, tracker, sink, 260_000L, ref frameIdx, new Vector2(-30f, 55f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidPalmOfPartingKb, 260_000L, 3, 1UL) { EffectPositionYalms = chiseledPos }]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidPalmOfPartingKb, sink.Knockbacks[0].ActionId);
            Assert.False(sink.Knockbacks[0].IsRadial);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms, 2);

            // Radial knockback (22667, 12y).
            entities[1] = MakeNpc(HelperId, OidChiseledSculpture, chiseledPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true);
            entities[2] = MakeNpc(HelperId + 1UL, OidBeastlySculpture, beastlyPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, isCasting: true, castActionId: AidLaserEyeKb, castRemainingMs: 6_500L, castTotalMs: 6_500L, castLocation: beastlyPos);
            Step(
                module, tracker, sink, 307_000L, ref frameIdx, new Vector2(-70f, -20f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperId, AidPalmOfPartingKb, 265_500L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidLaserEyeKb, 307_000L, 3, 3UL) { EffectPositionYalms = beastlyPos }
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidLaserEyeKb, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(12f, sink.Knockbacks[0].DistanceYalms, 2);

            // Earth Shaker (HM 40 -> 22661) originates from lissom sculpture (0x3091), not PrimaryBoss.
            var allyPos = new Vector3(42f, 0f, 52f);
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(36f, 0f, 56f) },
                new(1, AllyId, JobId.Ninja, 80, 90_000u, 90_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, PositionYalms = allyPos }
            };
            Step(
                module, tracker, sink, 198_430L, ref frameIdx, new Vector2(36f, 56f),
                [entities[0], entities[3], MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)],
                [
                    new CombatEvent(CombatEventKind.CastFinished, HelperId + 1UL, AidLaserEyeKb, 198_400L, 3, 4UL),
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, IconEarthShaker, 198_430L, 4, 5UL, TargetObjectId: AllyId)
                ],
                party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(lissomPos.X, sink.Hazards[0].Origin.X, 1);
            Assert.Equal(lissomPos.Z, sink.Hazards[0].Origin.Y, 1);

            // CombatHints: TankBuster (22643) and Raidwides (22628/22634/22642/22655).
            module.ResetRun();
            tracker.Reset();
            var bossTb = MakeNpc(BossEntityId, OidBoss, new Vector3(0f, 0f, -75f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f, isCasting: true, castActionId: AidFormlessJudgment, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 74_740L, ref frameIdx, new Vector2(0f, -70f), [bossTb],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFormlessJudgment, 74_740L, 3, 6UL, TargetObjectId: LocalPlayerId)]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);

            var bossRw = MakeNpc(BossEntityId, OidBoss, new Vector3(0f, 0f, -75f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f, isCasting: true, castActionId: AidParadiseLost, castRemainingMs: 7_000L, castTotalMs: 7_000L);
            Step(
                module, tracker, sink, 350_000L, ref frameIdx, new Vector2(0f, -70f), [bossRw],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFormlessJudgment, 79_800L, 3, 7UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidParadiseLost, 350_000L, 3, 8UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidParadiseLost, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 360_000L, ref frameIdx, new Vector2(0f, -70f), [entities[0]], []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

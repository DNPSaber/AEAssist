using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Anabaseios: The Ninth Circle Normal (p9nkokytos, Territory 1147).
/// Covers three-bucket ownership, explicit Lumina durations, all 8 verified headmarkers (100/101/161/218/314/375/452/453),
/// both verified tethers (1/57), Beastly Roar knockback (33080), voidzone tracking (2013313), and AutoHazardSensor exclusions.
/// </summary>
public sealed class P9NKokytosMechanicsTests
{
    private const uint TerritoryP9N = 1147u;
    private const uint BossDataId = 0x3ED5u;        // 16085 Kokytos (Normal)
    private const uint CometDataId = 0x3ED6u;       // 16086 Comet
    private const uint FireSphereDataId = 0x3FCDu;  // 16333 Fire Sphere
    private const uint IceSphereDataId = 0x3FCEu;   // 16334 Ice Sphere
    private const uint VoidzoneDataId = 2013313u;   // Beastly Bile puddle

    private const uint AidGluttonysAugur = 33046u;
    private const uint AidGluttonysAugurResolve = 33047u;
    private const uint AidFireSmall = 33054u;
    private const uint AidBlizzardLarge = 33055u;
    private const uint AidFireLarge = 33056u;
    private const uint AidBlizzardSmall = 33057u;
    private const uint AidArchaicRockbreakerCenter = 33064u;
    private const uint AidShockwave = 33065u;
    private const uint AidArchaicRockbreakerWave = 33066u;
    private const uint AidSwingingKickFollowup = 33068u;
    private const uint AidArchaicDemolish = 33072u;
    private const uint AidAscendantFist = 33073u;
    private const uint AidCharybdis = 33075u;
    private const uint AidCometImpact = 33077u;
    private const uint AidCometBurst = 33078u;
    private const uint AidBeastlyLeapResolve = 33079u;
    private const uint AidBeastlyRoar = 33080u;
    private const uint AidGluttonousRampage = 33081u;
    private const uint AidGluttonousBite = 33082u;
    private const uint AidEclipticMeteorWarning = 33083u;
    private const uint AidBeastlyBile = 33086u;
    private const uint AidPulverizingPounce = 33087u;
    private const uint AidGlobalSpell = 33089u;
    private const uint AidGlobalSpellResolve = 33090u;
    private const uint AidBeastlyLeapProximity = 33094u;
    private const uint AidEclipticMeteorResolve = 33160u;
    private const uint AidFireOrbSmall = 34530u;
    private const uint AidFireOrbLarge = 34531u;
    private const uint AidIceOrbSmall = 34532u;
    private const uint AidIceOrbLarge = 34533u;

    // Omen-telegraphed actions intentionally left to AutoHazardSensor.
    private const uint AidSpinningKickOmen = 33070u;
    private const uint AidRearKickOmen = 33098u;
    private const uint AidFirePreviewA = 34599u;
    private const uint AidFirePreviewB = 34600u;
    private const uint AidIcePreviewA = 34601u;
    private const uint AidIcePreviewB = 34602u;

    private const uint IconArchaicDemolish = 100u;
    private const uint IconCharybdis = 101u;
    private const uint IconPulverizingPounce = 161u;
    private const uint IconAscendantFistTb = 218u;
    private const uint IconGluttonousRampageTb = 314u;
    private const uint IconBeastlyBile = 375u;
    private const uint IconFireSmall = 452u;
    private const uint IconFireLarge = 453u;

    private const uint TetherGluttonousFollowup = 1u;
    private const uint TetherGluttonousPrey = 57u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;
    private const ulong VoidzoneEntityId = 1073753299UL;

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

    private static EncounterScriptLoadResult LoadP9NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p9n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p9nkokytos", "scripts", "P9nkokytosEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p9nkokytos script compile failed: {loaded.ErrorSummary}");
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
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 150_000u,
        MaxHp: 150_000u,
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
        FacingRadians: 0f,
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
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP9N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndLeavesOmenActionsToSensor()
    {
        using var loaded = LoadP9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidGluttonysAugur, AidGluttonysAugurResolve, AidFireSmall, AidBlizzardLarge,
                AidFireLarge, AidBlizzardSmall, AidArchaicRockbreakerCenter, AidShockwave,
                AidArchaicRockbreakerWave, AidSwingingKickFollowup, AidArchaicDemolish,
                AidAscendantFist, AidCharybdis, AidCometImpact, AidCometBurst,
                AidBeastlyLeapResolve, AidBeastlyRoar, AidGluttonousRampage, AidGluttonousBite,
                AidEclipticMeteorWarning, AidBeastlyBile, AidPulverizingPounce, AidGlobalSpell,
                AidGlobalSpellResolve, AidBeastlyLeapProximity, AidEclipticMeteorResolve,
                AidFireOrbSmall, AidFireOrbLarge, AidIceOrbSmall, AidIceOrbLarge,
                33048u, 33049u, 33050u, 33053u, 33058u, 33059u, 33060u, 33061u, 33062u,
                33071u, 33074u, 33076u, 33084u, 33085u, 33091u, 33092u, 33102u, 33103u, 34529u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen-telegraphed actions must remain unowned for AutoHazardSensor.
            Assert.DoesNotContain(AidSpinningKickOmen, ownedActions);
            Assert.DoesNotContain(AidRearKickOmen, ownedActions);
            Assert.DoesNotContain(AidFirePreviewA, ownedActions);
            Assert.DoesNotContain(AidFirePreviewB, ownedActions);
            Assert.DoesNotContain(AidIcePreviewA, ownedActions);
            Assert.DoesNotContain(AidIcePreviewB, ownedActions);

            // Savage-only actions must never be owned by normal script.
            uint[] savageOnly = [33101u, 33106u, 33111u, 33113u, 33118u, 33120u, 33133u, 33146u, 33153u, 33336u, 33337u, 34709u];
            foreach (var aid in savageOnly)
                Assert.DoesNotContain(aid, ownedActions);

            // All 8 verified headmarkers and both verified tethers.
            uint[] expectedIcons =
            [
                IconArchaicDemolish, IconCharybdis, IconPulverizingPounce, IconAscendantFistTb,
                IconGluttonousRampageTb, IconBeastlyBile, IconFireSmall, IconFireLarge
            ];
            foreach (var icon in expectedIcons)
                Assert.Contains(icon, ownedIcons);

            Assert.Contains(TetherGluttonousFollowup, ownedTethers);
            Assert.Contains(TetherGluttonousPrey, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndVoidzoneClearsOnReset()
    {
        using var loaded = LoadP9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Beastly Leap proximity (33094) must NOT truncate to default 4.0s.
            var proxCasting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, CometDataId, center, isCasting: true, castActionId: AidBeastlyLeapProximity, castRemainingMs: 12_700L, castTotalMs: 12_700L, castLocation: center)
            };
            var proxNow = Step(module, tracker, sink, 242_890L, ref frameIdx, new Vector2(100f, 110f), proxCasting,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBeastlyLeapProximity, 242_890L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(15f, sink.Hazards[0].Param1);
            Assert.Equal(AidBeastlyLeapProximity, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - proxNow >= 12.0f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // Fire orb large (34531, 7.0s, r=16) and Blizzard large donut (33055, 7.0s, 30/14).
            module.ResetRun();
            tracker.Reset();
            var spherePos = new Vector3(108f, 0f, 100f);
            var orbCasting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, FireSphereDataId, spherePos, isCasting: true, castActionId: AidFireOrbLarge, castRemainingMs: 6_700L, castTotalMs: 6_700L, castLocation: spherePos),
                MakeNpc(HelperId + 1UL, IceSphereDataId, center, isCasting: true, castActionId: AidBlizzardLarge, castRemainingMs: 6_700L, castTotalMs: 6_700L, castLocation: center)
            };
            var orbNow = Step(module, tracker, sink, 327_380L, ref frameIdx, new Vector2(90f, 100f), orbCasting,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidFireOrbLarge, 327_380L, 3, 2UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidBlizzardLarge, 327_380L, 3, 3UL)
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var hasOrb = false;
            var hasDonut = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidFireOrbLarge)
                {
                    hasOrb = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(16f, sink.Hazards[i].Param1);
                    Assert.True(sink.Hazards[i].EndSec - orbNow >= 6.5f);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                }
                else if (sink.HazardMeta[i].ActionId == AidBlizzardLarge)
                {
                    hasDonut = true;
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.Equal(30f, sink.Hazards[i].Param1);
                    Assert.Equal(14f, sink.Hazards[i].Param2);
                    Assert.True(sink.Hazards[i].EndSec - orbNow >= 6.5f);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                }
            }
            Assert.True(hasOrb && hasDonut);

            // Beastly Bile voidzone entity (2013313) emits a 6y circle and clears on ResetRun.
            module.ResetRun();
            tracker.Reset();
            var puddlePos = new Vector3(110f, 0f, 100f);
            var withPuddle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(VoidzoneEntityId, VoidzoneDataId, puddlePos)
            };
            Step(module, tracker, sink, 230_000L, ref frameIdx, new Vector2(100f, 100f), withPuddle, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 231_000L, ref frameIdx, new Vector2(100f, 100f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f) },
                []);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StacksAndSpreads_MatchVerifiedHeadmarkersAndClearContracts()
    {
        using var loaded = LoadP9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var allyPos = new Vector2(110f, 100f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = center },
                new(1, AllyId, JobId.Scholar, 90, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            };

            // Large Fire spread (33056 + HM 453) on ally: radius 12 + 0.5 hitbox = 12.5y.
            Step(module, tracker, sink, 45_520L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconFireLarge, 45_520L, 4, 1UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidFireLarge, 45_520L, 3, 2UL, TargetObjectId: AllyId)
            ], party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(12.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidFireLarge, sink.HazardMeta[0].ActionId);

            // Clears on CastFinished (SpreadFromCastComponent contract).
            Step(module, tracker, sink, 52_500L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidFireLarge, 52_500L, 3, 3UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);

            // Beastly Bile spread (33086 + HM 375) on ally: radius 6 + 0.5 hitbox = 6.5y.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 221_110L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconBeastlyBile, 221_110L, 4, 4UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBeastlyBile, 221_110L, 3, 5UL, TargetObjectId: AllyId)
            ], party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidBeastlyBile, sink.HazardMeta[0].ActionId);

            // Archaic Demolish stack (33072 + HM 100) on ally: goal radius 6 * 0.8 = 4.8y, clears on ActionEffect.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 146_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconArchaicDemolish, 146_000L, 4, 6UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidArchaicDemolish, 146_000L, 3, 7UL, TargetObjectId: AllyId)
            ], party: party);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, precision: 3);

            Step(module, tracker, sink, 154_500L, ref frameIdx, allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidArchaicDemolish, 154_500L, 3, 8UL, TargetObjectId: AllyId)],
                party: party);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BeastlyRoarKnockback_GluttonousRampageTether_AndRaidwideHints()
    {
        using var loaded = LoadP9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Beastly Roar radial knockback (33080, 10y).
            var kbCasting = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f,
                    isCasting: true, castActionId: AidBeastlyRoar, castRemainingMs: 3_700L, castTotalMs: 3_700L, castLocation: center)
            };
            Step(module, tracker, sink, 220_080L, ref frameIdx, new Vector2(104f, 100f), kbCasting,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBeastlyRoar, 220_080L, 3, 1UL)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(10f, sink.Knockbacks[0].DistanceYalms);

            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, BossDataId, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            };
            Step(module, tracker, sink, 224_060L, ref frameIdx, new Vector2(104f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidBeastlyRoar, 224_060L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidBeastlyRoar, 224_070L, 3, 3UL)
            ]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Gluttonous Rampage dual tankbuster (33081 + HM 314 + Tether 57): emits StayOutside goal and clears on TetherBroken.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 242_840L, ref frameIdx, new Vector2(105f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGluttonousRampage, 242_840L, 3, 4UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, IconGluttonousRampageTb, 242_840L, 4, 5UL, TargetObjectId: LocalPlayerId),
                new CombatEvent(CombatEventKind.Tether, LocalPlayerId, TetherGluttonousPrey, 242_840L, 4, 6UL, TargetObjectId: BossEntityId)
            ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StayOutside, sink.LastGoalHintKind);
            Assert.Contains(LocalPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 252_300L, ref frameIdx, new Vector2(117f, 100f), idle,
                [new CombatEvent(CombatEventKind.TetherBroken, LocalPlayerId, TetherGluttonousPrey, 252_300L, 4, 7UL, TargetObjectId: BossEntityId)]);
            Assert.False(sink.HasGoal);

            // Shared P9N/P9S Ecliptic Meteor (33160) registers as known raidwide when triggered.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 276_800L, ref frameIdx, new Vector2(100f, 100f), idle,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidEclipticMeteorResolve, 276_800L, 3, 8UL)]);
            Assert.Contains(AidEclipticMeteorResolve, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

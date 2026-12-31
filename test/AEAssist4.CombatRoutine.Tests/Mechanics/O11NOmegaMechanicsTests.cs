using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Alphascape V3.0 Normal (o11nomega, Territory 800).
/// Covers verified square arena bounds, three-bucket ownership (incl. Tether 84 vs Action 12928 fix, HM 62/101),
/// explicit Lumina durations (incl. Rush 7.0s, Reformat 3.0s, Starboard 5.0s/3.0s),
/// Ballistic Impact 8.5s window (HM 101 -> 12927), Electric Slide stack (12933/HM 62),
/// Mustard Bomb tankbuster spread (12935), flame voidzone (2002331), and raidwide hints.
/// </summary>
public sealed class O11NOmegaMechanicsTests
{
    private const uint TerritoryO11N = 800u;
    private const uint OidBoss = 0x2477u;
    private const uint OidLevelChecker = 0x2479u;
    private const uint OidRocketPunch = 0x2596u;
    private const uint OidFlameVoidzone = 2002331u;

    private const uint AidForceQuit = 12922u;
    private const uint AidDeltaAttack = 12923u;
    private const uint AidFlameThrowerCone = 12925u;
    private const uint AidBallisticImpact = 12927u;
    private const uint AidBlaster = 12928u;
    private const uint AidStarboardWaveA = 12929u;
    private const uint AidStarboardWaveB = 12930u;
    private const uint AidLarboardWaveA = 12931u;
    private const uint AidLarboardWaveB = 12932u;
    private const uint AidElectricSlide = 12933u;
    private const uint AidAtomicRay = 12934u;
    private const uint AidMustardBomb = 12935u;
    private const uint AidRocketPunchRush = 13724u;
    private const uint AidReformat = 13737u;
    private const uint AidReset = 13738u;

    private const uint IconElectricSlide = 62u;
    private const uint IconBallisticImpact = 101u;
    private const uint TetherBlaster = 84u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong CheckerEntityId = 1073753240UL;
    private const ulong PunchEntityId = 1073753245UL;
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

    private static EncounterScriptLoadResult LoadO11NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o11n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o11nomega", "scripts", "O11nomegaEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o11nomega script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, JobRole role = JobRole.Tank) => new(
        ObjectId: LocalPlayerId,
        JobId: role == JobRole.Tank ? JobId.Paladin : JobId.Bard,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 60_000u,
        MaxHp: 60_000u,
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
        Role = role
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
        PartyMemberSnapshot[]? party = null,
        JobRole role = JobRole.Tank)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO11N, frameIndex++),
            Player = MakePlayer(playerXZ, role),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, role == JobRole.Tank ? JobId.Paladin : JobId.Bard, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
                {
                    Role = role,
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
    public void RegisterOwnedIds_FixesBlasterTether84AndCoversAllThreeBuckets()
    {
        using var loaded = LoadO11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 110f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidForceQuit, AidDeltaAttack, AidFlameThrowerCone, AidBallisticImpact, AidBlaster,
                AidStarboardWaveA, AidStarboardWaveB, AidLarboardWaveA, AidLarboardWaveB,
                AidElectricSlide, AidAtomicRay, AidMustardBomb, AidRocketPunchRush, AidReformat, AidReset,
                12912u, 12915u, 12920u, 12921u, 12924u, 12926u, 13736u, 13830u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            Assert.Contains(IconElectricSlide, ownedIcons);
            Assert.Contains(IconBallisticImpact, ownedIcons);

            // Real tether ID is 84 (0x0054), NOT legacy action ID 12928.
            Assert.Contains(TetherBlaster, ownedTethers);
            Assert.DoesNotContain(AidBlaster, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndClearOnCastFinished()
    {
        using var loaded = LoadO11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Rocket Punch Rush (13724, 7.0s, Rect 57x7.5) must NOT truncate to 4.0s.
            var rushEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(PunchEntityId, OidRocketPunch, new Vector3(84f, 0f, 100f), isCasting: true, castActionId: AidRocketPunchRush, castRemainingMs: 6_700L, castTotalMs: 6_700L, castLocation: new Vector3(84f, 0f, 100f))
            };
            var rushNow = Step(module, tracker, sink, 257_820L, ref frameIdx, new Vector2(100f, 110f), rushEntities,
                [new CombatEvent(CombatEventKind.CastStarted, PunchEntityId, AidRocketPunchRush, 257_820L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(57f, sink.Hazards[0].Param1);
            Assert.Equal(7.5f, sink.Hazards[0].Param2);
            Assert.Equal(AidRocketPunchRush, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - rushNow >= 6.5f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            Step(module, tracker, sink, 264_800L, ref frameIdx, new Vector2(100f, 110f), rushEntities,
                [new CombatEvent(CombatEventKind.CastFinished, PunchEntityId, AidRocketPunchRush, 264_800L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Reformat (13737, 3.0s, Donut 20/10), Starboard A (12929, 5.0s), and Starboard B (12930, 3.0s).
            module.ResetRun();
            tracker.Reset();
            var multiEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(CheckerEntityId, OidLevelChecker, center, isCasting: true, castActionId: AidReformat, castRemainingMs: 2_700L, castTotalMs: 2_700L, castLocation: center)
            };
            var multiNow = Step(module, tracker, sink, 314_670L, ref frameIdx, new Vector2(100f, 110f), multiEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, CheckerEntityId, AidReformat, 314_670L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStarboardWaveA, 314_670L, 3, 4UL)
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var seenReformat = false;
            var seenStarboard = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                if (aid == AidReformat)
                {
                    seenReformat = true;
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.Equal(20f, sink.Hazards[i].Param1);
                    Assert.Equal(10f, sink.Hazards[i].Param2);
                    Assert.True(sink.Hazards[i].EndSec - multiNow <= 3.1f);
                }
                else if (aid == AidStarboardWaveA)
                {
                    seenStarboard = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.True(sink.Hazards[i].EndSec - multiNow >= 4.9f);
                }
            }
            Assert.True(seenReformat && seenStarboard);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BallisticImpact8_5s_ElectricSlideStack_AndMustardBombTankbusterSpread()
    {
        using var loaded = LoadO11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var allyPos = new Vector3(108f, 0f, 100f);
            var playerPos = new Vector2(100f, 110f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, AllyId, JobId.Scholar, 70, 45_000u, 45_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };

            // Ballistic Impact (HM 101 -> 12927) must remain alive past 8.0s (live log delay +8.10s).
            Step(module, tracker, sink, 48_740L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconBallisticImpact, 48_740L, 4, 1UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidBallisticImpact, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 56_740L, ref frameIdx, playerPos, entities, [], party: party);
            Assert.Equal(1, sink.Hazards.Length);

            Step(module, tracker, sink, 56_860L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidBallisticImpact, 56_860L, 3, 2UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);

            // Electric Slide stack (HM 62 + 12933, 6f -> goal radius 4.8f), clears on ActionEffect.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 287_770L, ref frameIdx, playerPos, entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconElectricSlide, 287_770L, 4, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElectricSlide, 288_040L, 3, 4UL, TargetObjectId: AllyId)
            ], party: party);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, precision: 3);

            Step(module, tracker, sink, 293_000L, ref frameIdx, new Vector2(allyPos.X, allyPos.Z), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidElectricSlide, 293_000L, 3, 5UL, TargetObjectId: AllyId)],
                party: party);
            Assert.False(sink.HasGoal);

            // Mustard Bomb (12935) emits BOTH 5.5y spread (5 + 0.5 hitbox) AND TankBuster hint.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 20_290L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMustardBomb, 20_290L, 3, 6UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(5.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidMustardBomb, sink.HazardMeta[0].ActionId);
            Assert.Contains(AllyId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 25_280L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMustardBomb, 25_280L, 3, 7UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BlasterTether84_Voidzone2002331_AndRaidwideHints()
    {
        using var loaded = LoadO11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var allyPos = new Vector3(110f, 0f, 100f);
            var playerPos = new Vector2(100f, 110f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, AllyId, JobId.Scholar, 70, 45_000u, 45_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = allyPos }
            };

            // Blaster retains the impact circle across the untether-to-hit gap.
            Step(module, tracker, sink, 301_140L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherBlaster, 301_140L, 4, 1UL, TargetObjectId: AllyId)],
                party: party);
            Assert.True(sink.Hazards.Length >= 1);
            var hasBlasterCircle = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBlaster && sink.Hazards[i].Kind == HazardKind.Circle && sink.Hazards[i].Param1 == 15f)
                    hasBlasterCircle = true;
            }
            Assert.True(hasBlasterCircle);

            Step(module, tracker, sink, 309_530L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, TetherBlaster, 309_530L, 4, 2UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Contains(sink.HazardMeta.ToArray(), hazard => hazard.ActionId == AidBlaster);
            Step(module, tracker, sink, 309_720L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, 0u, 309_720L, 4, 3UL)],
                party: party);
            Assert.Contains(sink.HazardMeta.ToArray(), hazard => hazard.ActionId == AidBlaster);
            Step(module, tracker, sink, 309_900L, ref frameIdx, playerPos, entities, [], party: party);
            Assert.Equal(0, sink.Hazards.Length);

            Step(module, tracker, sink, 310_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherBlaster, 310_000L, 4, 4UL, TargetObjectId: AllyId)],
                party: party);
            Step(module, tracker, sink, 318_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, TetherBlaster, 318_000L, 4, 5UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Contains(sink.HazardMeta.ToArray(), hazard => hazard.ActionId == AidBlaster);
            Step(module, tracker, sink, 318_130L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidBlaster, 318_130L, 4, 6UL, TargetObjectId: AllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);

            // Flame voidzone (2002331) emits persistent 6y circle (StartSec == nowSec) and clears on ResetRun.
            module.ResetRun();
            tracker.Reset();
            var vzEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeNpc(VoidzoneEntityId, OidFlameVoidzone, allyPos)
            };
            var vzNow = Step(module, tracker, sink, 50_000L, ref frameIdx, playerPos, vzEntities, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1);
            Assert.Equal(vzNow, sink.Hazards[0].StartSec, precision: 3);

            module.ResetRun();
            tracker.Reset();
            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            };
            Step(module, tracker, sink, 51_000L, ref frameIdx, playerPos, idle, []);
            Assert.Equal(0, sink.Hazards.Length);

            // Atomic Ray (12934) and Delta Attack (12923) populate KnownRaidwideActionIds.
            Step(module, tracker, sink, 9_140L, ref frameIdx, playerPos, idle,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAtomicRay, 9_140L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDeltaAttack, 9_140L, 3, 4UL)
            ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            var known = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidAtomicRay, known);
            Assert.Contains(AidDeltaAttack, known);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

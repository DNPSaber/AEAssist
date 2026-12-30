using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for AAC Cruiserweight M3 Normal (m07nbruteabombinator, Territory 1260).
/// Covers three-bucket ownership, zero M7S ID contamination, P1-to-P2 bridge transition on Neo Bombarian Special,
/// Brutal Smash shared tankbuster (headmarker 600 / 42272 / 42273), Electrogenetic Force (42311 / 108),
/// Pulp Smash (161 / 42278), Abominable Blink (327 / 43154), Explosion 3-bomb tracking (42286),
/// Lashing Lariat (42322 / 42324), Brutish Swing mirrors (42295 / 42302), and reset hygiene.
/// </summary>
public sealed class M07NBruteAbombinatorMechanicsTests
{
    private const uint TerritoryM7N = 1260u;
    private const uint BossDataId = 0x4781u;
    private const uint AddDataId = 0x4782u;

    private const uint AidBrutalImpact = 42264u;
    private const uint AidBrutishSwingDonut = 42271u;
    private const uint AidBrutalSmash1 = 42272u;
    private const uint AidBrutalSmash2 = 42273u;
    private const uint AidPulpSmash = 42278u;
    private const uint AidQuarrySwamp = 42285u;
    private const uint AidExplosion = 42286u;
    private const uint AidNeoBombarianSpecial = 42287u;
    private const uint AidBrutishSwingNorthCone = 42293u;
    private const uint AidBrutishSwingNorthDonutSector = 42295u;
    private const uint AidBrutishSwingWallConeLong = 42302u;
    private const uint AidBrutishSwingWallDonutSectorLong = 42303u;
    private const uint AidRevengeOfTheVines = 42307u;
    private const uint AidElectrogeneticForce = 42311u;
    private const uint AidPowerslam = 42312u;
    private const uint AidBrutishSwingWallConeShort = 42317u;
    private const uint AidBrutishSwingWallDonutSectorShort = 42319u;
    private const uint AidLashingLariat1 = 42322u;
    private const uint AidLashingLariat2 = 42324u;
    private const uint AidSlaminator = 42328u;
    private const uint AidAbominableBlink = 43154u;
    private const uint AidWindingWildwinds = 43275u;
    private const uint AidCrossingCrosswinds = 43276u;
    private const uint AidGlowerPower = 43339u;

    // Clean standard-Omen AoEs intentionally left to AutoHazardSensor.
    private const uint AidCleanCircleSwing = 42270u;
    private const uint AidCleanThornyUpheaval = 42279u;
    private const uint AidCleanThornyWave = 42280u;
    private const uint AidCleanSporeSac = 42282u;
    private const uint AidCleanPollen = 42283u;
    private const uint AidCleanSporesplosion = 42309u;

    private const uint IconElectrogeneticForce = 108u;
    private const uint IconPulpSmash = 161u;
    private const uint IconAbominableBlink = 327u;
    private const uint IconBrutalSmash = 600u;

    private const uint TetherWallJumpA = 326u;
    private const uint TetherWallJumpB = 339u;

    private const ulong MainTankId = 0x10000001UL;
    private const ulong OffTankId = 0x10000002UL;
    private const ulong DpsId = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000101UL;
    private const ulong AddEntityId = 0x40000102UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_m07n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m07nbruteabombinator", "scripts", "M07nbruteabombinatorEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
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
        float facing = 0f,
        bool isTargetable = true,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: 1.0f,
        FacingRadians: facing,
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
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static PartyMemberSnapshot MakeMember(byte slot, ulong id, JobId job, JobRole role, Vector3 pos) =>
        new(slot, id, job, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
        {
            Role = role,
            PositionYalms = pos
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        ulong selfId,
        JobId selfJob,
        JobRole selfRole,
        Vector2 selfXZ,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM7N, frameIdx++),
            Player = new PlayerSnapshot(
                selfId, selfJob, 100, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
            { Role = selfRole },
            Entities = entities,
            Party = party,
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnershipBucketsAreCompleteAndFreeOfM7sContaminationAndOverSwallowing()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new[] { MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f)) };
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), entities, party, Array.Empty<CombatEvent>());

            uint[] requiredActions =
            [
                AidBrutalImpact, AidBrutishSwingDonut, AidBrutalSmash1, AidBrutalSmash2,
                AidPulpSmash, AidQuarrySwamp, AidExplosion, AidNeoBombarianSpecial,
                AidBrutishSwingNorthCone, AidBrutishSwingNorthDonutSector,
                AidBrutishSwingWallConeLong, AidBrutishSwingWallDonutSectorLong,
                AidRevengeOfTheVines, AidElectrogeneticForce, AidPowerslam,
                AidBrutishSwingWallConeShort, AidBrutishSwingWallDonutSectorShort,
                AidLashingLariat1, AidLashingLariat2, AidSlaminator, AidAbominableBlink,
                AidWindingWildwinds, AidCrossingCrosswinds, AidGlowerPower
            ];
            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            uint[] cleanSensorActions =
            [
                AidCleanCircleSwing, AidCleanThornyUpheaval, AidCleanThornyWave,
                AidCleanSporeSac, AidCleanPollen, AidCleanSporesplosion
            ];
            foreach (var aid in cleanSensorActions)
                Assert.DoesNotContain(aid, ownedActions);

            uint[] m7sForbiddenActions =
            [
                42331u, 42332u, 42337u, 42338u, 42358u, 42361u, 42364u,
                42374u, 42386u, 42387u, 42403u, 42405u, 42408u, 42410u, 42414u, 43156u, 43277u, 43278u, 43340u
            ];
            foreach (var aid in m7sForbiddenActions)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconElectrogeneticForce, ownedIcons);
            Assert.Contains(IconPulpSmash, ownedIcons);
            Assert.Contains(IconAbominableBlink, ownedIcons);
            Assert.Contains(IconBrutalSmash, ownedIcons);

            Assert.Contains(TetherWallJumpA, ownedTethers);
            Assert.Contains(TetherWallJumpB, ownedTethers);
            Assert.DoesNotContain(325u, ownedTethers);
            Assert.DoesNotContain(338u, ownedTethers);
            Assert.DoesNotContain(84u, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void NeoBombarianSpecialEmitsKnockbackAndTransitionsToP2ArenaAndResets()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), isCasting: true, castActionId: AidNeoBombarianSpecial, castRemainingMs: 8000L, castTotalMs: 8000L);
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), [boss], party,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidNeoBombarianSpecial, 10_000L, 3, 1UL, TargetObjectId: BossEntityId)
            ]);

            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
            Assert.Equal(new Vector2(100f, 100f), module.CurrentBounds.CenterXZ);
            Assert.Equal(2, sink.PlatformIslands.Length);
            Assert.False(sink.Knockbacks.IsEmpty);
            Assert.Equal(KinematicsKind.Knockback, sink.Knockbacks[0].Kind);
            Assert.Equal(58f, sink.Knockbacks[0].DistanceYalms);
            Assert.False(sink.Knockbacks[0].ImmuneCanNegate);

            var idleBoss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 5f));
            Step(module, tracker, sink, 18_100L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 10f), [idleBoss], party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidNeoBombarianSpecial, 18_000L, 3, 2UL, TargetObjectId: BossEntityId)
            ]);

            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
            Assert.Equal(new Vector2(100f, 5f), module.CurrentBounds.CenterXZ);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);
            Assert.Equal(25f, module.CurrentBounds.HalfLength);
            Assert.True(sink.Knockbacks.IsEmpty);

            module.ResetRun();
            Assert.Equal(new Vector2(100f, 100f), module.CurrentBounds.CenterXZ);
            Assert.Equal(20f, module.CurrentBounds.HalfLength);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BrutalSmashDirectsOffTankToStackAndNonTankToAvoidDelayedSnapshot()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var mtPos = new Vector3(100f, 0f, 92f);
            var otPos = new Vector3(104f, 0f, 96f);
            var dpsPos = new Vector3(100f, 0f, 105f);
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, MainTankId, JobId.Paladin, JobRole.Tank, mtPos),
                MakeMember(1, OffTankId, JobId.Warrior, JobRole.Tank, otPos),
                MakeMember(2, DpsId, JobId.Samurai, JobRole.MeleeDps, dpsPos)
            };

            // Off-tank view: mandatory StackOnAlly toward MT at 6f * 0.8f = 4.8f.
            Step(module, tracker, sink, 25_000L, ref frameIdx, OffTankId, JobId.Warrior, JobRole.Tank, new Vector2(otPos.X, otPos.Z), [boss], party,
            [
                new CombatEvent(CombatEventKind.Headmarker, MainTankId, IconBrutalSmash, 25_000L, 4, 1UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.SoakDisk, sink.Goal.Kind);
            Assert.Equal(new Vector2(mtPos.X, mtPos.Z), sink.Goal.TargetPosition);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            // Non-tank view: delayed 6f circle anchored on MT with explicit actionId 42273.
            Step(module, tracker, sink, 25_500L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);
            Assert.Equal(AidBrutalSmash2, sink.HazardMeta[0].ActionId);

            // Clears immediately on ActionEffect 42273 (or 42272).
            Step(module, tracker, sink, 31_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidBrutalSmash2, 31_000L, 3, 2UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LashingLariatExplosionAndBrutishSwingEmitAccurateGeometryAndClearOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 10f)) };
            var helperLariat = MakeNpc(HelperEntityId, BossDataId, new Vector3(100f, 0f, 39.5f), facing: -MathF.PI * 0.5f, isTargetable: false, isCasting: true, castActionId: AidLashingLariat1, castRemainingMs: 5500L, castTotalMs: 5500L, castLocation: new Vector3(100f, 0f, 39.5f));
            var addDonut = MakeNpc(AddEntityId, AddDataId, new Vector3(100f, 0f, 5f), facing: 0f, isTargetable: false, isCasting: true, castActionId: AidBrutishSwingWallDonutSectorLong, castRemainingMs: 8000L, castTotalMs: 8000L, castLocation: new Vector3(100f, 0f, 5f));

            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 10f), [helperLariat, addDonut], party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidLashingLariat1, 10_000L, 3, 1UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = new Vector3(100f, 0f, 39.5f) },
                new CombatEvent(CombatEventKind.CastStarted, AddEntityId, AidBrutishSwingWallDonutSectorLong, 10_000L, 3, 2UL, TargetObjectId: AddEntityId) { EffectPositionYalms = new Vector3(100f, 0f, 5f) }
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            Assert.Equal(new Vector2(100f, 5f), module.CurrentBounds.CenterXZ);
            var metas = sink.HazardMeta.ToArray();
            Assert.Contains(metas, m => m.ActionId == AidLashingLariat1);
            Assert.Contains(metas, m => m.ActionId == AidBrutishSwingWallDonutSectorLong);

            var lariatIdx = Array.FindIndex(metas, m => m.ActionId == AidLashingLariat1);
            Assert.Equal(HazardKind.Rect, sink.Hazards[lariatIdx].Kind);
            Assert.Equal(70f, sink.Hazards[lariatIdx].Param1, 2);
            Assert.Equal(16f, sink.Hazards[lariatIdx].Param2, 2);
            Assert.True(sink.Hazards[lariatIdx].StartSec >= sink.Hazards[lariatIdx].EndSec - 0.5f);

            // Clear casts and confirm zero leftover hazards.
            Step(module, tracker, sink, 18_500L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 10f),
            [
                MakeNpc(HelperEntityId, BossDataId, new Vector3(100f, 0f, 39.5f), isTargetable: false),
                MakeNpc(AddEntityId, AddDataId, new Vector3(100f, 0f, 5f), isTargetable: false)
            ], party,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidLashingLariat1, 15_500L, 3, 3UL, TargetObjectId: HelperEntityId),
                new CombatEvent(CombatEventKind.CastFinished, AddEntityId, AidBrutishSwingWallDonutSectorLong, 18_000L, 3, 4UL, TargetObjectId: AddEntityId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplosionTracksAllThreeSimultaneousBombs()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var b1 = 0x40000201UL;
            var b2 = 0x40000202UL;
            var b3 = 0x40000203UL;
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 100f)) };
            EntitySnapshot[] bombs =
            [
                MakeNpc(b1, BossDataId, new Vector3(86.14f, 0f, 108f), isTargetable: false, isCasting: true, castActionId: AidExplosion, castRemainingMs: 9000L, castTotalMs: 9000L, castLocation: new Vector3(86.14f, 0f, 108f)),
                MakeNpc(b2, BossDataId, new Vector3(113.86f, 0f, 108f), isTargetable: false, isCasting: true, castActionId: AidExplosion, castRemainingMs: 9000L, castTotalMs: 9000L, castLocation: new Vector3(113.86f, 0f, 108f)),
                MakeNpc(b3, BossDataId, new Vector3(100f, 0f, 84f), isTargetable: false, isCasting: true, castActionId: AidExplosion, castRemainingMs: 9000L, castTotalMs: 9000L, castLocation: new Vector3(100f, 0f, 84f))
            ];

            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 100f), bombs, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, b1, AidExplosion, 10_000L, 3, 1UL, TargetObjectId: b1) { EffectPositionYalms = new Vector3(86.14f, 0f, 108f) },
                new CombatEvent(CombatEventKind.CastStarted, b2, AidExplosion, 10_000L, 3, 2UL, TargetObjectId: b2) { EffectPositionYalms = new Vector3(113.86f, 0f, 108f) },
                new CombatEvent(CombatEventKind.CastStarted, b3, AidExplosion, 10_000L, 3, 3UL, TargetObjectId: b3) { EffectPositionYalms = new Vector3(100f, 0f, 84f) }
            ]);

            Assert.Equal(3, sink.Hazards.Length);
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                Assert.Equal(25f, sink.Hazards[i].Param1, 2);
                Assert.Equal(AidExplosion, sink.HazardMeta[i].ActionId);
            }

            module.ResetRun();
            Step(module, tracker, sink, 20_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 100f), Array.Empty<EntitySnapshot>(), party, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StackBaitAndSpreadTimingsStayActiveThroughVerifiedLeadWindows()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var mtPos = new Vector3(92f, 0f, 20f);
            var dpsPos = new Vector3(100f, 0f, 5f);
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 0f));
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, MainTankId, JobId.Paladin, JobRole.Tank, mtPos),
                MakeMember(1, DpsId, JobId.Samurai, JobRole.MeleeDps, dpsPos)
            };

            // Pulp Smash (161) stays active past 5.2s (verified resolve delta 5.36s, durationSec=5.5s).
            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party,
            [
                new CombatEvent(CombatEventKind.Headmarker, MainTankId, IconPulpSmash, 10_000L, 4, 1UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 15_350L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party, Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 15_380L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidPulpSmash, 15_380L, 3, 2UL, TargetObjectId: MainTankId)
            ]);
            Assert.False(sink.HasGoal);

            // Abominable Blink (327) stays active past 5.0s (verified resolve delta 6.38s, defaultDurationSec=6.5s).
            Step(module, tracker, sink, 20_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party,
            [
                new CombatEvent(CombatEventKind.Headmarker, MainTankId, IconAbominableBlink, 20_000L, 4, 3UL, TargetObjectId: MainTankId)
            ]);
            Step(module, tracker, sink, 26_300L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(24f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidAbominableBlink, sink.HazardMeta[0].ActionId);
            Step(module, tracker, sink, 26_400L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), [boss], party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidAbominableBlink, 26_400L, 3, 4UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.True(t0 >= 0f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

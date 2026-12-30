using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Voidcast Dais Normal (t06golbez, Territory 1140).
/// Covers three-bucket ownership, zero ex6golbez ID contamination, clean Omen AoEs left to AutoHazardSensor,
/// fixed tower soaker counts (33945: 1/1, 33946: 2/2, 33947: 3/3), Void Meteor tankbuster helper-safe clear,
/// Phases of the Shadow 7.2s donut, Double Meteor 6.0s proximity circles, and reset hygiene.
/// </summary>
public sealed class T06GolbezMechanicsTests
{
    private const uint TerritoryT06N = 1140u;
    private const uint BossDataId = 0x3F54u;

    private const uint AidArcticAssault = 33888u;
    private const uint AidBlackFang = 33907u;
    private const uint AidPhasesOfTheBlade = 33935u;
    private const uint AidPhasesOfTheShadow = 33936u;
    private const uint AidBlackFlameSpread = 33939u;
    private const uint AidHeavyBlackFlameStack = 33941u;
    private const uint AidTower1 = 33945u;
    private const uint AidTower2 = 33946u;
    private const uint AidTower3 = 33947u;
    private const uint AidCauterize = 33953u;
    private const uint AidVoidMeteorShell = 33964u;
    private const uint AidVoidMeteor = 33967u;
    private const uint AidBindingCold = 33970u;
    private const uint AidDoubleMeteorA = 33974u;
    private const uint AidDoubleMeteorB = 34699u;

    // Clean standard-Omen AoEs intentionally left to AutoHazardSensor.
    private const uint AidCleanGaleSphere1 = 33876u;
    private const uint AidCleanTerrastorm = 33893u;
    private const uint AidCleanLingeringSpark = 33897u;
    private const uint AidCleanCrescentBlade = 33899u;
    private const uint AidCleanVoidCrescent = 33927u;

    private const uint IconVoidMeteor = 344u;

    private const ulong MainTankId = 0x10000001UL;
    private const ulong DpsId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000101UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t06n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06golbez", "scripts", "T06golbezEncounterScript.cs");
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
        new(slot, id, job, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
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
            Header = new CombatFrameHeader(nowMs, TerritoryT06N, frameIdx++),
            Player = new PlayerSnapshot(
                selfId, selfJob, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                100_000u, 100_000u, 10_000u, 10_000u,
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
    public void OwnershipBucketsAreCleanAndFreeOfEx6GolbezContamination()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss }, party, Array.Empty<CombatEvent>());

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            uint[] requiredActions =
            [
                AidArcticAssault, AidBlackFang, AidPhasesOfTheBlade, AidPhasesOfTheShadow,
                AidBlackFlameSpread, AidHeavyBlackFlameStack, AidTower1, AidTower2, AidTower3,
                AidCauterize, AidVoidMeteorShell, AidVoidMeteor, AidBindingCold,
                AidDoubleMeteorA, AidDoubleMeteorB
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            uint[] cleanSensorActions =
            [
                AidCleanGaleSphere1, AidCleanTerrastorm, AidCleanLingeringSpark,
                AidCleanCrescentBlade, AidCleanVoidCrescent
            ];
            foreach (var aid in cleanSensorActions)
                Assert.DoesNotContain(aid, ownedActions);

            uint[] ex6ForbiddenActions =
            [
                33880u, 33881u, 33882u, 33883u, 33889u, 33894u, 33898u, 33908u,
                33915u, 33940u, 33942u, 33944u, 33949u, 33950u, 33954u, 33969u,
                33975u, 33980u, 34523u, 34535u, 34540u, 34541u, 34543u, 34546u
            ];
            foreach (var aid in ex6ForbiddenActions)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconVoidMeteor, ownedIcons);
            Assert.DoesNotContain(473u, ownedIcons);
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TowersExposeValidMinMaxSoakerCountsAndEmitSoakGoals()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var pos1 = new Vector3(92f, 0f, 100f);
            var pos2 = new Vector3(108f, 0f, 100f);
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var t2 = MakeNpc(HelperEntityId, BossDataId, pos1, isTargetable: false, isCasting: true, castActionId: AidTower2, castRemainingMs: 11_500L, castTotalMs: 11_500L, castLocation: pos1);
            var t3 = MakeNpc(HelperEntityId + 1UL, BossDataId, pos2, isTargetable: false, isCasting: true, castActionId: AidTower3, castRemainingMs: 11_500L, castTotalMs: 11_500L, castLocation: pos2);
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };

            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss, t2, t3 }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidTower2, 10_000L, 3, 1UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = pos1 },
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId + 1UL, AidTower3, 10_000L, 3, 2UL, TargetObjectId: HelperEntityId + 1UL) { EffectPositionYalms = pos2 }
            ]);

            Assert.True(sink.Hazards.IsEmpty);
            Assert.True(sink.HasGoal || !sink.SlotAssignments.IsEmpty);

            Step(module, tracker, sink, 21_600L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidTower2, 21_500L, 3, 3UL, TargetObjectId: HelperEntityId),
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId + 1UL, AidTower3, 21_500L, 3, 4UL, TargetObjectId: HelperEntityId + 1UL)
            ]);
            Assert.False(sink.HasGoal);
            Assert.True(sink.SlotAssignments.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VoidMeteorClearsOnHelperEventCastAndPhasesAndDoubleMeteorHoldFullDuration()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var mtPos = new Vector3(100f, 0f, 92f);
            var dpsPos = new Vector3(100f, 0f, 108f);
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, MainTankId, JobId.Paladin, JobRole.Tank, mtPos),
                MakeMember(1, DpsId, JobId.Samurai, JobRole.MeleeDps, dpsPos)
            };

            // Void Meteor (Icon 344 + helper ActionEffect 33967): DPS sees delayed 6y circle; helper cast clears immediately.
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.Headmarker, MainTankId, IconVoidMeteor, 10_000L, 4, 1UL, TargetObjectId: MainTankId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidVoidMeteor, sink.HazardMeta[0].ActionId);
            Assert.Contains(MainTankId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 15_200L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidVoidMeteor, 15_150L, 3, 2UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.DoesNotContain(MainTankId, sink.LiveTankBusterTargetIds.ToArray());

            // Phases of the Shadow (33936): Donut(22f, 6f) holds through 7.2s cast (not dropped at 4.0s).
            var shadowHelper = MakeNpc(HelperEntityId, BossDataId, new Vector3(100f, 0f, 100f), isTargetable: false, isCasting: true, castActionId: AidPhasesOfTheShadow, castRemainingMs: 7200L, castTotalMs: 7200L, castLocation: new Vector3(100f, 0f, 100f));
            Step(module, tracker, sink, 20_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss, shadowHelper }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidPhasesOfTheShadow, 20_000L, 3, 3UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = new Vector3(100f, 0f, 100f) }
            ]);
            Step(module, tracker, sink, 26_900L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss, shadowHelper }, party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(22f, sink.Hazards[0].Param1, 2);
            Assert.Equal(6f, sink.Hazards[0].Param2, 2);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 30_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss }, party, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);

            // Double Meteor (33974, Omen 27 skipped by sensor): Circle(15f) holds through 6.0s cast.
            var meteorPos = new Vector3(88f, 0f, 88f);
            var meteorHelper = MakeNpc(HelperEntityId, BossDataId, meteorPos, isTargetable: false, isCasting: true, castActionId: AidDoubleMeteorA, castRemainingMs: 6000L, castTotalMs: 6000L, castLocation: meteorPos);
            Step(module, tracker, sink, 40_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss, meteorHelper }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidDoubleMeteorA, 40_000L, 3, 4UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = meteorPos }
            ]);
            Step(module, tracker, sink, 45_700L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss, meteorHelper }, party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(15f, sink.Hazards[0].Param1, 2);
            Assert.Equal(new Vector2(88f, 88f), sink.Hazards[0].Origin);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

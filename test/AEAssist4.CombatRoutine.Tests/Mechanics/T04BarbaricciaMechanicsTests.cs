using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Storm's Crown Normal (t04barbariccia, Territory 1071).
/// Covers three-bucket ownership, zero ex4barbariccia ID contamination, clean Omen AoEs left to AutoHazardSensor,
/// Tornado Chain 20/11 donut (30159), Savage Barbery 20/6 donut (30138, 8.0s), Hair Spray 8.0s spread (30171),
/// Impact knockback (30169), Void Aero III shared tankbuster (30135), and reset hygiene.
/// </summary>
public sealed class T04BarbaricciaMechanicsTests
{
    private const uint TerritoryT04N = 1071u;
    private const uint BossDataId = 0x39D1u;

    private const uint AidBoldBoulderTb = 29647u;
    private const uint AidUpwardKb = 29805u;
    private const uint AidDeadlyTwistSector = 29831u;
    private const uint AidVoidAeroIV = 30134u;
    private const uint AidVoidAeroIIISharedTb = 30135u;
    private const uint AidSavageBarberyDonut = 30138u;
    private const uint AidSavageBarberyCircleA = 30139u;
    private const uint AidCatabasis = 30140u;
    private const uint AidMaelstrom = 30142u;
    private const uint AidSavageBarberyLine = 30144u;
    private const uint AidSavageBarberyCircleB = 30145u;
    private const uint AidHairRaidCone = 30147u;
    private const uint AidDeadlyTwistCharge = 30155u;
    private const uint AidTornadoChainDonut = 30159u;
    private const uint AidBrittleBoulder = 30166u;
    private const uint AidImpactCircle = 30168u;
    private const uint AidImpactKb = 30169u;
    private const uint AidHairSpraySpread = 30171u;
    private const uint AidHairFlayStack = 30172u;

    // Clean standard-Omen AoEs intentionally left to AutoHazardSensor.
    private const uint AidCleanVoidGale = 29803u;
    private const uint AidCleanSecretBreeze = 30149u;
    private const uint AidCleanTornadoChainIn = 30158u;
    private const uint AidCleanIronGauntlet = 30162u;
    private const uint AidCleanHeavyBlow = 30163u;
    private const uint AidCleanBoulder = 30167u;
    private const uint AidCleanHair = 30176u;

    private const ulong MainTankId = 0x10000001UL;
    private const ulong OffTankId = 0x10000002UL;
    private const ulong DpsId = 0x10000003UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t04n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t04barbariccia", "scripts", "T04barbaricciaEncounterScript.cs");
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
            Header = new CombatFrameHeader(nowMs, TerritoryT04N, frameIdx++),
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
    public void OwnershipBucketsAreCleanAndFreeOfEx4BarbaricciaContamination()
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
            uint[] requiredActions =
            [
                AidBoldBoulderTb, AidUpwardKb, AidDeadlyTwistSector, AidVoidAeroIV,
                AidVoidAeroIIISharedTb, AidSavageBarberyDonut, AidSavageBarberyCircleA,
                AidCatabasis, AidMaelstrom, AidSavageBarberyLine, AidSavageBarberyCircleB,
                AidHairRaidCone, AidDeadlyTwistCharge, AidTornadoChainDonut,
                AidBrittleBoulder, AidImpactCircle, AidImpactKb, AidHairSpraySpread, AidHairFlayStack
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            uint[] cleanSensorActions =
            [
                AidCleanVoidGale, AidCleanSecretBreeze, AidCleanTornadoChainIn,
                AidCleanIronGauntlet, AidCleanHeavyBlow, AidCleanBoulder, AidCleanHair
            ];
            foreach (var aid in cleanSensorActions)
                Assert.DoesNotContain(aid, ownedActions);

            uint[] ex4ForbiddenActions =
            [
                29715u, 29717u, 30100u, 30102u, 30109u, 30110u, 30112u, 30113u, 30118u, 30119u, 30120u, 30123u
            ];
            foreach (var aid in ex4ForbiddenActions)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Empty(sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TornadoChainAndSavageBarberyDonutsExposeExactInnerRadiiAndFullDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var center = new Vector3(100f, 0f, 100f);
            var boss = MakeNpc(BossEntityId, BossDataId, center);
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };

            // Tornado Chain donut (30159): 20y outer / 11y inner (Omen 403 gl_sircle_2011v), 6.5s cast.
            var tornado = MakeNpc(HelperEntityId, BossDataId, center, isTargetable: false, isCasting: true, castActionId: AidTornadoChainDonut, castRemainingMs: 6500L, castTotalMs: 6500L, castLocation: center);
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss, tornado }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidTornadoChainDonut, 10_000L, 3, 1UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = center }
            ]);
            Step(module, tracker, sink, 16_200L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss, tornado }, party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(20f, sink.Hazards[0].Param1, 2);
            Assert.Equal(11f, sink.Hazards[0].Param2, 2);
            Assert.Equal(AidTornadoChainDonut, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 16_600L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidTornadoChainDonut, 16_500L, 3, 2UL, TargetObjectId: HelperEntityId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // Savage Barbery donut (30138): 20y outer / 6y inner (Omen 354 er_sicle_2006_n1), 8.0s cast.
            var barbery = MakeNpc(HelperEntityId, BossDataId, center, isTargetable: false, isCasting: true, castActionId: AidSavageBarberyDonut, castRemainingMs: 8000L, castTotalMs: 8000L, castLocation: center);
            Step(module, tracker, sink, 20_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss, barbery }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidSavageBarberyDonut, 20_000L, 3, 3UL, TargetObjectId: HelperEntityId) { EffectPositionYalms = center }
            ]);
            Step(module, tracker, sink, 27_700L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss, barbery }, party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(20f, sink.Hazards[0].Param1, 2);
            Assert.Equal(6f, sink.Hazards[0].Param2, 2);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HairSpraySpreadImpactKnockbackAndSharedTankbusterWorkAndResetCleanly()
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
            var dpsPos = new Vector3(100f, 0f, 108f);
            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, MainTankId, JobId.Paladin, JobRole.Tank, mtPos),
                MakeMember(1, OffTankId, JobId.Warrior, JobRole.Tank, otPos),
                MakeMember(2, DpsId, JobId.Samurai, JobRole.MeleeDps, dpsPos)
            };

            // Hair Spray spread (30171): holds through 8.0s cast (not dropped at default 5.0s) and clears on CastFinished.
            var spreadHelper = MakeNpc(HelperEntityId, BossDataId, new Vector3(100f, 0f, 100f), isTargetable: false, isCasting: true, castActionId: AidHairSpraySpread, castRemainingMs: 8000L, castTotalMs: 8000L);
            Step(module, tracker, sink, 10_000L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(mtPos.X, mtPos.Z), new EntitySnapshot[] { boss, spreadHelper }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidHairSpraySpread, 10_000L, 3, 1UL, TargetObjectId: DpsId)
            ]);
            Step(module, tracker, sink, 17_800L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(mtPos.X, mtPos.Z), new EntitySnapshot[] { boss, spreadHelper }, party, Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(4.5f, sink.Hazards[0].Param1, 2); // 4.0f + 0.5f player hitbox
            Assert.Equal(AidHairSpraySpread, sink.HazardMeta[0].ActionId);
            Step(module, tracker, sink, 18_100L, ref frameIdx, MainTankId, JobId.Paladin, JobRole.Tank, new Vector2(mtPos.X, mtPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidHairSpraySpread, 18_000L, 3, 2UL, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // Impact knockback (30169): 6y radial knockback.
            var kbHelper = MakeNpc(HelperEntityId, BossDataId, new Vector3(100f, 0f, 100f), isTargetable: false, isCasting: true, castActionId: AidImpactKb, castRemainingMs: 6200L, castTotalMs: 6200L);
            Step(module, tracker, sink, 25_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(dpsPos.X, dpsPos.Z), new EntitySnapshot[] { boss, kbHelper }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidImpactKb, 25_000L, 3, 3UL, TargetObjectId: HelperEntityId)
            ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(6f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.True(sink.Knockbacks[0].IsRadial);

            // Void Aero III shared tankbuster (30135): off-tank gets StackOnAlly at 5f * 0.8f = 4f.
            Step(module, tracker, sink, 35_000L, ref frameIdx, OffTankId, JobId.Warrior, JobRole.Tank, new Vector2(otPos.X, otPos.Z), new EntitySnapshot[] { boss }, party,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVoidAeroIIISharedTb, 35_000L, 3, 4UL, TargetObjectId: MainTankId)
            ]);
            Assert.True(sink.HasGoal);
            Assert.Equal(4f, sink.Goal.MaxRangeYalms, 2);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 40_000L, ref frameIdx, OffTankId, JobId.Warrior, JobRole.Tank, new Vector2(otPos.X, otPos.Z), new EntitySnapshot[] { boss }, party, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
            Assert.True(sink.Knockbacks.IsEmpty);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

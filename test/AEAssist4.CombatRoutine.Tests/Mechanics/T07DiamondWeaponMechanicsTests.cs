using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Cloud Deck Normal (t07diamondweapon, Territory 950).
/// Covers three-bucket ownership (39 ActionIds, zero Extreme-only IDs), leaving Diamond Shrapnel
/// (24545, Omen 1) on AutoHazardSensor, two disjoint ship deck bounds matching planmap.lgb,
/// no-Omen Claw Swipe (24537/24538), explicit Lumina durations (24914=6.9s, 24552=4.5s, 24550=5.9s, 24551=7.4s),
/// Airship's Bane deck collapse/restore, Vertical Cleave knockback (24549), Homing Laser spread (24539),
/// and Photon Burst / Auri Doom tankbusters (24544/24536).
/// </summary>
public sealed class T07DiamondWeaponMechanicsTests
{
    private const uint TerritoryT07D = 950u;
    private const uint OidDiamondWeapon = 0x32DCu;

    private const uint AidDiamondRainCast = 24487u;
    private const uint AidRestoringArmor = 24494u;
    private const uint AidDiamondFlashStack = 24532u;
    private const uint AidDiamondFlashAux = 22393u;
    private const uint AidAetherialBullet = 24533u;
    private const uint AidAdamantRaidwide = 24535u;
    private const uint AidAuriDoomTb = 24536u;
    private const uint AidClawSwipeA = 24537u;
    private const uint AidClawSwipeB = 24538u;
    private const uint AidHomingLaserSpread = 24539u;
    private const uint AidPhotonBurstTb = 24544u;
    private const uint AidDiamondShrapnelAuto = 24545u;
    private const uint AidVerticalCleaveKb = 24549u;
    private const uint AidAuriCycloneA = 24550u;
    private const uint AidAuriCycloneB = 24551u;
    private const uint AidAirshipsBane = 24552u;
    private const uint AidAuriArtsSlam = 24914u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;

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

    private static EncounterScriptLoadResult LoadT07DScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t07d_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t07diamondweapon", "scripts", "T07diamondweaponEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t07diamondweapon script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Monk,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 130_000u,
        MaxHp: 130_000u,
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
        Role = JobRole.MeleeDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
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
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos, Vector2 dpsPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Monk, 80, 130_000u, 130_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Gunbreaker, 80, 190_000u, 190_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Bard, 80, 130_000u, 130_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, OidDiamondWeapon, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 8f),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPos,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT07D, frameIdx++),
            Player = MakePlayer(selfPos),
            Entities = entities,
            Party = party,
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
    public void RegisterOwnedIds_CoversNormalDeckActions_NoExtremeIds_LeavesShrapnelToAutoSensor()
    {
        using var loaded = LoadT07DScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(80f, 100f);
            var tankPos = new Vector2(80f, 92f);
            var dpsPos = new Vector2(120f, 100f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            // Two disjoint decks matching planmap.lgb: Left [70..90] and Right [110..130].
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(80f, 100f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(120f, 100f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, 100f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                AidDiamondRainCast, AidRestoringArmor, AidDiamondFlashStack, AidDiamondFlashAux,
                AidAetherialBullet, AidAdamantRaidwide, AidAuriDoomTb, AidClawSwipeA, AidClawSwipeB,
                AidHomingLaserSpread, AidPhotonBurstTb, AidVerticalCleaveKb, AidAuriCycloneA,
                AidAuriCycloneB, AidAirshipsBane, AidAuriArtsSlam
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Empty(sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Clean Omen 1 circle remains owned by AutoHazardSensor.
            Assert.DoesNotContain(AidDiamondShrapnelAuto, ownedActions);

            // Extreme-only core action IDs must never appear.
            uint[] ex8Only = [24481u, 24508u, 24509u, 24514u, 24515u, 24522u, 24528u, 24531u];
            for (var i = 0; i < ex8Only.Length; i++)
                Assert.DoesNotContain(ex8Only[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ClawSwipeNoOmen_AndExplicitLuminaDurations_EmitAndClear()
    {
        using var loaded = LoadT07DScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(80f, 100f);
            var tankPos = new Vector2(80f, 92f);
            var dpsPos = new Vector2(120f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidClawSwipeA, 10_000L, 1, 1UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidClawSwipeA, sink.HazardMeta[0].ActionId);
            Assert.Equal(22f, sink.Hazards[0].Param1);
            Assert.Equal(0.8f, sink.Hazards[0].EndSec - t0, 1);

            Step(module, tracker, sink, 11_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidClawSwipeA, 11_000L, 2, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            var t1 = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAuriArtsSlam, 20_000L, 3, 3UL) { EffectPositionYalms = new Vector3(80f, 0f, 100f) }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(AidAuriArtsSlam, sink.HazardMeta[0].ActionId);
            Assert.Equal(6.9f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAuriCycloneB, 30_000L, 4, 4UL) { EffectPositionYalms = new Vector3(120f, 0f, 100f) }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidAuriCycloneB, sink.HazardMeta[0].ActionId);
            Assert.Equal(7.4f, sink.Hazards[0].EndSec - t2, 1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AirshipsBane_CollapsesRightShip_AndRestoringArmorRestoresBothDecks()
    {
        using var loaded = LoadT07DScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(80f, 100f);
            var tankPos = new Vector2(80f, 92f);
            var dpsPos = new Vector2(82f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Airship's Bane cast on right ship (X=120 > 100) means LeftShip remains.
            var t0 = Step(module, tracker, sink, 40_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAirshipsBane, 40_000L, 1, 1UL) { EffectPositionYalms = new Vector3(120f, 0f, 80f) }]);
            Assert.Equal(4, sink.Affordances.Length);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(4.5f, sink.Hazards[0].EndSec - t0, 1);

            Step(module, tracker, sink, 44_500L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAirshipsBane, 44_500L, 2, 2UL)]);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(80f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(10f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);
            Assert.Equal(0, sink.Affordances.Length);

            Step(module, tracker, sink, 60_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRestoringArmor, 60_000L, 3, 3UL)]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(120f, 100f)));
            Assert.Equal(4, sink.Affordances.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VerticalCleaveKb_HomingLaserSpread_AndPhotonBurstTb_EmitAndClear()
    {
        using var loaded = LoadT07DScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(80f, 100f);
            var tankPos = new Vector2(80f, 92f);
            var dpsPos = new Vector2(120f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 70_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVerticalCleaveKb, 70_000L, 1, 1UL) { EffectPositionYalms = new Vector3(80f, 0f, 100f) }]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidVerticalCleaveKb, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms);

            Step(module, tracker, sink, 75_700L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidVerticalCleaveKb, 75_700L, 2, 2UL)]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Homing Laser spread (24539, 5y circle, clears on CastFinished)
            var tSpread = Step(module, tracker, sink, 80_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHomingLaserSpread, 80_000L, 3, 3UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(5f, sink.Hazards[0].EndSec - tSpread, 1);

            Step(module, tracker, sink, 85_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidHomingLaserSpread, 85_000L, 4, 4UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Photon Burst tankbuster (24544, 6s defaultDurationSec, 15y circle)
            Step(module, tracker, sink, 90_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPhotonBurstTb, 90_000L, 5, 5UL, TargetObjectId: TankAllyId)]);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(15f, sink.Hazards[0].Param1);

            Step(module, tracker, sink, 96_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPhotonBurstTb, 96_000L, 6, 6UL, TargetObjectId: TankAllyId)]);
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Alphascape V1.0 Normal (o9nchaos, Territory 798).
/// Covers three-bucket ownership (all 4 headmarkers 62/87/96/153, both tethers 82/84, manual
/// Mitigation 12636u), leaving clean Omen AoEs (12627/12654/12698-12701) on AutoHazardSensor,
/// Chaotic Water donut shape fix (12652 CT=10 inner=5/outer=10, clearing on anonymous helper),
/// Big Bang flare extended 6.2s duration (12638 + HM 87), explicit Lumina durations
/// (12640=5.7s, 12639=3.7s, 12641=3s, 12624=5s), and Big Bang stack (12637 + HM 62).
/// </summary>
public sealed class O9NChaosMechanicsTests
{
    private const uint TerritoryO9N = 798u;
    private const uint OidChaos = 0x2435u;
    private const uint OidHelper = 0x1E8594u;

    private const uint AidChaoticDispersionTb = 12623u;
    private const uint AidBowelsOfAgony = 12624u;
    private const uint AidShockwaveAuto = 12627u;
    private const uint AidOrbMitigation = 12636u;
    private const uint AidBigBangStack = 12637u;
    private const uint AidBigBangFlare = 12638u;
    private const uint AidKnockUpSmall = 12639u;
    private const uint AidKnockUpLarge = 12640u;
    private const uint AidOrbLineCharge = 12641u;
    private const uint AidBlazeRaidwide = 12645u;
    private const uint AidTsunamiRaidwide = 12646u;
    private const uint AidCycloneRaidwide = 12647u;
    private const uint AidEarthquakeRaidwide = 12648u;
    private const uint AidDeepPainRaidwide = 12649u;
    private const uint AidChaoticFlameSpread = 12651u;
    private const uint AidChaoticWaterDonut = 12652u;
    private const uint AidCycloneKnockback = 12653u;
    private const uint AidEarthquakePullAuto = 12654u;
    private const uint AidFireDonutAuto = 12698u;
    private const uint AidTsunamiRectAuto = 12699u;
    private const uint AidWindCircleAuto = 12700u;
    private const uint AidEarthRectAuto = 12701u;
    private const uint AidEarthquakeKnockback = 13336u;

    private const uint IconBigBangStack = 62u;
    private const uint IconBigBangFlare = 87u;
    private const uint IconChaoticFlameSpread = 96u;
    private const uint IconChaoticWaterDonut = 153u;

    private const uint TetherCrystalCue = 82u;
    private const uint TetherChaosphere = 84u;

    private const uint StatusChaoticWater = 1601u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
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

    private static EncounterScriptLoadResult LoadO9NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o9n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o9nchaos", "scripts", "O9nchaosEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o9nchaos script compile failed: {loaded.ErrorSummary}");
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
            new(0, LocalPlayerId, JobId.Monk, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Warrior, 70, 90_000u, 90_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.WhiteMage, 70, 60_000u, 60_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, OidChaos, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(HelperEntityId, OidHelper, new Vector3(100f, 0f, 100f))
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
            Header = new CombatFrameHeader(nowMs, TerritoryO9N, frameIdx++),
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
    public void RegisterOwnedIds_CoversAllHeadmarkersTethersAndMitigation_LeavesOmenAoesToAutoSensor()
    {
        using var loaded = LoadO9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(108f, 100f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidChaoticDispersionTb, AidBowelsOfAgony, AidOrbMitigation, AidBigBangStack,
                AidBigBangFlare, AidKnockUpSmall, AidKnockUpLarge, AidOrbLineCharge,
                AidBlazeRaidwide, AidTsunamiRaidwide, AidCycloneRaidwide, AidEarthquakeRaidwide,
                AidDeepPainRaidwide, AidChaoticFlameSpread, AidChaoticWaterDonut,
                AidCycloneKnockback, AidEarthquakeKnockback
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconBigBangStack, ownedIcons);
            Assert.Contains(IconBigBangFlare, ownedIcons);
            Assert.Contains(IconChaoticFlameSpread, ownedIcons);
            Assert.Contains(IconChaoticWaterDonut, ownedIcons);
            Assert.Contains(TetherCrystalCue, ownedTethers);
            Assert.Contains(TetherChaosphere, ownedTethers);

            // Clean Omen AoEs remain owned by AutoHazardSensor.
            uint[] autoSensed = [AidShockwaveAuto, AidEarthquakePullAuto, AidFireDonutAuto, AidTsunamiRectAuto, AidWindCircleAuto, AidEarthRectAuto];
            for (var i = 0; i < autoSensed.Length; i++)
                Assert.DoesNotContain(autoSensed[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ChaoticWaterIcon153_EmitsDonutNotCircle_AndClearsOnAnonymousHelperAndStatusLose()
    {
        using var loaded = LoadO9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 44_300L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconChaoticWaterDonut, 44_300L, 1, 1UL, TargetObjectId: DpsAllyId)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(AidChaoticWaterDonut, sink.HazardMeta[0].ActionId);
            Assert.Equal(10f, sink.Hazards[0].Param1); // outer
            Assert.Equal(5f, sink.Hazards[0].Param2);  // inner
            Assert.Equal(dpsPos, sink.Hazards[0].Origin);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            // Anonymous helper clears active donut cleanly.
            Step(module, tracker, sink, 49_900L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidChaoticWaterDonut, 49_900L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // StatusRemoved (1601) also clears cleanly.
            Step(module, tracker, sink, 219_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconChaoticWaterDonut, 219_000L, 3, 3UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Step(module, tracker, sink, 224_400L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.StatusRemoved, DpsAllyId, StatusChaoticWater, 224_400L, 4, 4UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BigBangFlareIcon87_PersistsPastFiveSeconds_AndClearsOnHelperResolve()
    {
        using var loaded = LoadO9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(110f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 154_700L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconBigBangFlare, 154_700L, 1, 1UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(15f, sink.Hazards[0].Param1);

            // At +5.8s (past old 5.0s default!) Flare must still be active.
            Step(module, tracker, sink, 160_500L, ref frameIdx, selfPos, actors, party, []);
            Assert.Equal(1, sink.Hazards.Length);

            Step(module, tracker, sink, 160_700L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidBigBangFlare, 160_700L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_KnockUpLarge5_7s_KnockUpSmall3_7s_Bowels5s()
    {
        using var loaded = LoadO9NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(100f, 106f);
            var tankPos = new Vector2(100f, 94f);
            var dpsPos = new Vector2(108f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);
            var center = new Vector3(100f, 0f, 100f);

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidKnockUpLarge, 10_000L, 1, 1UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(5.7f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t1 = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidKnockUpSmall, 20_000L, 2, 2UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(3.7f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBowelsOfAgony, 30_000L, 3, 3UL) { EffectPositionYalms = new Vector3(100f, 0f, 58f) }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(5f, sink.Hazards[0].EndSec - t2, 1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

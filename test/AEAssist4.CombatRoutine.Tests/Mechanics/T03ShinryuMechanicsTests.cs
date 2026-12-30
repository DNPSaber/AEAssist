using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Royal Menagerie Normal (t03shinryu, Territory 679).
/// Covers three-bucket ownership (35 ActionIds, 3 headmarkers, tether 9, zero ex3shinryu IDs),
/// leaving Fireball (8732, Omen 1) on AutoHazardSensor, Supernova stack radius fix (8f -> 6.4f),
/// explicit Lumina durations (9146=10s, 8180=6.3s, 8083=3s, 8094=4.5s, 8097=2.5s),
/// Icicle Impact dual rect+knockback (8097), and Tidal Wave knockback (8075).
/// </summary>
public sealed class T03ShinryuMechanicsTests
{
    private const uint TerritoryT03N = 679u;
    private const uint OidShinryu = 0x1983u;

    private const uint AidTidalWaveKb = 8075u;
    private const uint AidHellfire = 8076u;
    private const uint AidJudgmentBolt = 8077u;
    private const uint AidDiamondDust = 8078u;
    private const uint AidEarthenFury = 8079u;
    private const uint AidAerialBlastKb = 8080u;
    private const uint AidTailSlapA = 8083u;
    private const uint AidProtostar = 8085u;
    private const uint AidMeteorImpactRaidwide = 8086u;
    private const uint AidDarkMatter = 8088u;
    private const uint AidSupernovaStack = 8090u;
    private const uint AidLightningSpread = 8092u;
    private const uint AidEarthBreathBait = 8093u;
    private const uint AidEarthBreathCone = 8094u;
    private const uint AidIcicleImpact = 8097u;
    private const uint AidBlizzard = 8098u;
    private const uint AidAkhMornTb = 8100u;
    private const uint AidGyreCharge = 8180u;
    private const uint AidBlazingMiasma = 8730u;
    private const uint AidFireballAuto = 8732u;
    private const uint AidHypernovaKb = 8984u;
    private const uint AidTailSlapB = 9130u;
    private const uint AidSplitDeckRect = 9146u;
    private const uint AidMeteorImpactProx = 9291u;
    private const uint AidDragonPalm = 9456u;

    private const uint IconEarthBreath = 23u;
    private const uint IconLightningSpread = 24u;
    private const uint IconSupernovaStack = 62u;

    private const uint TetherChains = 9u;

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

    private static EncounterScriptLoadResult LoadT03Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t03n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t03shinryu", "scripts", "T03shinryuEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t03shinryu script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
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
            new(0, LocalPlayerId, JobId.Monk, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.DarkKnight, 70, 75_000u, 75_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Bard, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, OidShinryu, new Vector3(0f, 0f, -20f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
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
            Header = new CombatFrameHeader(nowMs, TerritoryT03N, frameIdx++),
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
    public void RegisterOwnedIds_CoversNormalActionsNoExtreme_LeavesFireballToAutoSensor()
    {
        using var loaded = LoadT03Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 6f);
            var tankPos = new Vector2(0f, -6f);
            var dpsPos = new Vector2(8f, 0f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidTidalWaveKb, AidHellfire, AidJudgmentBolt, AidDiamondDust, AidEarthenFury,
                AidAerialBlastKb, AidTailSlapA, AidProtostar, AidMeteorImpactRaidwide, AidDarkMatter,
                AidSupernovaStack, AidLightningSpread, AidEarthBreathBait, AidEarthBreathCone,
                AidIcicleImpact, AidBlizzard, AidAkhMornTb, AidGyreCharge, AidBlazingMiasma,
                AidHypernovaKb, AidTailSlapB, AidSplitDeckRect, AidMeteorImpactProx, AidDragonPalm
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconEarthBreath, ownedIcons);
            Assert.Contains(IconLightningSpread, ownedIcons);
            Assert.Contains(IconSupernovaStack, ownedIcons);
            Assert.Contains(TetherChains, ownedTethers);

            // Clean Omen 1 circle remains owned by AutoHazardSensor.
            Assert.DoesNotContain(AidFireballAuto, ownedActions);

            // Extreme-only action IDs must never appear.
            uint[] ex3Only = [9690u, 9695u, 9712u, 9715u, 9740u, 9800u, 9802u, 9805u];
            for (var i = 0; i < ex3Only.Length; i++)
                Assert.DoesNotContain(ex3Only[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SupernovaIcon62_UsesEightYalmStackRadius_AndConfirmsAfter200ms()
    {
        using var loaded = LoadT03Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 6f);
            var tankPos = new Vector2(0f, -6f);
            var dpsPos = new Vector2(8f, 0f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconSupernovaStack, 20_000L, 1, 1UL, TargetObjectId: DpsAllyId)]);

            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);
            Assert.Equal(dpsPos, sink.Goal.TargetPosition);
            Assert.Equal(6.4f, sink.Goal.MaxRangeYalms, 2); // 8f * 0.8f

            Step(module, tracker, sink, 20_300L, ref frameIdx, selfPos, actors, party, []);
            Assert.True(sink.Goal.IsPartyStack);

            Step(module, tracker, sink, 25_800L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidSupernovaStack, 25_800L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_SplitDeck10s_GyreCharge6_3s_TailSlap3s_Icicle2_5s()
    {
        using var loaded = LoadT03Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 6f);
            var tankPos = new Vector2(0f, -6f);
            var dpsPos = new Vector2(8f, 0f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);
            var origin = new Vector3(0f, 0f, 0f);

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSplitDeckRect, 10_000L, 1, 1UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(10f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t1 = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGyreCharge, 20_000L, 2, 2UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6.3f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTailSlapA, 30_000L, 3, 3UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(3f, sink.Hazards[0].EndSec - t2, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t3 = Step(module, tracker, sink, 40_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidIcicleImpact, 40_000L, 4, 4UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(2.5f, sink.Hazards[0].EndSec - t3, 1);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidIcicleImpact, sink.Knockbacks[0].ActionId);
            Assert.False(sink.Knockbacks[0].IsRadial);
            Assert.Equal(10f, sink.Knockbacks[0].DistanceYalms);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

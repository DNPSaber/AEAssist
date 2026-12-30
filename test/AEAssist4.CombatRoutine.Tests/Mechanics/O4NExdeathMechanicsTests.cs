using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Deltascape V4.0 Normal (o4nexdeath, Territory 694).
/// Covers verified Circle(0,0,20) bounds, three-bucket ownership (all 3 headmarkers 25/62/87
/// and tether 64), leaving Blizzard III puddle (9404, Omen 1) on AutoHazardSensor,
/// Pyretic (960) and Freezing (3480) stay/move polarity modes, explicit Lumina durations
/// (Vine Sweep 7.5s, Thunder Ring 5s, Zombie Breath 3s), Vacuum Wave knockback (9400),
/// Flare bait (9411 + HM 87), and Holy stack (9413 + HM 62) with 0.2s party-stack confirmation.
/// </summary>
public sealed class O4NExdeathMechanicsTests
{
    private const uint TerritoryO4N = 694u;
    private const uint OidExdeath = 0x1E77u;
    private const uint OidExdeathClone = 0x1E78u;
    private const uint OidDeathlyVine = 0x1E79u;
    private const uint OidBlackHole = 0x1E7Au;

    private const uint AidDecisiveBattleShell = 9224u;
    private const uint AidDecisiveBattleProximity = 9226u;
    private const uint AidDoomShell = 9399u;
    private const uint AidVacuumWaveKb = 9400u;
    private const uint AidFire3Shell = 9401u;
    private const uint AidFire3Spread = 9402u;
    private const uint AidBlizzard3Shell = 9403u;
    private const uint AidBlizzard3PuddleAuto = 9404u;
    private const uint AidThunder3TbShell = 9405u;
    private const uint AidThunder3TbResolve = 9406u;
    private const uint AidFire3PyreticRaidwide = 9407u;
    private const uint AidBlizzard3FreezeRaidwide = 9408u;
    private const uint AidThunder3Ring = 9409u;
    private const uint AidFlareShell = 9410u;
    private const uint AidFlareBait = 9411u;
    private const uint AidHolyShell = 9412u;
    private const uint AidHolyStack = 9413u;
    private const uint AidMeteorMain = 9414u;
    private const uint AidMeteorAlt = 9415u;
    private const uint AidBlackHoleRaidwide = 9416u;
    private const uint AidBlackSparkInstant = 9417u;
    private const uint AidCollisionInstant = 9418u;
    private const uint AidZombieBreath = 9419u;
    private const uint AidVineSweep = 9420u;

    private const uint IconFire3Spread = 25u;
    private const uint IconHolyStack = 62u;
    private const uint IconFlareBait = 87u;

    private const uint TetherElementalCue = 64u;

    private const uint StatusPyretic = 960u;
    private const uint StatusDeepFreeze = 3480u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong CloneEntityId = 0x40000101UL;
    private const ulong VineEntityId = 0x40000102UL;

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

    private static EncounterScriptLoadResult LoadO4NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o4n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o4nexdeath", "scripts", "O4nexdeathEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o4nexdeath script compile failed: {loaded.ErrorSummary}");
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
            new(1, TankAllyId, JobId.Paladin, 70, 75_000u, 75_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Dancer, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(BossEntityId, OidExdeath, new Vector3(0f, 0f, 0f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 3.8f),
            MakeEntity(CloneEntityId, OidExdeathClone, new Vector3(0f, 0f, -8f), CombatEntityCategory.Hostile, isTargetable: false, isHostile: true),
            MakeEntity(VineEntityId, OidDeathlyVine, new Vector3(12f, 0f, 0f), CombatEntityCategory.Hostile, isTargetable: false, isHostile: true),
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
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO4N, frameIdx++),
            Player = MakePlayer(selfPos),
            Entities = entities,
            Party = party,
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
    public void RegisterOwnedIds_CoversAllHeadmarkersTetherAndShells_LeavesBlizzardPuddleToAutoSensor()
    {
        using var loaded = LoadO4NScript(out var tempDir);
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

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 18f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 22f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidDecisiveBattleShell, AidDecisiveBattleProximity, AidDoomShell, AidVacuumWaveKb,
                AidFire3Shell, AidFire3Spread, AidBlizzard3Shell, AidThunder3TbShell,
                AidThunder3TbResolve, AidFire3PyreticRaidwide, AidBlizzard3FreezeRaidwide,
                AidThunder3Ring, AidFlareShell, AidFlareBait, AidHolyShell, AidHolyStack,
                AidMeteorMain, AidMeteorAlt, AidBlackHoleRaidwide, AidBlackSparkInstant,
                AidCollisionInstant, AidZombieBreath, AidVineSweep
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconFire3Spread, ownedIcons);
            Assert.Contains(IconHolyStack, ownedIcons);
            Assert.Contains(IconFlareBait, ownedIcons);
            Assert.Contains(TetherElementalCue, ownedTethers);

            // Clean Omen 1 Blizzard III puddle remains owned by AutoHazardSensor.
            Assert.DoesNotContain(AidBlizzard3PuddleAuto, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Fire3Spread_Icon25_SuppressesHeadmarkerAndUsesFourSecondDuration()
    {
        using var loaded = LoadO4NScript(out var tempDir);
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

            var t0 = Step(module, tracker, sink, 33_300L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFire3Spread, 33_300L, 1, 1UL, TargetObjectId: DpsAllyId)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(AidFire3Spread, sink.HazardMeta[0].ActionId);
            Assert.Equal(4.5f, sink.Hazards[0].Param1, 2); // 4f spread + 0.5f player hitbox compensation
            Assert.Equal(4f, sink.Hazards[0].EndSec - t0, 1);

            Step(module, tracker, sink, 37_300L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFire3Spread, 37_300L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StayMoveStatuses_Pyretic960AndFreezing3480_EmitDistinctModes()
    {
        using var loaded = LoadO4NScript(out var tempDir);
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

            // Pyretic (960): must suppress actions and enter Pyretic special mode.
            Step(module, tracker, sink, 50_300L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.StatusApplied, LocalPlayerId, StatusPyretic, 50_300L, 1, 1UL, TargetObjectId: LocalPlayerId)],
                new StatusSnapshot[] { new(LocalPlayerId, StatusPyretic, BossEntityId, 4_000L, 0) });

            Assert.Equal(WorldSpecialMode.Pyretic, sink.ImminentSpecialMode);
            Assert.True(sink.SuppressActions);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            // Freezing (3480): requires continuous movement, must NOT set SuppressActions.
            Step(module, tracker, sink, 74_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.StatusApplied, LocalPlayerId, StatusDeepFreeze, 74_000L, 2, 2UL, TargetObjectId: LocalPlayerId)],
                new StatusSnapshot[] { new(LocalPlayerId, StatusDeepFreeze, BossEntityId, 4_000L, 0) });

            Assert.Equal(WorldSpecialMode.Freezing, sink.ImminentSpecialMode);
            Assert.False(sink.SuppressActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VineSweep7_5s_ThunderRing5s_ZombieBreath3s_AndVacuumWaveKb_EmitAndClear()
    {
        using var loaded = LoadO4NScript(out var tempDir);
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
                [new CombatEvent(CombatEventKind.CastStarted, VineEntityId, AidVineSweep, 10_000L, 1, 1UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidVineSweep, sink.HazardMeta[0].ActionId);
            Assert.Equal(7.5f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t1 = Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidThunder3Ring, 20_000L, 2, 2UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(14.8f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, CloneEntityId, AidZombieBreath, 30_000L, 3, 3UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidZombieBreath, sink.HazardMeta[0].ActionId);
            Assert.Equal(20f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].EndSec - t2, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            Step(module, tracker, sink, 40_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVacuumWaveKb, 40_000L, 4, 4UL) { EffectPositionYalms = origin }]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidVacuumWaveKb, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(11f, sink.Knockbacks[0].DistanceYalms);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlareBaitIcon87_HolyStackIcon62_ConfirmPartyStackAndClear()
    {
        using var loaded = LoadO4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = new Vector2(0f, 6f);
            var tankPos = new Vector2(0f, -6f);
            var dpsPos = new Vector2(10f, 0f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Holy stack (HM 62 -> 9413) with 0.2s party-stack confirmation window
            Step(module, tracker, sink, 97_900L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconHolyStack, 97_900L, 1, 1UL, TargetObjectId: DpsAllyId)]);
            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);
            Assert.Equal(dpsPos, sink.Goal.TargetPosition);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            Step(module, tracker, sink, 98_200L, ref frameIdx, selfPos, actors, party, []);
            Assert.True(sink.Goal.IsPartyStack);

            Step(module, tracker, sink, 102_800L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidHolyStack, 102_800L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.False(sink.HasGoal);

            // Flare (HM 87 -> 9411)
            Step(module, tracker, sink, 105_100L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Headmarker, DpsAllyId, IconFlareBait, 105_100L, 3, 3UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(12f, sink.Hazards[0].Param1);
            Assert.Equal(dpsPos, sink.Hazards[0].Origin);

            Step(module, tracker, sink, 110_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFlareBait, 110_000L, 4, 4UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

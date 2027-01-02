using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Verse: Furor Normal (e06garuda, Territory 903).
/// Covers three-bucket ownership (all 3 headmarkers 22/211/218 and 4 tethers 104/105/106/109),
/// leaving clean Omen AoEs (19413/19426/19440/20025) to AutoHazardSensor,
/// tether bait clearing across anonymous helper/add entities (106 -> 19434/19435, 109 -> 19425/19431),
/// Air Bump stack (19417 + HM 211) with 0.2s party-stack confirmation window,
/// Instant Incineration tankbuster (19437 + HM 218), and explicit Lumina durations (Conflag Strike 31s, Touchdown 5s, Eruption 3.5s).
/// </summary>
public sealed class E06GarudaMechanicsTests
{
    private const uint TerritoryE6N = 903u;
    private const uint OidGaruda = 0x2D0Eu;
    private const uint OidIfrit = 0x2D0Fu;
    private const uint OidRaktapaksa = 0x2D10u;
    private const uint OidHelper = 0x1E8490u;
    private const uint OidAdd = 0x2DA1u;

    private const uint AidVacuumSliceAuto = 19413u;
    private const uint AidSuperstorm = 19415u;
    private const uint AidAirBumpStack = 19417u;
    private const uint AidThorns = 19418u;
    private const uint AidDownburstA = 19419u;
    private const uint AidDownburstB = 19420u;
    private const uint AidStormOfFuryA = 19424u;
    private const uint AidStormOfFuryResolveA = 19425u;
    private const uint AidExplosionAuto = 19426u;
    private const uint AidStormOfFuryB = 19430u;
    private const uint AidStormOfFuryResolveB = 19431u;
    private const uint AidTouchdown = 19432u;
    private const uint AidHandsOfFlameResolve = 19433u;
    private const uint AidHandsOfHellResolveBoss = 19434u;
    private const uint AidHandsOfHellResolveAdd = 19435u;
    private const uint AidHeatBurst = 19436u;
    private const uint AidInstantIncinerationTb = 19437u;
    private const uint AidConflagStrike = 19438u;
    private const uint AidSpikeOfFlameAuto = 19440u;
    private const uint AidInfernoHowl = 19441u;
    private const uint AidRadiantPlume = 19442u;
    private const uint AidEruption = 19444u;
    private const uint AidDownburstKnockback = 19488u;
    private const uint AidIrresistiblePullAuto = 20025u;

    private const uint IconHandsOfHellTelegraph = 22u;
    private const uint IconAirBumpStack = 211u;
    private const uint IconInstantIncinerationTb = 218u;

    private const uint TetherHandsOfFlame = 104u;
    private const uint TetherHandsOfHellSecondary = 105u;
    private const uint TetherHandsOfHell = 106u;
    private const uint TetherStormOfFury = 109u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
    private const ulong GarudaEntityId = 0x40000100UL;
    private const ulong IfritEntityId = 0x40000101UL;
    private const ulong HelperEntityId = 0x40000200UL;
    private const ulong AddEntityId = 0x40000300UL;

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

    private static EncounterScriptLoadResult LoadE6NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e06n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e06garuda", "scripts", "E06garudaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e06garuda script compile failed: {loaded.ErrorSummary}");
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
        CurrentTargetObjectId: GarudaEntityId)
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
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        float facingRad = 0f) => new(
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

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos, Vector2 dpsPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Monk, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Warrior, 80, 180_000u, 180_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Summoner, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(Vector2 tankPos, Vector2 dpsPos) =>
        new EntitySnapshot[]
        {
            MakeEntity(GarudaEntityId, OidGaruda, new Vector3(100f, 0f, 92f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
            MakeEntity(IfritEntityId, OidIfrit, new Vector3(100f, 0f, 108f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4f),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y), CombatEntityCategory.PartyMember, isTargetable: true),
            MakeEntity(HelperEntityId, OidHelper, new Vector3(100f, 0f, 100f)),
            MakeEntity(AddEntityId, OidAdd, new Vector3(100f, 0f, 108f))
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
            Header = new CombatFrameHeader(nowMs, TerritoryE6N, frameIdx++),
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
    public void RegisterOwnedIds_CoversAllHeadmarkersTethersAndShells_LeavesOmenAoesToAutoSensor()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfPos = new Vector2(100f, 104f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidSuperstorm, AidAirBumpStack, AidThorns, AidDownburstA, AidDownburstB,
                AidStormOfFuryA, AidStormOfFuryResolveA, AidStormOfFuryB, AidStormOfFuryResolveB,
                AidTouchdown, AidHandsOfFlameResolve, AidHandsOfHellResolveBoss, AidHandsOfHellResolveAdd,
                AidHeatBurst, AidInstantIncinerationTb, AidConflagStrike, AidInfernoHowl,
                AidRadiantPlume, AidEruption, AidDownburstKnockback
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Contains(IconHandsOfHellTelegraph, ownedIcons);
            Assert.Contains(IconAirBumpStack, ownedIcons);
            Assert.Contains(IconInstantIncinerationTb, ownedIcons);

            Assert.Contains(TetherHandsOfFlame, ownedTethers);
            Assert.Contains(TetherHandsOfHellSecondary, ownedTethers);
            Assert.Contains(TetherHandsOfHell, ownedTethers);
            Assert.Contains(TetherStormOfFury, ownedTethers);

            Assert.Contains(AidVacuumSliceAuto, ownedActions);
            Assert.Contains(AidExplosionAuto, ownedActions);
            Assert.Contains(AidIrresistiblePullAuto, ownedActions);
            Assert.Contains(19421u, ownedActions);
            Assert.Contains(19422u, ownedActions);
            Assert.Contains(19423u, ownedActions);
            Assert.Contains(19427u, ownedActions);
            Assert.Contains(19428u, ownedActions);
            Assert.Contains(19429u, ownedActions);

            // Clean Omen AoE remains owned by AutoHazardSensor.
            Assert.DoesNotContain(AidSpikeOfFlameAuto, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TetherBaits_StormOfFury109AndHandsOfHell106_ClearOnHelperAndAddResolves()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 102f);
            var selfPos = new Vector2(92f, 100f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Storm of Fury reversed tether (Player -> Garuda), cone 40x0.262rad, clears on anonymous helper 19425.
            Step(module, tracker, sink, 68_200L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Tether, DpsAllyId, TetherStormOfFury, 68_200L, 1, 1UL, TargetObjectId: GarudaEntityId)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidStormOfFuryResolveA, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.5f);

            Step(module, tracker, sink, 74_200L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidStormOfFuryResolveA, 74_200L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Hands of Hell tether 106 (Player -> Ifrit), rect 40x3, clears on add resolve 19435.
            Step(module, tracker, sink, 136_500L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.Tether, DpsAllyId, TetherHandsOfHell, 136_500L, 3, 3UL, TargetObjectId: IfritEntityId)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidHandsOfHellResolveBoss, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 144_800L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, AddEntityId, AidHandsOfHellResolveAdd, 144_800L, 4, 4UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AirBumpStack19417_ConfirmsPartyStackAfter200msAndClearsOnActionEffect()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfPos = new Vector2(100f, 104f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 27_900L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidAirBumpStack, 27_900L, 1, 1UL, TargetObjectId: DpsAllyId)]);

            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);
            Assert.Equal(dpsPos, sink.Goal.TargetPosition);
            Assert.Equal(3.2f, sink.Goal.MaxRangeYalms, 2);

            // Step past stackConfirmationSec (0.2s) to verify Goal.IsPartyStack promotion.
            Step(module, tracker, sink, 28_200L, ref frameIdx, selfPos, actors, party, []);
            Assert.True(sink.Goal.IsPartyStack);

            // CastFinished does NOT clear StackWithCastComponent early; ActionEffect clears it.
            Step(module, tracker, sink, 33_100L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidAirBumpStack, 33_100L, 2, 2UL, TargetObjectId: DpsAllyId)]);
            Assert.True(sink.HasGoal);

            Step(module, tracker, sink, 33_300L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidAirBumpStack, 33_300L, 3, 3UL, TargetObjectId: DpsAllyId)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void InstantIncinerationTb_AndDownburstKnockback_EmitAndClear()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfPos = new Vector2(100f, 104f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            Step(module, tracker, sink, 148_200L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, IfritEntityId, AidInstantIncinerationTb, 148_200L, 1, 1UL, TargetObjectId: TankAllyId)]);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 153_200L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, IfritEntityId, AidInstantIncinerationTb, 153_200L, 2, 2UL, TargetObjectId: TankAllyId)]);
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());

            // Downburst (19488) radial 7y knockback
            var kbOrigin = new Vector3(100f, 0f, 100f);
            Step(module, tracker, sink, 45_100L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidDownburstKnockback, 45_100L, 3, 3UL) { EffectPositionYalms = kbOrigin }]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidDownburstKnockback, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(7f, sink.Knockbacks[0].DistanceYalms);

            Step(module, tracker, sink, 49_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidDownburstKnockback, 49_000L, 4, 4UL)]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_ConflagStrike31s_Touchdown5s_Eruption3_5s()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfPos = new Vector2(100f, 104f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);
            var center = new Vector3(100f, 0f, 100f);

            var t0 = Step(module, tracker, sink, 330_500L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, GarudaEntityId, AidConflagStrike, 330_500L, 1, 1UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidConflagStrike, sink.HazardMeta[0].ActionId);
            Assert.Equal(31f, sink.Hazards[0].EndSec - t0, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t1 = Step(module, tracker, sink, 110_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, IfritEntityId, AidTouchdown, 110_000L, 2, 2UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidTouchdown, sink.HazardMeta[0].ActionId);
            Assert.Equal(5f, sink.Hazards[0].EndSec - t1, 1);

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);

            var t2 = Step(module, tracker, sink, 154_300L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidEruption, 154_300L, 3, 3UL) { EffectPositionYalms = center }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidEruption, sink.HazardMeta[0].ActionId);
            Assert.Equal(3.5f, sink.Hazards[0].EndSec - t2, 1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VacuumSlice19413_AndIrresistiblePull20025_KeepPersistentWallAndPullGuardUntilMapEffectClear()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfSafeSouth = new Vector2(89.2f, 114.8f); // Real 0011 MCH position
            var selfSafeEast = new Vector2(112.5f, 113.8f); // Real 0012 MCH position
            var pullHelper1 = 0x40000211UL;
            var pullHelper2 = 0x40000212UL;
            var orbId = 0x40000311UL;

            var baseActors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfSafeSouth, tankPos, dpsPos);

            // 1. Vacuum Slice (19413) casts along X axis (rot = PI/2) at (100,100), finishes at 82.2s, MapEffect appear at 82.7s.
            var garudaActor = new EncounterActor
            {
                EntityId = GarudaEntityId,
                DataId = OidGaruda,
                PositionYalms = new Vector3(100f, 0f, 100f),
                FacingRad = MathF.PI * 0.5f
            };
            Step(module, tracker, sink, 78_200L, ref frameIdx, selfSafeSouth, baseActors, party, []);
            module.DispatchCastStarted(in garudaActor, new ActorCastInfo
            {
                ActionId = AidVacuumSliceAuto,
                StartSec = 78.2f,
                EndSec = 82.2f,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                RotationRad = MathF.PI * 0.5f
            }, 78.2f);
            Step(module, tracker, sink, 82_200L, ref frameIdx, selfSafeSouth, baseActors, party,
                [new CombatEvent(CombatEventKind.CastFinished, GarudaEntityId, AidVacuumSliceAuto, 82_200L, 2, 2UL)]);
            Step(module, tracker, sink, 82_700L, ref frameIdx, selfSafeSouth, baseActors, party,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00800040u, 82_700L, 3, 3UL, AuxiliaryValue: 1u)]);

            // At 90.0s (well past cast finish), wind wall Z in [96,104] MUST remain active and carry BlinkBarrier.
            Step(module, tracker, sink, 90_000L, ref frameIdx, selfSafeSouth, baseActors, party, []);
            var wall90 = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(AidVacuumSliceAuto, wall90.Id);
            Assert.True(wall90.BlinkBarrier.IsDefined);
            Assert.True(wall90.SignedDistance(new Vector2(89.2f, 100f)) < 0f);
            Assert.True(wall90.SignedDistance(selfSafeSouth) > 0f);

            // 2. Irresistible Pull (20025) + Tumultuous Nexus orb at (94,116) -> Knockback(-5y draw-in) + KnockbackDependent 9.2m guard + predicted orb at (94,111).
            EntitySnapshot[] pullActors =
            [
                .. baseActors,
                MakeEntity(pullHelper1, OidHelper, new Vector3(100f, 0f, 100f), isCasting: true, castActionId: AidIrresistiblePullAuto, castRemainingMs: 3700L, castTotalMs: 3700L, facingRad: 0f),
                MakeEntity(pullHelper2, OidHelper, new Vector3(100f, 0f, 100f), isCasting: true, castActionId: AidIrresistiblePullAuto, castRemainingMs: 3700L, castTotalMs: 3700L, facingRad: MathF.PI),
                MakeEntity(orbId, 0x2D11u, new Vector3(94f, 0f, 116f))
            ];
            Step(module, tracker, sink, 94_800L, ref frameIdx, selfSafeSouth, pullActors, party,
                [
                    new CombatEvent(CombatEventKind.CastStarted, pullHelper1, AidIrresistiblePullAuto, 94_800L, 4, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, pullHelper2, AidIrresistiblePullAuto, 94_800L, 5, 5UL)
                ]);

            var kb = Assert.Single(sink.Knockbacks.ToArray());
            Assert.Equal(KinematicsKind.Knockback, kb.Kind);
            Assert.Equal(-5f, kb.DistanceYalms, precision: 2);
            Assert.Equal(AidIrresistiblePullAuto, kb.ActionId);
            Assert.InRange(kb.OriginXZ.X, 89.1f, 89.3f);
            Assert.InRange(kb.OriginXZ.Y, 99.9f, 100.1f);

            var hazards = sink.Hazards.ToArray();
            var metas = sink.HazardMeta.ToArray();
            var guardIdx = Array.FindIndex(hazards, h => h.Id == AidIrresistiblePullAuto);
            Assert.True(guardIdx >= 0);
            Assert.Equal(9.2f, hazards[guardIdx].Param2, precision: 2);
            Assert.True(metas[guardIdx].KnockbackDependent);
            Assert.True(hazards[guardIdx].SignedDistance(selfSafeSouth) > 0f);
            Assert.True(hazards[guardIdx].SignedDistance(selfSafeEast) > 0f);

            var expectedOrbId = HazardSpec.InstanceId(AidExplosionAuto, orbId);
            var predOrb = Assert.Single(hazards, h => h.Kind == HazardKind.Circle && h.Id == expectedOrbId);
            Assert.Equal(8f, predOrb.Param1, precision: 2);
            Assert.InRange(Vector2.Distance(predOrb.Origin, new Vector2(94f, 111f)), 0f, 0.1f);

            // 3. After pull and explosion finish, DrawIn and orb clear while persistent wind wall stays until MapEffect clear.
            Step(module, tracker, sink, 98_800L, ref frameIdx, selfSafeSouth, baseActors, party,
                [
                    new CombatEvent(CombatEventKind.CastFinished, pullHelper1, AidIrresistiblePullAuto, 98_800L, 6, 6UL),
                    new CombatEvent(CombatEventKind.CastFinished, pullHelper2, AidIrresistiblePullAuto, 98_800L, 7, 7UL),
                    new CombatEvent(CombatEventKind.ActionEffect, orbId, AidExplosionAuto, 98_800L, 8, 8UL)
                ]);
            Assert.Empty(sink.Knockbacks.ToArray());
            var remaining = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(AidVacuumSliceAuto, remaining.Id);

            // 4. MapEffect clear removes the wind wall immediately.
            Step(module, tracker, sink, 102_000L, ref frameIdx, selfSafeSouth, baseActors, party,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x02000004u, 102_000L, 9, 9UL, AuxiliaryValue: 1u)]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Ferostorm_EmitsOpposite90DegConesAndClearsOnResolveEvent()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfPos = new Vector2(100f, 114f);
            var actors = MakeActors(tankPos, dpsPos);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // 19422 (rot = 0) -> cones at -45 deg and +135 deg (half-angle 45 deg).
            Step(module, tracker, sink, 9_200L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, GarudaEntityId, 19422u, 9_200L, 1, 1UL)]);

            var cones = sink.Hazards.ToArray();
            Assert.Equal(2, cones.Length);
            Assert.All(cones, c =>
            {
                Assert.Equal(HazardKind.Cone, c.Kind);
                Assert.Equal(40f, c.Param1, precision: 2);
                Assert.InRange(c.Param2, (MathF.PI * 0.25f) - 0.01f, (MathF.PI * 0.25f) + 0.01f);
            });
            Assert.Contains(cones, c => MathF.Abs(MechanicsMath.WrapAngleRad(c.FacingRadians - (-MathF.PI * 0.25f))) < 0.02f);
            Assert.Contains(cones, c => MathF.Abs(MechanicsMath.WrapAngleRad(c.FacingRadians - (MathF.PI * 0.75f))) < 0.02f);

            // CastFinished(19422) does NOT clear early; ActionEffect(19421) clears both.
            Step(module, tracker, sink, 14_200L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastFinished, GarudaEntityId, 19422u, 14_200L, 2, 2UL)]);
            Assert.Equal(2, sink.Hazards.Length);

            Step(module, tracker, sink, 14_640L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, 19421u, 14_640L, 3, 3UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // 19423 (rot = 0) -> cones at +45 deg and -135 deg.
            Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos, actors, party,
                [new CombatEvent(CombatEventKind.CastStarted, GarudaEntityId, 19423u, 30_000L, 4, 4UL)]);
            var cones2 = sink.Hazards.ToArray();
            Assert.Equal(2, cones2.Length);
            Assert.Contains(cones2, c => MathF.Abs(MechanicsMath.WrapAngleRad(c.FacingRadians - (MathF.PI * 0.25f))) < 0.02f);
            Assert.Contains(cones2, c => MathF.Abs(MechanicsMath.WrapAngleRad(c.FacingRadians - (-MathF.PI * 0.75f))) < 0.02f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Ferostorm_StableInstanceIds_AndPreciseResolveClearing()
    {
        using var loaded = LoadE6NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var tankPos = new Vector2(100f, 96f);
            var dpsPos = new Vector2(108f, 100f);
            var selfPos = new Vector2(100f, 114f);
            var helperConeA = 0x40000231UL;
            var actors = MakeActors(tankPos, dpsPos);
            EntitySnapshot[] actorsWithFacingHelper =
            [
                .. actors,
                MakeEntity(helperConeA, OidHelper, new Vector3(100f, 0f, 100f), facingRad: -MathF.PI * 0.25f)
            ];
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Start both Garuda (19422 -> 19421) and Raktapaksa (19427 -> 19429).
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos, actorsWithFacingHelper, party,
                [
                    new CombatEvent(CombatEventKind.CastStarted, GarudaEntityId, 19422u, 10_000L, 1, 1UL),
                    new CombatEvent(CombatEventKind.CastStarted, IfritEntityId, 19427u, 10_000L, 1, 2UL)
                ]);
            var allCones = sink.Hazards.ToArray();
            var allMeta = sink.HazardMeta.ToArray();
            Assert.Equal(4, allCones.Length);
            Assert.All(allCones, c => Assert.True(c.Id >= 0x80000000u));
            var coneBIdx = Enumerable.Range(0, allCones.Length).Single(i =>
                allMeta[i].ActionId == 19421u &&
                MathF.Abs(MechanicsMath.WrapAngleRad(allCones[i].FacingRadians - (MathF.PI * 0.75f))) < 0.02f);
            var coneBId = allCones[coneBIdx].Id;

            // Resolving helper with facing -PI/4 and actionId 19421 clears ONLY that one cone, preserving coneB and both Raktapaksa (19429) cones.
            Step(module, tracker, sink, 14_500L, ref frameIdx, selfPos, actorsWithFacingHelper, party,
                [new CombatEvent(CombatEventKind.ActionEffect, helperConeA, 19421u, 14_500L, 2, 3UL)]);
            var remaining = sink.Hazards.ToArray();
            var remainingMeta = sink.HazardMeta.ToArray();
            Assert.Equal(3, remaining.Length);
            Assert.Contains(remaining, c => c.Id == coneBId);
            Assert.Equal(2, remainingMeta.Count(m => m.ActionId == 19429u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

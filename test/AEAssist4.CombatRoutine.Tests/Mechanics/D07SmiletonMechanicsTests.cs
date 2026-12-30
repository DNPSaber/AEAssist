using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit tests verifying d07smileton (Smileton, Territory 976) pilot mechanics across all 3 bosses:
/// Boss 1 curse-alternating line beams, delayed snapshots, cleanup, ownership, and HM 218 tankbuster;
/// Boss 2 ownership registration (actions + tether 23) and Steel Beam tankbuster hint;
/// Boss 3 Electric Arc 8y/HM 62 stack, Leveling Missile HM 139 spread, Piercing Missile HM 218,
/// Violent Discharge raidwide hint, Iron Kiss short-cast hazard, and Excavation Bomb 27698 ownership.
/// </summary>
public sealed class D07SmiletonMechanicsTests
{
    private const uint TerritorySmileton = 976u;

    private const uint OidFace = 0x34CFu;
    private const uint OidLittleFace = 0x34D0u;
    private const uint OidFrameworker = 0x34D1u;
    private const uint OidBigCheese = 0x34D3u;
    private const uint OidBomb = 0x3585u;
    private const uint OidExcavationBomb = 0x38CFu;

    private const uint AidLinesOfFire = 26421u;
    private const uint AidFrownyFace = 26422u;
    private const uint AidSmileyFace = 26423u;
    private const uint AidMixedFeel = 26424u;
    private const uint AidOffMyLawnCast = 26430u;
    private const uint AidHeartOnFireIV = 26434u;
    private const uint AidOffMyLawnKnockback = 27742u;

    private const uint AidSteelBeam = 26436u;
    private const uint AidOmnidimensionalVisual = 26440u;
    private const uint AidPrintWorkersHelper = 26443u;
    private const uint AidPrintWorkersBoss = 28092u;

    private const uint AidIronKiss = 26445u;
    private const uint AidExplosivesDistribution = 26446u;
    private const uint AidPiercingMissile = 26449u;
    private const uint AidViolentDischarge = 26450u;
    private const uint AidElectricArc = 26451u;
    private const uint AidLevelingMissileCast = 26452u;
    private const uint AidLevelingMissileSpread = 26453u;
    private const uint AidDispenseExplosives = 27696u;
    private const uint AidExplosivePower = 27697u;
    private const uint AidExcavated = 27698u;
    private const uint AidMineArm = 27700u;

    private const uint SidSmileyFace = 2763u;
    private const uint SidFrownyFace = 2764u;

    private const uint IconElectricArc = 62u;
    private const uint IconOffMyLawnArrow = 96u;
    private const uint IconDownForCount = 137u;
    private const uint IconLevelingMissile = 139u;
    private const uint IconTankBuster = 218u;

    private const uint TetherPrintWorkers = 23u;
    private const uint TetherLinesOfFire = 169u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0001UL;
    private const ulong Statue1Id = 0x4000_0010UL;
    private const ulong Statue2Id = 0x4000_0011UL;
    private const ulong BombId = 0x4000_0020UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_smileton_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d07smileton", "scripts", "D07smiletonEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Smileton script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EncounterActor MakePlayer(ulong id, Vector2 posXZ, JobRole role = JobRole.MeleeDps, int slot = 0) => new()
    {
        EntityId = id,
        Category = CombatEntityCategory.PartyMember,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 0.5f,
        IsPlayer = true,
        IsLocalPlayer = id == LocalPlayerId,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 80_000u,
        MaxHp = 80_000u,
        Role = role,
        PartySlot = slot
    };

    private static EncounterActor MakeNpc(ulong id, uint dataId, Vector2 posXZ, float facingRad = 0f, bool isHostile = true) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRad = facingRad,
        HitboxRadius = 2f,
        IsHostile = isHostile,
        IsTargetable = isHostile,
        InCombat = true,
        CurrentHp = 1_000_000u,
        MaxHp = 1_000_000u
    };

    private static EncounterWorldView MakeView(
        float nowSec,
        EncounterActor player,
        EncounterActor boss,
        EncounterActor[] party,
        EncounterActor[] actors,
        EncounterStatus[] statuses,
        ArenaBoundsSpec arena,
        EncounterRunState runState) => new()
    {
        NowSec = nowSec,
        DeltaSec = 0.1f,
        TerritoryId = TerritorySmileton,
        PhaseId = "default",
        Player = player,
        PlayerSlot = player.PartySlot,
        PrimaryBoss = boss,
        HasPrimaryBoss = true,
        Party = party,
        Actors = actors,
        Statuses = statuses,
        Arena = arena,
        RunState = runState
    };

    private static EncounterModule ActivateBoss(
        MultiBossEncounterScript script,
        EncounterActor player,
        EncounterActor boss,
        EncounterRunState runState)
    {
        EncounterActor[] party = [player];
        EncounterActor[] actors = [boss];
        var syncView = MakeView(0f, player, boss, party, actors, [], ArenaBoundsSpec.Unbounded(), runState);
        var module = script.SyncActiveBoss(in syncView);
        Assert.NotNull(module);
        return module;
    }

    [Fact]
    public void Boss1_FaceCurseLines_AlternatesOppositeCurseAndUsesDelayedSnapshot()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var runState = new EncounterRunState();
            var player = MakePlayer(LocalPlayerId, new Vector2(-45f, -20f));
            var boss = MakeNpc(BossEntityId, OidFace, new Vector2(-45f, -35f));
            var module = ActivateBoss(script, player, boss, runState);

            var statueFrowny = MakeNpc(Statue1Id, OidLittleFace, new Vector2(-60f, -20f), MathF.PI * 0.5f, isHostile: false);
            var statueSmiley = MakeNpc(Statue2Id, OidLittleFace, new Vector2(-60f, -10f), MathF.PI * 0.5f, isHostile: false);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss, statueFrowny, statueSmiley];

            // Cast both 26422 (Frowny) and 26423 (Smiley) with 6.7s cast + 26424 narrow center line.
            module.DispatchCastStarted(in statueFrowny, new ActorCastInfo
            {
                ActionId = AidFrownyFace,
                LocationXZ = new Vector2(-60f, -20f),
                HasLocation = true,
                RotationRad = MathF.PI * 0.5f,
                StartSec = 10f,
                EndSec = 16.7f
            }, 10f);
            module.DispatchCastStarted(in statueSmiley, new ActorCastInfo
            {
                ActionId = AidSmileyFace,
                LocationXZ = new Vector2(-60f, -10f),
                HasLocation = true,
                RotationRad = MathF.PI * 0.5f,
                StartSec = 10f,
                EndSec = 16.7f
            }, 10f);
            module.DispatchCastStarted(in statueFrowny, new ActorCastInfo
            {
                ActionId = AidMixedFeel,
                LocationXZ = new Vector2(-60f, -15f),
                HasLocation = true,
                RotationRad = MathF.PI * 0.5f,
                StartSec = 10f,
                EndSec = 16.7f
            }, 10f);

            // With Smiley debuff active (2763), Smiley lane (26423) and Mixed (26424) are hazards,
            // while opposite Frowny lane (26422) is suppressed so player can alternate safely.
            var statusesSmiley = new[]
            {
                new EncounterStatus { TargetEntityId = LocalPlayerId, StatusId = SidSmileyFace, RemainingSec = 15f }
            };
            var view = MakeView(11f, player, boss, party, actors, statusesSmiley, module.DefaultBounds, runState);
            sink.BeginFrame(11f);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidFrownyFace));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSmileyFace));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMixedFeel));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLinesOfFire));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidOffMyLawnCast));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidOffMyLawnKnockback));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconOffMyLawnArrow));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDownForCount));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTankBuster));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherLinesOfFire));

            Assert.Equal(2, sink.Hazards.Length);
            var hasSmileyHazard = false;
            var hasMixedHazard = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var meta = sink.HazardMeta[i];
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.5f);
                if (meta.ActionId == AidSmileyFace)
                    hasSmileyHazard = true;
                else if (meta.ActionId == AidMixedFeel)
                    hasMixedHazard = true;
            }
            Assert.True(hasSmileyHazard);
            Assert.True(hasMixedHazard);

            // With Frowny debuff active (2764), Frowny lane (26422) becomes the hazard and Smiley (26423) is safe.
            var statusesFrowny = new[]
            {
                new EncounterStatus { TargetEntityId = LocalPlayerId, StatusId = SidFrownyFace, RemainingSec = 15f }
            };
            var viewFrowny = MakeView(11.5f, player, boss, party, actors, statusesFrowny, module.DefaultBounds, runState);
            sink.BeginFrame(11.5f);
            module.Update(in viewFrowny);
            module.Emit(in viewFrowny, sink);

            var hasFrownyHazard = false;
            hasSmileyHazard = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidFrownyFace)
                    hasFrownyHazard = true;
                else if (sink.HazardMeta[i].ActionId == AidSmileyFace)
                    hasSmileyHazard = true;
            }
            Assert.True(hasFrownyHazard);
            Assert.False(hasSmileyHazard);

            // Finishing casts clears active hazards completely.
            module.DispatchCastFinished(in statueFrowny, new ActorCastInfo { ActionId = AidFrownyFace }, 16.7f);
            module.DispatchCastFinished(in statueSmiley, new ActorCastInfo { ActionId = AidSmileyFace }, 16.7f);
            module.DispatchCastFinished(in statueFrowny, new ActorCastInfo { ActionId = AidMixedFeel }, 16.7f);
            var viewAfter = MakeView(16.8f, player, boss, party, actors, [], module.DefaultBounds, runState);
            sink.BeginFrame(16.8f);
            module.Update(in viewAfter);
            module.Emit(in viewAfter, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_Frameworker_RegistersOwnershipAndSteelBeamHint()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var runState = new EncounterRunState();
            var player = MakePlayer(LocalPlayerId, new Vector2(64f, -104f));
            var boss = MakeNpc(BossEntityId, OidFrameworker, new Vector2(64f, -112f));
            var module = ActivateBoss(script, player, boss, runState);

            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = AidSteelBeam,
                TargetEntityId = LocalPlayerId,
                StartSec = 20f,
                EndSec = 25f
            }, 20f);

            var view = MakeView(20.5f, player, boss, party, actors, [], module.DefaultBounds, runState);
            sink.BeginFrame(20.5f);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSteelBeam));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidOmnidimensionalVisual));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPrintWorkersBoss));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPrintWorkersHelper));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherPrintWorkers));
            Assert.True(sink.NextTankBusterInSec.HasValue);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_BigCheese_CoversStack8ySpreadIconMineAndViolentDischarge()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var runState = new EncounterRunState();
            var player = MakePlayer(LocalPlayerId, new Vector2(-22f, -40f), slot: 0);
            var ally = MakePlayer(AllyId, new Vector2(-22f, -48f), slot: 1);
            var boss = MakeNpc(BossEntityId, OidBigCheese, new Vector2(-22f, -44f));
            var module = ActivateBoss(script, player, boss, runState);

            var bomb = MakeNpc(BombId, OidBomb, new Vector2(-26f, -44f), isHostile: false);
            var mine = MakeNpc(BombId + 1UL, OidExcavationBomb, new Vector2(-18f, -44f), isHostile: false);
            EncounterActor[] party = [player, ally];
            EncounterActor[] actors = [boss, bomb, mine];

            // 1. Trigger Electric Arc (26451) on ally -> 8y stack goal + owns HM 62.
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = AidElectricArc,
                TargetEntityId = AllyId,
                StartSec = 30f,
                EndSec = 34.7f
            }, 30f);

            // 2. Trigger Violent Discharge (26450) raidwide hint.
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = AidViolentDischarge,
                StartSec = 30f,
                EndSec = 34.7f
            }, 30f);

            // 3. Trigger Leveling Missile spread icon (HM 139) on ally -> 6y spread hazard.
            module.DispatchEventIcon(in boss, IconLevelingMissile, AllyId, 30f);

            // 4. Trigger Iron Kiss short cast (26445) -> 16y circle hazard.
            module.DispatchCastStarted(in bomb, new ActorCastInfo
            {
                ActionId = AidIronKiss,
                LocationXZ = new Vector2(-26f, -44f),
                HasLocation = true,
                StartSec = 30f,
                EndSec = 31.2f
            }, 30f);

            var view = MakeView(30.2f, player, boss, party, actors, [], module.DefaultBounds, runState);
            sink.BeginFrame(30.2f);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidExplosivesDistribution));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLevelingMissileCast));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLevelingMissileSpread));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDispenseExplosives));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidExplosivePower));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidExcavated));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMineArm));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidViolentDischarge));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPiercingMissile));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconElectricArc));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconLevelingMissile));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTankBuster));

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            // StackWithCastComponent applies a 0.8x inward soak factor: 8y Lumina EffectRange -> 6.4y goal radius.
            Assert.Equal(6.4f, sink.Goal.MaxRangeYalms, 2);
            Assert.True(sink.NextRaidwideInSec.HasValue);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidViolentDischarge));

            var foundBombHazard = false;
            var foundSpreadHazard = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidIronKiss && MathF.Abs(sink.Hazards[i].Param1 - 16f) < 0.1f)
                    foundBombHazard = true;
                if (sink.Hazards[i].Kind == HazardKind.Circle && MathF.Abs(sink.Hazards[i].Param1 - 6.5f) < 0.6f)
                    foundSpreadHazard = true;
            }
            Assert.True(foundBombHazard);
            Assert.True(foundSpreadHazard);

            // Clearing Leveling Missile spread via EventCast 26453, Iron Kiss via CastFinished,
            // and Electric Arc via EventCast 26451 (StackWithCastComponent retains goal until server EventCast / +1.0s grace).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidLevelingMissileSpread, TargetEntityId = AllyId }, 35f);
            module.DispatchCastFinished(in bomb, new ActorCastInfo { ActionId = AidIronKiss }, 31.2f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidElectricArc, TargetEntityId = AllyId }, 34.7f);
            var viewCleared = MakeView(35.1f, player, boss, party, [boss], [], module.DefaultBounds, runState);
            sink.BeginFrame(35.1f);
            module.Update(in viewCleared);
            module.Emit(in viewCleared, sink);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

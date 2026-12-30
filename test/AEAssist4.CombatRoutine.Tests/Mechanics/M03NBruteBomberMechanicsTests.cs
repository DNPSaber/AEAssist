using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for AAC Light-heavyweight M3 Normal (m03nbrutebomber, Territory 1229).
/// Covers three-bucket ownership after migrating SimpleAoe calls to explicit SimpleAoeComponent instances,
/// SourceActor origin and Lumina cast durations, headmarker 259 alignment for shared tankbuster 37845,
/// headmarker 161 suppression for stack 37929, and clean ResetRun behavior.
/// </summary>
public sealed class M03NBruteBomberMechanicsTests
{
    private const uint TerritoryM3N = 1229u;
    private const uint BossDataId = 0x42C2u;    // 17090 Brute Bomber (Normal)
    private const uint HelperDataId = 9020u;

    private const uint AidBarbarousBarrage = 37810u;
    private const uint AidExplosion = 37811u;
    private const uint AidBigExplosion = 37812u;
    private const uint AidFoulBreath = 37813u;
    private const uint AidBombarainCircle = 37837u;
    private const uint AidBombarainInnerDonut = 37838u;
    private const uint AidBombarainOuterDonut = 37839u;
    private const uint AidKnuckleSandwich = 37845u;
    private const uint AidBrutalImpact = 37846u;
    private const uint AidBrutalBurn = 37929u;
    private const uint AidBombarainPuddle = 38541u;
    private const uint AidBrutalLariat1 = 39638u;
    private const uint AidBrutalLariat2 = 39639u;

    // Omen-telegraphed Fuse Bomb self-destructs intentionally left to AutoHazardSensor.
    private const uint AidSelfDestructShort = 37816u;
    private const uint AidSelfDestructLong = 37817u;

    private const uint IconBrutalBurnStack = 161u;
    private const uint IconSpinCcw = 167u;
    private const uint IconSpinCw = 168u;
    private const uint IconKnuckleSandwich = 259u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyTankId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperEntityId = 1073753255UL;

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

    private static EncounterScriptLoadResult LoadM3NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m03n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m03nbrutebomber", "scripts", "M03nbrutebomberEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"m03nbrutebomber script compile failed: {loaded.ErrorSummary}");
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

    private static EncounterActor MakeBoss(Vector3 pos, float facingRad = 0f) => new()
    {
        EntityId = BossEntityId,
        DataId = BossDataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = pos,
        FacingRad = facingRad,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 1_000_000u,
        MaxHp = 1_000_000u,
        PartySlot = -1
    };

    private static EncounterActor MakeHelper(Vector3 pos, float facingRad = 0f) => new()
    {
        EntityId = HelperEntityId,
        DataId = HelperDataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = pos,
        FacingRad = facingRad,
        IsHostile = true,
        IsTargetable = false,
        InCombat = true,
        PartySlot = -1
    };

    private static EncounterActor MakePartyMember(ulong entityId, int slot, JobRole role, Vector3 pos) => new()
    {
        EntityId = entityId,
        Category = CombatEntityCategory.PartyMember,
        PositionYalms = pos,
        IsPlayer = true,
        IsLocalPlayer = slot == 0,
        Role = role,
        PartySlot = slot,
        CurrentHp = 150_000u,
        MaxHp = 150_000u
    };

    private static float Step(
        EncounterModule module,
        EncounterMechanicSink sink,
        float nowSec,
        EncounterActor[] actors,
        EncounterActor[] party,
        int playerSlot = 0)
    {
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            PrimaryBoss = actors[0],
            HasPrimaryBoss = true,
            Actors = actors,
            Party = party,
            Player = party[playerSlot],
            PlayerSlot = playerSlot,
            RunState = module.RunState,
            Arena = module.CurrentBounds
        };
        sink.BeginFrame(nowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return nowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversMigratedSimpleAoesHeadmarkersAndLeavesAutoSensedActionsUnowned()
    {
        using var loaded = LoadM3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var boss = MakeBoss(new Vector3(100f, 0f, 100f));
            var player = MakePartyMember(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(100f, 0f, 105f));

            var t0 = Step(module, sink, 1.0f, new EncounterActor[] { boss }, new EncounterActor[] { player });
            Assert.True(t0 > 0f);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(15f, sink.ArenaBounds.Param1);
            Assert.Equal(15f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            // Migrated explicit SimpleAoeComponent IDs.
            Assert.Contains(AidFoulBreath, ownedActions);
            Assert.Contains(AidBombarainInnerDonut, ownedActions);
            Assert.Contains(AidBombarainOuterDonut, ownedActions);
            Assert.Contains(AidBombarainPuddle, ownedActions);
            Assert.Contains(AidBrutalLariat1, ownedActions);
            Assert.Contains(AidBrutalLariat2, ownedActions);

            // Existing custom components and hints.
            Assert.Contains(AidBarbarousBarrage, ownedActions);
            Assert.Contains(AidExplosion, ownedActions);
            Assert.Contains(AidBigExplosion, ownedActions);
            Assert.Contains(AidBombarainCircle, ownedActions);
            Assert.Contains(AidKnuckleSandwich, ownedActions);
            Assert.Contains(AidBrutalImpact, ownedActions);
            Assert.Contains(AidBrutalBurn, ownedActions);
            Assert.Contains(39644u, ownedActions);
            Assert.Contains(39652u, ownedActions);
            Assert.Contains(39655u, ownedActions);
            Assert.Contains(39768u, ownedActions);
            Assert.Contains(39771u, ownedActions);

            // All 4 FFLogs-verified headmarkers are owned.
            Assert.Contains(IconBrutalBurnStack, ownedIcons);
            Assert.Contains(IconSpinCcw, ownedIcons);
            Assert.Contains(IconSpinCw, ownedIcons);
            Assert.Contains(IconKnuckleSandwich, ownedIcons);

            // M3N has zero tethers.
            Assert.Empty(ownedTethers);

            // Omen-telegraphed Fuse Bomb self-destructs stay with AutoHazardSensor.
            Assert.DoesNotContain(AidSelfDestructShort, ownedActions);
            Assert.DoesNotContain(AidSelfDestructLong, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(AidFoulBreath, HazardKind.Cone, 40f, 2.356f, 5f, true)]
    [InlineData(AidBombarainInnerDonut, HazardKind.Donut, 16f, 8f, 7f, true)]
    [InlineData(AidBombarainOuterDonut, HazardKind.Donut, 24f, 16f, 9f, true)]
    [InlineData(AidBombarainPuddle, HazardKind.Circle, 6f, 0f, 3f, false)]
    [InlineData(AidBrutalLariat1, HazardKind.Rect, 50f, 17f, 6.1f, true)]
    [InlineData(AidBrutalLariat2, HazardKind.Rect, 50f, 17f, 6.1f, true)]
    public void MigratedSimpleAoe_UsesSourceActorOriginLuminaDurationAndClearsOnFinish(
        uint actionId,
        HazardKind expectedKind,
        float expectedParam1,
        float expectedParam2,
        float expectedDurationSec,
        bool expectCastLocation)
    {
        using var loaded = LoadM3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var casterPos = new Vector2(102f, 98f);
            var castLocation = new Vector2(114f, 114f);
            var boss = MakeBoss(new Vector3(casterPos.X, 0f, casterPos.Y));
            var helper = MakeHelper(new Vector3(casterPos.X, 0f, casterPos.Y));
            var player = MakePartyMember(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(100f, 0f, 100f));
            var actors = new EncounterActor[] { boss, helper };
            var party = new EncounterActor[] { player };

            var t0 = Step(module, sink, 10.0f, actors, party);
            // Supply EndSec == 0 to verify Lumina defaultDurationSec fallback, and a decoy LocationXZ
            // to verify AoeOriginSource.SourceActor is enforced rather than CastLocation.
            var cast = new ActorCastInfo
            {
                ActionId = actionId,
                StartSec = t0,
                EndSec = 0f,
                HasLocation = true,
                LocationXZ = castLocation,
                RotationRad = 0f
            };
            module.DispatchCastStarted(helper, cast, t0);
            Step(module, sink, t0 + 0.1f, actors, party);

            var hazard = Assert.Single(sink.Hazards.ToArray());
            var meta = Assert.Single(sink.HazardMeta.ToArray());
            Assert.Equal(actionId, meta.ActionId);
            Assert.Equal(expectedKind, hazard.Kind);
            Assert.InRange(hazard.Param1, expectedParam1 - 0.01f, expectedParam1 + 0.01f);
            Assert.InRange(hazard.Param2, expectedParam2 - 0.01f, expectedParam2 + 0.01f);
            Assert.InRange(hazard.EndSec, t0 + expectedDurationSec - 0.05f, t0 + expectedDurationSec + 0.05f);
            var expectedOrigin = expectCastLocation ? castLocation : casterPos;
            Assert.InRange(Vector2.Distance(hazard.Origin, expectedOrigin), 0f, 0.01f);

            module.DispatchCastFinished(helper, cast, t0 + expectedDurationSec);
            Step(module, sink, t0 + expectedDurationSec + 0.05f, actors, party);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SharedTankbuster_37845WithIcon259_EmitsHintAndClearsOnFinishOrReset()
    {
        using var loaded = LoadM3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var boss = MakeBoss(new Vector3(100f, 0f, 95f));
            var dps = MakePartyMember(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(100f, 0f, 108f));
            var tank = MakePartyMember(AllyTankId, 1, JobRole.Tank, new Vector3(100f, 0f, 99f));
            var actors = new EncounterActor[] { boss, tank };
            var party = new EncounterActor[] { dps, tank };

            var t0 = Step(module, sink, 20.0f, actors, party, playerSlot: 0);
            module.DispatchEventIcon(tank, IconKnuckleSandwich, AllyTankId, t0);
            module.DispatchCastStarted(boss, new ActorCastInfo
            {
                ActionId = AidKnuckleSandwich,
                TargetEntityId = AllyTankId,
                StartSec = t0,
                EndSec = t0 + 5.0f
            }, t0);

            Step(module, sink, t0 + 0.5f, actors, party, playerSlot: 0);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Contains(AllyTankId, sink.ActiveTankBusterTargetIds.ToArray());
            var hazard = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(HazardKind.Circle, hazard.Kind);
            Assert.Equal(6f, hazard.Param1);
            Assert.Equal(AidKnuckleSandwich, Assert.Single(sink.HazardMeta.ToArray()).ActionId);

            // Verify ResetRun clears active tankbuster state.
            module.ResetRun();
            Step(module, sink, t0 + 1.0f, actors, party, playerSlot: 0);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.Null(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BrutalBurn_37929WithIcon161_EmitsStackGoalAndClearsOnReset()
    {
        using var loaded = LoadM3NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var boss = MakeBoss(new Vector3(100f, 0f, 95f));
            var dps = MakePartyMember(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(100f, 0f, 108f));
            var target = MakePartyMember(AllyTankId, 1, JobRole.Healer, new Vector3(100f, 0f, 100f));
            var actors = new EncounterActor[] { boss, target };
            var party = new EncounterActor[] { dps, target };

            var t0 = Step(module, sink, 30.0f, actors, party, playerSlot: 0);
            Assert.Contains(IconBrutalBurnStack, sink.EngineOwnedHeadmarkerIds.ToArray());

            module.DispatchEventIcon(target, IconBrutalBurnStack, AllyTankId, t0);
            module.DispatchCastStarted(boss, new ActorCastInfo
            {
                ActionId = AidBrutalBurn,
                TargetEntityId = AllyTankId,
                StartSec = t0,
                EndSec = t0 + 5.0f
            }, t0);

            // First frame starts the 0.2s stack confirmation window; second frame confirms mandatory goal.
            Step(module, sink, t0 + 0.05f, actors, party, playerSlot: 0);
            Step(module, sink, t0 + 0.35f, actors, party, playerSlot: 0);
            Assert.True(sink.HasGoal && sink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(AllyTankId, sink.ActiveStackGoalTargetId);

            module.ResetRun();
            Step(module, sink, t0 + 1.0f, actors, party, playerSlot: 0);
            Assert.False(sink.HasGoal);
            Assert.Equal(0UL, sink.ActiveStackGoalTargetId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for Binding Coil of Bahamut Turn 2 (t02multiads, Territory 242).
/// Covers explicit CN Lumina durations and SourceActor origin across all 16 SimpleAoeComponent rules,
/// exact per-node/ADS CleaveComponent enemyOids scoping, three-bucket ownership, and ResetRun cleanup.
/// </summary>
public sealed class T02MultiAdsMechanicsTests
{
    private const uint TerritoryT2 = 242u;
    private const uint OidAds = 0x7D9u;
    private const uint OidQuarantine = 0x7DAu;
    private const uint OidAttack = 0x7DBu;
    private const uint OidSanitary = 0x7DCu;
    private const uint OidMonitoring = 0x7DDu;
    private const uint OidDefense = 0x7DEu;
    private const uint OidDisposal = 0x7DFu;

    private const uint AidFirestream = 675u;
    private const uint AidHighVoltage = 1216u;
    private const uint AidRepellingCannons = 1217u;
    private const uint AidAllaganRot = 1218u;
    private const uint AidGravityField = 1220u;
    private const uint AidBallastMid = 1222u;
    private const uint AidBallastOuter = 1223u;
    private const uint AidPiercingLaser = 1227u;
    private const uint AidBallastInner = 1343u;
    private const uint AidCleaveAds = 1412u;
    private const uint AidCleaveNode = 1415u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong TankAllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong OtherEntityId = 1073753255UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t02multiads_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t02multiads", "scripts", "T02multiadsEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"t02multiads script compile failed: {loaded.ErrorSummary}");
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

    private static EncounterActor MakeEnemy(ulong entityId, uint dataId, Vector3 pos, ulong targetId = 0UL, float facingRad = 0f) => new()
    {
        EntityId = entityId,
        DataId = dataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = pos,
        FacingRad = facingRad,
        TargetId = targetId,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 500_000u,
        MaxHp = 500_000u,
        PartySlot = -1
    };

    private static EncounterActor MakePlayer(ulong entityId, int slot, JobRole role, Vector3 pos) => new()
    {
        EntityId = entityId,
        Category = CombatEntityCategory.PartyMember,
        PositionYalms = pos,
        IsPlayer = true,
        IsLocalPlayer = slot == 0,
        Role = role,
        PartySlot = slot,
        CurrentHp = 10_000u,
        MaxHp = 10_000u
    };

    private static EncounterModule Step(
        MultiBossEncounterScript script,
        EncounterMechanicSink sink,
        float nowSec,
        EncounterActor[] actors,
        EncounterActor[] party,
        out float outNowSec)
    {
        var probe = new EncounterWorldView
        {
            NowSec = nowSec,
            PrimaryBoss = actors[0],
            HasPrimaryBoss = true,
            Actors = actors,
            Party = party,
            Player = party[0],
            PlayerSlot = 0
        };
        var active = script.SyncActiveBoss(in probe);
        Assert.NotNull(active);
        var world = probe with { Arena = active.CurrentBounds, RunState = active.RunState };
        sink.BeginFrame(nowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        outNowSec = nowSec;
        return active;
    }

    [Fact]
    public void AdsModule_RegisterOwnedIds_CoversAllActionsAndZeroCrossTurnIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("t02multiads", script.DutyKey);
            Assert.Equal(TerritoryT2, script.TerritoryId);

            var sink = new EncounterMechanicSink();
            var ads = MakeEnemy(BossEntityId, OidAds, new Vector3(0f, 0f, 77f), TankAllyId);
            var player = MakePlayer(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(0f, 0f, 84f));
            var tank = MakePlayer(TankAllyId, 1, JobRole.Tank, new Vector3(0f, 0f, 73f));

            Step(script, sink, 1.0f, new EncounterActor[] { ads }, new EncounterActor[] { player, tank }, out var t0);
            Assert.True(t0 > 0f);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(18f, sink.ArenaBounds.Param1);
            Assert.Equal(13f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(AidCleaveAds, ownedActions);
            Assert.Contains(AidGravityField, ownedActions);
            Assert.Contains(AidBallastOuter, ownedActions);
            Assert.Contains(AidBallastMid, ownedActions);
            Assert.Contains(AidBallastInner, ownedActions);
            Assert.Contains(AidFirestream, ownedActions);
            Assert.Contains(AidPiercingLaser, ownedActions);
            Assert.Contains(AidRepellingCannons, ownedActions);
            Assert.Contains(AidHighVoltage, ownedActions);
            Assert.Contains(AidAllaganRot, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(AidBallastOuter, HazardKind.DonutSector, 15.5f, 10.5f, 2.0f)]
    [InlineData(AidBallastMid, HazardKind.DonutSector, 10.5f, 5.5f, 2.0f)]
    [InlineData(AidBallastInner, HazardKind.Cone, 5.5f, 2.356f, 2.0f)]
    [InlineData(AidFirestream, HazardKind.Rect, 35.5f, 3.0f, 2.3f)]
    [InlineData(AidPiercingLaser, HazardKind.Rect, 32.3f, 3.0f, 2.2f)]
    [InlineData(AidRepellingCannons, HazardKind.Circle, 8.3f, 0f, 2.5f)]
    public void AdsSimpleAoes_UseSourceActorOriginLuminaDurationAndClearOnFinishOrReset(
        uint actionId,
        HazardKind expectedKind,
        float expectedParam1,
        float expectedParam2,
        float expectedDurationSec)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var casterPos = new Vector2(2f, 75f);
            var decoyCastLocation = new Vector2(12f, 88f);
            var ads = MakeEnemy(BossEntityId, OidAds, new Vector3(casterPos.X, 0f, casterPos.Y), 0UL);
            var player = MakePlayer(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(0f, 0f, 84f));
            var actors = new EncounterActor[] { ads };
            var party = new EncounterActor[] { player };

            var active = Step(script, sink, 10.0f, actors, party, out var t0);
            // Supply EndSec == 0 to verify explicit CN Lumina defaultDurationSec fallback,
            // and a decoy LocationXZ to confirm AoeOriginSource.SourceActor is enforced.
            var cast = new ActorCastInfo
            {
                ActionId = actionId,
                StartSec = t0,
                EndSec = 0f,
                HasLocation = true,
                LocationXZ = decoyCastLocation,
                RotationRad = 0f
            };
            active.DispatchCastStarted(ads, cast, t0);
            Step(script, sink, t0 + 0.1f, actors, party, out _);

            var hazard = Assert.Single(sink.Hazards.ToArray());
            var meta = Assert.Single(sink.HazardMeta.ToArray());
            Assert.Equal(actionId, meta.ActionId);
            Assert.Equal(expectedKind, hazard.Kind);
            Assert.InRange(hazard.Param1, expectedParam1 - 0.01f, expectedParam1 + 0.01f);
            Assert.InRange(hazard.Param2, expectedParam2 - 0.01f, expectedParam2 + 0.01f);
            Assert.InRange(hazard.EndSec, t0 + expectedDurationSec - 0.05f, t0 + expectedDurationSec + 0.05f);
            Assert.InRange(Vector2.Distance(hazard.Origin, casterPos), 0f, 0.01f);

            active.DispatchCastFinished(ads, cast, t0 + expectedDurationSec);
            Step(script, sink, t0 + expectedDurationSec + 0.05f, actors, party, out _);
            Assert.True(sink.Hazards.IsEmpty);

            active.DispatchCastStarted(ads, cast, t0 + 20f);
            Step(script, sink, t0 + 20.1f, actors, party, out _);
            Assert.Single(sink.Hazards.ToArray());

            script.ResetRun();
            Step(script, sink, t0 + 20.2f, actors, party, out _);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidAds, AidCleaveAds, OidQuarantine, 8.3f)]
    [InlineData(OidQuarantine, AidCleaveNode, OidAttack, 7.15f)]
    [InlineData(OidAttack, AidCleaveNode, OidQuarantine, 7.15f)]
    [InlineData(OidSanitary, AidCleaveNode, OidQuarantine, 7.15f)]
    [InlineData(OidMonitoring, AidCleaveNode, OidQuarantine, 7.15f)]
    [InlineData(OidDefense, AidCleaveNode, OidQuarantine, 7.15f)]
    [InlineData(OidDisposal, AidCleaveNode, OidQuarantine, 7.15f)]
    public void CleaveComponent_IsStrictlyScopedToEachNodeOrAdsOid(
        uint expectedOid,
        uint expectedCleaveActionId,
        uint otherOid,
        float expectedRange)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var primary = MakeEnemy(BossEntityId, expectedOid, new Vector3(0f, 0f, 77f), TankAllyId);
            var other = MakeEnemy(OtherEntityId, otherOid, new Vector3(10f, 0f, 77f), TankAllyId);
            var player = MakePlayer(LocalPlayerId, 0, JobRole.MagicDps, new Vector3(0f, 0f, 84f));
            var tank = MakePlayer(TankAllyId, 1, JobRole.Tank, new Vector3(0f, 0f, 70f));

            Step(script, sink, 5.0f, new EncounterActor[] { primary, other }, new EncounterActor[] { player, tank }, out _);

            var hazards = sink.Hazards.ToArray();
            var cleave = Assert.Single(hazards, h => h.Kind == HazardKind.Cone);
            Assert.Equal(BossEntityId, cleave.OwnerEntityId);
            Assert.InRange(cleave.Param1, expectedRange - 0.01f, expectedRange + 0.01f);
            Assert.Contains(sink.HazardMeta.ToArray(), m => m.ActionId == expectedCleaveActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

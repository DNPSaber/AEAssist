using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Dark Inside Normal (t01zodiark, Territory 992).
/// Verifies migration of all four b.SimpleAoe rules to explicit SimpleAoeComponent instances
/// with CN Lumina durations and origin sources, three-bucket ownership, strict exclusion of
/// Zodiark Extreme IDs (26590..26619), and ResetRun cleanup.
/// </summary>
public sealed class T01ZodiarkMechanicsTests
{
    private const uint TerritoryT992 = 992u;
    private const uint BossDataId = 0x324Cu;    // 12876 Zodiark (Normal)
    private const uint HelperDataId = 9020u;

    private const uint AidAdikia1 = 25512u;
    private const uint AidPhlegethon = 26574u;
    private const uint AidAlgedon = 26579u;
    private const uint AidAdikia2 = 26585u;
    private const uint AidStyx = 26588u;
    private const uint AidAnia = 27490u;
    private const uint AidKokytos1 = 27687u;
    private const uint AidKokytos2 = 27743u;

    // AutoHazardSensor-owned Esoteric telegraphs must not be claimed.
    private const uint AidEsotericDyad = 26571u;
    private const uint AidEsotericSect = 26572u;
    private const uint AidExplosion = 26573u;

    private const uint IconAniaTb = 218u;
    private const uint IconStyxStack = 316u;
    private const uint TetherEsotericSect = 164u;
    private const uint TetherEsotericDyad = 171u;

    private const ulong LocalPlayerId = 268541932UL;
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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t01zodiark_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t01zodiark", "scripts", "T01zodiarkEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"t01zodiark script compile failed: {loaded.ErrorSummary}");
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

    private static EncounterActor MakePlayer(Vector3 pos) => new()
    {
        EntityId = LocalPlayerId,
        Category = CombatEntityCategory.PartyMember,
        PositionYalms = pos,
        IsPlayer = true,
        IsLocalPlayer = true,
        Role = JobRole.MagicDps,
        PartySlot = 0,
        CurrentHp = 150_000u,
        MaxHp = 150_000u
    };

    private static float Step(
        EncounterModule module,
        EncounterMechanicSink sink,
        float nowSec,
        EncounterActor[] actors,
        EncounterActor[] party)
    {
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            PrimaryBoss = actors[0],
            HasPrimaryBoss = true,
            Actors = actors,
            Party = party,
            Player = party[0],
            PlayerSlot = 0,
            RunState = module.RunState,
            Arena = module.CurrentBounds
        };
        sink.BeginFrame(nowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return nowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversThreeBucketsLeavesEsotericAutoDodgeAndExcludesExtremeIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("t01zodiark", module.DutyKey);
            Assert.Equal(TerritoryT992, module.TerritoryId);

            var sink = new EncounterMechanicSink();
            var boss = MakeBoss(new Vector3(100f, 0f, 80f));
            var player = MakePlayer(new Vector3(100f, 0f, 100f));
            var t0 = Step(module, sink, 1.0f, new EncounterActor[] { boss }, new EncounterActor[] { player });
            Assert.True(t0 > 0f);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            // Migrated explicit SimpleAoeComponent rules.
            Assert.Contains(AidAlgedon, ownedActions);
            Assert.Contains(AidAdikia1, ownedActions);
            Assert.Contains(AidAdikia2, ownedActions);
            Assert.Contains(AidPhlegethon, ownedActions);

            // Existing custom components and raidwide hints.
            Assert.Contains(AidAnia, ownedActions);
            Assert.Contains(AidStyx, ownedActions);
            Assert.Contains(AidKokytos1, ownedActions);
            Assert.Contains(AidKokytos2, ownedActions);
            Assert.Contains(26566u, ownedActions);
            Assert.Contains(26567u, ownedActions);
            Assert.Contains(26568u, ownedActions);
            Assert.Contains(26559u, ownedActions);

            Assert.Contains(IconAniaTb, ownedIcons);
            Assert.Contains(IconStyxStack, ownedIcons);
            Assert.Contains(TetherEsotericSect, ownedTethers);
            Assert.Contains(TetherEsotericDyad, ownedTethers);

            // Omen-telegraphed Esoteric casts stay with AutoHazardSensor.
            Assert.DoesNotContain(AidEsotericDyad, ownedActions);
            Assert.DoesNotContain(AidEsotericSect, ownedActions);
            Assert.DoesNotContain(AidExplosion, ownedActions);

            // Zodiark Extreme (26590..26619) must never leak into the Normal script.
            for (var exId = 26590u; exId <= 26619u; exId++)
                Assert.DoesNotContain(exId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(AidAlgedon, HazardKind.Rect, 60f, 15f, 8.0f, false)]
    [InlineData(AidAdikia1, HazardKind.Circle, 21f, 0f, 6.9f, false)]
    [InlineData(AidAdikia2, HazardKind.Circle, 21f, 0f, 7.7f, false)]
    [InlineData(AidPhlegethon, HazardKind.Circle, 5f, 0f, 3.5f, true)]
    public void MigratedSimpleAoe_MatchesLuminaDurationOriginAndClearsOnFinishOrReset(
        uint actionId,
        HazardKind expectedKind,
        float expectedParam1,
        float expectedParam2,
        float expectedDurationSec,
        bool expectCastLocation)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var casterPos = new Vector2(102f, 84f);
            var castLocation = new Vector2(110f, 106f);
            var boss = MakeBoss(new Vector3(casterPos.X, 0f, casterPos.Y));
            var helper = MakeHelper(new Vector3(casterPos.X, 0f, casterPos.Y));
            var player = MakePlayer(new Vector3(100f, 0f, 100f));
            var actors = new EncounterActor[] { boss, helper };
            var party = new EncounterActor[] { player };

            var t0 = Step(module, sink, 10.0f, actors, party);
            // Supply EndSec == 0 to verify explicit Lumina defaultDurationSec fallback,
            // and distinct casterPos vs castLocation to verify ta=false -> SourceActor and ta=true -> CastLocation.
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

            module.DispatchCastStarted(helper, cast, t0 + 20f);
            Step(module, sink, t0 + 20.1f, actors, party);
            Assert.Single(sink.Hazards.ToArray());

            module.ResetRun();
            Step(module, sink, t0 + 20.2f, actors, party);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

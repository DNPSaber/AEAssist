using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for t_x6fe_1295 (The Final Day / Necron Normal, Territory 1295).
/// Verifies explicit Lumina durations and origin sources for the three SimpleAoeComponent rules
/// (44535 SourceActor 5s, 44536 CastLocation 3s, 44540 CastLocation 3s), three-bucket ownership,
/// strict exclusion of Extreme IDs (44550..44594), and ResetRun cleanup.
/// </summary>
public sealed class TX6fe1295MechanicsTests
{
    private const uint TerritoryT1295 = 1295u;
    private const uint BossDataId = 18544u;
    private const uint HelperDataId = 9020u;

    private const uint AidGrandCrossProximity = 44535u;
    private const uint AidGrandCrossPuddle = 44536u;
    private const uint AidFearOfDeathPuddle = 44540u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1295_mech_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_x6fe_1295", "scripts", "TX6fe1295EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"t_x6fe_1295 script compile failed: {loaded.ErrorSummary}");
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
    public void RegisterOwnedIds_CoversThreeBucketsAndExcludesExtremeIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var script = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t_x6fe_1295", script.DutyKey);
            Assert.Equal(TerritoryT1295, script.TerritoryId);

            var sink = new EncounterMechanicSink();
            var boss = MakeBoss(new Vector3(100f, 0f, 88f));
            var player = MakePlayer(new Vector3(100f, 0f, 100f));
            var t0 = Step(module, sink, 1.0f, new EncounterActor[] { boss }, new EncounterActor[] { player });
            Assert.True(t0 > 0f);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(18f, sink.ArenaBounds.Param1);
            Assert.Equal(15f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            // Normal SimpleAoeComponent and Raidwide/custom rules.
            Assert.Contains(AidGrandCrossProximity, ownedActions);
            Assert.Contains(AidGrandCrossPuddle, ownedActions);
            Assert.Contains(AidFearOfDeathPuddle, ownedActions);
            Assert.Contains(44521u, ownedActions);
            Assert.Contains(44533u, ownedActions);
            Assert.Contains(44538u, ownedActions);
            Assert.Contains(44539u, ownedActions);
            Assert.Contains(44541u, ownedActions);
            Assert.Contains(44542u, ownedActions);
            Assert.Contains(44545u, ownedActions);
            Assert.Contains(44546u, ownedActions);
            Assert.Contains(44547u, ownedActions);
            Assert.Contains(44548u, ownedActions);
            Assert.Contains(44549u, ownedActions);
            Assert.Contains(44817u, ownedActions);
            Assert.Contains(45166u, ownedActions);
            Assert.Contains(45181u, ownedActions);
            Assert.Contains(45182u, ownedActions);

            // Headmarkers and tether owned by custom components.
            Assert.Contains(604u, ownedIcons);
            Assert.Contains(605u, ownedIcons);
            Assert.Contains(615u, ownedIcons);
            Assert.Contains(621u, ownedIcons);
            Assert.Contains(622u, ownedIcons);
            Assert.Contains(102u, ownedTethers);

            // Extreme trial (44550..44594) must never leak into the Normal script.
            for (var exId = 44550u; exId <= 44594u; exId++)
                Assert.DoesNotContain(exId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(AidGrandCrossProximity, HazardKind.Rect, 100f, 5f, 5f, false)]
    [InlineData(AidGrandCrossPuddle, HazardKind.Circle, 3f, 0f, 3f, true)]
    [InlineData(AidFearOfDeathPuddle, HazardKind.Circle, 3f, 0f, 3f, true)]
    public void SimpleAoeRules_MatchLuminaDurationOriginAndClearOnFinishOrReset(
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
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var casterPos = new Vector2(101f, 89f);
            var castLocation = new Vector2(108f, 104f);
            var boss = MakeBoss(new Vector3(casterPos.X, 0f, casterPos.Y));
            var helper = MakeHelper(new Vector3(casterPos.X, 0f, casterPos.Y));
            var player = MakePlayer(new Vector3(100f, 0f, 100f));
            var actors = new EncounterActor[] { boss, helper };
            var party = new EncounterActor[] { player };

            var t0 = Step(module, sink, 10.0f, actors, party);
            // Supply EndSec == 0 to verify the explicit Lumina defaultDurationSec fallback,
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

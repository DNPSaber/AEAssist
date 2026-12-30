using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for Matoya's Relict (d12matoyas_relict, Territory 933).
/// Covers SyncActiveBoss switching across all three bosses, arena bounds alignment with flow.json,
/// ownership of all 5 verified FFLogs headmarkers (139/169/198/218/230) and tethers (7/8),
/// explicit CN Lumina durations and origin sources across all 8 SimpleAoeComponent rules,
/// and ResetRun cleanup.
/// </summary>
public sealed class D12MatoyasRelictMechanicsTests
{
    private const uint TerritoryId = 933u;
    private const uint OidMudman = 0x300Cu;       // Boss 1
    private const uint OidNixie = 0x307Fu;        // Boss 2
    private const uint OidMotherPorxie = 0x300Bu; // Boss 3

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d12matoya_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d12matoyas_relict", "scripts", "D12matoyasRelictEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"d12matoyas_relict script compile failed: {loaded.ErrorSummary}");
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

    private static EncounterActor MakeEnemy(ulong entityId, uint dataId, Vector3 pos, bool targetable = true) => new()
    {
        EntityId = entityId,
        DataId = dataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = pos,
        IsHostile = true,
        IsTargetable = targetable,
        InCombat = true,
        CurrentHp = 1_000_000u,
        MaxHp = 1_000_000u,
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
    public void AllThreeBosses_MatchFlowArenasAndOwnVerifiedHeadmarkersAndTethers()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d12matoyas_relict", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var sink = new EncounterMechanicSink();

            // Boss 1: Mudman
            Step(script, sink, 1.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidMudman, new Vector3(-180f, -220f, -140f)) },
                new EncounterActor[] { MakePlayer(new Vector3(-180f, -220f, -135f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            var b1Actions = sink.EngineOwnedActionIds.ToArray();
            var b1Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var b1Tethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(21633u, b1Actions);
            Assert.Contains(21652u, b1Actions);
            Assert.Contains(21650u, b1Actions);
            Assert.Contains(21631u, b1Actions);
            Assert.Contains(218u, b1Icons);
            Assert.Contains(7u, b1Tethers);

            // Boss 2: Nixie
            Step(script, sink, 2.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidNixie, new Vector3(0f, 150f, -150f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, 150f, -145f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);
            var b2Actions = sink.EngineOwnedActionIds.ToArray();
            var b2Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var b2Tethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(22928u, b2Actions);
            Assert.Contains(22931u, b2Actions);
            Assert.Contains(230u, b2Icons);
            Assert.Contains(139u, b2Icons);
            Assert.Contains(8u, b2Tethers);

            // Boss 3: Mother Porxie
            Step(script, sink, 3.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidMotherPorxie, new Vector3(0f, 0f, 0f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, 0f, 5f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);
            var b3Actions = sink.EngineOwnedActionIds.ToArray();
            var b3Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(22822u, b3Actions);
            Assert.Contains(22807u, b3Actions);
            Assert.Contains(22808u, b3Actions);
            Assert.Contains(22806u, b3Actions);
            Assert.Contains(22814u, b3Actions);
            Assert.Contains(22815u, b3Actions);
            Assert.Contains(20045u, b3Actions);
            Assert.Contains(22801u, b3Actions);
            Assert.Contains(22802u, b3Actions);
            Assert.Contains(169u, b3Icons);
            Assert.Contains(198u, b3Icons);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidMudman, 21633u, HazardKind.Circle, 6f, 0f, 4.0f, true, -180f, -140f)]
    [InlineData(OidMotherPorxie, 22822u, HazardKind.Rect, 40f, 3f, 3.0f, true, 0f, 0f)]
    [InlineData(OidMotherPorxie, 22807u, HazardKind.Rect, 50f, 2.5f, 3.0f, false, 0f, 0f)]
    [InlineData(OidMotherPorxie, 22808u, HazardKind.Circle, 5f, 0f, 3.0f, true, 0f, 0f)]
    [InlineData(OidMotherPorxie, 22806u, HazardKind.Circle, 30f, 0f, 7.0f, true, 0f, 0f)]
    [InlineData(OidMotherPorxie, 22814u, HazardKind.Donut, 40f, 5f, 10.5f, false, 0f, 0f)]
    [InlineData(OidMotherPorxie, 22815u, HazardKind.Donut, 40f, 5f, 16.0f, false, 0f, 0f)]
    [InlineData(OidMotherPorxie, 20045u, HazardKind.Donut, 40f, 5f, 8.0f, false, 0f, 0f)]
    public void AllEightSimpleAoeRules_MatchLuminaDurationOriginAndClearOnFinishOrReset(
        uint bossOid,
        uint actionId,
        HazardKind expectedKind,
        float expectedParam1,
        float expectedParam2,
        float expectedDurationSec,
        bool expectCastLocation,
        float arenaX,
        float arenaZ)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var casterPos = new Vector2(arenaX + 2f, arenaZ - 2f);
            var castLocation = new Vector2(arenaX + 10f, arenaZ + 10f);
            var boss = MakeEnemy(BossEntityId, bossOid, new Vector3(arenaX, 0f, arenaZ));
            var helper = MakeEnemy(HelperEntityId, 9020u, new Vector3(casterPos.X, 0f, casterPos.Y), targetable: false);
            var player = MakePlayer(new Vector3(arenaX, 0f, arenaZ + 5f));
            var actors = new EncounterActor[] { boss, helper };
            var party = new EncounterActor[] { player };

            var active = Step(script, sink, 10.0f, actors, party, out var t0);
            // Supply EndSec == 0 to verify explicit CN Lumina defaultDurationSec fallback,
            // and distinct casterPos vs castLocation to verify SourceActor vs CastLocation.
            var cast = new ActorCastInfo
            {
                ActionId = actionId,
                StartSec = t0,
                EndSec = 0f,
                HasLocation = true,
                LocationXZ = castLocation,
                RotationRad = 0f
            };
            active.DispatchCastStarted(helper, cast, t0);
            Step(script, sink, t0 + 0.1f, actors, party, out _);

            var hazard = Assert.Single(sink.Hazards.ToArray());
            var meta = Assert.Single(sink.HazardMeta.ToArray());
            Assert.Equal(actionId, meta.ActionId);
            Assert.Equal(expectedKind, hazard.Kind);
            Assert.InRange(hazard.Param1, expectedParam1 - 0.01f, expectedParam1 + 0.01f);
            Assert.InRange(hazard.Param2, expectedParam2 - 0.01f, expectedParam2 + 0.01f);
            Assert.InRange(hazard.EndSec, t0 + expectedDurationSec - 0.05f, t0 + expectedDurationSec + 0.05f);

            var expectedOrigin = expectCastLocation ? castLocation : casterPos;
            Assert.InRange(Vector2.Distance(hazard.Origin, expectedOrigin), 0f, 0.01f);

            active.DispatchCastFinished(helper, cast, t0 + expectedDurationSec);
            Step(script, sink, t0 + expectedDurationSec + 0.05f, actors, party, out _);
            Assert.True(sink.Hazards.IsEmpty);

            active.DispatchCastStarted(helper, cast, t0 + 20f);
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
}

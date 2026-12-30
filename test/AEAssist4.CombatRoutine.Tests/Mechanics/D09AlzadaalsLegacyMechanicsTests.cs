using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for Alzadaal's Legacy (d09alzadaals_legacy, Territory 1050).
/// Covers SyncActiveBoss switching across all three bosses, arena bounds alignment with flow.json,
/// ownership of all 4 FFLogs-verified headmarkers (96/161/218/329), SourceActor origin and CN Lumina
/// durations across all 4 SimpleAoeComponent rules, and ResetRun cleanup.
/// </summary>
public sealed class D09AlzadaalsLegacyMechanicsTests
{
    private const uint TerritoryId = 1050u;
    private const uint OidAmbujam = 0x3879u;        // Boss 1
    private const uint OidArmoredChariot = 0x386Cu; // Boss 2
    private const uint OidKapikulu = 0x36C1u;       // Boss 3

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d09alzadaal_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d09alzadaals_legacy", "scripts", "D09alzadaalsLegacyEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"d09alzadaals_legacy script compile failed: {loaded.ErrorSummary}");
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
    public void AllThreeBosses_MatchFlowArenasAndOwnAllFourFFLogsHeadmarkers()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d09alzadaals_legacy", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var sink = new EncounterMechanicSink();

            // Boss 1: Ambujam
            Step(script, sink, 1.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidAmbujam, new Vector3(124.05f, 303f, -89.88f)) },
                new EncounterActor[] { MakePlayer(new Vector3(124.05f, 303f, -84.88f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(19.0f, sink.ArenaBounds.Param1);
            var b1Actions = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(29467u, b1Actions);
            Assert.Contains(29556u, b1Actions);
            Assert.Contains(28512u, b1Actions);
            Assert.Contains(28508u, b1Actions);
            Assert.Contains(29158u, b1Actions);

            // Boss 2: Armored Chariot
            Step(script, sink, 2.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidArmoredChariot, new Vector3(0f, -16f, -182f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, -16f, -177f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);
            var b2Actions = sink.EngineOwnedActionIds.ToArray();
            var b2Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(29555u, b2Actions);
            Assert.Contains(28446u, b2Actions);
            Assert.Contains(28447u, b2Actions);
            Assert.Contains(329u, b2Icons);
            Assert.Contains(218u, b2Icons);

            // Boss 3: Kapikulu
            Step(script, sink, 3.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidKapikulu, new Vector3(110f, -350f, -68f)) },
                new EncounterActor[] { MakePlayer(new Vector3(110f, -350f, -63f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(24.5f, sink.ArenaBounds.Param2);
            var b3Actions = sink.EngineOwnedActionIds.ToArray();
            var b3Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(28525u, b3Actions);
            Assert.Contains(28527u, b3Actions);
            Assert.Contains(28529u, b3Actions);
            Assert.Contains(28520u, b3Actions);
            Assert.Contains(28528u, b3Actions);
            Assert.Contains(28530u, b3Actions);
            Assert.Contains(96u, b3Icons);
            Assert.Contains(161u, b3Icons);
            Assert.Contains(218u, b3Icons);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidAmbujam, 29467u, HazardKind.Circle, 8f, 0f, 7.0f, 124.05f, -89.88f, false)]
    [InlineData(OidAmbujam, 29556u, HazardKind.Circle, 8f, 0f, 7.0f, 124.05f, -89.88f, false)]
    [InlineData(OidKapikulu, 28529u, HazardKind.Rect, 5f, 20f, 5.0f, 110f, -68f, true)]
    [InlineData(OidKapikulu, 28520u, HazardKind.Rect, 60f, 7.5f, 5.5f, 110f, -68f, true)]
    public void SimpleAoeRules_UseSourceActorOriginLuminaDurationAndClearOnFinishOrReset(
        uint bossOid,
        uint actionId,
        HazardKind expectedKind,
        float expectedParam1,
        float expectedParam2,
        float expectedDurationSec,
        float arenaX,
        float arenaZ,
        bool expectCastLocation)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var casterPos = new Vector2(arenaX + 2f, arenaZ - 2f);
            var decoyCastLocation = new Vector2(arenaX + 10f, arenaZ + 10f);
            var boss = MakeEnemy(BossEntityId, bossOid, new Vector3(arenaX, 0f, arenaZ));
            var helper = MakeEnemy(HelperEntityId, 9020u, new Vector3(casterPos.X, 0f, casterPos.Y), targetable: false);
            var player = MakePlayer(new Vector3(arenaX, 0f, arenaZ + 5f));
            var actors = new EncounterActor[] { boss, helper };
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
            active.DispatchCastStarted(helper, cast, t0);
            Step(script, sink, t0 + 0.1f, actors, party, out _);

            var hazard = Assert.Single(sink.Hazards.ToArray());
            var meta = Assert.Single(sink.HazardMeta.ToArray());
            Assert.Equal(actionId, meta.ActionId);
            Assert.Equal(expectedKind, hazard.Kind);
            Assert.InRange(hazard.Param1, expectedParam1 - 0.01f, expectedParam1 + 0.01f);
            Assert.InRange(hazard.Param2, expectedParam2 - 0.01f, expectedParam2 + 0.01f);
            Assert.InRange(hazard.EndSec, t0 + expectedDurationSec - 0.05f, t0 + expectedDurationSec + 0.05f);
            var expectedOrigin = expectCastLocation ? decoyCastLocation : casterPos;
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

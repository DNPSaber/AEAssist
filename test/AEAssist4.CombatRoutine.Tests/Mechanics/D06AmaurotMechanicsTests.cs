using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for Amaurot (d06amaurot, Territory 838).
/// Covers SyncActiveBoss switching across all three bosses, arena bounds alignment with flow.json,
/// ownership of both FFLogs-verified headmarkers (57/139), explicit CN Lumina durations and origin
/// sources across all 12 SimpleAoeComponent rules, and ResetRun cleanup.
/// </summary>
public sealed class D06AmaurotMechanicsTests
{
    private const uint TerritoryId = 838u;
    private const uint OidFirstBeast = 0x27B6u; // Boss 1
    private const uint OidBellwether = 0x27B8u; // Boss 2
    private const uint OidTherion = 0x27C1u;    // Boss 3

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d06amaurot_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d06amaurot", "scripts", "D06amaurotEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"d06amaurot script compile failed: {loaded.ErrorSummary}");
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
    public void AllThreeBosses_MatchFlowArenasAndOwnBothFFLogsHeadmarkers()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d06amaurot", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var sink = new EncounterMechanicSink();

            // Boss 1: The First Beast
            Step(script, sink, 1.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidFirstBeast, new Vector3(-80f, 748f, 82f)) },
                new EncounterActor[] { MakePlayer(new Vector3(-80f, 748f, 87f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);
            var b1Actions = sink.EngineOwnedActionIds.ToArray();
            var b1Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(15566u, b1Actions);
            Assert.Contains(15564u, b1Actions);
            Assert.Contains(15562u, b1Actions);
            Assert.Contains(17108u, b1Actions);
            Assert.Contains(15565u, b1Actions);
            Assert.Contains(15558u, b1Actions);
            Assert.Contains(13642u, b1Actions);
            Assert.Contains(15560u, b1Actions);
            Assert.Contains(15563u, b1Actions);
            Assert.Contains(57u, b1Icons);
            Assert.Contains(139u, b1Icons);

            // Boss 2: Bellwether
            Step(script, sink, 2.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidBellwether, new Vector3(60f, 728f, -361f)) },
                new EncounterActor[] { MakePlayer(new Vector3(60f, 728f, -356f)) },
                out _);
            var b2Actions = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(16765u, b2Actions);
            Assert.Contains(15572u, b2Actions);
            Assert.Contains(15571u, b2Actions);
            Assert.Contains(15567u, b2Actions);
            Assert.Contains(15568u, b2Actions);

            // Boss 3: Therion
            Step(script, sink, 3.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidTherion, new Vector3(0f, -720f, -45f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, -720f, -40f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(10f, sink.ArenaBounds.Param1);
            Assert.Equal(30f, sink.ArenaBounds.Param2);
            var b3Actions = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(15586u, b3Actions);
            Assert.Contains(15578u, b3Actions);
            Assert.Contains(15587u, b3Actions);
            Assert.Contains(15575u, b3Actions);
            Assert.Contains(17107u, b3Actions);
            Assert.Contains(15580u, b3Actions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidFirstBeast, 15566u, HazardKind.Cone, 9f, 1.047f, 3.0f, false, -80f, 82f)]
    [InlineData(OidFirstBeast, 15564u, HazardKind.Rect, 35f, 20f, 8.0f, false, -80f, 82f)]
    [InlineData(OidFirstBeast, 15562u, HazardKind.Circle, 10f, 0f, 4.5f, true, -80f, 82f)]
    [InlineData(OidFirstBeast, 17108u, HazardKind.Circle, 10f, 0f, 4.5f, true, -80f, 82f)]
    [InlineData(OidFirstBeast, 15565u, HazardKind.Circle, 10f, 0f, 4.0f, false, -80f, 82f)]
    [InlineData(OidFirstBeast, 15558u, HazardKind.Circle, 6f, 0f, 3.0f, true, -80f, 82f)]
    [InlineData(OidFirstBeast, 13642u, HazardKind.Circle, 6f, 0f, 3.5f, true, -80f, 82f)]
    [InlineData(OidBellwether, 16765u, HazardKind.Circle, 5f, 0f, 3.0f, true, 60f, -361f)]
    [InlineData(OidBellwether, 15572u, HazardKind.Circle, 4f, 0f, 4.0f, true, 60f, -361f)]
    [InlineData(OidBellwether, 15571u, HazardKind.Rect, 40f, 4f, 4.0f, false, 60f, -361f)]
    [InlineData(OidTherion, 15586u, HazardKind.Circle, 6f, 0f, 3.0f, true, 0f, -45f)]
    [InlineData(OidTherion, 15578u, HazardKind.Circle, 20f, 0f, 7.0f, true, 0f, -45f)]
    public void AllTwelveSimpleAoeRules_MatchLuminaDurationOriginAndClearOnFinishOrReset(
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
            var castLocation = new Vector2(arenaX + 8f, arenaZ + 8f);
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

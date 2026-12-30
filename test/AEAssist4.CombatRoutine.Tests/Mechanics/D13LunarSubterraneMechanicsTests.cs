using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Lunar Subterrane (d13lunar_subterrane, Territory 1164).
/// Covers SyncActiveBoss switching across all three bosses, arena bounds alignment with flow.json,
/// ownership of all 3 FFLogs-verified headmarkers (93/139/218), explicit CN Lumina durations
/// and origin sources across all 9 SimpleAoeComponent rules, and ResetRun cleanup.
/// </summary>
public sealed class D13LunarSubterraneMechanicsTests
{
    private const uint TerritoryId = 1164u;
    private const uint OidDarkElf = 0x3FE2u;       // Boss 1
    private const uint OidDamcyanAntlion = 0x4022u;// Boss 2
    private const uint OidDurante = 0x4042u;       // Boss 3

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d13lunar_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d13lunar_subterrane", "scripts", "D13lunarSubterraneEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"d13lunar_subterrane script compile failed: {loaded.ErrorSummary}");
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
    public void AllThreeBosses_MatchFlowArenasAndOwnAllThreeFFLogsHeadmarkers()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d13lunar_subterrane", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var sink = new EncounterMechanicSink();

            // Boss 1: Dark Elf
            Step(script, sink, 1.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidDarkElf, new Vector3(-401f, -550.7f, -231f)) },
                new EncounterActor[] { MakePlayer(new Vector3(-401f, -550.7f, -226f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(15.5f, sink.ArenaBounds.Param1);
            Assert.Equal(15.5f, sink.ArenaBounds.Param2);
            var b1Actions = sink.EngineOwnedActionIds.ToArray();
            var b1Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(34787u, b1Actions);
            Assert.Contains(34788u, b1Actions);
            Assert.Contains(34782u, b1Actions);
            Assert.Contains(35204u, b1Actions);
            Assert.Contains(139u, b1Icons);
            Assert.Contains(218u, b1Icons);

            // Boss 2: Damcyan Antlion
            Step(script, sink, 2.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidDamcyanAntlion, new Vector3(0f, 199.9f, 60f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, 199.9f, 65f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(25f, sink.ArenaBounds.Param2);
            var b2Actions = sink.EngineOwnedActionIds.ToArray();
            var b2Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(34443u, b2Actions);
            Assert.Contains(34822u, b2Actions);
            Assert.Contains(34813u, b2Actions);
            Assert.Contains(93u, b2Icons);

            // Boss 3: Durante
            Step(script, sink, 3.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidDurante, new Vector3(0f, 219.9f, -422f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, 219.9f, -417f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(22.5f, sink.ArenaBounds.Param1);
            var b3Actions = sink.EngineOwnedActionIds.ToArray();
            var b3Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(34996u, b3Actions);
            Assert.Contains(34995u, b3Actions);
            Assert.Contains(35002u, b3Actions);
            Assert.Contains(36056u, b3Actions);
            Assert.Contains(35009u, b3Actions);
            Assert.Contains(35005u, b3Actions);
            Assert.Contains(35006u, b3Actions);
            Assert.Contains(35882u, b3Actions);
            Assert.Contains(139u, b3Icons);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidDarkElf, 34787u, HazardKind.Rect, 8f, 4f, 6.5f, true, -401f, -231f)]
    [InlineData(OidDamcyanAntlion, 34443u, HazardKind.Circle, 12f, 0f, 6.0f, true, 0f, 60f)]
    [InlineData(OidDurante, 34996u, HazardKind.Cone, 30f, 0.262f, 6.5f, false, 0f, -422f)]
    [InlineData(OidDurante, 34995u, HazardKind.Circle, 8f, 0f, 6.0f, false, 0f, -422f)]
    [InlineData(OidDurante, 35002u, HazardKind.Circle, 25f, 0f, 8.0f, false, 0f, -422f)]
    [InlineData(OidDurante, 36056u, HazardKind.Rect, 60f, 10f, 7.3f, false, 0f, -422f)]
    [InlineData(OidDurante, 35009u, HazardKind.Cone, 50f, 0.785f, 5.0f, false, 0f, -422f)]
    [InlineData(OidDurante, 35005u, HazardKind.Circle, 9f, 0f, 12.0f, false, 0f, -422f)]
    [InlineData(OidDurante, 35006u, HazardKind.Circle, 11f, 0f, 5.0f, false, 0f, -422f)]
    public void AllNineSimpleAoeRules_MatchLuminaDurationOriginAndClearOnFinishOrReset(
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

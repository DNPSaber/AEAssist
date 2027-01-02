using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Strayborough Deadwalk (d08strayboroughdeadwalk, Territory 1204).
/// Covers SyncActiveBoss switching across all three bosses, three-bucket ownership,
/// explicit CN Lumina durations and SourceActor origin for all 6 SimpleAoeComponent rules,
/// and ResetRun cleanup.
/// </summary>
public sealed class D08StrayboroughDeadwalkMechanicsTests
{
    private const uint TerritoryId = 1204u;
    private const uint OidLeonogg = 0x4183u;       // Boss 1
    private const uint OidJackInThePot = 0x41CAu;  // Boss 2
    private const uint OidTrUmerei = 0x421Fu;      // Boss 3

    private const uint AidLeonoggScream = 36531u;
    private const uint AidTricksomeTreat = 36720u;
    private const uint AidImpact = 37133u;
    private const uint AidBitterRegretWide = 37139u;
    private const uint AidBitterRegretTall = 37147u;
    private const uint AidNegativeRegret = 37340u;

    private const uint AidAutoTrashCircle = 39307u; // Left to AutoHazardSensor.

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d08strayborough_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d08strayboroughdeadwalk", "scripts", "D08strayboroughdeadwalkEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"d08strayboroughdeadwalk script compile failed: {loaded.ErrorSummary}");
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
    public void AllThreeBosses_RegisterThreeBucketOwnershipAndLeaveTrashToAutoSensor()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d08strayboroughdeadwalk", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var sink = new EncounterMechanicSink();

            // Boss 1: Leonogg I
            Step(script, sink, 1.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidLeonogg, new Vector3(0f, 0f, 150f)) },
                new EncounterActor[] { MakePlayer(new Vector3(0f, 0f, 155f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            var b1Actions = sink.EngineOwnedActionIds.ToArray();
            var b1Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(AidLeonoggScream, b1Actions);
            Assert.Contains(36529u, b1Actions);
            Assert.Contains(39686u, b1Actions);
            Assert.Contains(39687u, b1Actions);
            Assert.Contains(197u, b1Icons);
            Assert.DoesNotContain(AidAutoTrashCircle, b1Actions);

            // Boss 2: Jack-in-the-Pot
            Step(script, sink, 2.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidJackInThePot, new Vector3(17f, 0f, -170f)) },
                new EncounterActor[] { MakePlayer(new Vector3(17f, 0f, -165f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            var b2Actions = sink.EngineOwnedActionIds.ToArray();
            var b2Tethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(AidTricksomeTreat, b2Actions);
            Assert.Contains(36725u, b2Actions);
            Assert.Contains(36726u, b2Actions);
            Assert.Contains(36723u, b2Actions);
            Assert.Contains(36724u, b2Actions);
            Assert.Contains(276u, b2Tethers);

            // Boss 3: Trumerei
            Step(script, sink, 3.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidTrUmerei, new Vector3(148f, 0f, -433f)) },
                new EncounterActor[] { MakePlayer(new Vector3(148f, 0f, -428f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);
            var b3Actions = sink.EngineOwnedActionIds.ToArray();
            var b3Icons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var b3Tethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(AidBitterRegretTall, b3Actions);
            Assert.Contains(AidBitterRegretWide, b3Actions);
            Assert.Contains(AidImpact, b3Actions);
            Assert.Contains(AidNegativeRegret, b3Actions);
            Assert.Contains(37168u, b3Actions);
            Assert.Contains(37143u, b3Actions);
            Assert.Contains(37146u, b3Actions);
            Assert.Contains(37148u, b3Actions);
            Assert.Contains(136u, b3Icons);
            Assert.Contains(196u, b3Icons);
            Assert.Contains(1u, b3Tethers);
            Assert.Contains(57u, b3Tethers);
            Assert.Contains(277u, b3Tethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidLeonogg, AidLeonoggScream, HazardKind.Cone, 20f, 0.524f, 5.0f, 0f, 150f, true)]
    [InlineData(OidJackInThePot, AidTricksomeTreat, HazardKind.Circle, 19f, 0f, 3.0f, 17f, -170f, false)]
    [InlineData(OidTrUmerei, AidBitterRegretTall, HazardKind.Rect, 50f, 6f, 6.7f, 148f, -433f, true)]
    [InlineData(OidTrUmerei, AidBitterRegretWide, HazardKind.Rect, 50f, 8f, 6.0f, 148f, -433f, true)]
    [InlineData(OidTrUmerei, AidImpact, HazardKind.Rect, 40f, 2f, 6.0f, 148f, -433f, true)]
    [InlineData(OidTrUmerei, AidNegativeRegret, HazardKind.Rect, 40f, 2f, 6.0f, 148f, -433f, true)]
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
            var decoyCastLocation = new Vector2(arenaX + 12f, arenaZ + 12f);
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

    [Fact]
    public void TeaAwhirlTeacups_TetherDoesNotUseGhostSourceAsCupEntryPos()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();
            var bossPos = new Vector2(-100f, -100f);
            var cupInitialPos = new Vector2(10f, 10f);
            const ulong cupId = 0x4000_9991UL;
            const ulong ghostId = 0x4000_9992UL;

            var boss = MakeEnemy(BossEntityId, OidJackInThePot, new Vector3(bossPos.X, 0f, bossPos.Y));
            var cup = MakeEnemy(cupId, 16850u, new Vector3(cupInitialPos.X, 0f, cupInitialPos.Y), targetable: false);
            var ghost = MakeEnemy(ghostId, 16851u, new Vector3(bossPos.X, 0f, bossPos.Y), targetable: false);
            var player = MakePlayer(new Vector3(0f, 0f, 0f));

            var actors = new[] { boss, cup, ghost };
            var party = new[] { player };
            var active = Step(script, sink, 10.0f, actors, party, out var t0);

            // Tether originates from ghost at (-100,-100), far from cup at (10,10).
            active.DispatchTethered(ghost, new ActorTetherEvent { TetherId = 276u, TargetEntityId = cupId }, t0);
            Step(script, sink, t0 + 0.1f, actors, party, out _);

            // Spin finishes while cup has NOT moved from (10,10).
            active.DispatchCastFinished(boss, new ActorCastInfo { ActionId = 36717u, StartSec = t0, EndSec = t0 + 1.0f }, t0 + 1.0f);
            Step(script, sink, t0 + 1.2f, actors, party, out _);

            // Before ForecastDelayAfterSpinSec (1.0s), unmoved cup must NOT falsely trigger teleport detection against ghost position.
            Assert.Empty(sink.Hazards.ToArray());

            // Once cup actually teleports >1y away to (25, 25), destination is immediately ready.
            var movedCup = MakeEnemy(cupId, 16850u, new Vector3(25f, 0f, 25f), targetable: false);
            Step(script, sink, t0 + 1.3f, new[] { boss, movedCup, ghost }, party, out _);
            var hazard = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(new Vector2(25f, 25f), hazard.Origin);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

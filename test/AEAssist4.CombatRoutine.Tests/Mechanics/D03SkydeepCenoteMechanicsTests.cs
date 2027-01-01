using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for The Skydeep Cenote (d03skydeep_cenote, Territory 1194).
/// Covers SyncActiveBoss switching across all three bosses, arena bounds alignment with flow.json,
/// three-bucket ownership, explicit CN Lumina durations and origin sources across all 14 SimpleAoeComponent rules,
/// and ResetRun cleanup.
/// </summary>
public sealed class D03SkydeepCenoteMechanicsTests
{
    private const uint TerritoryId = 1194u;
    private const uint OidFeatherRay = 0x41D3u; // Boss 1
    private const uint OidFirearms = 0x4184u;   // Boss 2
    private const uint OidMaulskull = 0x41C7u;  // Boss 3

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d03skydeep_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d03skydeep_cenote", "scripts", "D03skydeepCenoteEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(new string[] { scriptPath }, tempCacheDir);
        Assert.True(loaded.Succeeded, $"d03skydeep_cenote script compile failed: {loaded.ErrorSummary}");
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
    public void AllThreeBosses_MatchFlowArenasAndRegisterOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d03skydeep_cenote", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var sink = new EncounterMechanicSink();

            // Boss 1: Feather Ray
            Step(script, sink, 1.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidFeatherRay, new Vector3(-105f, -52f, -160f)) },
                new EncounterActor[] { MakePlayer(new Vector3(-105f, -52f, -155f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(15.5f, sink.ArenaBounds.Param1);
            Assert.Equal(15.5f, sink.ArenaBounds.Param2);
            var b1 = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(36728u, b1);
            Assert.Contains(36727u, b1);
            Assert.Contains(36739u, b1);
            Assert.Contains(38185u, b1);

            // Boss 2: Firearms
            Step(script, sink, 2.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidFirearms, new Vector3(-85f, -210f, -155f)) },
                new EncounterActor[] { MakePlayer(new Vector3(-85f, -210f, -150f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(24.5f, sink.ArenaBounds.Param1);
            Assert.Equal(24.5f, sink.ArenaBounds.Param2);
            var b2 = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(38581u, b2);
            Assert.Contains(38582u, b2);
            Assert.Contains(38583u, b2);
            Assert.Contains(38584u, b2);
            Assert.Contains(38660u, b2);
            Assert.Contains(38661u, b2);
            Assert.Contains(38662u, b2);
            Assert.Contains(38663u, b2);
            Assert.Contains(36445u, b2);
            Assert.Contains(36447u, b2);
            Assert.Contains(36448u, b2);
            Assert.Contains(36450u, b2);

            // Boss 3: Maulskull
            Step(script, sink, 3.0f,
                new EncounterActor[] { MakeEnemy(BossEntityId, OidMaulskull, new Vector3(100f, -192f, -430f)) },
                new EncounterActor[] { MakePlayer(new Vector3(100f, -192f, -425f)) },
                out _);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);
            var b3 = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(36683u, b3);
            Assert.Contains(36706u, b3);
            Assert.Contains(36676u, b3);
            Assert.Contains(36666u, b3);
            Assert.Contains(36709u, b3);
            Assert.Contains(36710u, b3);
            Assert.Contains(39122u, b3);
            Assert.Contains(36690u, b3);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidFeatherRay, 36728u, HazardKind.Cone, 24f, 0.2618f, 4.0f, true, -105f, -160f)]
    [InlineData(OidFirearms, 38581u, HazardKind.Rect, 42f, 4f, 8.2f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38582u, HazardKind.Rect, 49f, 4f, 8.2f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38583u, HazardKind.Rect, 35f, 4f, 8.2f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38584u, HazardKind.Rect, 36f, 4f, 8.2f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38660u, HazardKind.Rect, 10f, 5f, 8.5f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38661u, HazardKind.Rect, 10f, 5f, 8.5f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38662u, HazardKind.Rect, 10f, 5f, 8.5f, true, -85f, -155f)]
    [InlineData(OidFirearms, 38663u, HazardKind.Rect, 10f, 5f, 8.5f, true, -85f, -155f)]
    [InlineData(OidFirearms, 36445u, HazardKind.Circle, 35f, 0f, 10.9f, false, -85f, -155f)]
    [InlineData(OidMaulskull, 36683u, HazardKind.Circle, 8f, 0f, 3.0f, true, 100f, -430f)]
    [InlineData(OidMaulskull, 36706u, HazardKind.Circle, 10f, 0f, 8.0f, false, 100f, -430f)]
    [InlineData(OidMaulskull, 36676u, HazardKind.Circle, 10f, 0f, 7.0f, false, 100f, -430f)]
    [InlineData(OidMaulskull, 36666u, HazardKind.Circle, 10f, 0f, 9.0f, false, 100f, -430f)]
    public void AllFourteenSimpleAoeRules_MatchLuminaDurationOriginAndClearOnFinishOrReset(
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

    [Fact]
    public void Boss1_BurstComponent_TracksPreExistingPooledBubblesResyncsOnCastAndRemovesIndividually()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();

            var boss = MakeEnemy(BossEntityId, OidFeatherRay, new Vector3(-105f, -52f, -160f));
            var smallBubble = new EncounterActor
            {
                EntityId = 0x5001UL,
                DataId = 0x41D4u,
                Category = CombatEntityCategory.Hostile,
                PositionYalms = new Vector3(-105f, -52f, -160f),
                HitboxRadius = 1.1f,
                PartySlot = -1
            };
            var idleLargeBubble = new EncounterActor
            {
                EntityId = 0x5002UL,
                DataId = 0x41D4u,
                Category = CombatEntityCategory.Hostile,
                PositionYalms = new Vector3(-105f, -52f, -160f),
                HitboxRadius = 2.2f,
                PartySlot = -1
            };
            var largeBubble1 = new EncounterActor
            {
                EntityId = 0x5003UL,
                DataId = 0x41D4u,
                Category = CombatEntityCategory.Hostile,
                PositionYalms = new Vector3(-101f, -52f, -156f),
                HitboxRadius = 2.2f,
                PartySlot = -1
            };
            var largeBubble2 = new EncounterActor
            {
                EntityId = 0x5004UL,
                DataId = 0x41D4u,
                Category = CombatEntityCategory.Hostile,
                PositionYalms = new Vector3(-112f, -52f, -164f),
                HitboxRadius = 2.2f,
                PartySlot = -1
            };
            var unseenBubble = new EncounterActor
            {
                EntityId = 0x5005UL,
                DataId = 0x41D4u,
                Category = CombatEntityCategory.Hostile,
                PositionYalms = new Vector3(-96f, -52f, -165f),
                HitboxRadius = 2.2f,
                PartySlot = -1
            };
            var actors = new EncounterActor[] { boss, smallBubble, idleLargeBubble, largeBubble1, largeBubble2 };
            var party = new EncounterActor[] { MakePlayer(new Vector3(-105f, -52f, -155f)) };

            // Do not dispatch ActorCreated: real pool actors already exist before combat starts.
            var active = Step(script, sink, 10.0f, actors, party, out _);

            active.DispatchCastStarted(boss, new ActorCastInfo
            {
                ActionId = 36737u, // Rolling Current East => X - 8
                StartSec = 10.0f,
                EndSec = 18.0f
            }, 10.0f);
            Step(script, sink, 10.1f, actors, party, out _);

            var predicted = sink.Hazards.ToArray();
            Assert.Equal(2, predicted.Length);
            Assert.All(sink.HazardMeta.ToArray(), m => Assert.Equal(36738u, m.ActionId));
            Assert.Contains(predicted, h => Vector2.Distance(h.Origin, new Vector2(-109f, -156f)) <= 0.05f && MathF.Abs(h.EndSec - 21.4f) <= 0.05f);
            Assert.Contains(predicted, h => Vector2.Distance(h.Origin, new Vector2(-120f, -164f)) <= 0.05f && MathF.Abs(h.EndSec - 21.4f) <= 0.05f);

            // Real Burst cast resyncs bubble 1 in place, and adds fallback entry for unseen bubble.
            var burst1Cast = new ActorCastInfo
            {
                ActionId = 36738u,
                StartSec = 18.0f,
                EndSec = 19.2f,
                HasLocation = true,
                LocationXZ = new Vector2(-109.03f, -156.02f)
            };
            active.DispatchCastStarted(largeBubble1, burst1Cast, 18.0f);
            active.DispatchCastStarted(unseenBubble, new ActorCastInfo
            {
                ActionId = 36738u,
                StartSec = 18.1f,
                EndSec = 19.5f,
                HasLocation = true,
                LocationXZ = new Vector2(-96f, -165f)
            }, 18.1f);
            Step(script, sink, 18.2f, actors, party, out _);

            var synced = sink.Hazards.ToArray();
            Assert.Equal(3, synced.Length);
            Assert.Contains(synced, h => Vector2.Distance(h.Origin, new Vector2(-109.03f, -156.02f)) <= 0.02f && MathF.Abs(h.EndSec - 19.2f) <= 0.05f);
            Assert.Contains(synced, h => Vector2.Distance(h.Origin, new Vector2(-96f, -165f)) <= 0.02f && MathF.Abs(h.EndSec - 19.5f) <= 0.05f);

            // Finishing one bubble must not clear the other active bubble bursts.
            active.DispatchCastFinished(largeBubble1, burst1Cast, 19.2f);
            Step(script, sink, 19.25f, actors, party, out _);

            var remaining = sink.Hazards.ToArray();
            Assert.Equal(2, remaining.Length);
            Assert.DoesNotContain(remaining, h => Vector2.Distance(h.Origin, new Vector2(-109.03f, -156.02f)) <= 0.05f);
            Assert.Contains(remaining, h => Vector2.Distance(h.Origin, new Vector2(-120f, -164f)) <= 0.05f);
            Assert.Contains(remaining, h => Vector2.Distance(h.Origin, new Vector2(-96f, -165f)) <= 0.05f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1_WorrisomeWavePlayer_StaysActiveThroughCastEndPlus6Point3Seconds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var sink = new EncounterMechanicSink();

            var boss = MakeEnemy(BossEntityId, OidFeatherRay, new Vector3(-105f, -52f, -160f));
            var player = MakePlayer(new Vector3(-105f, -52f, -155f));
            var ally1 = new EncounterActor
            {
                EntityId = 0x6001UL,
                Category = CombatEntityCategory.PartyMember,
                PositionYalms = new Vector3(-100f, -52f, -158f),
                FacingRad = 0f,
                PartySlot = 1,
                CurrentHp = 150_000u,
                MaxHp = 150_000u
            };
            var ally2 = new EncounterActor
            {
                EntityId = 0x6002UL,
                Category = CombatEntityCategory.PartyMember,
                PositionYalms = new Vector3(-110f, -52f, -158f),
                FacingRad = MathF.PI,
                PartySlot = 2,
                CurrentHp = 150_000u,
                MaxHp = 150_000u
            };
            var actors = new EncounterActor[] { boss };
            var party = new EncounterActor[] { player, ally1, ally2 };

            var active = Step(script, sink, 23.60f, actors, party, out _);
            var wave1Cast = new ActorCastInfo
            {
                ActionId = 36728u,
                StartSec = 23.68f,
                EndSec = 27.60f,
                HasLocation = true,
                LocationXZ = new Vector2(-105f, -160f)
            };
            active.DispatchCastStarted(boss, wave1Cast, 23.68f);
            active.DispatchCastFinished(boss, wave1Cast, 27.60f);

            // Must still stay active 5.9s after cast finish (original code expired at t=29.98s).
            Step(script, sink, 33.50f, actors, party, out _);
            var activeMeta = sink.HazardMeta.ToArray();
            Assert.Equal(2, activeMeta.Length);
            Assert.All(activeMeta, m => Assert.Equal(36729u, m.ActionId));
            Assert.All(sink.Hazards.ToArray(), h => Assert.InRange(h.EndSec, 33.85f, 33.95f));

            // First ally Wave2 event must keep a brief 0.15s window for remaining allies before clearing.
            active.DispatchEventCast(ally1, new ActorCastInfo { ActionId = 36729u, StartSec = 33.55f }, 33.55f);
            Step(script, sink, 33.65f, actors, party, out _);
            Assert.Equal(2, sink.Hazards.ToArray().Length);

            Step(script, sink, 34.00f, actors, party, out _);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

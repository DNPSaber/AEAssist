using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d09yuweyawata_field_station (Yuweyawata Field Station, T1242/C1008):
/// verifies bounded arenas across all 9 registered modules (6 trash + 3 bosses),
/// FFLogs-verified headmarker suppression (315/218/558/139), Lumina fallback durations
/// (40638=5s, 40646=15s, 40656=5s, 40657=7.5s, 40610=8s, 40605=9.2s), and clean reset/finish.
/// </summary>
public sealed class D09YuweyawataMechanicsTests
{
    private const uint TerritoryId = 1242u;

    private const uint OidForestBat = 0x4612u;
    private const uint OidForestWoolback = 0x46A4u;
    private const uint OidBoss1Zaghnal = 0x4641u;
    private const uint OidRottenResearcher = 0x4652u;
    private const uint OidStationSpecter = 0x4616u;
    private const uint OidBoss2Kanilokka = 0x464Au;
    private const uint OidSprightlyPhoebad = 0x4619u;
    private const uint OidSprightlyClayGolem = 0x461Bu;
    private const uint OidBoss3Lunipyati = 0x464Cu;

    private const uint IconLightningStorm = 315u;
    private const uint IconDarkSoulsTb = 218u;
    private const uint IconTelltaleTears = 558u;
    private const uint IconJaggedEdge = 139u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0001UL;
    private const ulong HelperEntityId = 0x4000_0010UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d09yuweyawata_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d09yuweyawata_field_station", "scripts",
            "D09yuweyawataFieldStationEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"D09 Yuweyawata compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EncounterActor MakePlayer(ulong id, Vector2 posXZ, JobRole role = JobRole.Tank, int slot = 0) => new()
    {
        EntityId = id,
        Category = CombatEntityCategory.PartyMember,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 0.5f,
        IsPlayer = true,
        IsLocalPlayer = id == LocalPlayerId,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 120_000u,
        MaxHp = 120_000u,
        Role = role,
        PartySlot = slot
    };

    private static EncounterActor MakeNpc(ulong id, uint dataId, Vector2 posXZ, float facingRad = 0f, bool isHostile = true) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRad = facingRad,
        HitboxRadius = 3.5f,
        IsHostile = isHostile,
        IsTargetable = isHostile,
        InCombat = true,
        CurrentHp = 2_000_000u,
        MaxHp = 2_000_000u
    };

    private static EncounterWorldView MakeView(
        float nowSec,
        EncounterActor player,
        EncounterActor boss,
        EncounterActor[] party,
        EncounterActor[] actors,
        ArenaBoundsSpec arena,
        EncounterRunState runState) => new()
    {
        NowSec = nowSec,
        DeltaSec = 0.1f,
        TerritoryId = TerritoryId,
        PhaseId = "default",
        Player = player,
        PlayerSlot = player.PartySlot,
        PrimaryBoss = boss,
        HasPrimaryBoss = true,
        Party = party,
        Actors = actors,
        Statuses = [],
        Arena = arena,
        RunState = runState
    };

    private static EncounterModule ActivateModule(
        MultiBossEncounterScript script,
        uint dataId,
        Vector2 posXZ,
        EncounterRunState runState,
        out EncounterActor player,
        out EncounterActor npc)
    {
        player = MakePlayer(LocalPlayerId, posXZ);
        npc = MakeNpc(BossEntityId, dataId, posXZ);
        EncounterActor[] party = [player];
        EncounterActor[] actors = [npc];
        var syncView = MakeView(0f, player, npc, party, actors, ArenaBoundsSpec.Unbounded(), runState);
        var module = script.SyncActiveBoss(in syncView);
        Assert.NotNull(module);
        return module;
    }

    [Fact]
    public void AllNineModules_HaveBoundedArenasCoveringFlowCoordinates()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            (uint DataId, Vector2 SampleXZ)[] cases =
            [
                (OidForestBat, new Vector2(-9.15f, 526.17f)),
                (OidForestWoolback, new Vector2(47.97f, 368.20f)),
                (OidBoss1Zaghnal, new Vector2(73f, 277f)),
                (OidRottenResearcher, new Vector2(53.80f, 139.21f)),
                (OidStationSpecter, new Vector2(116.46f, 8.40f)),
                (OidBoss2Kanilokka, new Vector2(116f, -66f)),
                (OidSprightlyPhoebad, new Vector2(100.91f, -224.82f)),
                (OidSprightlyClayGolem, new Vector2(109.15f, -402.99f)),
                (OidBoss3Lunipyati, new Vector2(34f, -710f))
            ];

            foreach (var (dataId, sampleXZ) in cases)
            {
                var module = ActivateModule(script, dataId, sampleXZ, new EncounterRunState(), out _, out _);
                Assert.NotEqual(ArenaShape.Unbounded, module.DefaultBounds.Shape);
                var bounds = module.DefaultBounds.ToArenaBounds();
                Assert.False(bounds.IsUnbounded, $"Module 0x{dataId:X4} should not be unbounded.");
                Assert.True(bounds.ContainsRawPoint(sampleXZ), $"Module 0x{dataId:X4} bounds should contain {sampleXZ}.");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1_LindblumZaghnal_OwnershipAndFallbackDuration()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateModule(script, OidBoss1Zaghnal, new Vector2(73f, 277f), runState, out var player, out var boss);
            var ally = MakePlayer(AllyId, new Vector2(75f, 279f), JobRole.MeleeDps, slot: 1);
            var helper = MakeNpc(HelperEntityId, 0x4642u, new Vector2(73f, 277f), isHostile: false);
            EncounterActor[] party = [player, ally];
            EncounterActor[] actors = [boss, ally, helper];

            const float nowSec = 10f;
            module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = 40638u,
                LocationXZ = new Vector2(78f, 277f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = 40637u,
                TargetEntityId = AllyId,
                StartSec = nowSec,
                EndSec = nowSec + 5f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40637u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40638u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40625u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40626u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40627u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 41121u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 41122u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconLightningStorm));

            var found40638 = false;
            var found40637 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 40638u)
                {
                    found40638 = true;
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 4.9f, 5.1f);
                }
                else if (sink.HazardMeta[i].ActionId == 40637u)
                {
                    found40637 = true;
                }
            }
            Assert.True(found40638);
            Assert.True(found40637);

            module.DispatchCastFinished(in helper, new ActorCastInfo { ActionId = 40638u }, nowSec + 5f);
            module.DispatchCastFinished(in helper, new ActorCastInfo { ActionId = 40637u }, nowSec + 5f);
            var endView = MakeView(nowSec + 5.1f, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec + 5.1f);
            module.Update(in endView);
            module.Emit(in endView, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_OverseerKanilokka_OwnershipAndFallbackDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateModule(script, OidBoss2Kanilokka, new Vector2(116f, -66f), runState, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 20f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40646u,
                LocationXZ = new Vector2(116f, -66f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40656u,
                LocationXZ = new Vector2(116f, -66f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40657u,
                LocationXZ = new Vector2(116f, -66f),
                HasLocation = true,
                RotationRad = MathF.PI * 0.5f,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40640u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40641u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40642u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40644u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40645u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40646u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40649u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40651u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40656u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40657u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40658u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDarkSoulsTb));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTelltaleTears));

            var found40646 = false;
            var found40656 = false;
            var found40657 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var rem = sink.Hazards[i].EndSec - nowSec;
                if (aid == 40646u)
                {
                    found40646 = true;
                    Assert.InRange(rem, 14.9f, 15.1f);
                }
                else if (aid == 40656u)
                {
                    found40656 = true;
                    Assert.InRange(rem, 4.9f, 5.1f);
                }
                else if (aid == 40657u)
                {
                    found40657 = true;
                    Assert.InRange(rem, 7.4f, 7.6f);
                }
            }
            Assert.True(found40646);
            Assert.True(found40656);
            Assert.True(found40657);

            module.ResetRun();
            sink.BeginFrame(nowSec + 1f);
            module.Emit(in view, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Lunipyati_OwnershipFallbackDurationsAndJaggedEdgeCleanup()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateModule(script, OidBoss3Lunipyati, new Vector2(34f, -710f), runState, out var player, out var boss);
            var ally = MakePlayer(AllyId, new Vector2(38f, -708f), JobRole.MeleeDps, slot: 1);
            EncounterActor[] party = [player, ally];
            EncounterActor[] actors = [boss, ally];

            const float nowSec = 30f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40610u,
                LocationXZ = new Vector2(34f, -710f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40605u,
                LocationXZ = new Vector2(34f, -710f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40615u,
                TargetEntityId = AllyId,
                StartSec = nowSec,
                EndSec = nowSec + 5f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40603u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40605u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40606u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40607u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40608u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40609u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40610u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40611u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40613u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40614u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40615u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40616u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40661u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40662u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconJaggedEdge));

            var found40610 = false;
            var found40605 = false;
            var found40615 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var rem = sink.Hazards[i].EndSec - nowSec;
                if (aid == 40610u)
                {
                    found40610 = true;
                    Assert.InRange(rem, 7.9f, 8.1f);
                }
                else if (aid == 40605u)
                {
                    found40605 = true;
                    Assert.InRange(rem, 9.1f, 9.3f);
                }
                else if (aid == 40615u)
                {
                    found40615 = true;
                }
            }
            Assert.True(found40610);
            Assert.True(found40605);
            Assert.True(found40615);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 40610u }, nowSec + 8f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 40605u }, nowSec + 9.2f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 40615u }, nowSec + 5f);
            var endView = MakeView(nowSec + 9.3f, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec + 9.3f);
            module.Update(in endView);
            module.Emit(in endView, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

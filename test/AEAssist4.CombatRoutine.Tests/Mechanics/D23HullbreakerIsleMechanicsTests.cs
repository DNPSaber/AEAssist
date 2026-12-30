using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d23hullbreakerisle (Hullbreaker Isle, T361/C23):
/// verifies all 3 boss arenas are bounded, explicit SimpleAoeComponent durations and
/// SourceActor origins (2206=2.5s, 2228=2s, 2230=3s, 2210/2218=4s, 2212=3s), Kraken
/// scoped cleave 2209u and icon 7u bait, and zero leak from d14hullbreakerislehard.
/// </summary>
public sealed class D23HullbreakerIsleMechanicsTests
{
    private const uint TerritoryId = 361u;

    private const uint OidBoss1Sasquatch = 0xB98u;
    private const uint OidBoss2Sjoorm = 0xBB2u;
    private const uint OidBoss3Kraken = 0xB9Au;
    private const uint OidKrakenArm = 0xB9Cu;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0001UL;
    private const ulong ArmEntityId = 0x4000_0002UL;

    private static readonly uint[] HardBlacklistActions =
    [
        557u, 911u, 1003u, 1107u, 6109u, 6110u, 6112u, 6116u, 6119u, 6121u, 6122u, 6123u, 6124u, 6129u, 6132u, 6133u, 6135u, 6137u
    ];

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d23hbi_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d23hullbreakerisle", "scripts",
            "D23hullbreakerisleEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"D23 Hullbreaker Isle compile failed: {loaded.ErrorSummary}");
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
        CurrentHp = 20_000u,
        MaxHp = 20_000u,
        Role = role,
        PartySlot = slot
    };

    private static EncounterActor MakeNpc(ulong id, uint dataId, Vector2 posXZ, ulong targetId = 0UL) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 3f,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 200_000u,
        MaxHp = 200_000u,
        TargetId = targetId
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
        PlayerSlot = 0,
        PrimaryBoss = boss,
        HasPrimaryBoss = true,
        Party = party,
        Actors = actors,
        Statuses = [],
        Arena = arena,
        RunState = runState
    };

    private static EncounterModule ActivateBoss(
        MultiBossEncounterScript script,
        uint dataId,
        Vector2 posXZ,
        EncounterRunState runState,
        out EncounterActor player,
        out EncounterActor boss)
    {
        player = MakePlayer(LocalPlayerId, posXZ);
        boss = MakeNpc(BossEntityId, dataId, posXZ);
        EncounterActor[] party = [player];
        EncounterActor[] actors = [boss];
        var syncView = MakeView(0f, player, boss, party, actors, ArenaBoundsSpec.Unbounded(), runState);
        var module = script.SyncActiveBoss(in syncView);
        Assert.NotNull(module);
        return module;
    }

    [Fact]
    public void AllThreeBossModules_HaveBoundedArenas()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            (uint DataId, Vector2 SampleXZ)[] cases =
            [
                (OidBoss1Sasquatch, new Vector2(220f, -10f)),
                (OidBoss2Sjoorm, new Vector2(-80f, -125f)),
                (OidBoss3Kraken, new Vector2(-353f, 33f))
            ];

            foreach (var (dataId, sampleXZ) in cases)
            {
                var module = ActivateBoss(script, dataId, sampleXZ, new EncounterRunState(), out _, out _);
                Assert.NotEqual(ArenaShape.Unbounded, module.DefaultBounds.Shape);
                var bounds = module.DefaultBounds.ToArenaBounds();
                Assert.False(bounds.IsUnbounded);
                Assert.True(bounds.ContainsRawPoint(sampleXZ), $"Boss 0x{dataId:X} bounds should contain {sampleXZ}.");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1AndBoss2_ExplicitDurationsAndSourceActor()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 1: Sasquatch 2206u (2.5s) + icon 1u / 2208u ownership
            var rs1 = new EncounterRunState();
            var sink1 = new EncounterMechanicSink();
            var m1 = ActivateBoss(script, OidBoss1Sasquatch, new Vector2(220f, -10f), rs1, out var p1, out var b1);
            var v1 = MakeView(10f, p1, b1, [p1], [b1], m1.DefaultBounds, rs1);
            m1.DispatchCastStarted(in b1, new ActorCastInfo
            {
                ActionId = 2206u,
                LocationXZ = new Vector2(222f, -12f),
                HasLocation = true,
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            sink1.BeginFrame(10f);
            m1.Update(in v1);
            m1.Emit(in v1, sink1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 2206u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 2208u));
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 1u));
            for (var i = 0; i < HardBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink1.EngineOwnedActionIds, HardBlacklistActions[i]));
            Assert.Equal(1, sink1.Hazards.Length);
            Assert.InRange(sink1.Hazards[0].EndSec - 10f, 2.4f, 2.6f);
            m1.ResetRun();

            // Boss 2: Sjoorm 2228u (2.0s SourceActor) + 2230u (3.0s CastLocation)
            var rs2 = new EncounterRunState();
            var sink2 = new EncounterMechanicSink();
            var m2 = ActivateBoss(script, OidBoss2Sjoorm, new Vector2(-80f, -125f), rs2, out var p2, out var b2);
            var v2 = MakeView(20f, p2, b2, [p2], [b2], m2.DefaultBounds, rs2);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 2228u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 2230u,
                LocationXZ = new Vector2(-75f, -120f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            sink2.BeginFrame(20f);
            m2.Update(in v2);
            m2.Emit(in v2, sink2);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 2228u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 2230u));
            var found2228 = false;
            var found2230 = false;
            for (var i = 0; i < sink2.HazardMeta.Length; i++)
            {
                var aid = sink2.HazardMeta[i].ActionId;
                var rem = sink2.Hazards[i].EndSec - 20f;
                if (aid == 2228u)
                {
                    found2228 = true;
                    Assert.InRange(sink2.Hazards[i].Origin.X, -80.1f, -79.9f);
                    Assert.InRange(rem, 1.9f, 2.1f);
                }
                else if (aid == 2230u)
                {
                    found2230 = true;
                    Assert.InRange(sink2.Hazards[i].Origin.X, -75.1f, -74.9f);
                    Assert.InRange(rem, 2.9f, 3.1f);
                }
            }
            Assert.True(found2228);
            Assert.True(found2230);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Kraken_OwnershipScopedCleaveAndAllyBait()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var rs = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss3Kraken, new Vector2(-353f, 33f), rs, out var player, out var boss);
            var ally = MakePlayer(AllyId, new Vector2(-345f, 33f), JobRole.MeleeDps, slot: 1);
            var arm = MakeNpc(ArmEntityId, OidKrakenArm, new Vector2(-350f, 40f), targetId: AllyId);
            EncounterActor[] party = [player, ally];
            EncounterActor[] actors = [boss, ally, arm];

            const float nowSec = 30f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 2218u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 2212u,
                LocationXZ = new Vector2(-355f, 35f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchEventIcon(in boss, 7u, AllyId, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, rs);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 2209u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 2210u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 2212u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 2218u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 7u));
            for (var i = 0; i < HardBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, HardBlacklistActions[i]));

            var found2218 = false;
            var found2212 = false;
            var foundBait = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 2218u)
                {
                    found2218 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, -353.1f, -352.9f);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 3.9f, 4.1f);
                }
                else if (aid == 2212u)
                {
                    found2212 = true;
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.9f, 3.1f);
                }
                else if (sink.Hazards[i].Kind == HazardKind.Circle && sink.Hazards[i].Param1 >= 23.9f)
                {
                    foundBait = true;
                }
            }
            Assert.True(found2218);
            Assert.True(found2212);
            Assert.True(foundBait);

            module.ResetRun();
            sink.BeginFrame(nowSec + 1f);
            module.Emit(in view, sink);
            // ResetRun clears 2218/2212/bait; the only remaining hazard is the live 2209u cleave from the alive arm in view.Actors.
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(2209u, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

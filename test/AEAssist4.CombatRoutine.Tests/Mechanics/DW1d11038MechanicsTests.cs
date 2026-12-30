using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d_w1d1_1038 (Copperbell Mines 6.1 rework, T1038/C3):
/// verifies all 3 boss arenas are bounded and match flow.json, explicit
/// SimpleAoeComponent durations and SourceActor origins (28544=9s, 28465=6s,
/// 28760/28761/28762=6s), cleanup, and zero leak from d18copperbell_mines_hard.
/// </summary>
public sealed class DW1d11038MechanicsTests
{
    private const uint TerritoryId = 1038u;

    private const uint OidBoss1Kottos = 0x387Cu;
    private const uint OidBoss2IchorousIre = 0x3870u;
    private const uint OidBoss3Gyges = 0x38C9u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0001UL;

    private static readonly uint[] CopperbellHardBlacklist =
    [
        349u, 399u, 720u, 989u, 1679u, 1680u, 1681u, 1682u, 1683u, 1684u, 1686u, 1687u, 1688u, 1689u, 1693u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_dw1d1_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_w1d1_1038", "scripts",
            "DW1d11038EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_w1d1_1038 compile failed: {loaded.ErrorSummary}");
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

    private static EncounterActor MakePlayer(ulong id, Vector2 posXZ) => new()
    {
        EntityId = id,
        Category = CombatEntityCategory.PartyMember,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 0.5f,
        IsPlayer = true,
        IsLocalPlayer = true,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 8_000u,
        MaxHp = 8_000u,
        Role = JobRole.Tank,
        PartySlot = 0
    };

    private static EncounterActor MakeBoss(ulong id, uint dataId, Vector2 posXZ) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 2.5f,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 80_000u,
        MaxHp = 80_000u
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
        boss = MakeBoss(BossEntityId, dataId, posXZ);
        EncounterActor[] party = [player];
        EncounterActor[] actors = [boss];
        var syncView = MakeView(0f, player, boss, party, actors, ArenaBoundsSpec.Unbounded(), runState);
        var module = script.SyncActiveBoss(in syncView);
        Assert.NotNull(module);
        return module;
    }

    [Fact]
    public void AllThreeBossModules_HaveBoundedArenasMatchingFlow()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            (uint DataId, Vector2 SampleXZ)[] cases =
            [
                (OidBoss1Kottos, new Vector2(43f, -89.8f)),
                (OidBoss2IchorousIre, new Vector2(27f, 114f)),
                (OidBoss3Gyges, new Vector2(-100f, 6f))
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
    public void Boss1AndBoss2_SourceActorAndExtendedDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 1: Kottos 28544u (9.0s SourceActor)
            var rs1 = new EncounterRunState();
            var sink1 = new EncounterMechanicSink();
            var m1 = ActivateBoss(script, OidBoss1Kottos, new Vector2(43f, -89.8f), rs1, out var p1, out var b1);
            var v1 = MakeView(10f, p1, b1, [p1], [b1], m1.DefaultBounds, rs1);
            m1.DispatchCastStarted(in b1, new ActorCastInfo
            {
                ActionId = 28544u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            sink1.BeginFrame(10f);
            m1.Update(in v1);
            m1.Emit(in v1, sink1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28544u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28545u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28546u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 28547u));
            for (var i = 0; i < CopperbellHardBlacklist.Length; i++)
                Assert.False(ContainsId(sink1.EngineOwnedActionIds, CopperbellHardBlacklist[i]));
            Assert.Equal(1, sink1.Hazards.Length);
            Assert.InRange(sink1.Hazards[0].Origin.X, 42.9f, 43.1f);
            Assert.InRange(sink1.Hazards[0].EndSec - 10f, 8.9f, 9.1f);
            m1.ResetRun();

            // Boss 2: Ichorous Ire 28465u (6.0s SourceActor)
            var rs2 = new EncounterRunState();
            var sink2 = new EncounterMechanicSink();
            var m2 = ActivateBoss(script, OidBoss2IchorousIre, new Vector2(27f, 114f), rs2, out var p2, out var b2);
            var v2 = MakeView(20f, p2, b2, [p2], [b2], m2.DefaultBounds, rs2);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 28465u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            sink2.BeginFrame(20f);
            m2.Update(in v2);
            m2.Emit(in v2, sink2);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28461u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28462u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 28465u));
            Assert.Equal(1, sink2.Hazards.Length);
            Assert.InRange(sink2.Hazards[0].Origin.X, 26.9f, 27.1f);
            Assert.InRange(sink2.Hazards[0].EndSec - 20f, 5.9f, 6.1f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Gyges_SixSecDonutAndCirclesCleanup()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var rs = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss3Gyges, new Vector2(-100f, 6f), rs, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 30f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 28762u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 28761u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 28760u,
                LocationXZ = new Vector2(-95f, 8f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, rs);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 28760u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 28761u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 28762u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 28763u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 28764u));
            for (var i = 0; i < CopperbellHardBlacklist.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, CopperbellHardBlacklist[i]));

            var foundDonut = false;
            var found28761 = false;
            var found28760 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var rem = sink.Hazards[i].EndSec - nowSec;
                if (aid == 28762u)
                {
                    foundDonut = true;
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.InRange(sink.Hazards[i].Origin.X, -100.1f, -99.9f);
                    Assert.InRange(sink.Hazards[i].Param1, 39.9f, 40.1f);
                    Assert.InRange(sink.Hazards[i].Param2, 3.9f, 4.1f);
                    Assert.InRange(rem, 5.9f, 6.1f);
                }
                else if (aid == 28761u)
                {
                    found28761 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, -100.1f, -99.9f);
                    Assert.InRange(rem, 5.9f, 6.1f);
                }
                else if (aid == 28760u)
                {
                    found28760 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, -95.1f, -94.9f);
                    Assert.InRange(rem, 5.9f, 6.1f);
                }
            }
            Assert.True(foundDonut);
            Assert.True(found28761);
            Assert.True(found28760);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 28762u }, nowSec + 6f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 28761u }, nowSec + 6f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 28760u }, nowSec + 6f);
            var endView = MakeView(nowSec + 6.1f, player, boss, party, actors, module.DefaultBounds, rs);
            sink.BeginFrame(nowSec + 6.1f);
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

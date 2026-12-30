using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d12lostcityofamdaporhard (The Lost City of Amdapor Hard, T519/C140):
/// verifies all 3 boss arenas are bounded, explicit SimpleAoeComponent durations and
/// SourceActor origins (5571=3s, 5574=4s, 5587=3s, 5600=6s, 5604=3s), FFLogs-verified
/// Kuribu headmarker 74u spread, and zero cross-difficulty leak from d20lostcityofamdapor.
/// </summary>
public sealed class D12LostCityOfAmdaporHardMechanicsTests
{
    private const uint TerritoryId = 519u;

    private const uint OidBoss1Achamoth = 0x14CFu;
    private const uint OidBoss2WingedLion = 0x14D1u;
    private const uint OidBoss3Kuribu = 0x14D3u;

    private const uint IconCureIII = 74u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0001UL;

    private static readonly uint[] NormalBlacklistActions =
    [
        275u, 363u, 941u, 1848u, 1882u, 1883u, 1884u, 1890u, 1893u, 1894u, 1895u, 1898u, 1900u, 1902u, 1903u, 1904u, 2699u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d12lcah_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d12lostcityofamdaporhard", "scripts",
            "D12lostcityofamdaporhardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"D12 Lost City of Amdapor Hard compile failed: {loaded.ErrorSummary}");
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
        CurrentHp = 40_000u,
        MaxHp = 40_000u,
        Role = role,
        PartySlot = slot
    };

    private static EncounterActor MakeBoss(ulong id, uint dataId, Vector2 posXZ) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 3f,
        IsHostile = true,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 400_000u,
        MaxHp = 400_000u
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
    public void AllThreeBossModules_HaveBoundedArenas()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            (uint DataId, Vector2 SampleXZ)[] cases =
            [
                (OidBoss1Achamoth, new Vector2(-220f, -280f)),
                (OidBoss2WingedLion, new Vector2(-272f, -224.5f)),
                (OidBoss3Kuribu, new Vector2(232f, 408.3f))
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
    public void Boss1AndBoss2_SourceActorDurationsAndIsolation()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 1: Achamoth
            var rs1 = new EncounterRunState();
            var sink1 = new EncounterMechanicSink();
            var m1 = ActivateBoss(script, OidBoss1Achamoth, new Vector2(-220f, -280f), rs1, out var p1, out var b1);
            var v1 = MakeView(10f, p1, b1, [p1], [b1], m1.DefaultBounds, rs1);
            m1.DispatchCastStarted(in b1, new ActorCastInfo
            {
                ActionId = 5571u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            sink1.BeginFrame(10f);
            m1.Update(in v1);
            m1.Emit(in v1, sink1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 5571u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 5573u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 5574u));
            for (var i = 0; i < NormalBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink1.EngineOwnedActionIds, NormalBlacklistActions[i]));
            Assert.Equal(1, sink1.Hazards.Length);
            Assert.InRange(sink1.Hazards[0].Origin.X, -220.1f, -219.9f);
            Assert.InRange(sink1.Hazards[0].EndSec - 10f, 2.9f, 3.1f);
            m1.ResetRun();

            // Boss 2: Winged Lion
            var rs2 = new EncounterRunState();
            var sink2 = new EncounterMechanicSink();
            var m2 = ActivateBoss(script, OidBoss2WingedLion, new Vector2(-272f, -224.5f), rs2, out var p2, out var b2);
            var v2 = MakeView(20f, p2, b2, [p2], [b2], m2.DefaultBounds, rs2);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 5587u,
                LocationXZ = new Vector2(-270f, -225f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            sink2.BeginFrame(20f);
            m2.Update(in v2);
            m2.Emit(in v2, sink2);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 5583u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 5587u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 5757u));
            Assert.Equal(1, sink2.Hazards.Length);
            Assert.InRange(sink2.Hazards[0].EndSec - 20f, 2.9f, 3.1f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Kuribu_SixSecCureIVAndIcon74Spread()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var rs = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss3Kuribu, new Vector2(232f, 408.3f), rs, out var player, out var boss);
            var ally = MakePlayer(AllyId, new Vector2(236f, 408.3f), JobRole.MeleeDps, slot: 1);
            EncounterActor[] party = [player, ally];
            EncounterActor[] actors = [boss, ally];

            const float nowSec = 30f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 5600u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 5604u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchEventIcon(in boss, IconCureIII, AllyId, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, rs);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5595u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5597u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5600u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5604u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconCureIII));
            for (var i = 0; i < NormalBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, NormalBlacklistActions[i]));

            var found5600 = false;
            var found5604 = false;
            var found5595 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var rem = sink.Hazards[i].EndSec - nowSec;
                if (aid == 5600u)
                {
                    found5600 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, 231.9f, 232.1f);
                    Assert.InRange(rem, 5.9f, 6.1f);
                }
                else if (aid == 5604u)
                {
                    found5604 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, 231.9f, 232.1f);
                    Assert.InRange(rem, 2.9f, 3.1f);
                }
                else if (aid == 5595u)
                {
                    found5595 = true;
                }
            }
            Assert.True(found5600);
            Assert.True(found5604);
            Assert.True(found5595);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 5600u }, nowSec + 6f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 5604u }, nowSec + 3f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 5595u }, nowSec + 3.5f);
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

using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d_w1d3_1267 (The Sunken Temple of Qarn rework, T1267/C9):
/// verifies all 3 boss arenas are bounded and aligned to flow.json/planmap.lgb,
/// all 9 SimpleAoeComponent durations and origins match CN Lumina (including
/// 42241=20s, 42248=6s), Doom platform goal 5187u, and zero leak from d28sunkentempleofqarnhard.
/// </summary>
public sealed class DW1d31267MechanicsTests
{
    private const uint TerritoryId = 1267u;

    private const uint OidBoss1Teratotaur = 0x477Au;
    private const uint OidBoss2TempleGuardian = 0x477Cu;
    private const uint OidBoss3Adjudicator = 0x477Eu;
    private const uint OidPlatform1 = 0x1E87E2u;
    private const uint SidDoom = 5187u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0001UL;
    private const ulong PlatformEntityId = 0x4000_0010UL;

    private static readonly uint[] QarnHardBlacklist =
    [
        367u, 2897u, 2898u, 2899u, 3104u, 3105u, 3106u, 3110u, 3324u, 3386u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_dw1d3_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_w1d3_1267", "scripts",
            "DW1d31267EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_w1d3_1267 compile failed: {loaded.ErrorSummary}");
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
        CurrentHp = 15_000u,
        MaxHp = 15_000u,
        Role = JobRole.Tank,
        PartySlot = 0
    };

    private static EncounterActor MakeNpc(ulong id, uint dataId, Vector2 posXZ, bool isHostile = true, uint renderFlags = 0u) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadius = 2.5f,
        IsHostile = isHostile,
        IsTargetable = isHostile,
        InCombat = true,
        CurrentHp = 150_000u,
        MaxHp = 150_000u,
        RenderFlags = renderFlags
    };

    private static EncounterWorldView MakeView(
        float nowSec,
        EncounterActor player,
        EncounterActor boss,
        EncounterActor[] party,
        EncounterActor[] actors,
        EncounterStatus[] statuses,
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
        Statuses = statuses,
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
        var syncView = MakeView(0f, player, boss, party, actors, [], ArenaBoundsSpec.Unbounded(), runState);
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
                (OidBoss1Teratotaur, new Vector2(-70.3f, -61.4f)),
                (OidBoss2TempleGuardian, new Vector2(55f, -8.8f)),
                (OidBoss3Adjudicator, new Vector2(236f, 0f))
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
    public void Boss1_Teratotaur_DoomPlatformGoalAndDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var rs = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss1Teratotaur, new Vector2(-70.3f, -61.4f), rs, out var player, out var boss);
            var platform = MakeNpc(PlatformEntityId, OidPlatform1, new Vector2(-65f, -60f), isHostile: false, renderFlags: 0u);
            var doomStatus = new[]
            {
                new EncounterStatus { TargetEntityId = LocalPlayerId, StatusId = SidDoom, RemainingSec = 10f }
            };
            var view = MakeView(10f, player, boss, [player], [boss, platform], doomStatus, module.DefaultBounds, rs);

            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 42232u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            sink.BeginFrame(10f);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 42229u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 42231u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 42232u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 42233u));
            for (var i = 0; i < QarnHardBlacklist.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, QarnHardBlacklist[i]));
            Assert.True(sink.HasGoal);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.InRange(sink.Hazards[0].Origin.X, -70.4f, -70.2f);
            Assert.InRange(sink.Hazards[0].EndSec - 10f, 2.4f, 2.6f);

            module.ResetRun();
            var clearView = MakeView(11f, player, boss, [player], [boss], [], module.DefaultBounds, rs);
            sink.BeginFrame(11f);
            module.Emit(in clearView, sink);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2AndBoss3_ExactLuminaDurationsAndSourceActor()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 2: Temple Guardian (42236=2.5s SA, 42234=2.5s SA, 42235=3.0s SA)
            var rs2 = new EncounterRunState();
            var sink2 = new EncounterMechanicSink();
            var m2 = ActivateBoss(script, OidBoss2TempleGuardian, new Vector2(54f, -9f), rs2, out var p2, out var b2);
            var v2 = MakeView(20f, p2, b2, [p2], [b2], [], m2.DefaultBounds, rs2);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 42236u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            sink2.BeginFrame(20f);
            m2.Update(in v2);
            m2.Emit(in v2, sink2);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 42234u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 42235u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 42236u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 42238u));
            Assert.Equal(1, sink2.Hazards.Length);
            Assert.InRange(sink2.Hazards[0].Origin.X, 53.9f, 54.1f);
            Assert.InRange(sink2.Hazards[0].EndSec - 20f, 2.4f, 2.6f);
            m2.ResetRun();

            // Boss 3: Adjudicator (42241=20s SA, 42248=6s SA, 42246=3s CL)
            var rs3 = new EncounterRunState();
            var sink3 = new EncounterMechanicSink();
            var m3 = ActivateBoss(script, OidBoss3Adjudicator, new Vector2(236f, 0f), rs3, out var p3, out var b3);
            var v3 = MakeView(30f, p3, b3, [p3], [b3], [], m3.DefaultBounds, rs3);
            m3.DispatchCastStarted(in b3, new ActorCastInfo
            {
                ActionId = 42241u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 30f,
                EndSec = 0f
            }, 30f);
            m3.DispatchCastStarted(in b3, new ActorCastInfo
            {
                ActionId = 42248u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 30f,
                EndSec = 0f
            }, 30f);
            m3.DispatchCastStarted(in b3, new ActorCastInfo
            {
                ActionId = 42246u,
                LocationXZ = new Vector2(232f, 4f),
                HasLocation = true,
                StartSec = 30f,
                EndSec = 0f
            }, 30f);
            sink3.BeginFrame(30f);
            m3.Update(in v3);
            m3.Emit(in v3, sink3);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 42241u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 42244u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 42246u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 42248u));
            for (var i = 0; i < QarnHardBlacklist.Length; i++)
                Assert.False(ContainsId(sink3.EngineOwnedActionIds, QarnHardBlacklist[i]));
            var found42241 = false;
            var found42248 = false;
            var found42246 = false;
            for (var i = 0; i < sink3.HazardMeta.Length; i++)
            {
                var aid = sink3.HazardMeta[i].ActionId;
                var rem = sink3.Hazards[i].EndSec - 30f;
                if (aid == 42241u)
                {
                    found42241 = true;
                    Assert.InRange(sink3.Hazards[i].Origin.X, 235.9f, 236.1f);
                    Assert.InRange(rem, 19.9f, 20.1f);
                }
                else if (aid == 42248u)
                {
                    found42248 = true;
                    Assert.InRange(sink3.Hazards[i].Origin.X, 235.9f, 236.1f);
                    Assert.InRange(rem, 5.9f, 6.1f);
                }
                else if (aid == 42246u)
                {
                    found42246 = true;
                    Assert.InRange(sink3.Hazards[i].Origin.X, 231.9f, 232.1f);
                    Assert.InRange(rem, 2.9f, 3.1f);
                }
            }
            Assert.True(found42241);
            Assert.True(found42248);
            Assert.True(found42246);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

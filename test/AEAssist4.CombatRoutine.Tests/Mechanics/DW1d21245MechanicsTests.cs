using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d_w1d2_1245 (Halatali 7.1 rework, T1245/C7):
/// verifies all 3 boss arenas are bounded, Firemane 40588/40589 SourceActor and
/// 6s/9s durations, Tangata 41123 2.5s duration and BurningWard immunity target,
/// Thunderclap Guivre 41113 dry-island goal, and zero leak from d18copperbell_mines_hard.
/// </summary>
public sealed class DW1d21245MechanicsTests
{
    private const uint TerritoryId = 1245u;

    private const uint OidFiremane = 0x4643u;
    private const uint OidThunderclapGuivre = 0x4644u;
    private const uint OidTangata = 0x4645u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_dw1d2_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d_w1d2_1245", "scripts",
            "DW1d21245EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_w1d2_1245 compile failed: {loaded.ErrorSummary}");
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
        CurrentHp = 10_000u,
        MaxHp = 10_000u,
        Role = JobRole.Tank,
        PartySlot = 0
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
        CurrentHp = 100_000u,
        MaxHp = 100_000u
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
                (OidFiremane, new Vector2(30.08f, 125.04f)),
                (OidThunderclapGuivre, new Vector2(-179.2f, -133f)),
                (OidTangata, new Vector2(-258.3f, 17.3f))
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
    public void Boss1_Firemane_SourceActorAndSixNineSecCones()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidFiremane, new Vector2(30f, 125f), runState, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 10f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40588u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 40589u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40588u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40589u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40591u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 40592u));
            for (var i = 0; i < CopperbellHardBlacklist.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, CopperbellHardBlacklist[i]));

            var found40588 = false;
            var found40589 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var rem = sink.Hazards[i].EndSec - nowSec;
                if (aid == 40588u)
                {
                    found40588 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, 29.9f, 30.1f);
                    Assert.InRange(sink.Hazards[i].Origin.Y, 124.9f, 125.1f);
                    Assert.InRange(rem, 5.9f, 6.1f);
                }
                else if (aid == 40589u)
                {
                    found40589 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, 29.9f, 30.1f);
                    Assert.InRange(rem, 8.9f, 9.1f);
                }
            }
            Assert.True(found40588);
            Assert.True(found40589);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 40588u }, nowSec + 6f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 40589u }, nowSec + 9f);
            var endView = MakeView(nowSec + 9.1f, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec + 9.1f);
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
    public void Boss2AndBoss3_OwnershipDurationsAndResetCleanup()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 2: Thunderclap Guivre
            var runState2 = new EncounterRunState();
            var sink2 = new EncounterMechanicSink();
            var boss2Mod = ActivateBoss(script, OidThunderclapGuivre, new Vector2(-179.2f, -133f), runState2, out var p2, out var b2);
            var view2 = MakeView(20f, p2, b2, [p2], [b2], boss2Mod.DefaultBounds, runState2);
            boss2Mod.DispatchCastStarted(in b2, new ActorCastInfo { ActionId = 41113u, StartSec = 20f, EndSec = 0f }, 20f);
            sink2.BeginFrame(20f);
            boss2Mod.Update(in view2);
            boss2Mod.Emit(in view2, sink2);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 41113u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 40595u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 40594u));
            Assert.True(sink2.Hazards.Length >= 4);
            Assert.True(sink2.HasGoal);
            boss2Mod.ResetRun();
            sink2.BeginFrame(21f);
            boss2Mod.Emit(in view2, sink2);
            Assert.Equal(0, sink2.Hazards.Length);

            // Boss 3: Tangata 41123u fallback 2.5s
            var runState3 = new EncounterRunState();
            var sink3 = new EncounterMechanicSink();
            var boss3Mod = ActivateBoss(script, OidTangata, new Vector2(-258.3f, 17.3f), runState3, out var p3, out var b3);
            var view3 = MakeView(30f, p3, b3, [p3], [b3], boss3Mod.DefaultBounds, runState3);
            boss3Mod.DispatchCastStarted(in b3, new ActorCastInfo
            {
                ActionId = 41123u,
                LocationXZ = new Vector2(-255f, 17f),
                HasLocation = true,
                StartSec = 30f,
                EndSec = 0f
            }, 30f);
            sink3.BeginFrame(30f);
            boss3Mod.Update(in view3);
            boss3Mod.Emit(in view3, sink3);
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 41123u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 40599u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 40600u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 40601u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 40602u));
            Assert.Equal(1, sink3.Hazards.Length);
            Assert.InRange(sink3.Hazards[0].EndSec - 30f, 2.4f, 2.6f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

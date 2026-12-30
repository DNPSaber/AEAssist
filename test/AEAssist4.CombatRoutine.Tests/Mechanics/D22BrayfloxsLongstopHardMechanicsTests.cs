using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d22brayfloxslongstophard (Brayflox's Longstop Hard, T362/C20):
/// verifies all 3 boss arenas are bounded, explicit SimpleAoeComponent durations and
/// SourceActor origins (2182=3.5s, 1923=2.5s, 1921=3s, 1940=2s), boss-scoped cleaves
/// (1930/1931/1939), and zero cross-difficulty leak from d_s1d2_1041.
/// </summary>
public sealed class D22BrayfloxsLongstopHardMechanicsTests
{
    private const uint TerritoryId = 362u;

    private const uint OidBoss1Commander = 0xAE7u;
    private const uint OidBoss2Vangob = 0xAE9u;
    private const uint OidBoss2Add = 0xAEAu;
    private const uint OidBoss3Gobmachine = 0xAECu;
    private const uint OidBoss3Bomb = 0xAEDu;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0001UL;
    private const ulong AddEntityId = 0x4000_0002UL;

    private static readonly uint[] NormalBlacklistActions =
    [
        280u, 448u, 505u, 506u, 508u, 564u, 980u, 982u, 984u, 985u, 1041u, 28657u, 28658u, 28659u, 28660u, 29618u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d22blh_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d22brayfloxslongstophard", "scripts",
            "D22brayfloxslongstophardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"D22 Brayflox Hard compile failed: {loaded.ErrorSummary}");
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
        HitboxRadius = 2.5f,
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
                (OidBoss1Commander, new Vector2(114f, -26f)),
                (OidBoss2Vangob, new Vector2(-10f, -162f)),
                (OidBoss3Gobmachine, new Vector2(-28f, -238f))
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
    public void Boss1AndBoss2_ExplicitDurationsSourceActorAndScopedCleave()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 1: Illuminati Commander (2182=3.5s CL, 1923=2.5s SA)
            var rs1 = new EncounterRunState();
            var sink1 = new EncounterMechanicSink();
            var m1 = ActivateBoss(script, OidBoss1Commander, new Vector2(114f, -26f), rs1, out var p1, out var b1);
            var v1 = MakeView(10f, p1, b1, [p1], [b1], m1.DefaultBounds, rs1);
            m1.DispatchCastStarted(in b1, new ActorCastInfo
            {
                ActionId = 2182u,
                LocationXZ = new Vector2(118f, -22f),
                HasLocation = true,
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            m1.DispatchCastStarted(in b1, new ActorCastInfo
            {
                ActionId = 1923u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 10f,
                EndSec = 0f
            }, 10f);
            sink1.BeginFrame(10f);
            m1.Update(in v1);
            m1.Emit(in v1, sink1);
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 2182u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 1923u));
            for (var i = 0; i < NormalBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink1.EngineOwnedActionIds, NormalBlacklistActions[i]));
            var found2182 = false;
            var found1923 = false;
            for (var i = 0; i < sink1.HazardMeta.Length; i++)
            {
                var aid = sink1.HazardMeta[i].ActionId;
                var rem = sink1.Hazards[i].EndSec - 10f;
                if (aid == 2182u)
                {
                    found2182 = true;
                    Assert.InRange(rem, 3.4f, 3.6f);
                }
                else if (aid == 1923u)
                {
                    found1923 = true;
                    Assert.InRange(sink1.Hazards[i].Origin.X, 113.9f, 114.1f);
                    Assert.InRange(rem, 2.4f, 2.6f);
                }
            }
            Assert.True(found2182);
            Assert.True(found1923);
            m1.ResetRun();

            // Boss 2: Magitek Vangob G-III (1921=3.0s CL, 1940=2.0s SA, cleave 1939 scoped to 0xAE9u)
            var rs2 = new EncounterRunState();
            var sink2 = new EncounterMechanicSink();
            var m2 = ActivateBoss(script, OidBoss2Vangob, new Vector2(-10f, -162f), rs2, out var p2, out _);
            var ally2 = MakePlayer(AllyId, new Vector2(-4f, -162f), JobRole.MeleeDps, slot: 1);
            var b2 = MakeNpc(BossEntityId, OidBoss2Vangob, new Vector2(-10f, -162f), targetId: AllyId);
            var add2 = MakeNpc(AddEntityId, OidBoss2Add, new Vector2(-20f, -162f), targetId: AllyId);
            var v2 = MakeView(20f, p2, b2, [p2, ally2], [b2, ally2, add2], m2.DefaultBounds, rs2);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 1940u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            m2.DispatchCastStarted(in b2, new ActorCastInfo
            {
                ActionId = 1921u,
                LocationXZ = new Vector2(-8f, -160f),
                HasLocation = true,
                StartSec = 20f,
                EndSec = 0f
            }, 20f);
            sink2.BeginFrame(20f);
            m2.Update(in v2);
            m2.Emit(in v2, sink2);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 1918u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 1921u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 1924u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 1939u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 1940u));
            Assert.True(ContainsId(sink2.EngineOwnedHeadmarkerIds, 1u));
            var count1939 = 0;
            var found1940 = false;
            var found1921 = false;
            for (var i = 0; i < sink2.HazardMeta.Length; i++)
            {
                var aid = sink2.HazardMeta[i].ActionId;
                if (aid == 1939u) count1939++;
                else if (aid == 1940u)
                {
                    found1940 = true;
                    Assert.InRange(sink2.Hazards[i].Origin.X, -10.1f, -9.9f);
                    Assert.InRange(sink2.Hazards[i].EndSec - 20f, 1.9f, 2.1f);
                }
                else if (aid == 1921u)
                {
                    found1921 = true;
                    Assert.InRange(sink2.Hazards[i].EndSec - 20f, 2.9f, 3.1f);
                }
            }
            Assert.Equal(1, count1939); // Only boss 0xAE9u, NOT add 0xAEAu
            Assert.True(found1940);
            Assert.True(found1921);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Gobmachine_CleavesScopedStrictlyToBossOid()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var rs = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss3Gobmachine, new Vector2(-28f, -238f), rs, out var player, out _);
            var ally = MakePlayer(AllyId, new Vector2(-20f, -238f), JobRole.MeleeDps, slot: 1);
            var boss = MakeNpc(BossEntityId, OidBoss3Gobmachine, new Vector2(-28f, -238f), targetId: AllyId);
            var bomb = MakeNpc(AddEntityId, OidBoss3Bomb, new Vector2(-35f, -238f), targetId: AllyId);
            var view = MakeView(30f, player, boss, [player, ally], [boss, ally, bomb], module.DefaultBounds, rs);

            sink.BeginFrame(30f);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1930u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1931u));
            for (var i = 0; i < NormalBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, NormalBlacklistActions[i]));

            var count1930 = 0;
            var count1931 = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 1930u) count1930++;
                else if (sink.HazardMeta[i].ActionId == 1931u) count1931++;
            }
            Assert.Equal(1, count1930);
            Assert.Equal(1, count1931);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

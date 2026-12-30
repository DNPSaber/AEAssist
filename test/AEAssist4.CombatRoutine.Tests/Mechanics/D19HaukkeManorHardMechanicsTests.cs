using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d19haukkemanorhard (Haukke Manor Hard, T350/C19):
/// verifies all 3 boss arenas are bounded (Boss 1 Unbounded removed), explicit
/// SimpleAoeComponent durations and SourceActor origins, manual registration of
/// Mitigation action 1762u, and zero cross-difficulty ID leak from d06haukke.
/// </summary>
public sealed class D19HaukkeManorHardMechanicsTests
{
    private const uint TerritoryId = 350u;

    private const uint OidBoss1Jester = 0x96Cu;
    private const uint OidBoss2Ash = 0x96Fu;
    private const uint OidBoss3Halicarnassus = 0x973u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0001UL;

    private static readonly uint[] NormalBlacklistActions =
    [
        489u, 705u, 855u, 860u, 1040u, 28645u, 28646u, 28648u, 28649u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d19hmh_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d19haukkemanorhard", "scripts",
            "D19haukkemanorhardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"D19 Haukke Manor Hard compile failed: {loaded.ErrorSummary}");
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
        CurrentHp = 20_000u,
        MaxHp = 20_000u,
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
        CurrentHp = 200_000u,
        MaxHp = 200_000u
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
                (OidBoss1Jester, new Vector2(-20.8f, 0.04f)),
                (OidBoss2Ash, new Vector2(-2f, 0.5f)),
                (OidBoss3Halicarnassus, new Vector2(0f, 0f))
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
    public void Boss2_Ash_SourceActorAndExactLuminaDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss2Ash, new Vector2(-2f, 0.5f), runState, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 10f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 1706u,
                LocationXZ = new Vector2(40f, 40f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 1704u,
                LocationXZ = new Vector2(3f, 2f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1701u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1704u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1706u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1708u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1709u));
            for (var i = 0; i < NormalBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, NormalBlacklistActions[i]));

            var found1706 = false;
            var found1704 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 1706u)
                {
                    found1706 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, -2.1f, -1.9f);
                    Assert.InRange(sink.Hazards[i].Origin.Y, 0.4f, 0.6f);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.9f, 3.1f);
                }
                else if (aid == 1704u)
                {
                    found1704 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, 2.9f, 3.1f);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 0.9f, 1.1f);
                }
            }
            Assert.True(found1706);
            Assert.True(found1704);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 1706u }, nowSec + 3f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 1704u }, nowSec + 1f);
            var endView = MakeView(nowSec + 3.1f, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec + 3.1f);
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
    public void Boss3_Halicarnassus_OwnsMitigation1762AndDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateBoss(script, OidBoss3Halicarnassus, new Vector2(0f, 0f), runState, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 20f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 1714u,
                LocationXZ = new Vector2(5f, 5f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 1717u,
                LocationXZ = new Vector2(-5f, 5f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 1716u,
                LocationXZ = new Vector2(30f, 30f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1762u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1714u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1715u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1716u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1717u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1719u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1720u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1721u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1722u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1724u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 854u));
            for (var i = 0; i < NormalBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, NormalBlacklistActions[i]));

            var found1714 = false;
            var found1717 = false;
            var found1716 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var rem = sink.Hazards[i].EndSec - nowSec;
                if (aid == 1714u)
                {
                    found1714 = true;
                    Assert.InRange(rem, 2.4f, 2.6f);
                }
                else if (aid == 1717u)
                {
                    found1717 = true;
                    Assert.InRange(rem, 3.4f, 3.6f);
                }
                else if (aid == 1716u)
                {
                    found1716 = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, -0.1f, 0.1f);
                    Assert.InRange(rem, 2.9f, 3.1f);
                }
            }
            Assert.True(found1714);
            Assert.True(found1717);
            Assert.True(found1716);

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
}

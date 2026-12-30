using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d09saintmociannesarboretum (Saint Mocianne's Arboretum, T511/C41):
/// verifies all 6 modules are bounded (zero Unbounded), explicit SimpleAoeComponent durations
/// and SourceActor origins, FFLogs-verified tether 47u and headmarker 43u ownership,
/// and isolation from Saint Mocianne's Arboretum (Hard) IDs.
/// </summary>
public sealed class D09SaintMociannesMechanicsTests
{
    private const uint TerritoryId = 511u;

    private const uint OidMalboroTerra = 0x141Fu;
    private const uint OidBoss1RoseGarden = 0x142Fu;
    private const uint OidVelveteenAnt = 0x1423u;
    private const uint OidBoss2QueenHawk = 0x1432u;
    private const uint OidTangledNarbrooi = 0x142Au;
    private const uint OidBoss3Belladonna = 0x1434u;

    private const uint TetherGuard = 47u;
    private const uint IconPetalStorm = 43u;

    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0001UL;

    private static readonly uint[] HardBlacklistActions =
    [
        11848u, 11850u, 12576u, 12586u, 12590u, 12595u, 12601u, 12607u, 12828u, 13196u, 13216u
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d09sma_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d09saintmociannesarboretum", "scripts",
            "D09saintmociannesarboretumEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"D09 Saint Mociannes compile failed: {loaded.ErrorSummary}");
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

    private static EncounterActor MakeNpc(ulong id, uint dataId, Vector2 posXZ, float facingRad = 0f) => new()
    {
        EntityId = id,
        DataId = dataId,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRad = facingRad,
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
    public void AllSixModules_HaveBoundedNonOverlappingArenas()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            (uint DataId, Vector2 SampleXZ)[] cases =
            [
                (OidMalboroTerra, new Vector2(83f, 49f)),
                (OidBoss1RoseGarden, new Vector2(0f, -82.146f)),
                (OidVelveteenAnt, new Vector2(-120f, -159f)),
                (OidBoss2QueenHawk, new Vector2(-267.99f, -134f)),
                (OidTangledNarbrooi, new Vector2(-100f, -10f)),
                (OidBoss3Belladonna, new Vector2(0f, 0f))
            ];

            foreach (var (dataId, sampleXZ) in cases)
            {
                var module = ActivateModule(script, dataId, sampleXZ, new EncounterRunState(), out _, out _);
                Assert.NotEqual(ArenaShape.Unbounded, module.DefaultBounds.Shape);
                var bounds = module.DefaultBounds.ToArenaBounds();
                Assert.False(bounds.IsUnbounded);
                Assert.True(bounds.ContainsRawPoint(sampleXZ), $"Module 0x{dataId:X4} should contain {sampleXZ}.");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1_RoseGarden_SourceActorAndFiveSecFallback()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateModule(script, OidBoss1RoseGarden, new Vector2(0f, -82.146f), runState, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 10f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 5333u,
                LocationXZ = new Vector2(50f, 50f),
                HasLocation = true,
                RotationRad = 0f,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5333u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5228u));
            for (var i = 0; i < HardBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, HardBlacklistActions[i]));

            var found = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 5333u)
                {
                    found = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.InRange(sink.Hazards[i].Origin.X, -0.1f, 0.1f);
                    Assert.InRange(sink.Hazards[i].Origin.Y, -82.25f, -82.05f);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 4.9f, 5.1f);
                }
            }
            Assert.True(found);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 5333u }, nowSec + 5f);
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
    public void Boss2_QueenHawk_TetherOwnershipAndTwoPointFiveSecRect()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateModule(script, OidBoss2QueenHawk, new Vector2(-267.99f, -134f), runState, out var player, out var boss);
            EncounterActor[] party = [player];
            EncounterActor[] actors = [boss];

            const float nowSec = 20f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 5240u,
                LocationXZ = new Vector2(0f, 0f),
                HasLocation = true,
                RotationRad = 0f,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5240u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5243u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5236u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5237u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherGuard));
            for (var i = 0; i < HardBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, HardBlacklistActions[i]));

            var found = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 5240u)
                {
                    found = true;
                    Assert.InRange(sink.Hazards[i].Origin.X, -268.1f, -267.85f);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.4f, 2.6f);
                }
            }
            Assert.True(found);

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
    public void Boss3_Belladonna_DonutSourceActorAndIcon43Spread()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var runState = new EncounterRunState();
            var sink = new EncounterMechanicSink();
            var module = ActivateModule(script, OidBoss3Belladonna, new Vector2(0f, 0f), runState, out var player, out var boss);
            var ally = MakePlayer(AllyId, new Vector2(5f, 0f), JobRole.MeleeDps, slot: 1);
            EncounterActor[] party = [player, ally];
            EncounterActor[] actors = [boss, ally];

            const float nowSec = 30f;
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 5215u,
                LocationXZ = new Vector2(20f, 20f),
                HasLocation = true,
                StartSec = nowSec,
                EndSec = 0f
            }, nowSec);
            module.DispatchEventIcon(in boss, IconPetalStorm, AllyId, nowSec);

            var view = MakeView(nowSec, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec);
            module.Update(in view);
            module.Emit(in view, sink);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5215u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5216u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5218u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5219u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 5221u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPetalStorm));
            for (var i = 0; i < HardBlacklistActions.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, HardBlacklistActions[i]));

            var foundDonut = false;
            var foundSpread = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 5215u)
                {
                    foundDonut = true;
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.InRange(sink.Hazards[i].Origin.X, -0.1f, 0.1f);
                    Assert.InRange(sink.Hazards[i].Origin.Y, -0.1f, 0.1f);
                    Assert.InRange(sink.Hazards[i].Param1, 39.9f, 40.1f);
                    Assert.InRange(sink.Hazards[i].Param2, 8.9f, 9.1f);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 3.9f, 4.1f);
                }
                else if (sink.HazardMeta[i].ActionId == 5218u)
                {
                    foundSpread = true;
                }
            }
            Assert.True(foundDonut);
            Assert.True(foundSpread);

            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 5215u }, nowSec + 4f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 5218u }, nowSec + 3.2f);
            var endView = MakeView(nowSec + 4.1f, player, boss, party, actors, module.DefaultBounds, runState);
            sink.BeginFrame(nowSec + 4.1f);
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

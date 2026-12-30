using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 炼狱之章第 3 狱零式（p7sagdistis，Territory 1086）三岛与桥梁 ComplexPolygonArena 回归测试：
/// 验证外桥与中心 Y 桥激活后，三座岛屿圆心与场地中心点均不会被内部缝边截断导致 ContainsPlayer 误判为场外。
/// </summary>
public sealed class P7SAgdistisMechanicsTests
{
    private const uint TerritoryP7S = 1086u;
    private const uint BossDataId = 0x3A2Du;
    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong BossEntityId = 0x40000100UL;

    private static readonly Vector2 CenterNW = new(85.71058f, 91.75f);
    private static readonly Vector2 CenterS = new(100f, 116.5f);
    private static readonly Vector2 CenterNE = new(114.28942f, 91.75f);
    private static readonly Vector2 ArenaCenter = new(100f, 100f);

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

    private static EncounterScriptLoadResult LoadP7SScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p7s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p7sagdistis", "scripts", "P7sagdistisEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p7sagdistis script compile failed: {loaded.ErrorSummary}");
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

    private static void Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        CombatEvent[] events)
    {
        var boss = new EntitySnapshot(
            ObjectId: BossEntityId,
            DataId: BossDataId,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(100f, 0f, 80f),
            HitboxRadiusYalms: 10f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 1_000_000u,
            MaxHp: 1_000_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: LocalPlayerId)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP7S, frameIndex++),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Paladin, 90, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = new[] { boss },
            Party = new[]
            {
                new PartyMemberSnapshot(0, LocalPlayerId, JobId.Paladin, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
    }

    private static CombatEvent MakeMapEffect(long nowMs, uint index, uint state, uint seq) =>
        new(CombatEventKind.MapEffect, 0UL, state, nowMs, 1, seq, AuxiliaryValue: index);

    [Fact]
    public void SplitArena_OuterAndCenterBridges_KeepIslandCentersAndCenterHubWalkable()
    {
        using var loaded = LoadP7SScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1u;

            // P1: 20y circle.
            Step(module, tracker, sink, 1_000L, ref frameIdx, ArenaCenter, []);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            // Split islands (MapEffect index=0, state=0x00800040) without bridges.
            Step(module, tracker, sink, 2_000L, ref frameIdx, CenterS, [MakeMapEffect(2_000L, 0u, 0x00800040u, seq++)]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsPlayer(CenterNW));
            Assert.True(sink.ArenaBounds.ContainsPlayer(CenterS));
            Assert.True(sink.ArenaBounds.ContainsPlayer(CenterNE));
            Assert.False(sink.ArenaBounds.ContainsPlayer(ArenaCenter));

            // Activate N bridge (index=1) + EW bridges (index=2): island centers must remain deeply walkable.
            Step(module, tracker, sink, 3_000L, ref frameIdx, CenterS,
            [
                MakeMapEffect(3_000L, 1u, 0x00020001u, seq++),
                MakeMapEffect(3_000L, 2u, 0x00020001u, seq++)
            ]);
            foreach (var center in new[] { CenterNW, CenterS, CenterNE })
            {
                Assert.True(sink.ArenaBounds.ContainsPlayer(center), $"Island center {center} must stay walkable with outer bridges.");
                Assert.True(sink.ArenaBounds.SignedDistanceInside(center, applyPlayerInset: true) > 5f);
            }
            Assert.True(sink.ArenaBounds.ContainsPlayer((CenterNW + CenterNE) * 0.5f));
            Assert.True(sink.ArenaBounds.ContainsPlayer((CenterNW + CenterS) * 0.5f));
            Assert.True(sink.ArenaBounds.ContainsPlayer((CenterNE + CenterS) * 0.5f));
            Assert.False(sink.ArenaBounds.ContainsPlayer(ArenaCenter));

            // Activate center Y-bridge (index=6): ArenaCenter + all 3 island centers + arm midpoints must be walkable; void gaps stay out.
            Step(module, tracker, sink, 4_000L, ref frameIdx, ArenaCenter, [MakeMapEffect(4_000L, 6u, 0x00020001u, seq++)]);
            foreach (var center in new[] { CenterNW, CenterS, CenterNE })
            {
                Assert.True(sink.ArenaBounds.ContainsPlayer(center), $"Island center {center} must stay walkable with center Y-bridge.");
                Assert.True(sink.ArenaBounds.SignedDistanceInside(center, applyPlayerInset: true) > 5f);
            }
            Assert.True(sink.ArenaBounds.ContainsPlayer(ArenaCenter), "ArenaCenter must be walkable when center Y-bridge is active.");
            Assert.True(sink.ArenaBounds.SignedDistanceInside(ArenaCenter, applyPlayerInset: true) > 3f);
            // Midpoints of the 3 center-bridge spans (between ArenaCenter and the island rims at 6.5y).
            Assert.True(sink.ArenaBounds.ContainsPlayer(ArenaCenter + (Vector2.Normalize(CenterNW - ArenaCenter) * 3.25f)));
            Assert.True(sink.ArenaBounds.ContainsPlayer(ArenaCenter + (Vector2.Normalize(CenterS - ArenaCenter) * 3.25f)));
            Assert.True(sink.ArenaBounds.ContainsPlayer(ArenaCenter + (Vector2.Normalize(CenterNE - ArenaCenter) * 3.25f)));
            // Void gap between N bridge and center Y-bridge remains non-walkable.
            Assert.False(sink.ArenaBounds.ContainsPlayer(new Vector2(100f, 82f)));

            // ResetRun restores P1 circle.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 5_000L, ref frameIdx, ArenaCenter, []);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}

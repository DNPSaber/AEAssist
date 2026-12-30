using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression test for FRU (Futures Rewritten Ultimate, Territory 1238) P2 Light Rampant:
/// verifies OnUntethered accepts TetherBroken with TetherId == 0u and clears stale chain links.
/// </summary>
public sealed class FruLightRampantUntetherRegressionTests
{
    private const uint TerritoryFru = 1238u;
    private const uint TetherLightRampantChains = 110u;
    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;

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

    [Fact]
    public void LightRampant_OnUntetheredWithZeroTetherId_ClearsChainLinkAndStopsEmittingStretchGoal()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae4_fru_lr_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "fru", "scripts", "FruEncounterScript.cs");
            var compiler = new EncounterScriptCompiler();
            using var loaded = compiler.CompileFromFiles([scriptPath], tempDir);
            Assert.True(loaded.Succeeded, $"FRU script compile failed: {loaded.ErrorSummary}");
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var playerPos = new Vector2(100f, 92f);
            var allyPos = new Vector2(100f, 100f);

            var playerSnap = new PlayerSnapshot(
                LocalPlayerId, JobId.Paladin, 100, new Vector3(playerPos.X, 0f, playerPos.Y), 0f,
                200_000u, 200_000u, 10_000u, 10_000u, false, false, null, null, false, true, null)
            { Role = JobRole.Tank };

            EntitySnapshot[] entities =
            [
                new(AllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(allyPos.X, 0f, allyPos.Y), 0.5f, 0f,
                    false, false, null, null, true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
                { ObjectKind = EntityObjectKind.Player }
            ];
            PartyMemberSnapshot[] party =
            [
                new(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, AllyId, JobId.Sage, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            ];

            // 1) Tether link established between local player and ally -> must emit Light Rampant coupled band & LR-CHAIN marker.
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(50_000L, TerritoryFru, 1UL),
                Player = playerSnap,
                Entities = entities,
                Party = party,
                Statuses = Array.Empty<StatusSnapshot>(),
                Events = new CombatEventBatch(49_984L, 50_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.Tether, LocalPlayerId, TetherLightRampantChains, 50_000L, 4, 1UL, TargetObjectId: AllyId) })
            };
            var w1 = tracker.ProcessFrame(in f1, activeModule: module);
            sink.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink);
            Assert.Equal(1, sink.CoupledBands.Length);

            // 2) TetherBroken arrives with TetherId == 0u -> must clear link and stop emitting coupled band.
            var f2 = new CombatFrame
            {
                Header = new CombatFrameHeader(52_000L, TerritoryFru, 2UL),
                Player = playerSnap,
                Entities = entities,
                Party = party,
                Statuses = Array.Empty<StatusSnapshot>(),
                Events = new CombatEventBatch(51_984L, 52_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.TetherBroken, LocalPlayerId, 0u, 52_000L, 4, 2UL, TargetObjectId: 0UL) })
            };
            var w2 = tracker.ProcessFrame(in f2, activeModule: module);
            sink.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, sink);
            Assert.Equal(0, sink.CoupledBands.Length);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}

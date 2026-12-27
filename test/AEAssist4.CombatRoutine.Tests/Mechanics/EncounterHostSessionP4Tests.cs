using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// P4 回归测试：验证 <see cref="MechanicsCoordinator"/> 以 <c>RuntimeSessionId</c>（而非 <c>SampledAtMs</c>）
/// 驱动 <see cref="EncounterHost"/> 会话绑定，仅在 <c>RuntimeSessionId</c> 或 <c>TerritoryId</c> 变化时重置。
/// </summary>
public sealed class EncounterHostSessionP4Tests
{
    private const uint HaukkeManorTerritoryId = 1040u;
    private const uint AlternateTerritoryId = 1038u;
    private const string SentinelKey = "p4_session_sentinel";

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official", "duties");
    }

    [Fact]
    public void MechanicsCoordinatorKeepsEncounterHostBoundAcrossAdvancingSampledAtMsAndResetsOnSessionOrTerritoryChange()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = FindDutiesDirectory();

        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-p4-session-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: cacheDir);
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(data: new MockMemApiData()),
                new MechanicsSolveDispatcher(config, clock),
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            static CombatFrame MakeFrame(long sampledAtMs, ulong sessionId, uint territoryId) => new()
            {
                Header = new CombatFrameHeader
                {
                    SampledAtMs = sampledAtMs,
                    RuntimeSessionId = sessionId
                },
                Encounter = new EncounterSnapshot
                {
                    TerritoryId = territoryId
                },
                Player = new PlayerSnapshot
                {
                    ObjectId = 1UL,
                    PositionYalms = Vector3.Zero,
                    InCombat = true
                }
            };

            // Initial frame binds session 100 on territory 1040.
            var f1 = MakeFrame(1_000L, 100UL, HaukkeManorTerritoryId);
            coordinator.OnCombatFrame(in f1, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal("d06haukke", host.ActiveDutyKey);

            // Stamp private RunState sentinel; if SwitchDuty ran on advancing SampledAtMs it would wipe it.
            Assert.True(host.RunState.SetInt64(SentinelKey, 42L));

            // Advance SampledAtMs repeatedly under the SAME RuntimeSessionId and TerritoryId.
            var f2 = MakeFrame(1_100L, 100UL, HaukkeManorTerritoryId);
            coordinator.OnCombatFrame(in f2, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal(42L, host.RunState.GetInt64(SentinelKey));
            Assert.Equal("d06haukke", host.ActiveDutyKey);

            var f3 = MakeFrame(2_500L, 100UL, HaukkeManorTerritoryId);
            coordinator.OnCombatFrame(in f3, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal(42L, host.RunState.GetInt64(SentinelKey));
            Assert.Equal("d06haukke", host.ActiveDutyKey);

            // Changing RuntimeSessionId on the same territory MUST reset EncounterHost RunState.
            var f4 = MakeFrame(2_600L, 101UL, HaukkeManorTerritoryId);
            coordinator.OnCombatFrame(in f4, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal(0L, host.RunState.GetInt64(SentinelKey));
            Assert.Equal("d06haukke", host.ActiveDutyKey);

            // Stamp again, then verify changing TerritoryId also resets EncounterHost RunState.
            Assert.True(host.RunState.SetInt64(SentinelKey, 99L));
            var f5 = MakeFrame(2_700L, 101UL, AlternateTerritoryId);
            coordinator.OnCombatFrame(in f5, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal(0L, host.RunState.GetInt64(SentinelKey));
            Assert.NotEqual("d06haukke", host.ActiveDutyKey);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, recursive: true);
        }
    }
}

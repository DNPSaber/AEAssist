using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

// Run the duty script, party assignment and mobility planner against the same party snapshots.
public sealed class M9nVampFataleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AetherialManipulationDoesNotAbandonTheOnlyNorthEastSoaker(bool asyncSolver)
    {
        var config = new Configuration();
        config.Mechanics.Enabled = config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = asyncSolver;
        config.Mechanics.CustomDutiesDirectory = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties");
        var clock = new FixedClock();
        using var cache = new TemporaryDirectory();
        using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: cache.Path);
        Assert.True(host.PrewarmTerritoryForReplay(1320, TimeSpan.FromSeconds(30)));
        var channel = new MechanicsWorldHintsChannel();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(config, host, new AutoHazardSensor(new MockMemApiData()),
            dispatcher, channel, new MechanicsUnplannedHitTracker());

        var northEast = new Vector2(104.997f, 83.970f);
        var southWest = new Vector2(94.987f, 95.995f);
        Tick(276_364, new(101.858f, 97.779f), new(105.759f, 98.854f), new(103.686f, 99.678f), new(100.206f, 99.138f),
            new(100.206f, 101.579f), new(103.656f, 97.883f), new(100.267f, 97.307f), new(100.877f, 99.748f));
        Tick(279_617, new(104.733f, 85.322f), new(107.652f, 97.246f), new(107.358f, 95.965f), new(101.064f, 96.947f),
            new(94.744f, 97.613f), new(96.265f, 95.294f), new(97.470f, 95.077f), new(101.319f, 95.664f));
        AssertStaysInTower();
        Tick(281_666, new(104.835f, 82.840f), new(106.796f, 88.893f), new(107.530f, 100.694f), new(94.358f, 97.556f),
            new(95.157f, 97.212f), new(96.056f, 98.039f), new(97.124f, 95.964f), new(106.357f, 96.885f));
        AssertStaysInTower();

        void AssertStaysInTower()
        {
            Assert.Equal(GoalKind.PointAnchor, coordinator.LastEffectiveGoal.Kind);
            Assert.Equal(northEast, coordinator.LastEffectiveGoal.TargetPosition);
            Assert.True(coordinator.LastMobilityOptions.Count > 0);
            Assert.Equal(155u, coordinator.LastMobilityOptions[0].ActionId);
            var result = coordinator.PlannerRuntime.LastResult;
            Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
            Assert.True(Vector2.Distance(result.TargetPoint, northEast) <= 3f);
            Assert.False(result.PlannedMobility.HasAction);
            Assert.Null(coordinator.LastMobilityRequest);
            Assert.Equal(0UL, channel.LatestOutput.WorldHints.CasterMobility.RecommendedTeleportAllyObjectId);
        }

        void Tick(long now, params Vector2[] positions)
        {
            var party = positions.Select((p, i) => new PartyMemberSnapshot
            {
                Slot = (byte)(i + 1), ObjectId = (ulong)(i + 1), PositionYalms = new Vector3(p.X, 0, p.Y),
                IsDead = false, IsTargetable = true, HitboxRadiusYalms = 0.5f
            }).ToArray();
            var boss = new EntitySnapshot(100, 0x4ADCu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, 1) { IsBoss = true };
            EntitySnapshot Tower(ulong id, Vector2 p) => new(id, 9020, CombatEntityCategory.Hostile,
                new Vector3(p.X, 0, p.Y), 0.5f, 0f, false, true, 45883, 283_332 - now, false, true, false, true, 1, 1, 0, 0, id);
            CombatEvent[] events = now == 276_364
                ? [new(CombatEventKind.CastStarted, 101, 45883, now, 1, 1), new(CombatEventKind.CastStarted, 102, 45883, now, 1, 2)]
                : [];
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(now, 1320, 1),
                Encounter = new EncounterSnapshot { TerritoryId = 1320, DutyState = DutyState.InProgress, InCombat = true },
                Player = new PlayerSnapshot(1, JobId.BlackMage, 100, party[0].PositionYalms, 0f, 100_000, 100_000, 10_000, 10_000,
                    InCombat: true, IsDead: false) { Role = JobRole.MagicDps, PartyPosition = PartyPosition.D4 },
                Party = party,
                ActionStates = new ActionStateSnapshot[]
                {
                    new(BlackMageActions.AetherialManipulation.Key, Availability.Available, 155, 155, true, true,
                        10_000, 0, 1, 1, 0, 0, 800, null, 25f, ActionTargetCompatibility.Friendly, true, true)
                },
                CurrentTarget = new CurrentTargetSnapshot(100),
                Entities = new[] { boss, Tower(101, northEast), Tower(102, southWest) },
                Events = new CombatEventBatch(now - 16, now, new EventLoss(EventLossKind.Complete, null), events)
            };
            coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        }
    }

    private sealed class FixedClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0;
    }
}

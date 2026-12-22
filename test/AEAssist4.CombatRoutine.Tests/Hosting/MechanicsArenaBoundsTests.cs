using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>首领场地边界只在对应首领战内约束移动，用真实的静语庄园（1040）数据验证。</summary>
public sealed class MechanicsArenaBoundsTests
{
    private const uint HaukkeManorTerritoryId = 1040;

    // 实测卡住的位置：第一处小怪点，距第一个首领房中心约 46y。
    private static readonly Vector3 FirstPull = new(46.7f, 9.9f, 0.5f);

    // 第一个首领房东侧边界在 X≈22.1，此处越界不足 1y。
    private static readonly Vector3 JustOutsideFirstArena = new(22.6f, 0f, 0f);

    [Fact]
    public void TravellingOutsideCombatIsNotPulledTowardBossRoom()
    {
        using var rig = new Rig();

        Assert.False(rig.Step(FirstPull, inCombat: false).IsActive);
    }

    [Fact]
    public void FightingTrashIsNotPulledTowardBossRoom()
    {
        using var rig = new Rig();

        Assert.False(rig.Step(FirstPull, inCombat: true, Enemy(isBoss: false)).IsActive);
        Assert.False(rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: false)).IsActive);
    }

    [Fact]
    public void BossNearbyButNotEngagedDoesNotApplyBounds()
    {
        using var rig = new Rig();

        Assert.False(rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true, inCombat: false)).IsActive);
    }

    [Fact]
    public void BossFightInAnotherRoomIsNotPulledTowardFirstArena()
    {
        using var rig = new Rig();

        Assert.False(rig.Step(FirstPull, inCombat: true, Enemy(isBoss: true)).IsActive);
    }

    [Fact]
    public void PlayerAtArenaEdgeReturnsInsideDuringBossFight()
    {
        using var rig = new Rig();

        var request = rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));

        Assert.True(request.IsActive);
        Assert.True(request.TargetPoint3D.X < JustOutsideFirstArena.X);
    }

    [Fact]
    public void BoundsHoldWhileBossIsAwayAndEndWithCombat()
    {
        using var rig = new Rig();
        rig.Step(Vector3.Zero, inCombat: true, Enemy(isBoss: true));

        Assert.True(rig.Step(JustOutsideFirstArena, inCombat: true).IsActive);
        Assert.False(rig.Step(JustOutsideFirstArena, inCombat: false).IsActive);
        Assert.False(rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: false)).IsActive);
    }

    private static EntitySnapshot Enemy(bool isBoss, bool inCombat = true) => new()
    {
        ObjectId = 100,
        DataId = 100,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = Vector3.Zero,
        HitboxRadiusYalms = 1f,
        IsHostile = true,
        IsDead = false,
        IsTargetable = true,
        InCombat = inCombat,
        IsBoss = isBoss
    };

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "duties");
    }

    // 真实的避险协调器与副本数据，同步求解，逐帧推进。
    private sealed class Rig : IDisposable
    {
        private readonly MechanicsCoordinator _coordinator;
        private long _nowMs = 1_000;

        public Rig()
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = FindDutiesDirectory();
            var clock = new ZeroClock();
            Host = new EncounterHost(config, computeClock: clock);
            _coordinator = new MechanicsCoordinator(
                config,
                Host,
                new AutoHazardSensor(data: new AEAssist4.Simulator.Mocks.MockMemApiData()),
                new MechanicsSolveDispatcher(config, clock),
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());
        }

        private EncounterHost Host { get; }

        public MicroMovementRequest Step(Vector3 position, bool inCombat, params EntitySnapshot[] entities)
        {
            _nowMs += 100;
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader { SampledAtMs = _nowMs },
                Encounter = new EncounterSnapshot { TerritoryId = HaukkeManorTerritoryId },
                Player = new PlayerSnapshot { ObjectId = 1, PositionYalms = position, InCombat = inCombat },
                Entities = entities
            };
            _coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal("d06haukke", Host.ActiveDutyKey);
            return _coordinator.LatestMicroRequest;
        }

        public void Dispose() => _coordinator.Dispose();
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }
}

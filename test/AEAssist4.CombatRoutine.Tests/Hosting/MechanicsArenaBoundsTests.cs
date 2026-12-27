using System.Numerics;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>首领场地边界只在对应首领战内约束移动，并覆盖纯视觉辅助、异步管线、仲裁释放与调试投影。</summary>
public sealed class MechanicsArenaBoundsTests
{
    private const uint HaukkeManorTerritoryId = 1040;

    // 实测卡住的位置：第一处小怪点，距第一个首领房中心约 46y。
    private static readonly Vector3 FirstPull = new(46.7f, 9.9f, 0.5f);

    // 第一个首领房（D061ManorClaviger，中心 (0.3, 0.1)，halfWidth=21.8，halfDepth=14.6）东侧边界在 X=22.1，此处越界 0.6y（< EnterOutsideToleranceYalms 1.0y）。
    private static readonly Vector3 JustOutsideFirstArena = new(22.7f, 0f, 0f);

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
        Assert.True(request.HasActiveHazard);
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

    [Fact]
    public void PureVisualAssistModeSolvesSafeSpotWithoutSubmittingMicroMovement()
    {
        using var rig = new Rig(controlMovement: false, radarEnabled: true, sceneGuideEnabled: true);

        var request = rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));

        Assert.False(request.IsActive);
        Assert.False(request.HasActiveHazard);
        Assert.False(rig.Hints.IsMechanicsSolverActive);
        Assert.False(rig.Coordinator.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.VisualAssistOnly, rig.Coordinator.LastTakeoverReason);
        Assert.True(rig.Coordinator.TryGetSnapshot(out var snapshot));
        Assert.True(snapshot.NeedsMove);
        Assert.True(snapshot.TargetPointXZ.X < JustOutsideFirstArena.X);
        Assert.False(snapshot.IsControlMovementActive);
    }

    [Fact]
    public void ControlMovementMidFightToggleOffClearsHintsAndMicroRequest()
    {
        using var rig = new Rig(controlMovement: true, radarEnabled: true);

        var activeReq = rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));
        Assert.True(activeReq.IsActive);
        Assert.True(rig.Hints.IsMechanicsSolverActive);

        rig.Config.Mechanics.ControlMovement = false;
        var releasedReq = rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));

        Assert.False(releasedReq.IsActive);
        Assert.False(releasedReq.HasActiveHazard);
        Assert.False(rig.Hints.IsMechanicsSolverActive);
        Assert.True(rig.Coordinator.TryGetSnapshot(out var snapshot));
        Assert.True(snapshot.NeedsMove);
    }

    [Fact]
    public void AsyncSolverPipelineSubmitsAndProducesResult()
    {
        using var rig = new Rig(controlMovement: false, radarEnabled: true, asyncSolverEnabled: true);

        rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));
        var wait = new SpinWait();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (rig.Coordinator.GetSolveStats().CompletedSolveCount == 0 && stopwatch.ElapsedMilliseconds < 2_000)
            wait.SpinOnce();
        rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));

        var stats = rig.Coordinator.GetSolveStats();
        Assert.True(stats.IsAsyncThreadRunning);
        Assert.True(stats.LatestGeneration >= 1);
        Assert.True(stats.CompletedSolveCount >= 1);
        Assert.True(rig.Coordinator.TryGetSnapshot(out var snapshot));
        Assert.True(snapshot.NeedsMove);
        Assert.True(snapshot.TargetPointXZ.X < JustOutsideFirstArena.X);
    }

    [Fact]
    public void MechanicsDebugStateProviderProjectsAllCoreSections()
    {
        using var rig = new Rig(controlMovement: true, radarEnabled: true);
        rig.Step(JustOutsideFirstArena, inCombat: true, Enemy(isBoss: true));

        var arbiter = new MovementArbiter(new NoopMovement(), new NoopNavigation());
        var provider = new MechanicsDebugStateProvider(rig.Config, rig.Coordinator, arbiter);
        var root = new JsonObject();
        Assert.True(provider.Project("mechanics", root, DebugProjectionLimits.Default));
        Assert.NotNull(root["config"]);
        Assert.NotNull(root["engine"]);
        Assert.NotNull(root["arenaGate"]);
        Assert.NotNull(root["solver"]);
        Assert.NotNull(root["hazards"]);
        Assert.NotNull(root["slots"]);
        Assert.NotNull(root["movement"]);
        Assert.NotNull(root["unplannedHits"]);
        Assert.Equal("d06haukke", root["engine"]?["dutyKey"]?.GetValue<string>());
    }

    [Fact]
    public void MovementArbiterReleasesMicroOwnershipWithoutPreemptingMacro()
    {
        var arbiter = new MovementArbiter(new NoopMovement(), new NoopNavigation());
        var micro = new MicroMovementRequest(true, true, new Vector3(2f, 0f, 0f));
        var d1 = arbiter.Update(Vector3.Zero, in micro, MacroMovementRequest.None, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MicroSolver, d1.Owner);

        arbiter.ReleaseMicroOwnership();
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.Equal(MovementLockReason.Idle, arbiter.LastLockReason);

        var macro = new MacroMovementRequest(true, new Vector3(20f, 0f, 0f));
        var d2 = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.1f);
        Assert.Equal(MovementOwner.MacroNavex, d2.Owner);
        arbiter.ReleaseMicroOwnership();
        Assert.Equal(MovementOwner.MacroNavex, arbiter.Owner);
    }

    private static EntitySnapshot Enemy(bool isBoss, bool inCombat = true) => new()
    {
        ObjectId = 100,
        DataId = isBoss ? 0x110u : 100u,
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
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official", "duties");
    }

    // 真实的避险协调器与副本数据，逐帧推进。
    private sealed class Rig : IDisposable
    {
        private readonly string _scriptCacheDir;
        private long _nowMs = 1_000;

        public Rig(
            bool controlMovement = true,
            bool radarEnabled = false,
            bool sceneGuideEnabled = true,
            bool asyncSolverEnabled = false)
        {
            Config = new Configuration();
            Config.Mechanics.Enabled = true;
            Config.Mechanics.ControlMovement = controlMovement;
            Config.Mechanics.Radar.Enabled = radarEnabled;
            Config.Mechanics.Radar.ShowWorld3DOverlay = sceneGuideEnabled;
            Config.Mechanics.AsyncSolverEnabled = asyncSolverEnabled;
            Config.Mechanics.CustomDutiesDirectory = FindDutiesDirectory();
            _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-arena-bounds-cache-" + Guid.NewGuid().ToString("N"));
            var clock = new ZeroClock();
            Host = new EncounterHost(Config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Host.PrewarmTerritoryForReplay(HaukkeManorTerritoryId, TimeSpan.FromSeconds(30));
            Hints = new MechanicsWorldHintsChannel();
            Coordinator = new MechanicsCoordinator(
                Config,
                Host,
                new AutoHazardSensor(data: new AEAssist4.Simulator.Mocks.MockMemApiData()),
                new MechanicsSolveDispatcher(Config, clock),
                Hints,
                new MechanicsUnplannedHitTracker());
        }

        public Configuration Config { get; }
        public MechanicsWorldHintsChannel Hints { get; }
        public MechanicsCoordinator Coordinator { get; }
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
            Coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
            Assert.Equal("d06haukke", Host.ActiveDutyKey);
            return Coordinator.LatestMicroRequest;
        }

        public void Dispose()
        {
            Coordinator.Dispose();
            Host.Dispose();
            try
            {
                if (Directory.Exists(_scriptCacheDir))
                    Directory.Delete(_scriptCacheDir, recursive: true);
            }
            catch
            {
                // 忽略临时脚本缓存目录清理时的延迟释放。
            }
        }
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class NoopMovement : IMemApiMovement
    {
        public bool IsOverrideActive => false;
        public Vector3? DesiredDirection => null;
        public Vector3? DesiredDestination => null;
        public void MoveInDirection(Vector3 worldDirection) { }
        public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f) { }
        public void SetFacing(float radians) { }
        public void Stop() { }
        public bool TryJump() => false;
        public float? GetMovementSpeed() => 6.0f;
        public bool IsManualMovementActive() => false;
    }

    private sealed class NoopNavigation : IMemApiNavigation
    {
        public bool IsAvailable => false;
        public long SessionEpoch => 0;
        public bool IsGroundReady => false;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => false;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => null;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => false;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => false;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => 0;
        public bool PlanCancel(ulong planId) => false;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => null;
        public void PlanRelease(ulong planId) { }
    }
}

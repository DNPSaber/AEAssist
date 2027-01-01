using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulator.Mocks;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 动态地形三层方案 Wave 2 宿主运行时端到端集成测试：
/// 覆盖无界场地零脚本防跳崖、有限场地破洞硬否决与孤岛连通性、地块恢复、稳态零射线与预算限流、
/// <c>trust.terrain.diff</c> 差分日志、<c>trust.arena_mismatch</c> 告警与 Debug RPC <c>mechanics.dynamicFloor</c> 投影。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class DynamicTerrainIntegrationTests : IDisposable
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong BossId = 1073778247UL;
    private const uint TestTerritoryId = 1314u;

    private readonly string _tempDir;

    public DynamicTerrainIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-dynamic-terrain-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class TestClock : IClock, MechanicsIComputeClock
    {
        public long ElapsedMs { get; set; } = 1_000L;
        public long ElapsedMicroseconds
        {
            get => ElapsedMs * 1_000L;
            set => ElapsedMs = value / 1_000L;
        }
        public DateTimeOffset UtcNow => new(2026, 12, 25, 9, 30, 0, TimeSpan.Zero);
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

    private sealed class TestRig : IDisposable
    {
        public Configuration Config { get; }
        public TestClock Clock { get; } = new();
        public MockMemApiCollision Collision { get; } = new() { IsAvailable = true };
        public DynamicFloorGrid Grid { get; } = new();
        public DynamicFloorSampler Sampler { get; }
        public ArenaPhysicsValidator Validator { get; } = new();
        public EncounterHost EncounterHost { get; }
        public AutoHazardSensor HazardSensor { get; }
        public EncounterPerceptionPipeline Perception { get; }
        public MechanicsSolveDispatcher Dispatcher { get; }
        public MovementArbiter Arbiter { get; }
        public MechanicsWorldHintsChannel Hints { get; } = new();
        public MechanicsCoordinator Coordinator { get; }

        public TestRig(bool enableAsync = false)
        {
            Config = new Configuration();
            Config.Mechanics.Enabled = true;
            Config.Mechanics.ControlMovement = true;
            Config.Mechanics.AsyncSolverEnabled = enableAsync;
            Config.Mechanics.Radar.Enabled = true;
            Config.Mechanics.AutoApproachTargetInCombat = false;

            var resolver = new PartyPositionResolver();
            EncounterHost = new EncounterHost(Config, resolver, computeClock: Clock);
            HazardSensor = new AutoHazardSensor(new MockMemApiData());
            Sampler = new DynamicFloorSampler(Collision, Grid, Clock);
            var unplannedHits = new MechanicsUnplannedHitTracker();
            Arbiter = new MovementArbiter(new NoopMovement(), new NoopNavigation());
            Perception = new EncounterPerceptionPipeline(
                Config,
                EncounterHost,
                HazardSensor,
                Hints,
                movementArbiter: Arbiter,
                dynamicFloorSampler: Sampler,
                arenaPhysicsValidator: Validator);
            Dispatcher = new MechanicsSolveDispatcher(Config, Clock);
            Coordinator = new MechanicsCoordinator(
                Config,
                EncounterHost,
                HazardSensor,
                Dispatcher,
                Hints,
                unplannedHits,
                movementArbiter: Arbiter,
                perceptionPipeline: Perception);
        }

        public void Dispose()
        {
            Coordinator.Dispose();
            Dispatcher.Dispose();
        }
    }

    private static CombatFrame BuildFrame(
        long nowMs,
        Vector3 playerPos,
        bool inCombat = true,
        EntitySnapshot[]? entities = null,
        CombatEvent[]? events = null,
        uint territoryId = TestTerritoryId,
        ulong sessionId = 1UL)
    {
        var player = new PlayerSnapshot(
            LocalPlayerId,
            JobId.BlackMage,
            100,
            playerPos,
            0f,
            50_000u,
            100_000u,
            10_000u,
            10_000u,
            IsMoving: false,
            IsCasting: false,
            IsDead: false,
            InCombat: inCombat);

        var party = new[]
        {
            new PartyMemberSnapshot(
                Slot: 1,
                ObjectId: LocalPlayerId,
                JobId: JobId.BlackMage,
                Level: 100,
                CurrentHp: 50_000u,
                MaxHp: 100_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsDead: false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = playerPos,
                FacingRadians = 0f,
                ResolvedPartyPosition = PartyPosition.D4
            }
        };

        var ents = entities ?? [];
        var evs = events ?? [];

        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, territoryId, sessionId),
            Player = player,
            Party = party,
            Entities = ents,
            Events = new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null), evs)
        };
    }

    private static EntitySnapshot BuildBoss(Vector3 pos, uint castActionId = 0u, long castRemainingMs = 0L) =>
        new()
        {
            ObjectId = BossId,
            DataId = 19001u,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = pos,
            FacingRadians = 0f,
            HitboxRadiusYalms = 3.0f,
            CurrentHp = 100_000u,
            MaxHp = 100_000u,
            IsDead = false,
            IsHostile = true,
            IsTargetable = true,
            IsBoss = true,
            InCombat = true,
            IsCasting = castActionId != 0u,
            CastActionId = castActionId == 0u ? null : castActionId,
            CastRemainingMs = castActionId == 0u ? null : castRemainingMs
        };

    private string BeginFight(TestClock clock)
    {
        var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);
        var info = new CombatLogStartInfo(
            TerritoryId: TestTerritoryId,
            ContentId: 1064u,
            DutyName: "TerrainTest",
            JobId: "BlackMage",
            JobCode: "BLM",
            RotationKey: "ai.blm",
            RotationName: "BlackMageAI",
            RuntimeSessionId: 1L,
            Trigger: CombatStartTrigger.InCombat,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: false,
            CoreVersion: "1.0.0-test",
            StartedAtMonoMs: clock.ElapsedMs);
        session.BeginFight(in info);
        return session.ActiveFilePath!;
    }

    private static List<JsonElement> ReadRecords(string path)
    {
        var list = new List<JsonElement>();
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var doc = JsonDocument.Parse(line);
            list.Add(doc.RootElement.Clone());
        }
        return list;
    }

    [Fact]
    public void UnboundedArena_WithoutScript_DiscoversCliffAndPreventsFallingOff()
    {
        using var rig = new TestRig();
        var platform = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 10f, halfLengthYalms: 10f, playerEdgeInsetYalms: 0f);
        rig.Collision.SetArenaFloor(platform, floorY: 0f);

        // 在无界场地中连续推进，直到 BFS 洪水填充完成整块 20×20 平台扫描。
        var boss = BuildBoss(new Vector3(0f, 0f, -6f));
        for (var i = 0; i < 12; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, new Vector3(0f, 0f, 0f), entities: [boss]);
            rig.Coordinator.OnCombatFrame(in frame, false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        Assert.True(rig.Grid.HasData);
        Assert.True(rig.Grid.HasCompletedInitialScan);
        Assert.True(rig.Grid.WalkableCellCount > 150);
        Assert.True(rig.Grid.BlockedCellCount > 30);

        // 在玩家附近放置一个大圆形 AoE（半径 6y），验证求解落点仍在真实物理平台内，不掉崖。
        var nowSec = (rig.Clock.ElapsedMs + 50L) / 1000f;
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), null, rig.Grid);
        var hazard = HazardPrimitive.CreateCircle(new Vector2(2f, 2f), 6.0f, nowSec, nowSec + 4.0f, id: 1u);
        var playerState = new SolverPlayerState
        {
            Position = new Vector2(0f, 0f),
            MoveSpeedYalmsPerSec = 6.0f
        };
        var goalNone = GoalSpec.None();
        var res = rig.Dispatcher.SolveFrame(
            in domain,
            [hazard],
            in goalNone,
            in playerState,
            nowSec);

        Assert.True(res.NeedsMove);
        Assert.True(platform.ContainsRawPoint(res.TargetPoint), $"Target {res.TargetPoint} fell off 20x20 platform!");
        Assert.True(rig.Grid.ContainsReachableWalkable(res.TargetPoint, isArenaUnbounded: true));
    }

    [Fact]
    public void BoundedArena_MidRiftCutout_HardRejectsHoleAndTracksDisconnectedIsland()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);

        var boss = BuildBoss(new Vector3(0f, 0f, -10f));

        // 初始无洞完整扫描（包含地面与平地空气墙边探测）。
        for (var i = 0; i < 32; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, new Vector3(-8f, 0f, 0f), entities: [boss]);
            rig.Sampler.UpdateFrame(in frame, in arena, new Vector3(-8f, 0f, 0f), rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }
        Assert.True(rig.Grid.HasCompletedInitialScan);
        Assert.Equal(0, rig.Grid.DisconnectedWalkableCellCount);

        // 中部挖穿一条 5y 宽（半宽 2.5y）纵贯全场的裂谷，触发 MapEffect 重采样。
        rig.Collision.AddHoleRect(Vector2.Zero, halfW: 2.5f, halfH: 21f);
        var mapEv = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, rig.Clock.ElapsedMs + 50L, 0, 100UL, AuxiliaryValue: 1u);
        for (var i = 0; i < 40; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, new Vector3(-8f, 0f, 0f), entities: [boss], events: i == 0 ? [mapEv] : null);
            rig.Sampler.UpdateFrame(in frame, in arena, new Vector3(-8f, 0f, 0f), rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (i > 6 && rig.Grid.HasCompletedInitialScan && rig.Sampler.LastFrameStats.RaysIssued == 0)
                break;
        }

        Assert.True(rig.Grid.BlockedCellCount > 40);
        Assert.True(rig.Grid.DisconnectedWalkableCellCount > 40);

        // 验证裂谷中心被硬否决，对岸被标为 DisconnectedIsland。
        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(Vector2.Zero));
        Assert.Equal(FloorReachability.DisconnectedIsland, rig.Grid.GetReachability(new Vector2(8f, 0f)));
        Assert.Equal(FloorReachability.Reachable, rig.Grid.GetReachability(new Vector2(-8f, 0f)));

        // 在左侧玩家身边放危险圆，求解目标必须留在左侧可达岛上且避开裂谷。
        var nowSec = rig.Clock.ElapsedMs / 1000f;
        var domain = new WalkableDomain(arena, null, rig.Grid);
        var hazard = HazardPrimitive.CreateCircle(new Vector2(-8f, 0f), 4.0f, nowSec, nowSec + 4.0f, id: 2u);
        var goal = GoalSpec.CreatePointAnchor(new Vector2(8f, 0f), deadbandYalms: 1.0f);
        var playerState = new SolverPlayerState { Position = new Vector2(-8f, 0f), MoveSpeedYalmsPerSec = 6.0f };
        var res = rig.Dispatcher.SolveFrame(in domain, [hazard], in goal, in playerState, nowSec);

        Assert.True(res.NeedsMove);
        Assert.True(res.TargetPoint.X < -2.5f, $"Target {res.TargetPoint} crossed impassable mid rift!");
        Assert.True(rig.Grid.ContainsReachableWalkable(res.TargetPoint, isArenaUnbounded: false));
    }

    [Fact]
    public void BoundedArena_RestoredFloor_ClearsBlockAfterMapEffectAndDelay()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 15f, halfLengthYalms: 15f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        rig.Collision.AddHoleRect(new Vector2(0f, 0f), halfW: 3.0f, halfH: 3.0f);

        var playerPos = new Vector3(-8f, 0f, 0f);
        for (var i = 0; i < 16; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }
        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(Vector2.Zero));

        // 恢复地块并发送恢复 MapEffect，推进超过 0.25s 以包含二次校验波次。
        rig.Collision.ClearHoles();
        var restoreEv = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00100008u, rig.Clock.ElapsedMs + 50L, 0, 200UL, AuxiliaryValue: 2u);
        for (var i = 0; i < 20; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos, events: i == 0 ? [restoreEv] : null);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
        }

        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(Vector2.Zero));
        Assert.True(rig.Grid.ContainsReachableWalkable(Vector2.Zero, isArenaUnbounded: false));
    }

    [Fact]
    public void DynamicFloorSampler_EAnimCollapseAndEStateRestore_ResampleFloorWithoutMapEffect()
    {
        // Issue #432: Zurvan outer platforms crack/drop via EventObjectAnimation and reset via EventObjectState (no MapEffect);
        // physical floor grid must rescan on those events instead of keeping collapsed holes marked Walkable.
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var holeCenter = new Vector2(0f, -12f);
        var playerPos = new Vector3(3f, 0f, -5f);

        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "t07zurvan", null, false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }
        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(holeCenter));

        // Physical floor drops on collapse EAnim; sampler must observe Blocked cells and loss of reachability.
        rig.Collision.AddHoleRect(holeCenter, halfW: 4.5f, halfH: 4.5f);
        var collapseAnim = new CombatEvent(
            CombatEventKind.EventObjectAnimation,
            0x4000_0001UL,
            0x00100020u,
            rig.Clock.ElapsedMs + 50L,
            0,
            900UL);
        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos, events: i == 0 ? [collapseAnim] : null);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "t07zurvan", null, false, false);
        }
        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(holeCenter));
        Assert.False(rig.Grid.ContainsReachableWalkable(holeCenter, isArenaUnbounded: false));

        // Floor is restored on EState (no MapEffect either); grid must recover Walkable + reachable state.
        rig.Collision.ClearHoles();
        var restoreState = new CombatEvent(
            CombatEventKind.EventObjectState,
            0x4000_0001UL,
            16u,
            rig.Clock.ElapsedMs + 50L,
            0,
            901UL);
        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos, events: i == 0 ? [restoreState] : null);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "t07zurvan", null, false, false);
        }
        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(holeCenter));
        Assert.True(rig.Grid.ContainsReachableWalkable(holeCenter, isArenaUnbounded: false));
    }

    [Fact]
    public void DynamicFloorSampler_HighFrequencyEAnimStorm_IsThrottledByCooldownAndCoalescesDelayedVerify()
    {
        // Review #432 item 2: non-wave cooldown frames must not bypass MapEffectResampleCooldownSec (0.75s) via same-frame
        // _pendingResampleAfterWave execution. Cooldown-window EAnim storm must be coalesced into delayed verify instead.
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 8f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var holeCenter = new Vector2(0f, 0f);
        var playerPos = new Vector3(-4f, 0f, -4f);
        var clockMs = 10_000L;

        void PumpIdleUntilSteady()
        {
            for (var i = 0; i < 80; i++)
            {
                clockMs += 50L;
                var frame = BuildFrame(clockMs, playerPos);
                rig.Sampler.UpdateFrame(in frame, in arena, playerPos, clockMs / 1000f, "t07zurvan", null, false, false);
                if (rig.Grid.HasCompletedInitialScan && rig.Sampler.LastFrameStats.RaysIssued == 0)
                    return;
            }
            Assert.Fail("Sampler did not reach steady zero-ray state within timeout.");
        }

        PumpIdleUntilSteady();
        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(holeCenter));

        // Trigger one isolated EAnim from idle state and pump until steady state to measure one full rescan wave's ray cost.
        clockMs += 1_000L; // well past initial scan / any prior cooldown
        var tIsoMs = clockMs;
        var isolatedAnim = new CombatEvent(CombatEventKind.EventObjectAnimation, 0x4000_0001UL, 0x00010002u, tIsoMs, 0, 101UL);
        var isoFrame = BuildFrame(tIsoMs, playerPos, events: [isolatedAnim]);
        rig.Collision.ResetStats();
        rig.Sampler.UpdateFrame(in isoFrame, in arena, playerPos, tIsoMs / 1000f, "t07zurvan", null, false, false);
        for (var i = 0; i < 80 && rig.Sampler.LastFrameStats.RaysIssued > 0; i++)
        {
            clockMs += 50L;
            var frame = BuildFrame(clockMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, clockMs / 1000f, "t07zurvan", null, false, false);
        }
        var fullWaveRays = rig.Collision.RaycastCount;
        Assert.True(fullWaveRays > 0);

        // Now scanner is idle (_waveInProgress == false), but cooldown from tIso is still active (~0.75s from tIso).
        // Open a physical hole and send decorative EAnim every 50ms strictly inside the remaining cooldown window.
        rig.Collision.AddHoleRect(holeCenter, halfW: 1.5f, halfH: 1.5f);
        rig.Collision.ResetStats();
        var cooldownEndMs = tIsoMs + 750L;
        var eventsSent = 0;
        while (clockMs + 50L < cooldownEndMs)
        {
            clockMs += 50L;
            var ev = new CombatEvent(CombatEventKind.EventObjectAnimation, 0x4000_0001UL, 0x00010010u + (uint)eventsSent, clockMs, 0, (ulong)(200 + eventsSent));
            var frame = BuildFrame(clockMs, playerPos, events: [ev]);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, clockMs / 1000f, "t07zurvan", null, false, false);
            eventsSent++;
        }
        var stormRays = rig.Collision.RaycastCount;

        // Buggy same-frame _pendingResampleAfterWave bypass issues at least one near-full wave per 50ms event (~many multiples of fullWaveRays).
        Assert.True(eventsSent >= 5, $"Expected multiple in-cooldown events, got {eventsSent}.");
        Assert.True(stormRays < fullWaveRays,
            $"Expected cooldown to suppress same-frame rescan bypass during {eventsSent} EAnim storm, got {stormRays} rays vs fullWaveRays={fullWaveRays}.");

        // Once events stop and the coalesced delayed-verify deadline passes, hole must become Blocked via throttled rescan.
        var sawBlocked = false;
        for (var i = 0; i < 40; i++)
        {
            clockMs += 50L;
            var frame = BuildFrame(clockMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, clockMs / 1000f, "t07zurvan", null, false, false);
            if (rig.Grid.GetCellState(holeCenter) == DynamicFloorCellState.Blocked)
            {
                sawBlocked = true;
                break;
            }
        }
        Assert.True(sawBlocked, "Coalesced delayed resample after cooldown must eventually rescan and mark collapsed hole Blocked.");
        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(holeCenter));
        Assert.False(rig.Grid.ContainsReachableWalkable(holeCenter, isArenaUnbounded: false));

        PumpIdleUntilSteady();
    }

    [Fact]
    public void SteadyState_IssuesZeroRays_AndPerFrameBudgetIsEnforced()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);

        var playerPos = new Vector3(0f, 0f, 0f);
        var maxRaysSeen = 0;
        for (var i = 0; i < 32; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 16L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            var issued = rig.Sampler.LastFrameStats.RaysIssued;
            Assert.InRange(issued, 0, DynamicFloorSampler.DefaultMaxRaysPerFrame);
            if (issued > maxRaysSeen)
                maxRaysSeen = issued;
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        Assert.True(maxRaysSeen > 0);
        Assert.True(rig.Grid.HasCompletedInitialScan);

        // 稳态连续 30 帧无事件，射线增量必须严格为 0。
        var raysBefore = rig.Collision.RaycastCount;
        for (var i = 0; i < 30; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            Assert.Equal(0, rig.Sampler.LastFrameStats.RaysIssued);
        }
        Assert.Equal(raysBefore, rig.Collision.RaycastCount);
    }

    [Fact]
    public void MapEffect_EmitsTrustTerrainDiffJsonlWithRequiredFields()
    {
        using var rig = new TestRig();
        var logPath = BeginFight(rig.Clock);
        var session = CombatLog.Current!;

        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 12f, halfLengthYalms: 12f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var playerPos = new Vector3(-6f, 0f, 0f);

        for (var i = 0; i < 16; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p2", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        rig.Collision.AddHoleRect(new Vector2(2f, 0f), halfW: 2.5f, halfH: 2.5f);
        var mapEv = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200002u, rig.Clock.ElapsedMs + 50L, 0, 300UL, AuxiliaryValue: 5u);
        for (var i = 0; i < 16; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos, events: i == 0 ? [mapEv] : null);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p2", false, false);
        }

        session.EndFight(CombatEndReason.CombatEnded);
        var records = ReadRecords(logPath);
        var diffEvents = records.Where(r => r.TryGetProperty("ev", out var ev) && ev.GetString() == "trust.terrain.diff").ToList();
        Assert.NotEmpty(diffEvents);

        var data = diffEvents[0].GetProperty("d");
        Assert.Equal("test_duty", data.GetProperty("dutyKey").GetString());
        Assert.Equal("p2", data.GetProperty("stageId").GetString());
        Assert.True(data.GetProperty("disappearedCells").GetInt32() > 0);
        Assert.Equal(JsonValueKind.Array, data.GetProperty("mapEffects").ValueKind);
        Assert.Equal(5, data.GetProperty("mapEffects")[0].GetProperty("index").GetInt32());
        Assert.Equal(2, data.GetProperty("mapEffects")[0].GetProperty("s1").GetInt32());
        Assert.Equal(0x20, data.GetProperty("mapEffects")[0].GetProperty("s2").GetInt32());
        Assert.Equal(JsonValueKind.Object, data.GetProperty("disappearedAabb").ValueKind);
        Assert.True(data.GetProperty("reachableCells").GetInt32() > 0);
        Assert.True(data.TryGetProperty("restoredCells", out _));
        Assert.True(data.TryGetProperty("disconnectedCells", out _));
    }

    [Fact]
    public void ArenaPhysicsValidator_LogsMismatchAfterThreshold_AndDebugRpcExposesDynamicFloor()
    {
        using var rig = new TestRig();
        var logPath = BeginFight(rig.Clock);
        var session = CombatLog.Current!;

        // 1. 构造实心物理大平台 + 脚本窄场地，验证 script_outside_but_floor_solid (> 1.5s)。
        var physical = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        rig.Collision.SetArenaFloor(physical, floorY: 0f);
        rig.Grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                rig.Grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);
        rig.Grid.RecomputeConnectivity(new Vector2(15f, 0f), isArenaUnbounded: false);
        rig.Grid.HasCompletedInitialScan = true;

        var smallScriptArena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 10f, halfLengthYalms: 10f);
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(15f, 0f), nowSec: 1.0f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.Equal(0, rig.Validator.MismatchCount);
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(15f, 0f), nowSec: 2.6f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.Equal(1, rig.Validator.MismatchCount);
        Assert.Equal(ArenaPhysicsValidator.KindScriptOutsideFloorSolid, rig.Validator.LastMismatchKind);

        // 2. 在脚本场地内部置 Blocked 格，验证 script_walkable_but_floor_missing (> 1.5s)。
        for (var i = -1; i <= 1; i++)
            for (var j = -1; j <= 1; j++)
                rig.Grid.SetCellState(new Vector2(i * 1.25f, j * 1.25f), DynamicFloorCellState.Blocked, 0f);
        rig.Grid.RecomputeConnectivity(new Vector2(5f, 0f), isArenaUnbounded: false);

        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(0f, 0f), nowSec: 3.0f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(0f, 0f), nowSec: 4.6f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.Equal(2, rig.Validator.MismatchCount);
        Assert.Equal(ArenaPhysicsValidator.KindScriptWalkableFloorMissing, rig.Validator.LastMismatchKind);

        // 3. 验证 Debug RPC mechanics.dynamicFloor 投影字段完整。
        var provider = new MechanicsDebugStateProvider(rig.Config, rig.Coordinator, rig.Arbiter);
        var root = new JsonObject();
        var ok = provider.Project("mechanics", root, DebugProjectionLimits.Default);
        Assert.True(ok);
        var df = root["dynamicFloor"]?.AsObject();
        Assert.NotNull(df);
        Assert.True(df!["available"]!.GetValue<bool>());
        Assert.True(df["hasData"]!.GetValue<bool>());
        Assert.True(df["walkableCells"]!.GetValue<int>() > 0);
        Assert.True(df["blockedCells"]!.GetValue<int>() >= 9);
        Assert.Equal(2, df["mismatchCount"]!.GetValue<int>());
        Assert.Equal(ArenaPhysicsValidator.KindScriptWalkableFloorMissing, df["lastMismatchKind"]!.GetValue<string>());
        Assert.NotNull(df["reachableCells"]);
        Assert.NotNull(df["disconnectedCells"]);
        Assert.NotNull(df["topologyVersion"]);
        Assert.NotNull(df["lastFrameRays"]);

        session.EndFight(CombatEndReason.CombatEnded);
        var records = ReadRecords(logPath);
        var mismatches = records.Where(r => r.TryGetProperty("ev", out var ev) && ev.GetString() == "trust.arena_mismatch").ToList();
        Assert.Equal(2, mismatches.Count);
        Assert.Equal(ArenaPhysicsValidator.KindScriptOutsideFloorSolid, mismatches[0].GetProperty("d").GetProperty("kind").GetString());
        Assert.Equal(ArenaPhysicsValidator.KindScriptWalkableFloorMissing, mismatches[1].GetProperty("d").GetProperty("kind").GetString());
        Assert.True(mismatches[0].GetProperty("d").GetProperty("durationSec").GetDouble() >= 1.5);
        Assert.True(mismatches[1].GetProperty("d").GetProperty("insideBlockedCells").GetInt32() >= 9);
    }

    [Fact]
    public void ArenaPhysicsValidator_SustainedOutsideAndCutoutFloorSolid_DrivesScriptBoundsFallback()
    {
        using var rig = new TestRig();
        var logPath = BeginFight(rig.Clock);
        var session = CombatLog.Current!;

        rig.Grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                rig.Grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);
        // 在远端设置物理悬崖，验证降级至 FloorGrid 后仍能拦住真实虚空。
        rig.Grid.SetCellState(new Vector2(22f, 0f), DynamicFloorCellState.Blocked, 0f);
        rig.Grid.RecomputeConnectivity(new Vector2(15f, 0f), isArenaUnbounded: false);
        rig.Grid.HasCompletedInitialScan = true;

        var smallScriptArena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 10f, halfLengthYalms: 10f);
        // 1. 持续 outside+solid 1.5s 后开启降级，并在 15s 日志冷却期间持续保持 true。
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(15f, 0f), nowSec: 1.0f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.False(rig.Validator.IsScriptBoundsFallbackActive);
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(15f, 0f), nowSec: 2.6f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.True(rig.Validator.IsOutsideFloorSolidSustained);
        Assert.True(rig.Validator.IsScriptBoundsFallbackActive);
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(15f, 0f), nowSec: 6.0f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.True(rig.Validator.IsScriptBoundsFallbackActive);

        var fallbackDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), null, rig.Grid);
        Assert.True(fallbackDomain.ContainsWalkable(new Vector2(15f, 0f), 6.0f));
        Assert.False(fallbackDomain.ContainsWalkable(new Vector2(22f, 0f), 6.0f));

        // 回到脚本场地内当帧立即退出降级。
        rig.Validator.Observe(in smallScriptArena, rig.Grid, new Vector2(0f, 0f), nowSec: 6.1f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.False(rig.Validator.IsOutsideFloorSolidSustained);
        Assert.False(rig.Validator.IsScriptBoundsFallbackActive);

        // 2. 持续 cutout+solid 2.0s 后同样开启降级，离开洞区当帧立即退出。
        var hole = ArenaBounds.CreateRect(new Vector2(0f, 0f), halfWidthYalms: 4f, halfLengthYalms: 4f);
        var cutoutArena = ArenaBounds.CreateComposite(ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f), [hole]);
        rig.Validator.Observe(in cutoutArena, rig.Grid, new Vector2(0f, 0f), nowSec: 10.0f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.False(rig.Validator.IsCutoutFloorSolidSustained);
        rig.Validator.Observe(in cutoutArena, rig.Grid, new Vector2(0f, 0f), nowSec: 12.1f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.True(rig.Validator.IsCutoutFloorSolidSustained);
        Assert.True(rig.Validator.IsScriptBoundsFallbackActive);
        rig.Validator.Observe(in cutoutArena, rig.Grid, new Vector2(10f, 0f), nowSec: 12.2f, inCombat: true, bossEngaged: true, "test_duty", "p1");
        Assert.False(rig.Validator.IsCutoutFloorSolidSustained);
        Assert.False(rig.Validator.IsScriptBoundsFallbackActive);

        session.EndFight(CombatEndReason.CombatEnded);
        Assert.True(File.Exists(logPath));
    }

    [Fact]
    public void DynamicFloorSampler_FlatGroundAirWall_DetectedAndIsolatesConnectivity()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 8f, halfLengthYalms: 8f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        // 平地 (Y=0) 在 X=0 处竖立贯穿全场的空气墙。
        rig.Collision.AddBarrierSegment(new Vector2(0f, -10f), new Vector2(0f, 10f));

        var playerPos = new Vector3(-4f, 0f, 0f);
        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        Assert.True(rig.Grid.HasCompletedInitialScan);
        Assert.Equal(FloorReachability.Reachable, rig.Grid.GetReachability(new Vector2(-4f, 0f)));
        Assert.Equal(FloorReachability.DisconnectedIsland, rig.Grid.GetReachability(new Vector2(4f, 0f)));
    }

    [Fact]
    public void DynamicFloorSampler_StairStep_UsesMaxElevationAndDoesNotMarkFalseWall()
    {
        var stairCollision = new StairStepCollisionStub();
        var grid = new DynamicFloorGrid();
        var sampler = new DynamicFloorSampler(stairCollision, grid, new TestClock());
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 6f, halfLengthYalms: 6f);

        var playerPos = new Vector3(-3f, 0f, 0f);
        for (var i = 0; i < 24; i++)
        {
            var ms = 1_000L + (i * 50L);
            var frame = BuildFrame(ms, playerPos);
            sampler.UpdateFrame(in frame, in arena, playerPos, ms / 1000f, "test_duty", "p1", false, false);
            if (grid.HasCompletedInitialScan)
                break;
        }

        Assert.True(grid.HasCompletedInitialScan);
        Assert.Equal(FloorReachability.Reachable, grid.GetReachability(new Vector2(3f, 0f)));
        Assert.Equal(0, grid.DisconnectedWalkableCellCount);
    }

    private sealed class StairStepCollisionStub : IMemApiCollision
    {
        public bool IsAvailable => true;

        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = default;
            return false;
        }

        public bool TryProbeFloor(
            Vector2 worldXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float probeUpYalms = 1.5f,
            float maxDropYalms = 4.0f,
            float minNormalY = 0.7f)
        {
            var y = worldXZ.X >= 0f ? 1.0f : 0.0f;
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, y, worldXZ.Y), Vector3.UnitY, MathF.Max(0f, referenceY + probeUpYalms - y), 1UL);
            return true;
        }

        public bool TryProbeHorizontalBarrier(
            Vector2 fromXZ,
            Vector2 toXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float waistHeightYalms = 0.9f)
        {
            hit = default;
            // 仅在 [0, 1.0] 垂直范围存在台阶踢脚板：用较低端 0.0 作为参考时会误判，用较高端 1.0 则不会。
            var rayY = referenceY + waistHeightYalms;
            var crosses = (fromXZ.X < 0f && toXZ.X >= 0f) || (fromXZ.X >= 0f && toXZ.X < 0f);
            if (crosses && rayY <= 1.0f)
            {
                hit = new CollisionRaycastHit(new Vector3(0f, rayY, fromXZ.Y), new Vector3(-1f, 0f, 0f), 0.5f, 0UL);
                return true;
            }
            return false;
        }
    }

    [Fact]
    public void DynamicFloorSampler_UnboundedSeedAllFiveMiss_Retries3x3Neighborhood()
    {
        using var rig = new TestRig();
        var grid = rig.Grid;
        grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        var diagCenter = grid.GetCellCenter(25, 25);
        grid.Reset();

        // 仅在玩家所在格的对角邻格 (25,25) 存在地面，十字 5 格全部 miss。
        rig.Collision.SetFloorEvaluator((xz, _) =>
        {
            var dx = MathF.Abs(xz.X - diagCenter.X);
            var dz = MathF.Abs(xz.Y - diagCenter.Y);
            return dx < 0.6f && dz < 0.6f ? (true, 0f, Vector3.UnitY, 1UL) : (false, 0f, Vector3.UnitY, 0UL);
        });

        var unbounded = ArenaBounds.CreateUnbounded();
        var playerPos = new Vector3(0.1f, 0f, 0.1f);
        for (var i = 0; i < 6; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in unbounded, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        Assert.True(rig.Grid.WalkableCellCount >= 1);
        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(diagCenter));
    }

    [Fact]
    public void DynamicFloorSampler_LegacyMapEffect_DecodesSequenceAndParamCorrectly()
    {
        using var rig = new TestRig();
        var logPath = BeginFight(rig.Clock);
        var session = CombatLog.Current!;

        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 10f, halfLengthYalms: 10f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var playerPos = new Vector3(-5f, 0f, 0f);

        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        // sequence = 0x12, param = 0x34 -> actionId = 0x3412。
        rig.Collision.AddHoleRect(new Vector2(2f, 0f), halfW: 2.0f, halfH: 2.0f);
        var legacyEv = new CombatEvent(CombatEventKind.LegacyMapEffect, 0UL, 0x00003412u, rig.Clock.ElapsedMs + 50L, 0, 400UL, AuxiliaryValue: 0x0A0Bu);
        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos, events: i == 0 ? [legacyEv] : null);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
        }

        session.EndFight(CombatEndReason.CombatEnded);
        var records = ReadRecords(logPath);
        var diffEvents = records.Where(r => r.TryGetProperty("ev", out var ev) && ev.GetString() == "trust.terrain.diff").ToList();
        Assert.NotEmpty(diffEvents);
        var me = diffEvents[0].GetProperty("d").GetProperty("mapEffects")[0];
        Assert.Equal(0x12, me.GetProperty("index").GetInt32());
        Assert.Equal(0x12, me.GetProperty("s1").GetInt32());
        Assert.Equal(0x34, me.GetProperty("s2").GetInt32());
        Assert.Equal(0x0A0Bu, me.GetProperty("state").GetUInt32());
    }

    [Fact]
    public void DynamicFloorSampler_DelayedVerify_HandlesClockRollback()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 10f, halfLengthYalms: 10f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var playerPos = new Vector3(-5f, 0f, 0f);

        for (var i = 0; i < 24; i++)
        {
            rig.Clock.ElapsedMs = 10_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
            if (rig.Grid.HasCompletedInitialScan)
                break;
        }

        // 发送 MapEffect（此时未挖洞），然后把时钟倒流回 1.0s，并挖洞，验证二次校验仍能在 1.3s 触发。
        var mapEv = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, rig.Clock.ElapsedMs + 50L, 0, 500UL, AuxiliaryValue: 1u);
        rig.Clock.ElapsedMs += 50L;
        var f1 = BuildFrame(rig.Clock.ElapsedMs, playerPos, events: [mapEv]);
        rig.Sampler.UpdateFrame(in f1, in arena, playerPos, 15.0f, "test_duty", "p1", false, false);

        rig.Collision.AddHoleRect(new Vector2(2f, 0f), halfW: 2.0f, halfH: 2.0f);
        for (var i = 0; i < 20; i++)
        {
            var tSec = 1.0f + (i * 0.05f);
            rig.Clock.ElapsedMs += 50L;
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, tSec, "test_duty", "p1", false, false);
        }

        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(new Vector2(2f, 0f)));
    }

    [Fact]
    public void ArenaPhysicsValidator_YolIsolatedFloorGapsStayBlockedWithoutAnAreaWarning()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(24f, -475.7f), 19f);
        var player = new Vector2(25.996f, -463f);
        Vector2[] gaps =
        [
            new(18.125f, -476.875f), new(21.875f, -478.125f),
            new(21.875f, -473.125f), new(28.125f, -478.125f)
        ];
        var grid = CreateScannedFloor(arena.Center, player, gaps);
        var validator = new ArenaPhysicsValidator();

        validator.Observe(in arena, grid, player, 1f, true, true, "d03bardams_mettle", null);
        validator.Observe(in arena, grid, player, 3f, true, true, "d03bardams_mettle", null);
        validator.Observe(in arena, grid, new Vector2(31.644f, -465.561f), 19f, true, true, "d03bardams_mettle", null);

        Assert.Equal(0, validator.MismatchCount);
        Assert.Equal(1, validator.InsideBlockedRecomputeCount);
        Assert.All(gaps, point => Assert.Equal(DynamicFloorCellState.Blocked, grid.GetCellState(point)));
    }

    [Theory]
    [InlineData(-1, 0, 1, 0)]
    [InlineData(0, -1, 0, 1)]
    [InlineData(1, 0, 0, 1)]
    [InlineData(-1, 0, 0, -1)]
    public void ArenaPhysicsValidator_ThreeEdgeConnectedCellsRequireAnUncoveredBridgeAndLogTheFullCount(
        int ax, int az, int bx, int bz)
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var player = new Vector2(8f, 0f);
        var bridge = new Vector2(0.625f, 0.625f);
        var grid = CreateScannedFloor(arena.Center, player,
            bridge, bridge + new Vector2(ax, az) * DynamicFloorGrid.CellSizeYalms,
            bridge + new Vector2(bx, bz) * DynamicFloorGrid.CellSizeYalms, new Vector2(-7f, 5f));
        var validator = new ArenaPhysicsValidator();
        var logPath = BeginFight(new TestClock());
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(bridge, 0.4f, 1f, 4f, id: ArenaPhysicsValidator.TileGridVoidzoneIdBase)
        ];

        validator.Observe(in arena, grid, player, 1f, true, true, "test_duty", "p1", hazards);
        validator.Observe(in arena, grid, player, 3f, true, true, "test_duty", "p1", hazards);
        Assert.Equal(0, validator.MismatchCount);

        validator.Observe(in arena, grid, player, 5f, true, true, "test_duty", "p1", hazards);
        Assert.Equal(0, validator.MismatchCount);
        validator.Observe(in arena, grid, player, 7f, true, true, "test_duty", "p1", hazards);
        validator.Observe(in arena, grid, player, 8f, true, true, "test_duty", "p1", hazards);
        Assert.Equal(1, validator.MismatchCount);
        Assert.Equal(2, validator.InsideBlockedRecomputeCount);
        CombatLog.Current!.EndFight(CombatEndReason.CombatEnded);
        var warning = Assert.Single(ReadRecords(logPath), r => r.TryGetProperty("ev", out var ev) && ev.GetString() == "trust.arena_mismatch");
        Assert.Equal(4, warning.GetProperty("d").GetProperty("insideBlockedCells").GetInt32());
    }

    [Fact]
    public void ArenaPhysicsValidator_SingleBlockedCellUnderPlayerStillWarns()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var player = new Vector2(0.625f, 0.625f);
        var grid = CreateScannedFloor(arena.Center, player, player);
        var validator = new ArenaPhysicsValidator();

        validator.Observe(in arena, grid, player, 1f, true, true, "test_duty", "p1");
        validator.Observe(in arena, grid, player, 3f, true, true, "test_duty", "p1");
        Assert.Equal(1, validator.MismatchCount);
        Assert.Equal(ArenaPhysicsValidator.KindScriptWalkableFloorMissing, validator.LastMismatchKind);
    }

    private static DynamicFloorGrid CreateScannedFloor(Vector2 center, Vector2 player, params Vector2[] blocked)
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(center, 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable);
        foreach (var point in blocked)
            grid.SetCellState(point, DynamicFloorCellState.Blocked);
        grid.RecomputeConnectivity(player, isArenaUnbounded: false);
        grid.HasCompletedInitialScan = true;
        return grid;
    }

    [Fact]
    public void ArenaPhysicsValidator_CachesInsideBlockedCells_AndExemptsDegradedVoidzones()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 15f, halfLengthYalms: 15f);
        rig.Grid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                rig.Grid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, 0f);

        for (var i = -1; i <= 1; i++)
            for (var j = -1; j <= 1; j++)
                rig.Grid.SetCellState(new Vector2(i * 1.25f, j * 1.25f), DynamicFloorCellState.Blocked, 0f);
        rig.Grid.RecomputeConnectivity(new Vector2(8f, 0f), isArenaUnbounded: false);
        rig.Grid.HasCompletedInitialScan = true;

        // 连续 5 帧拓扑与场地不变时，仅第 1 帧重算 insideBlockedCells。
        for (var i = 0; i < 5; i++)
        {
            rig.Validator.Observe(in arena, rig.Grid, new Vector2(8f, 0f), nowSec: 1.0f + (i * 0.1f), inCombat: true, bossEngaged: true, "test_duty", "p1");
        }
        Assert.Equal(1, rig.Validator.InsideBlockedRecomputeCount);

        // 构造覆盖全部 9 个 Blocked 格的地砖超 16 洞降级 Voidzone，验证豁免误报。
        rig.Validator.Reset();
        var degradedVz = HazardPrimitive.CreateRect(
            Vector2.Zero,
            facingRadians: 0f,
            lengthYalms: 3.0f,
            halfWidthYalms: 3.0f,
            backLengthYalms: 3.0f,
            startSec: 1.0f,
            endSec: 4.0f,
            id: ArenaPhysicsValidator.TileGridVoidzoneIdBase + 1u);
        ReadOnlySpan<HazardPrimitive> vzSpan = [degradedVz];
        rig.Validator.Observe(in arena, rig.Grid, new Vector2(0f, 0f), nowSec: 1.0f, inCombat: true, bossEngaged: true, "test_duty", "p1", vzSpan);
        rig.Validator.Observe(in arena, rig.Grid, new Vector2(0f, 0f), nowSec: 3.0f, inCombat: true, bossEngaged: true, "test_duty", "p1", vzSpan);
        Assert.Equal(0, rig.Validator.MismatchCount);
    }

    [Fact]
    public void DynamicFloorSampler_UnboundedShift_ForcesConnectivityRecompute()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 40f, halfLengthYalms: 40f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var unbounded = ArenaBounds.CreateUnbounded();

        var startPos = new Vector3(0f, 0f, 0f);
        for (var i = 0; i < 6; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, startPos);
            rig.Sampler.UpdateFrame(in frame, in unbounded, startPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);
        }
        var hashBefore = rig.Grid.TopologyHash;

        // 水平移动超过 UnboundedReanchorDistYalms (12.0y)，验证平移帧强制重算连通性并更新拓扑指纹。
        var shiftedPos = new Vector3(15f, 0f, 0f);
        rig.Clock.ElapsedMs += 50L;
        var shiftFrame = BuildFrame(rig.Clock.ElapsedMs, shiftedPos);
        rig.Sampler.UpdateFrame(in shiftFrame, in unbounded, shiftedPos, rig.Clock.ElapsedMs / 1000f, "test_duty", "p1", false, false);

        Assert.True(rig.Grid.HasConnectivity);
        Assert.NotEqual(hashBefore, rig.Grid.TopologyHash);
    }

    [Theory]
    [InlineData(false, false, 1.75f, true)]
    [InlineData(true, false, 1.75f, true)]
    [InlineData(false, true, 1.75f, true)]
    [InlineData(true, true, 1.75f, true)]
    [InlineData(true, true, 1.51f, false)] // 有限场地滞空（低于脚下 >0.2y）不得以滞空高度重锚。
    [InlineData(true, false, 1.51f, false)]
    [InlineData(true, false, -5f, false)]
    [InlineData(false, false, 1.51f, false)] // 角色仍高于脚下地面，不能用滞空高度重锚。
    [InlineData(false, false, -5f, false)] // 低层地板不能填补当前层的洞。
    public void DynamicFloorSampler_ReanchorsOnlyFromConfirmedGroundOnAnUnboundedRamp(
        bool inCombat, bool bounded, float confirmedFloorY, bool expectReanchor)
    {
        using var rig = new TestRig();
        var arena = bounded ? ArenaBounds.CreateCircle(Vector2.Zero, 18f) : ArenaBounds.CreateUnbounded();
        const float upperFloorY = 1.75f;
        var crest = new Vector3(4.25f, upperFloorY, 0f);
        var crestXZ = new Vector2(crest.X, crest.Z);
        var plateauY = upperFloorY;
        // 从低处采样时，坡顶超出向上探测范围。玩家后来实际走上坡顶，脚下仍有连续地板。
        rig.Collision.SetFloorEvaluator((xz, _) =>
            (true, Math.Clamp(xz.X / 4f, 0f, 1f) * plateauY, Vector3.UnitY, 1UL));

        for (var i = 0; i < 12 && rig.Grid.GetCellState(crestXZ) != DynamicFloorCellState.Blocked; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + i * 50L;
            var low = BuildFrame(rig.Clock.ElapsedMs, Vector3.Zero, inCombat: false);
            rig.Sampler.UpdateFrame(in low, in arena, Vector3.Zero, rig.Clock.ElapsedMs / 1000f,
                "test_duty", "p1", false, false);
        }

        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(crestXZ));
        Assert.Equal(0f, rig.Grid.AnchorElevationY);
        plateauY = confirmedFloorY;
        rig.Collision.ResetStats();
        rig.Clock.ElapsedMs += 250L;
        var high = BuildFrame(rig.Clock.ElapsedMs, crest, inCombat);
        rig.Sampler.UpdateFrame(in high, in arena, crest, rig.Clock.ElapsedMs / 1000f,
            "test_duty", "p1", false, false);

        Assert.Equal(expectReanchor ? upperFloorY : 0f, rig.Grid.AnchorElevationY, 3);
        Assert.Equal(expectReanchor ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked,
            rig.Grid.GetCellState(crestXZ));
        Assert.InRange(rig.Collision.RaycastCount, 0, DynamicFloorSampler.DefaultMaxRaysPerFrame);
    }

    [Fact]
    public void DynamicFloorSampler_BoundedEntryWith1_7yElevationDeadZone_SyncsReferenceYAndScansWalkable()
    {
        // 复现 Issue #250 T1066 Boss 1：无界走廊爬坡后残留 _referenceY 比首领场地低 1.7y（落入 (1.5y, 2.0y] 死区），
        // 进入有限首领场地瞬间须按脚下真实着地高度重同步 _referenceY，防止整张场地被扫成 Blocked 锁死读条。
        using var rig = new TestRig();
        const float corridorY = -293.64f;
        const float bossFloorY = -291.94f; // +1.70y，落入 (FloorProbeUpYalms=1.5, ElevationResetDeltaYalms=2.0] 死区
        var bossArena = ArenaBounds.CreateRect(new Vector2(0f, -100f), halfWidthYalms: 18f, halfLengthYalms: 18f);
        var unbounded = ArenaBounds.CreateUnbounded();

        rig.Collision.SetFloorEvaluator((xz, _) =>
            xz.Y <= -80f
                ? (true, bossFloorY, Vector3.UnitY, 1UL)
                : (true, corridorY, Vector3.UnitY, 1UL));

        // 1. 先在无界走廊建立 _referenceY = -293.64f。
        var corridorPos = new Vector3(0f, corridorY, -60f);
        for (var i = 0; i < 4; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var f = BuildFrame(rig.Clock.ElapsedMs, corridorPos, inCombat: false);
            rig.Sampler.UpdateFrame(in f, in unbounded, corridorPos, rig.Clock.ElapsedMs / 1000f, "d_r2d2_1066", string.Empty, false, false);
        }
        Assert.Equal(corridorY, rig.Grid.AnchorElevationY, 2);

        // 2. 走入 Boss 1 有限场地，脚下真实高度为 -291.94f（delta = +1.70y）。
        var bossEntryPos = new Vector3(0f, bossFloorY, -88f);
        var bossEntryXZ = new Vector2(bossEntryPos.X, bossEntryPos.Z);
        for (var i = 0; i < 6; i++)
        {
            rig.Clock.ElapsedMs += 50L;
            var f = BuildFrame(rig.Clock.ElapsedMs, bossEntryPos, inCombat: true);
            rig.Sampler.UpdateFrame(in f, in bossArena, bossEntryPos, rig.Clock.ElapsedMs / 1000f, "d_r2d2_1066", "b1", false, stageChanged: i == 0);
        }

        Assert.Equal(bossFloorY, rig.Grid.AnchorElevationY, 2);
        Assert.True(rig.Grid.WalkableCellCount > 0, "Bounded arena entry must not scan all cells as Blocked.");
        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(bossEntryXZ));
    }

    [Fact]
    public void DynamicFloorSampler_BoundedEntryWhileAirborne_DoesNotAnchorToMidairYAndRecoversOnLanding()
    {
        using var rig = new TestRig();
        const float floorY = 0f;
        const float airborneY = 1.75f; // 高于地面 1.75y（> 0.5y 探测容差）
        var bossArena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        rig.Collision.SetArenaFloor(bossArena, floorY);

        // 先在 y=0 建立走廊基准
        var unbounded = ArenaBounds.CreateUnbounded();
        rig.Clock.ElapsedMs = 1_000L;
        var f0 = BuildFrame(rig.Clock.ElapsedMs, Vector3.Zero, inCombat: false);
        rig.Sampler.UpdateFrame(in f0, in unbounded, Vector3.Zero, 1.0f, "test_duty", string.Empty, false, false);
        Assert.Equal(floorY, rig.Grid.AnchorElevationY, 2);

        // 滞空进入有限场地时，脚下 0.5y 探针无命中，不得将 _referenceY 污染成空中高度 1.75y。
        var midairPos = new Vector3(2f, airborneY, 0f);
        rig.Clock.ElapsedMs = 1_200L;
        var fAir = BuildFrame(rig.Clock.ElapsedMs, midairPos, inCombat: true);
        rig.Sampler.UpdateFrame(in fAir, in bossArena, midairPos, 1.2f, "test_duty", "b1", false, stageChanged: true);

        Assert.Equal(floorY, rig.Grid.AnchorElevationY, 2);
        Assert.True(rig.Grid.WalkableCellCount > 0);
    }

    [Theory]
    [InlineData(7.375f, false)]
    [InlineData(7.520f, false)]
    [InlineData(7.520f, true)]
    public void UnboundedRamp_CombatCrestRestoresReachableFloorAndCastWindow(float startY, bool lowerLayer)
    {
        using var rig = new TestRig();
        var start = new Vector3(68.499f, startY, 100.872f);
        var crest = new Vector3(61.114f, 9.1692f, 98.771f);
        var crestXZ = new Vector2(crest.X, crest.Z);
        rig.Collision.SetFloorEvaluator((xz, rayY) =>
        {
            var y = startY + (crest.Y - startY) * Math.Clamp((start.X - xz.X) / 4f, 0f, 1f);
            return (true, lowerLayer && rayY < y ? startY : y, Vector3.UnitY, 1UL);
        });

        void Advance(Vector3 pos)
        {
            rig.Clock.ElapsedMs += 50;
            var frame = BuildFrame(rig.Clock.ElapsedMs, pos) with
            {
                Encounter = new EncounterSnapshot { TerritoryId = TestTerritoryId, InCombat = true }
            };
            rig.Coordinator.OnCombatFrame(in frame, false, false);
        }

        for (var i = 0; i < 50 && !rig.Grid.HasCompletedInitialScan; i++)
            Advance(start);

        Assert.True(rig.Grid.HasCompletedInitialScan);
        Assert.Equal(lowerLayer ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Unknown,
            rig.Grid.GetCellState(crestXZ));
        if (!lowerLayer)
            Assert.Equal(FloorReachability.Unreachable, rig.Grid.GetReachability(crestXZ));

        rig.Collision.ResetStats();
        Advance(crest);

        Assert.Equal(crest.Y, rig.Grid.AnchorElevationY, 3);
        Assert.True(rig.Grid.ContainsConfirmedReachableWalkable(crestXZ, isArenaUnbounded: true));
        Assert.True(rig.Hints.IsMechanicsSolverActive);
        Assert.True(rig.Hints.LatestOutput.MaxCastTimeMs is null or >= 3_000L);
        Assert.InRange(rig.Collision.RaycastCount, 1, DynamicFloorSampler.DefaultMaxRaysPerFrame);
    }

    private sealed class MutableMicrosClock : MechanicsIComputeClock
    {
        public long ElapsedMicroseconds { get; set; } = 1_000_000L;
    }

    private sealed class BudgetCountingCollision(
        MutableMicrosClock clock,
        long microsPerFloorProbe,
        long microsPerBarrierProbe = 50L) : IMemApiCollision
    {
        public bool IsAvailable { get; set; } = true;
        public int FloorProbes { get; private set; }
        public int BarrierProbes { get; private set; }
        public int TotalProbes => FloorProbes + BarrierProbes;
        public Func<Vector2, bool>? HasFloorAt { get; set; }

        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = default;
            return false;
        }

        public bool TryProbeFloor(
            Vector2 worldXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float probeUpYalms = 1.5f,
            float maxDropYalms = 4.0f,
            float minNormalY = 0.7f)
        {
            FloorProbes++;
            clock.ElapsedMicroseconds += microsPerFloorProbe;
            var ok = HasFloorAt?.Invoke(worldXZ) ?? true;
            if (!ok)
            {
                hit = default;
                return false;
            }
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, 0f, worldXZ.Y), Vector3.UnitY, probeUpYalms, 1UL);
            return true;
        }

        public bool TryProbeHorizontalBarrier(
            Vector2 fromXZ,
            Vector2 toXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float waistHeightYalms = 0.9f)
        {
            BarrierProbes++;
            clock.ElapsedMicroseconds += microsPerBarrierProbe;
            hit = default;
            return false;
        }
    }

    [Fact]
    public void DynamicFloorSampler_AdvancingClock_EnforcesMicrosecondFrameBudgetCutoff()
    {
        var clock = new MutableMicrosClock();
        var collision = new BudgetCountingCollision(clock, microsPerFloorProbe: 50L);
        var grid = new DynamicFloorGrid();
        var sampler = new DynamicFloorSampler(collision, grid, clock);
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 15f, halfLengthYalms: 15f);
        var playerPos = new Vector3(0f, 0f, 0f);
        var frame = BuildFrame(1_000L, playerPos);

        // 每条射线耗时 50µs，350µs 预算应在 7 条射线处立即截断，远低于 180 条上限。
        sampler.UpdateFrame(in frame, in arena, playerPos, 1.0f, "budget_duty", "p1", false, false);

        Assert.InRange(sampler.LastFrameStats.RaysIssued, 1, 8);
        Assert.True(sampler.LastFrameStats.RaysIssued < DynamicFloorSampler.DefaultMaxRaysPerFrame);
        Assert.Equal(sampler.LastFrameStats.RaysIssued, collision.FloorProbes);
    }

    [Fact]
    public void DynamicFloorSampler_MultiFrameInitialScan_KeepsTopologyHashStableOnIntermediateFrames()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 15f, halfLengthYalms: 15f);
        rig.Collision.SetArenaFloor(arena, floorY: 0f);
        var playerPos = new Vector3(0f, 0f, 0f);

        // 首帧引导：HasData 与 HasConnectivity 立即生效。
        rig.Clock.ElapsedMs = 1_000L;
        var f0 = BuildFrame(rig.Clock.ElapsedMs, playerPos);
        rig.Sampler.UpdateFrame(in f0, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "scan_duty", "p1", false, false);
        Assert.True(rig.Grid.HasData);
        Assert.True(rig.Grid.HasConnectivity);
        Assert.False(rig.Grid.HasCompletedInitialScan);
        var bootstrapHash = rig.Grid.TopologyHash;
        Assert.NotEqual(0UL, bootstrapHash);

        var intermediateFramesObserved = 0;
        for (var i = 1; i < 32; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 16L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos);
            rig.Sampler.UpdateFrame(in frame, in arena, playerPos, rig.Clock.ElapsedMs / 1000f, "scan_duty", "p1", false, false);
            if (!rig.Grid.HasCompletedInitialScan)
            {
                Assert.True(rig.Sampler.LastFrameStats.RaysIssued > 0);
                Assert.Equal(bootstrapHash, rig.Grid.TopologyHash);
                intermediateFramesObserved++;
            }
            else
            {
                break;
            }
        }

        Assert.True(intermediateFramesObserved >= 2);
        Assert.True(rig.Grid.HasCompletedInitialScan);
        Assert.NotEqual(bootstrapHash, rig.Grid.TopologyHash);
    }

    [Fact]
    public void DynamicFloorSampler_MidWaveMapEffectAndDelayedVerify_CoalesceWithoutInterruptingBarrierPass()
    {
        var clock = new MutableMicrosClock();
        var holeActive = false;
        var collision = new BudgetCountingCollision(clock, microsPerFloorProbe: 1L, microsPerBarrierProbe: 1L)
        {
            HasFloorAt = xz => !holeActive || !(MathF.Abs(xz.X - 2f) <= 2f && MathF.Abs(xz.Y) <= 2f)
        };
        var grid = new DynamicFloorGrid();
        var sampler = new DynamicFloorSampler(collision, grid, clock);
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 6f, halfLengthYalms: 6f);
        var playerPos = new Vector3(-4f, 0f, 0f);

        // 第 1 帧：完成地板探测并进入空气墙探测阶段（wave 仍在推进中）。
        var f1 = BuildFrame(1_000L, playerPos);
        sampler.UpdateFrame(in f1, in arena, playerPos, 1.0f, "coalesce_duty", "p1", false, false);
        Assert.False(grid.HasCompletedInitialScan);
        Assert.True(collision.BarrierProbes > 0);
        var floorProbesAfterFrame1 = collision.FloorProbes;

        // 第 2 帧：波次进行中同时挖洞并投递 MapEffect——不得打断当前空气墙阶段或重入地板队列。
        holeActive = true;
        var mapEv = new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 1_050L, 0, 700UL, AuxiliaryValue: 1u);
        var f2 = BuildFrame(1_050L, playerPos, events: [mapEv]);
        sampler.UpdateFrame(in f2, in arena, playerPos, 1.05f, "coalesce_duty", "p1", false, false);
        Assert.Equal(floorProbesAfterFrame1, collision.FloorProbes);

        // 第 3 帧：若仍在空气墙阶段且时间推进超 +0.25s，延迟二次校验也必须延后至波次结束。
        var f3 = BuildFrame(1_400L, playerPos);
        sampler.UpdateFrame(in f3, in arena, playerPos, 1.40f, "coalesce_duty", "p1", false, false);

        // 持续推进直至合并后的重采样波次完成并回到稳态零射线。
        var sawPendingHoleResample = false;
        for (var i = 0; i < 30; i++)
        {
            var ms = 1_450L + (i * 50L);
            var frame = BuildFrame(ms, playerPos);
            sampler.UpdateFrame(in frame, in arena, playerPos, ms / 1000f, "coalesce_duty", "p1", false, false);
            if (grid.GetCellState(new Vector2(2f, 0f)) == DynamicFloorCellState.Blocked)
                sawPendingHoleResample = true;
            if (sawPendingHoleResample && grid.HasCompletedInitialScan && sampler.LastFrameStats.RaysIssued == 0)
                break;
        }

        Assert.True(sawPendingHoleResample);
        Assert.Equal(DynamicFloorCellState.Blocked, grid.GetCellState(new Vector2(2f, 0f)));
        Assert.Equal(0, sampler.LastFrameStats.RaysIssued);
    }

    [Fact]
    public void EncounterPerceptionPipeline_OutOfCombatNonDutyFrame_IssuesZeroRaycastsAndStaysDormant()
    {
        using var rig = new TestRig();
        rig.Collision.SetArenaFloor(ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f), floorY: 0f);
        var playerPos = new Vector3(0f, 0f, 0f);

        for (var i = 0; i < 10; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var frame = BuildFrame(rig.Clock.ElapsedMs, playerPos, inCombat: false) with
            {
                Encounter = new EncounterSnapshot
                {
                    TerritoryId = 128u,
                    DutyState = DutyState.None,
                    InCombat = false,
                    IsPvp = false
                }
            };
            var snap = rig.Perception.EnsurePerceivedForFrame(in frame);
            Assert.True(snap.IsFrameExecutable);
            Assert.Null(snap.Domain.FloorGrid);
        }

        Assert.Equal(0, rig.Collision.RaycastCount);
        Assert.False(rig.Grid.HasAnchor);
        Assert.False(rig.Grid.HasData);
        Assert.Equal(0, rig.Sampler.LastFrameStats.RaysIssued);
    }

    [Theory]
    [InlineData(630.58f, true)]
    [InlineData(625.0f, false)]
    public void DynamicFloorSampler_UnboundedDownwardStairBlockedCell_ReanchorsOnlyWhenGrounded(
        float floorYAtStair, bool expectReanchor)
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateUnbounded();
        const float topY = 631.666f;
        const float stairPlayerY = 630.58f;
        var topPos = new Vector3(0.132f, topY, -10.891f);
        var stairPos = new Vector3(0.132f, stairPlayerY, -8.77f);
        var stairXZ = new Vector2(stairPos.X, stairPos.Z);
        var currentStairFloorY = floorYAtStair;

        rig.Collision.SetFloorEvaluator((xz, _) =>
            xz.Y < -9.5f
                ? (true, topY, Vector3.UnitY, 1UL)
                : (true, currentStairFloorY, Vector3.UnitY, 1UL));

        // 先在楼梯顶端建立基准高度，将下方楼梯格预先扫成 Blocked。
        currentStairFloorY = 625.0f;
        for (var i = 0; i < 12 && rig.Grid.GetCellState(stairXZ) != DynamicFloorCellState.Blocked; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var topFrame = BuildFrame(rig.Clock.ElapsedMs, topPos, inCombat: false);
            rig.Sampler.UpdateFrame(in topFrame, in arena, topPos, rig.Clock.ElapsedMs / 1000f,
                "test_duty", string.Empty, false, false);
        }

        Assert.Equal(DynamicFloorCellState.Blocked, rig.Grid.GetCellState(stairXZ));
        Assert.Equal(topY, rig.Grid.AnchorElevationY, 3);

        // 玩家走到楼梯坡面：脚下实测着地才重锚，滞空不得污染基准高度。
        currentStairFloorY = floorYAtStair;
        rig.Collision.ResetStats();
        rig.Clock.ElapsedMs += 250L;
        var stairFrame = BuildFrame(rig.Clock.ElapsedMs, stairPos, inCombat: true);
        rig.Sampler.UpdateFrame(in stairFrame, in arena, stairPos, rig.Clock.ElapsedMs / 1000f,
            "test_duty", string.Empty, false, false);

        Assert.Equal(expectReanchor ? stairPlayerY : topY, rig.Grid.AnchorElevationY, 3);
        Assert.Equal(expectReanchor ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked,
            rig.Grid.GetCellState(stairXZ));
        Assert.InRange(rig.Collision.RaycastCount, 0, DynamicFloorSampler.DefaultMaxRaysPerFrame);
    }

    [Fact]
    public void DynamicFloorSampler_UnboundedStandingOnUnknownCellWithEmptyQueue_SeedsUnderfoot()
    {
        using var rig = new TestRig();
        var arena = ArenaBounds.CreateUnbounded();
        var startPos = new Vector3(0f, 0f, 0f);
        var standingOnUnknown = new Vector3(8f, 0f, 0f);
        var standingXZ = new Vector2(standingOnUnknown.X, standingOnUnknown.Z);

        // 先在起点左侧建一个封闭孤岛，让初始波次完成且 (8, 0) 保持 Unknown，随后令 (8, 0) 存在地面。
        var bridgeOpen = false;
        rig.Collision.SetFloorEvaluator((xz, _) =>
            (bridgeOpen || xz.X <= 2f)
                ? (true, 0f, Vector3.UnitY, 1UL)
                : (false, 0f, Vector3.UnitY, 0UL));

        for (var i = 0; i < 30 && !rig.Grid.HasCompletedInitialScan; i++)
        {
            rig.Clock.ElapsedMs = 1_000L + (i * 50L);
            var f = BuildFrame(rig.Clock.ElapsedMs, startPos, inCombat: false);
            rig.Sampler.UpdateFrame(in f, in arena, startPos, rig.Clock.ElapsedMs / 1000f, "test_duty", string.Empty, false, false);
        }
        Assert.Equal(DynamicFloorCellState.Unknown, rig.Grid.GetCellState(standingXZ));

        // 玩家站在未超过 12y 重锚阈值的 Unknown 格 (8, 0) 上且队列为空：必须立即补种并确认脚下可行走。
        bridgeOpen = true;
        rig.Clock.ElapsedMs += 50L;
        var fStand = BuildFrame(rig.Clock.ElapsedMs, standingOnUnknown, inCombat: false);
        rig.Sampler.UpdateFrame(in fStand, in arena, standingOnUnknown, rig.Clock.ElapsedMs / 1000f, "test_duty", string.Empty, false, false);
        Assert.Equal(DynamicFloorCellState.Walkable, rig.Grid.GetCellState(standingXZ));
        Assert.True(rig.Grid.ContainsConfirmedReachableWalkable(standingXZ, isArenaUnbounded: true));
    }
}

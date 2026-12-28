using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulator.Mocks;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 动态地形性能与零分配回归测试：
/// 覆盖地砖挖空稳态零分配缓存、输入槽地形快照增量复用、以及多帧扫描与 MapEffect 波次下不饿死后台异步求解器。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class DynamicTerrainPerfRegressionTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const uint TestTerritoryId = 1314u;

    private sealed class TestClock : IClock, MechanicsIComputeClock
    {
        public long ElapsedMs { get; set; } = 1_000L;
        public long ElapsedMicroseconds
        {
            get => ElapsedMs * 1_000L;
            set => ElapsedMs = value / 1_000L;
        }
        public DateTimeOffset UtcNow => new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
    }

    private sealed class TestEncounterModule : EncounterModule
    {
        public TestEncounterModule(ArenaBoundsSpec defaultBounds)
            : base(defaultBounds)
        {
        }
    }

    private sealed class SlowBlockingKernel : ITacticalSolveKernel, IDisposable
    {
        private readonly ManualResetEventSlim _firstSolveStarted = new(false);
        private readonly ManualResetEventSlim _releaseSolve = new(false);
        private int _solveInvocations;
        private int _cancelledInvocations;

        public ManualResetEventSlim FirstSolveStarted => _firstSolveStarted;
        public ManualResetEventSlim ReleaseSolve => _releaseSolve;
        public int SolveInvocations => Volatile.Read(ref _solveInvocations);
        public int CancelledInvocations => Volatile.Read(ref _cancelledInvocations);

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            Interlocked.Increment(ref _solveInvocations);
            _firstSolveStarted.Set();

            // 模拟耗时数帧的后台求解；若被抢占取消则提前退出以暴露活锁。
            while (!_releaseSolve.IsSet)
            {
                if (cancel.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _cancelledInvocations);
                    output.IsValid = false;
                    output.WasPreempted = true;
                    return;
                }
                Thread.Sleep(2);
            }

            output.IsValid = true;
            output.WasPreempted = false;
            output.Epoch = input.Epoch;
            output.Generation = input.Generation;
            output.InputSampledAtMs = input.InputSampledAtMs;
            output.SolvedAtSec = input.NowSec;
            output.CommitAtSec = input.NowSec;
            output.TargetPointXZ = input.SelfPositionXZ;
            output.NextWaypointXZ = input.SelfPositionXZ;
            output.Segments[0] = new TrajectorySegment
            {
                StartXZ = input.SelfPositionXZ,
                EndXZ = input.SelfPositionXZ,
                DepartAtSec = input.NowSec,
                ArriveAtSec = input.NowSec + 1.0f,
                MoveMode = TrajectoryMoveMode.Wait
            };
            output.SegmentCount = 1;
        }

        public void Dispose()
        {
            _releaseSolve.Set();
            _firstSolveStarted.Dispose();
            _releaseSolve.Dispose();
        }
    }

    private static CombatFrame BuildFrame(
        long nowMs,
        Vector3 playerPos,
        CombatEvent[]? events = null)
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
            InCombat: true);

        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TestTerritoryId, 1UL),
            Player = player,
            Party = ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null), events ?? [])
        };
    }

    [Fact]
    public void TileGridAndSinkSetArenaBounds_SteadyStateAllocatesZeroBytes()
    {
        var baseBounds = ArenaBoundsSpec.Rect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        var module = new TestEncounterModule(baseBounds);
        var cfg = TileGridMapEffectConfig.CreateRegularGrid(
            baseBounds,
            originCenterXZ: Vector2.Zero,
            cols: 4,
            rows: 4,
            cellWidth: 10f,
            cellHeight: 10f,
            startMapEffectIndex: 0x01,
            brokenStates: [0x00200010u],
            warnStates: [0x00020001u],
            restoreStates: [0x00080004u],
            resetAllOnCastFinishedActionId: 9001u,
            hazardActionId: 9002u);

        var comp = module.ActivateComponent(new TileGridMapEffectComponent(module, in cfg));
        var sink = new EncounterMechanicSink();

        // 破坏 3 格（<= 16 洞，保持 CustomDiff / Composite 活跃）。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00200010u, ObservedAtSec = 1f });
        comp.OnMapEffect(new MapEffectEvent { Index = 0x02, State = 0x00200010u, ObservedAtSec = 1f });
        comp.OnMapEffect(new MapEffectEvent { Index = 0x03, State = 0x00200010u, ObservedAtSec = 1f });

        // 预热数帧，确保几何缓存与 JIT 就绪。
        for (var i = 0; i < 4; i++)
        {
            var world = new EncounterWorldView { NowSec = 2f + (i * 0.05f), PlayerSlot = 0, RunState = module.RunState };
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);
        }

        Assert.True(sink.HasArenaBounds);
        Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
        Assert.Equal((byte)3, module.CurrentBounds.CutoutCount);
        Assert.Equal(ArenaBoundsKind.Composite, sink.ArenaBounds.Kind);
        var cachedBoundsRef = sink.ArenaBounds;

        // 稳态 100 帧必须零托管堆分配。
        var allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            var world = new EncounterWorldView { NowSec = 3f + (i * 0.05f), PlayerSlot = 0, RunState = module.RunState };
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);
        }
        var allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.Equal(cachedBoundsRef.Kind, sink.ArenaBounds.Kind);
        // ArenaBounds.CreateComposite stores [outer, hole0, hole1, ...].
        Assert.Equal(4, sink.ArenaBounds.Holes.Length);

        // 新增第 4 个破洞时必须立即失效缓存并反映新几何。
        comp.OnMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00200010u, ObservedAtSec = 10f });
        var changedWorld = new EncounterWorldView { NowSec = 10.1f, PlayerSlot = 0, RunState = module.RunState };
        sink.BeginFrame(changedWorld.NowSec);
        module.Update(in changedWorld);
        module.Emit(in changedWorld, sink);
        Assert.Equal((byte)4, module.CurrentBounds.CutoutCount);
        Assert.Equal(5, sink.ArenaBounds.Holes.Length);
        Assert.False(sink.ArenaBounds.ContainsPlayer(new Vector2(15f, -15f)));
    }

    [Fact]
    public void MechanicsSolveDispatcher_CachesFloorGridAndCorridorPatchAcrossFrames()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var clock = new TestClock();
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);

        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        var patch = new RollingWalkablePatch();
        patch.UpdateAnchor(Vector2.Zero, sessionEpoch: 1UL);
        patch.MarkBlockedAt(new Vector2(6f, 0f));

        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(Vector2.Zero, elevationY: 0f);
        floor.SetCellState(Vector2.Zero, DynamicFloorCellState.Walkable, floorY: 0f);
        floor.SetCellState(new Vector2(5f, 0f), DynamicFloorCellState.Blocked, floorY: 0f);
        floor.HasCompletedInitialScan = true;
        floor.RecomputeConnectivity(Vector2.Zero, isArenaUnbounded: false);

        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f
        };
        var domain = new WalkableDomain(arena, patch, floor);
        HazardPrimitive[] hazards = [HazardSpec.Circle(new Vector2(12f, 0f), 3.0f, 0f, 20f, id: 1u).ToPrimitive()];

        // 第 1 帧：首次填充两者并记录缓存键。
        dispatcher.SolveFrame(in domain, hazards, GoalSpec.None(), in player, nowSec: 1.0f);
        var slot = dispatcher.SyncInputSlot;
        Assert.NotNull(slot);
        Assert.Equal(patch.Version, slot.CachedCorridorPatchVersion);
        Assert.True(slot.CorridorPatch.HasAnchor);
        Assert.Equal(patch.OriginMin, slot.CorridorPatch.OriginMin);
        Assert.Equal((ulong)floor.TopologyVersion, slot.CachedFloorTopologyVersion);
        Assert.Equal(floor.TopologyHash, slot.CachedFloorTopologyHash);
        Assert.True(slot.FloorGrid.HasData);

        // 写入非哈希哨兵标记，若后续稳态帧误触发 CopyFrom 会被覆盖。
        var patchCopyVer = slot.CorridorPatch.Version;
        slot.FloorGrid.HasCompletedInitialScan = false;

        // 第 2 帧：地形未变，不应重拷贝或重置。
        dispatcher.SolveFrame(in domain, hazards, GoalSpec.None(), in player, nowSec: 1.05f);
        Assert.Equal(patchCopyVer, slot.CorridorPatch.Version);
        Assert.False(slot.FloorGrid.HasCompletedInitialScan);
        Assert.Equal((ulong)floor.TopologyVersion, slot.CachedFloorTopologyVersion);
        Assert.Equal(floor.TopologyHash, slot.CachedFloorTopologyHash);

        // 第 3 帧：仅 FloorGrid 拓扑变更，必须立即更新 FloorGrid 且保持 CorridorPatch 命中缓存。
        floor.SetCellState(new Vector2(-5f, 0f), DynamicFloorCellState.Blocked, floorY: 0f);
        floor.RecomputeConnectivity(Vector2.Zero, isArenaUnbounded: false);
        dispatcher.SolveFrame(in domain, hazards, GoalSpec.None(), in player, nowSec: 1.10f);
        Assert.Equal((ulong)floor.TopologyVersion, slot.CachedFloorTopologyVersion);
        Assert.Equal(floor.TopologyHash, slot.CachedFloorTopologyHash);
        Assert.True(slot.FloorGrid.HasCompletedInitialScan);
        Assert.Equal(DynamicFloorCellState.Blocked, slot.FloorGrid.GetCellState(new Vector2(-5f, 0f)));
        Assert.Equal(patchCopyVer, slot.CorridorPatch.Version);

        // 第 4 帧：仅 CorridorPatch 变更，必须立即更新 CorridorPatch 且不重拷贝 FloorGrid。
        slot.FloorGrid.HasCompletedInitialScan = false;
        patch.MarkBlockedAt(new Vector2(-6f, 0f));
        dispatcher.SolveFrame(in domain, hazards, GoalSpec.None(), in player, nowSec: 1.15f);
        Assert.NotEqual(patchCopyVer, slot.CorridorPatch.Version);
        Assert.Equal(patch.Version, slot.CachedCorridorPatchVersion);
        Assert.False(slot.FloorGrid.HasCompletedInitialScan);

        // 第 5 帧：地形消失，必须重置并清理缓存键；第 6 帧持续为空不得重复 Reset。
        var emptyDomain = new WalkableDomain(arena);
        dispatcher.SolveFrame(in emptyDomain, hazards, GoalSpec.None(), in player, nowSec: 1.20f);
        Assert.Equal(int.MinValue, slot.CachedCorridorPatchVersion);
        Assert.False(slot.CorridorPatch.HasAnchor);
        Assert.Equal(ulong.MaxValue, slot.CachedFloorTopologyVersion);
        Assert.Equal(0UL, slot.CachedFloorTopologyHash);
        Assert.False(slot.FloorGrid.HasData);

        var patchResetVer = slot.CorridorPatch.Version;
        dispatcher.SolveFrame(in emptyDomain, hazards, GoalSpec.None(), in player, nowSec: 1.25f);
        Assert.Equal(patchResetVer, slot.CorridorPatch.Version);
    }

    [Fact]
    public void MultiFrameFloorScanAndMapEffect_DoesNotStarveAsyncHostOrEmitSteadyStateRays()
    {
        var clock = new TestClock();
        var collision = new MockMemApiCollision { IsAvailable = true };
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        collision.SetArenaFloor(arena, floorY: 0f);

        var floor = new DynamicFloorGrid();
        var sampler = new DynamicFloorSampler(collision, floor, clock);
        var patch = new RollingWalkablePatch();
        patch.UpdateAnchor(Vector2.Zero, sessionEpoch: 1UL);

        using var kernel = new SlowBlockingKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);
        host.Start();

        var playerPos = new Vector3(0f, 0f, 0f);
        var sawTopologyHashChangeWhileInFlight = false;
        var initialHash = 0UL;
        var firstSubmit = true;
        var mapEffectSent = false;

        for (var i = 0; i < 80; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 50L);
            var nowSec = clock.ElapsedMs / 1000f;
            CombatEvent[]? events = null;
            if (!mapEffectSent && floor.HasCompletedInitialScan)
            {
                collision.AddHoleRect(new Vector2(6f, 0f), halfW: 2.5f, halfH: 2.5f);
                events = [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, clock.ElapsedMs, 0, 101UL, AuxiliaryValue: 1u)];
                mapEffectSent = true;
            }

            var frame = BuildFrame(clock.ElapsedMs, playerPos, events);
            sampler.UpdateFrame(in frame, in arena, playerPos, nowSec, "perf_duty", "p1", false, false);

            var slot = host.BeginSubmit();
            if (!firstSubmit)
            {
                // BeginSubmit 走 ClearForReuse，必须保留上次写入的地形缓存版本键。
                Assert.True(slot.CachedCorridorPatchVersion == patch.Version || slot.CachedCorridorPatchVersion == int.MinValue);
            }

            slot.ArenaSummary = new TacticalArenaSummary
            {
                Arena = arena,
                HasCorridorPatch = true,
                HasFloorGrid = floor.HasData
            };
            if (slot.CachedCorridorPatchVersion != patch.Version || !slot.CorridorPatch.HasAnchor || slot.CorridorPatch.OriginMin != patch.OriginMin)
            {
                slot.CorridorPatch.CopyFrom(patch);
                slot.CachedCorridorPatchVersion = patch.Version;
            }
            if (floor.HasData && (slot.CachedFloorTopologyVersion != floor.TopologyVersion
                || slot.CachedFloorTopologyHash != floor.TopologyHash
                || !slot.FloorGrid.HasData
                || slot.FloorGrid.CenterXZ != floor.CenterXZ))
            {
                slot.FloorGrid.CopyFrom(floor);
                slot.CachedFloorTopologyVersion = floor.TopologyVersion;
                slot.CachedFloorTopologyHash = floor.TopologyHash;
            }
            slot.SelfPositionXZ = Vector2.Zero;
            slot.MoveSpeedYalmsPerSec = 6.0f;
            slot.HazardCount = 1;
            slot.Hazards[0] = HazardSpec.Circle(new Vector2(12f, 0f), 3.0f, nowSec, nowSec + 5f, id: 1u).ToPrimitive();

            var fullHash = slot.ComputePreemptionEdgeHash(includeFloorGrid: true);
            var coreHash = slot.ComputePreemptionEdgeHash(includeFloorGrid: false);
            slot.PrecomputedEdgeHash = fullHash;
            slot.PrecomputedCoreEdgeHash = coreHash;
            slot.HasPrecomputedEdgeHash = true;

            if (firstSubmit)
            {
                initialHash = floor.TopologyHash;
                host.CommitSubmit(ComputeTriggerPriority.P0Critical, clock.ElapsedMs, nowSec);
                Assert.True(kernel.FirstSolveStarted.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
                firstSubmit = false;
            }
            else
            {
                if (floor.TopologyHash != initialHash)
                    sawTopologyHashChangeWhileInFlight = true;
                host.CommitSubmit(ComputeTriggerPriority.P0Critical, clock.ElapsedMs, nowSec);
            }

            if (mapEffectSent && sawTopologyHashChangeWhileInFlight && i >= 60)
                break;
        }

        Assert.True(floor.HasCompletedInitialScan);
        Assert.True(mapEffectSent);
        Assert.True(sawTopologyHashChangeWhileInFlight);

        // 释放慢求解后必须顺利提交，且不得因纯地面拓扑变化被抢占活锁。
        kernel.ReleaseSolve.Set();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (host.CompletedSolveCount < 1 && DateTime.UtcNow < deadline)
            Thread.Sleep(5);

        Assert.True(host.CompletedSolveCount >= 1);
        Assert.Equal(0, kernel.CancelledInvocations);
        Assert.Equal(0L, host.PreemptedSolveCount);

        // 扫描及延迟校验波次完成后，稳态帧射线发射量必须严格为 0。
        for (var i = 0; i < 40; i++)
        {
            clock.ElapsedMs += 50L;
            var frame = BuildFrame(clock.ElapsedMs, playerPos);
            sampler.UpdateFrame(in frame, in arena, playerPos, clock.ElapsedMs / 1000f, "perf_duty", "p1", false, false);
        }

        var raysBeforeSteady = collision.RaycastCount;
        for (var i = 0; i < 20; i++)
        {
            clock.ElapsedMs += 50L;
            var frame = BuildFrame(clock.ElapsedMs, playerPos);
            sampler.UpdateFrame(in frame, in arena, playerPos, clock.ElapsedMs / 1000f, "perf_duty", "p1", false, false);
            Assert.Equal(0, sampler.LastFrameStats.RaysIssued);
        }
        Assert.Equal(raysBeforeSteady, collision.RaycastCount);
    }

    [Fact]
    public void MechanicsSolveDispatcherAsync_MultiFrameScanAndMapEffect_CommitsAndStopsRays()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = true;
        var clock = new TestClock();
        var collision = new MockMemApiCollision { IsAvailable = true };
        var arena = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f);
        collision.SetArenaFloor(arena, floorY: 0f);

        var floor = new DynamicFloorGrid();
        var sampler = new DynamicFloorSampler(collision, floor, clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);

        var playerPos = new Vector3(0f, 0f, 0f);
        var playerState = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f
        };
        HazardPrimitive[] hazards = [HazardSpec.Circle(new Vector2(10f, 0f), 3.0f, 1f, 20f, id: 7u).ToPrimitive()];
        var mapEffectSent = false;

        for (var i = 0; i < 45; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 50L);
            var nowSec = clock.ElapsedMs / 1000f;
            CombatEvent[]? events = null;
            if (!mapEffectSent && floor.HasCompletedInitialScan)
            {
                collision.AddHoleRect(new Vector2(5f, 0f), halfW: 2.5f, halfH: 2.5f);
                events = [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, clock.ElapsedMs, 0, 202UL, AuxiliaryValue: 1u)];
                mapEffectSent = true;
            }

            var frame = BuildFrame(clock.ElapsedMs, playerPos, events);
            sampler.UpdateFrame(in frame, in arena, playerPos, nowSec, "perf_duty_async", "p1", false, false);

            var domain = new WalkableDomain(arena, floorGrid: floor.HasData ? floor : null);
            dispatcher.SolveFrame(
                in domain,
                in arena,
                hazards,
                GoalSpec.None(),
                in playerState,
                nowSec,
                sampledAtMs: clock.ElapsedMs,
                selfVelocityXZ: Vector2.Zero,
                selfFacingRad: 0f,
                allies: ReadOnlySpan<TacticalAllyPose>.Empty,
                playerInDangerHint: false);
            Thread.Sleep(5);
        }

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (dispatcher.GetStats().CompletedSolveCount < 1 && DateTime.UtcNow < deadline)
            Thread.Sleep(10);

        Assert.True(mapEffectSent);
        Assert.True(floor.HasCompletedInitialScan);
        Assert.True(dispatcher.GetStats().CompletedSolveCount >= 1);

        // 等待 MapEffect 及其 +0.25s 延迟二次校验波次彻底收敛。
        for (var i = 0; i < 60; i++)
        {
            clock.ElapsedMs += 50L;
            var frame = BuildFrame(clock.ElapsedMs, playerPos);
            sampler.UpdateFrame(in frame, in arena, playerPos, clock.ElapsedMs / 1000f, "perf_duty_async", "p1", false, false);
        }

        var raysBeforeSteady = collision.RaycastCount;
        for (var i = 0; i < 20; i++)
        {
            clock.ElapsedMs += 50L;
            var frame = BuildFrame(clock.ElapsedMs, playerPos);
            sampler.UpdateFrame(in frame, in arena, playerPos, clock.ElapsedMs / 1000f, "perf_duty_async", "p1", false, false);
            Assert.Equal(0, sampler.LastFrameStats.RaysIssued);
        }
        Assert.Equal(raysBeforeSteady, collision.RaycastCount);
    }
}

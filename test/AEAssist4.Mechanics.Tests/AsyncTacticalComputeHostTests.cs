using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Regression tests for AsyncTacticalComputeHost: lazy thread lifecycle and P0 edge-triggered preemption livelock fix.
public sealed class AsyncTacticalComputeHostTests
{
    private sealed class BlockingKernel : ITacticalSolveKernel, IDisposable
    {
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);
        private int _solveCalls;
        private int _cancelObserved;

        public int SolveCalls => Volatile.Read(ref _solveCalls);
        public int CancelObserved => Volatile.Read(ref _cancelObserved);

        public bool WaitUntilEntered(int timeoutMs = 5000) => _entered.Wait(timeoutMs);
        public void Release() => _release.Set();

        public void Dispose()
        {
            _entered.Dispose();
            _release.Dispose();
        }

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            Interlocked.Increment(ref _solveCalls);
            _entered.Set();
            _release.Wait(5000);
            if (cancel.IsCancellationRequested)
            {
                Interlocked.Increment(ref _cancelObserved);
                output.WasPreempted = true;
                output.IsValid = false;
                return;
            }

            output.Segments[0] = new TrajectorySegment
            {
                StartXZ = input.SelfPositionXZ,
                EndXZ = input.SelfPositionXZ,
                ArriveAtSec = input.NowSec,
                DepartAtSec = input.NowSec + 0.5f,
                MoveMode = TrajectoryMoveMode.Stop
            };
            output.SegmentCount = 1;
            output.IsValid = true;
        }
    }

    [Fact]
    public void ConstructorDoesNotStartBackgroundThreadUntilStartCalled()
    {
        var clock = new StubComputeClock();
        var kernel = new TacticalPipelineKernel(clock);
        using var host = new AsyncTacticalComputeHost(kernel, clock);

        Assert.False(host.IsRunning);
        Assert.False(host.IsDisposed);

        host.Start();
        Assert.True(host.IsRunning);

        host.Stop();
        Assert.False(host.IsRunning);
    }

    [Fact]
    public void RestartWhileSolveIsBlockedCancelsOldInputAndSerializesNextSolve()
    {
        using var kernel = new BlockingKernel();
        using var host = new AsyncTacticalComputeHost(kernel, new StubComputeClock());
        host.Start();
        host.BeginSubmit();
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, 0, 0f);
        try
        {
            Assert.True(kernel.WaitUntilEntered());
            Assert.Equal(1, kernel.SolveCalls);
            host.Stop();
            host.Start();
            host.BeginSubmit();
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, 100, 0.1f);
            Assert.False(SpinWait.SpinUntil(() => kernel.SolveCalls > 1, 200));
        }
        finally
        {
            kernel.Release();
        }

        Assert.True(SpinWait.SpinUntil(() => host.CompletedSolveCount > 0, 5000));
        Assert.Equal(1, kernel.CancelObserved);
        Assert.Equal(2, kernel.SolveCalls);
        Assert.True(host.TryConsumeLatestPlan(out var plan));
        Assert.Equal(100L, plan.InputSampledAtMs);
    }

    [Fact]
    public void ConsecutiveInFlightP0SubmitsWithUnchangedTopologyDoNotPreemptAndLivelock()
    {
        var clock = new StubComputeClock();
        using var kernel = new BlockingKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);
        host.Start();

        // First P0 submission establishes the topology edge and enters the blocking kernel.
        var slot = host.BeginSubmit();
        slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
        slot.HazardCount = 1;
        slot.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(5f, 0f), 4f, 0f, 5f, id: 101u);
        slot.AllyCount = 1;
        slot.Allies[0] = new TacticalAllyPose { EntityId = 1, IsAlive = true };
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: 0L, nowSec: 0f);

        try
        {
            Assert.True(kernel.WaitUntilEntered());
            Assert.True(host.IsP0InFlight);

            // Simulate 60 consecutive frames of unchanged P0 topology while the first solve is still running.
            for (var frame = 1; frame <= 60; frame++)
            {
                var next = host.BeginSubmit();
                next.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
                next.HazardCount = 1;
                next.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(5f, 0f), 4f, 0f, 5f, id: 101u);
                next.AllyCount = 1;
                next.Allies[0] = new TacticalAllyPose { EntityId = 1, IsAlive = true };
                host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: frame * 16L, nowSec: frame * 0.016f);
            }
        }
        finally
        {
            // Release the blocked solve: it MUST NOT have been cancelled by the 60 duplicate-topology P0 frames.
            kernel.Release();
        }

        Assert.True(SpinWait.SpinUntil(() => host.CompletedSolveCount >= 1, 5000));
        Assert.Equal(0, kernel.CancelObserved);
        Assert.Equal(0L, host.PreemptedSolveCount);

        host.Stop();
    }

    private sealed class SequencedGateKernel : ITacticalSolveKernel, IDisposable
    {
        private readonly ManualResetEventSlim _firstEntered = new(false);
        private readonly ManualResetEventSlim _releaseFirst = new(false);
        private readonly ManualResetEventSlim _secondEntered = new(false);
        private readonly ManualResetEventSlim _releaseSecond = new(false);
        private int _solveCalls;
        private int _firstCancelled;
        private int _secondCancelled;

        public int SolveCalls => Volatile.Read(ref _solveCalls);
        public int FirstCancelled => Volatile.Read(ref _firstCancelled);
        public int SecondCancelled => Volatile.Read(ref _secondCancelled);

        public bool WaitFirstEntered(int timeoutMs = 5000) => _firstEntered.Wait(timeoutMs);
        public void ReleaseFirst() => _releaseFirst.Set();
        public bool WaitSecondEntered(int timeoutMs = 5000) => _secondEntered.Wait(timeoutMs);
        public void ReleaseSecond() => _releaseSecond.Set();

        public void Dispose()
        {
            _firstEntered.Dispose();
            _releaseFirst.Dispose();
            _secondEntered.Dispose();
            _releaseSecond.Dispose();
        }

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            var callIndex = Interlocked.Increment(ref _solveCalls);
            if (callIndex == 1)
            {
                _firstEntered.Set();
                _releaseFirst.Wait(5000);
                if (cancel.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _firstCancelled);
                    output.WasPreempted = true;
                    output.IsValid = false;
                    return;
                }
            }
            else if (callIndex == 2)
            {
                _secondEntered.Set();
                _releaseSecond.Wait(5000);
                if (cancel.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _secondCancelled);
                    output.WasPreempted = true;
                    output.IsValid = false;
                    return;
                }
            }

            output.Segments[0] = new TrajectorySegment
            {
                StartXZ = input.SelfPositionXZ,
                EndXZ = input.SelfPositionXZ,
                ArriveAtSec = input.NowSec,
                DepartAtSec = input.NowSec + 0.5f,
                MoveMode = TrajectoryMoveMode.Stop
            };
            output.SegmentCount = 1;
            output.IsValid = true;
        }
    }

    private sealed class AlternatingEpilogueRaceKernel : ITacticalSolveKernel, IDisposable
    {
        private readonly ManualResetEventSlim _fastFinishing = new(false);
        private readonly ManualResetEventSlim _gatedEntered = new(false);
        private readonly ManualResetEventSlim _releaseGated = new(false);
        private int _gatedCancelled;

        public int GatedCancelled => Volatile.Read(ref _gatedCancelled);

        public void ResetRound()
        {
            _fastFinishing.Reset();
            _gatedEntered.Reset();
            _releaseGated.Reset();
        }

        public bool WaitFastFinishing(int timeoutMs = 5000) => _fastFinishing.Wait(timeoutMs);
        public bool WaitGatedEntered(int timeoutMs = 5000) => _gatedEntered.Wait(timeoutMs);
        public void ReleaseGated() => _releaseGated.Set();

        public void Dispose()
        {
            _fastFinishing.Dispose();
            _gatedEntered.Dispose();
            _releaseGated.Dispose();
        }

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            var phase = input.InputSampledAtMs % 10L;
            output.Segments[0] = new TrajectorySegment
            {
                StartXZ = input.SelfPositionXZ,
                EndXZ = input.SelfPositionXZ,
                ArriveAtSec = input.NowSec,
                DepartAtSec = input.NowSec + 0.5f,
                MoveMode = TrajectoryMoveMode.Stop
            };
            output.SegmentCount = 1;
            output.IsValid = true;

            if (phase == 1L)
            {
                // 旧求解在即将返回前发信号且不阻塞，使后台线程退出 Solve 清理在途标记的窗口与主线程新核心边沿 P0 提交直接并发交错。
                _fastFinishing.Set();
                return;
            }

            if (phase == 2L)
            {
                _gatedEntered.Set();
                _releaseGated.Wait(5000);
                if (cancel.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _gatedCancelled);
                    output.WasPreempted = true;
                    output.IsValid = false;
                }
            }
        }
    }

    [Fact]
    public void NewerCoreEdgeP0SubmittedJustBeforeOlderSolveFinishesPreservesInFlightAndBlocksNonEdgePreemption()
    {
        var clock = new StubComputeClock();
        using var kernel = new SequencedGateKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);
        host.Start();

        try
        {
            // 1) 第一次核心边沿 P0 进入求解并停在即将结束前。
            var first = host.BeginSubmit();
            first.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
            first.HazardCount = 1;
            first.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(5f, 0f), 4f, 0f, 5f, id: 101u);
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: 0L, nowSec: 0f);

            Assert.True(kernel.WaitFirstEntered());
            Assert.True(host.IsP0InFlight);

            // 2) 在旧求解即将返回前提交一个具有新核心拓扑边沿的 P0（新增第二个危险源）。
            var second = host.BeginSubmit();
            second.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
            second.HazardCount = 2;
            second.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(5f, 0f), 4f, 0f, 5f, id: 101u);
            second.Hazards[1] = HazardPrimitive.CreateCircle(new Vector2(-6f, 3f), 5f, 0f, 5f, id: 102u);
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: 16L, nowSec: 0.016f);

            // 放行旧求解收尾，并等待后台工作线程进入新核心边沿 P0 求解。
            kernel.ReleaseFirst();
            Assert.True(kernel.WaitSecondEntered());

            // 新 P0 的在途锁存必须保持为 true，不得被旧求解的退出路径回写清零。
            Assert.True(host.IsP0InFlight);

            // 3) 随后连续提交相同核心拓扑的非边沿 P0（含仅动态地面版本号变化），均不得抢占打断在途的新 P0。
            for (var frame = 2; frame <= 16; frame++)
            {
                var nonEdge = host.BeginSubmit();
                nonEdge.ArenaSummary = new TacticalArenaSummary
                {
                    Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f),
                    HasFloorGrid = true
                };
                nonEdge.FloorGrid.SetAnchorCenteredAt(Vector2.Zero, 0f);
                nonEdge.FloorGrid.SetCellState(new Vector2(frame, 0f), DynamicFloorCellState.Blocked);
                nonEdge.HazardCount = 2;
                nonEdge.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(5f, 0f), 4f, 0f, 5f, id: 101u);
                nonEdge.Hazards[1] = HazardPrimitive.CreateCircle(new Vector2(-6f, 3f), 5f, 0f, 5f, id: 102u);
                host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: frame * 16L, nowSec: frame * 0.016f);
                Assert.True(host.IsP0InFlight);
            }
        }
        finally
        {
            kernel.ReleaseFirst();
            kernel.ReleaseSecond();
        }

        Assert.True(SpinWait.SpinUntil(() => host.CompletedSolveCount >= 1, 5000));
        Assert.Equal(1, kernel.FirstCancelled);
        Assert.Equal(0, kernel.SecondCancelled);
        Assert.Equal(1L, host.PreemptedSolveCount);

        host.Stop();
        Assert.False(host.IsP0InFlight);
    }

    [Fact]
    public void ConcurrentOlderCompletionEpilogueNeverClearsNewerCoreEdgeP0InFlight()
    {
        var clock = new StubComputeClock();
        using var kernel = new AlternatingEpilogueRaceKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);
        host.Start();

        for (var round = 1; round <= 24; round++)
        {
            kernel.ResetRound();
            var oddId = (uint)((round * 2) - 1);
            var evenId = (uint)(round * 2);
            var baseMs = round * 100L;

            // 阶段 1（sampledAtMs % 10 == 1）：进入内核后立即发信号并无阻塞进入完成尾声（ClearInFlightP0UpTo）。
            var odd = host.BeginSubmit();
            odd.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
            odd.HazardCount = 1;
            odd.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(oddId, 0f), 3f, 0f, 5f, id: 1000u + oddId);
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: baseMs + 1L, nowSec: (baseMs + 1L) * 0.001f);

            Assert.True(kernel.WaitFastFinishing());

            // 阶段 2（sampledAtMs % 10 == 2）：与旧求解完成尾声并发提交更新的核心边沿 P0。
            var even = host.BeginSubmit();
            even.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
            even.HazardCount = 1;
            even.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(evenId, 1f), 4f, 0f, 5f, id: 1000u + evenId);
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: baseMs + 2L, nowSec: (baseMs + 2L) * 0.001f);

            try
            {
                Assert.True(host.IsP0InFlight);
                Assert.True(kernel.WaitGatedEntered());
                Assert.True(host.IsP0InFlight);

                // 阶段 3（sampledAtMs % 10 == 5）：同核心拓扑的尾随 P0 必须被在途锁存挡住，不能误抢占阶段 2 求解。
                var duplicate = host.BeginSubmit();
                duplicate.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
                duplicate.HazardCount = 1;
                duplicate.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(evenId, 1f), 4f, 0f, 5f, id: 1000u + evenId);
                var duplicateGen = host.CommitSubmit(ComputeTriggerPriority.P0Critical, sampledAtMs: baseMs + 5L, nowSec: (baseMs + 5L) * 0.001f);
                Assert.True(host.IsP0InFlight);

                kernel.ReleaseGated();
                Assert.True(SpinWait.SpinUntil(
                    () => !host.IsP0InFlight
                        && (host.TryConsumeLatestPlan(out var latest) || host.TryGetActivePlan(out latest))
                        && latest.Generation == duplicateGen,
                    5000));
            }
            finally
            {
                kernel.ReleaseGated();
            }

            Assert.Equal(0, kernel.GatedCancelled);
        }

        host.Stop();
    }

    [Fact]
    public void HybridAvoidanceSolverKeepsL0StayWhenCorridorCellUnderPlayerIsBlockedWithoutImminentHazard()
    {
        var patch = new RollingWalkablePatch { HasNavexSupport = true };
        var playerPos = new Vector2(-27.0f, 51.3f);
        patch.UpdateAnchor(playerPos, sessionEpoch: 1UL);

        // 模拟 1.5y 粗格中心略微偏离网格而被标为 Blocked，同时周边相邻格为 Walkable。
        patch.ApplyProbeResult(playerPos, isWalkable: false);
        Assert.Equal(WalkableCellState.Blocked, patch.GetCellState(playerPos));
        patch.ApplyProbeResult(playerPos + new Vector2(1.5f, 0f), isWalkable: true);
        patch.ApplyProbeResult(playerPos + new Vector2(-1.5f, 0f), isWalkable: true);
        patch.ApplyProbeResult(playerPos + new Vector2(0f, 1.5f), isWalkable: true);
        patch.ApplyProbeResult(playerPos + new Vector2(0f, -1.5f), isWalkable: true);

        var domain = WalkableDomain.FromCorridor(patch);
        var workspace = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var player = new SolverPlayerState { Position = playerPos, MoveSpeedYalmsPerSec = 6.0f };
        var config = new SolverConfig();
        var noGoal = GoalSpec.None();

        // 1. 0 危险源：保持 L0Stay，不误把玩家拉回邻格。
        var idleResult = solver.Solve(workspace, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in noGoal, in player, nowSec: 1.0f, in config);
        Assert.Equal(SolveTier.L0Stay, idleResult.Tier);
        Assert.False(idleResult.NeedsMove);

        // 2. 存在远端非重叠危险源（stayMinSdf >= 0）：同样保持 L0Stay。
        ReadOnlySpan<HazardPrimitive> distantHazards = [HazardPrimitive.CreateCircle(playerPos + new Vector2(12f, 0f), 3f, 0f, 5f, id: 201u)];
        var safeResult = solver.Solve(workspace, in domain, distantHazards, in noGoal, in player, nowSec: 1.0f, in config);
        Assert.Equal(SolveTier.L0Stay, safeResult.Tier);
        Assert.False(safeResult.NeedsMove);

        // 3. 真实危险源覆盖玩家位置时仍正常躲避，且落点不得选在 Blocked 格内。
        ReadOnlySpan<HazardPrimitive> hitHazards = [HazardPrimitive.CreateCircle(playerPos, 1.2f, 0f, 5f, id: 202u)];
        var dodgeResult = solver.Solve(workspace, in domain, hitHazards, in noGoal, in player, nowSec: 1.0f, in config);
        Assert.True(dodgeResult.NeedsMove);
        Assert.NotEqual(WalkableCellState.Blocked, patch.GetCellState(dodgeResult.TargetPoint));
    }
}

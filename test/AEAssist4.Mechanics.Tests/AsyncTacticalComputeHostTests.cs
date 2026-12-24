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

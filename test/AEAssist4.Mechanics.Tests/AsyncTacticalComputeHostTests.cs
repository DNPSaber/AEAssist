using System.Diagnostics;
using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Regression tests for AsyncTacticalComputeHost: lazy thread lifecycle and P0 edge-triggered preemption livelock fix.
public sealed class AsyncTacticalComputeHostTests
{
    private sealed class BlockingKernel : ITacticalSolveKernel
    {
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);
        private int _solveCalls;
        private int _cancelObserved;

        public int SolveCalls => Volatile.Read(ref _solveCalls);
        public int CancelObserved => Volatile.Read(ref _cancelObserved);

        public void WaitUntilEntered(int timeoutMs = 2000) => _entered.Wait(timeoutMs);
        public void Release() => _release.Set();

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            Interlocked.Increment(ref _solveCalls);
            _entered.Set();
            _release.Wait(2000);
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
    public void ConsecutiveInFlightP0SubmitsWithUnchangedTopologyDoNotPreemptAndLivelock()
    {
        var clock = new StubComputeClock();
        var kernel = new BlockingKernel();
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

        kernel.WaitUntilEntered();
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

        // Release the blocked solve: it MUST NOT have been cancelled by the 60 duplicate-topology P0 frames.
        kernel.Release();

        var sw = Stopwatch.StartNew();
        while (host.CompletedSolveCount < 1 && sw.ElapsedMilliseconds < 2000)
            Thread.Sleep(5);

        Assert.True(host.CompletedSolveCount >= 1);
        Assert.Equal(0, kernel.CancelObserved);
        Assert.Equal(0L, host.PreemptedSolveCount);

        host.Stop();
    }
}

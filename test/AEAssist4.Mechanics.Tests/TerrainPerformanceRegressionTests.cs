using System.Diagnostics;
using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>纯库地形性能瓶颈优化回归与等价性测试。</summary>
public sealed class TerrainPerformanceRegressionTests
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
        public void ResetEntered() => _entered.Reset();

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

    private static DynamicFloorGrid CreateAnchoredGrid(Vector2 centerXZ, float elevationY = 0f)
    {
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(centerXZ, elevationY);
        return grid;
    }

    private static void FillRect(DynamicFloorGrid grid, int x0, int z0, int x1, int z1, DynamicFloorCellState state)
    {
        for (var gz = z0; gz <= z1; gz++)
        {
            for (var gx = x0; gx <= x1; gx++)
                grid.SetCellState(gx, gz, state, 0f);
        }
    }

    private static Vector2 BruteForceClampReachableWalkable(DynamicFloorGrid grid, Vector2 point, in ArenaBounds arena, float extraMargin)
    {
        if (!grid.HasAnchor)
            return arena.IsUnbounded ? point : arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin);

        var isUnbounded = arena.IsUnbounded;
        if (grid.ContainsReachableWalkable(point, isUnbounded, extraMargin)
            && (isUnbounded || arena.ContainsPlayer(point, extraMargin)))
        {
            return point;
        }

        var best = point;
        var bestDistSq = float.PositiveInfinity;
        var reach = grid.ReachabilityMap;
        var cells = grid.RawCells;
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            var row = gz * DynamicFloorGrid.GridSide;
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                var idx = row + gx;
                if (grid.HasConnectivity)
                {
                    if (reach[idx] != FloorReachability.Reachable)
                        continue;
                }
                else if (isUnbounded)
                {
                    if (cells[idx] != DynamicFloorCellState.Walkable)
                        continue;
                }
                else if (cells[idx] == DynamicFloorCellState.Blocked)
                {
                    continue;
                }

                var center = grid.GetCellCenter(gx, gz);
                var dSq = Vector2.DistanceSquared(point, center);
                if (dSq >= bestDistSq)
                    continue;
                if (!isUnbounded && !arena.ContainsPlayer(center, extraMargin))
                    continue;
                if (!grid.ContainsPhysicalFloor(center, isUnbounded, extraMargin))
                    continue;

                bestDistSq = dSq;
                best = center;
            }
        }

        if (float.IsFinite(bestDistSq))
            return best;

        return isUnbounded ? point : arena.ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin);
    }

    private static bool BruteForceEnterRectHole(in ArenaBounds hole, Vector2 origin, Vector2 dirUnit, float maxDistance, float expandMargin, out float hitDistance)
    {
        var tWalk = 0f;
        for (var step = 0; step < 128 && tWalk <= maxDistance; step++)
        {
            var distOutside = -hole.SignedDistanceInside(origin + (dirUnit * tWalk), applyPlayerInset: false, extraMargin: 0f) - expandMargin;
            if (distOutside <= 1e-3f)
            {
                hitDistance = tWalk;
                return true;
            }
            tWalk += MathF.Max(distOutside, 0.005f);
        }

        hitDistance = 0f;
        return false;
    }

    [Theory]
    [InlineData(false, 0f)]
    [InlineData(true, 0f)]
    [InlineData(false, 0.75f)]
    [InlineData(true, 0.75f)]
    public void ClampReachableWalkable_MatchesBruteForceEuclideanDistanceAcrossTopologies(bool isUnbounded, float extraMargin)
    {
        // Topology: narrow bridge, disconnected island, blocked center.
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRect(grid, 0, 0, DynamicFloorGrid.GridSide - 1, DynamicFloorGrid.GridSide - 1, DynamicFloorCellState.Blocked);
        // West platform
        FillRect(grid, 10, 18, 18, 30, DynamicFloorCellState.Walkable);
        // Narrow 2-cell bridge
        FillRect(grid, 19, 23, 28, 24, DynamicFloorCellState.Walkable);
        // East platform with blocked center hole
        FillRect(grid, 29, 18, 38, 30, DynamicFloorCellState.Walkable);
        FillRect(grid, 32, 22, 35, 26, DynamicFloorCellState.Blocked);
        // Disconnected island (far north)
        FillRect(grid, 20, 4, 28, 10, DynamicFloorCellState.Walkable);

        var seedPos = grid.GetCellCenter(14, 24);
        grid.RecomputeConnectivity(seedPos, isUnbounded);

        var arena = isUnbounded
            ? ArenaBounds.CreateUnbounded()
            : ArenaBounds.CreateRect(Vector2.Zero, 26f, 26f);

        Vector2[] testPoints =
        [
            grid.GetCellCenter(14, 24),          // valid inside
            grid.GetCellCenter(33, 24),          // blocked center of east platform
            grid.GetCellCenter(24, 7),           // disconnected island
            grid.GetCellCenter(24, 21),          // south of narrow bridge
            grid.GetCellCenter(24, 27),          // north of narrow bridge
            new Vector2(-45f, -45f),             // off-grid SW corner
            new Vector2(45f, -45f),              // off-grid SE corner
            new Vector2(-45f, 45f),              // off-grid NW corner
            new Vector2(45f, 45f),               // off-grid NE corner
            new Vector2(-50f, 0f),               // off-grid W edge
            new Vector2(50f, 0f),                // off-grid E edge
            new Vector2(0f, -50f),               // off-grid S edge
            new Vector2(0f, 50f),                // off-grid N edge
            grid.AnchorOriginMinXZ + new Vector2(DynamicFloorGrid.GridExtentYalms, DynamicFloorGrid.GridExtentYalms) // exact max corner
        ];

        foreach (var pt in testPoints)
        {
            var expected = BruteForceClampReachableWalkable(grid, pt, in arena, extraMargin);
            var actual = grid.ClampReachableWalkable(pt, in arena, extraMargin);
            var expectedDist = Vector2.Distance(pt, expected);
            var actualDist = Vector2.Distance(pt, actual);
            Assert.True(
                MathF.Abs(actualDist - expectedDist) <= 1e-3f,
                $"Mismatch at pt={pt}, unbounded={isUnbounded}, margin={extraMargin}: expected {expected} (d={expectedDist:F4}), actual {actual} (d={actualDist:F4}).");
        }
    }

    [Fact]
    public void ClampReachableWalkable_ZeroReachableCells_ReturnsFallbackImmediately()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRect(grid, 0, 0, DynamicFloorGrid.GridSide - 1, DynamicFloorGrid.GridSide - 1, DynamicFloorCellState.Blocked);
        grid.RecomputeConnectivity(Vector2.Zero, isArenaUnbounded: false);
        Assert.Equal(0, grid.ReachableCellCount);

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 10f);
        var outside = new Vector2(20f, 0f);
        Assert.Equal(arena.ClampInside(outside, applyPlayerInset: true, extraMargin: 0f), grid.ClampReachableWalkable(outside, in arena));

        var unbounded = ArenaBounds.CreateUnbounded();
        Assert.Equal(outside, grid.ClampReachableWalkable(outside, in unbounded));
    }

    [Fact]
    public void ClampReachableWalkable_WithoutConnectivity_MatchesBruteForce()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRect(grid, 20, 20, 28, 28, DynamicFloorCellState.Walkable);
        grid.SetCellState(24, 24, DynamicFloorCellState.Blocked);
        Assert.False(grid.HasConnectivity);

        var arena = ArenaBounds.CreateUnbounded();
        var pt = grid.GetCellCenter(24, 24);
        var expected = BruteForceClampReachableWalkable(grid, pt, in arena, 0f);
        var actual = grid.ClampReachableWalkable(pt, in arena, 0f);
        Assert.Equal(Vector2.Distance(pt, expected), Vector2.Distance(pt, actual), precision: 3);
    }

    [Fact]
    public void CopyBlockedCellCenters_ReturnsZeroWhenNoBlockedCells()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRect(grid, 20, 20, 26, 26, DynamicFloorCellState.Walkable);
        Span<Vector2> buffer = stackalloc Vector2[16];
        Assert.Equal(0, grid.CopyBlockedCellCenters(buffer));
    }

    [Fact]
    public void ContainsConfirmedSlideLanding_MatchesSplitChecks()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRect(grid, 20, 20, 24, 24, DynamicFloorCellState.Walkable);
        FillRect(grid, 26, 20, 28, 24, DynamicFloorCellState.Walkable); // disconnected island
        grid.SetCellState(25, 22, DynamicFloorCellState.Blocked);
        var player = grid.GetCellCenter(22, 22);
        grid.RecomputeConnectivity(player, isArenaUnbounded: true);

        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: grid);
        Vector2[] pts =
        [
            player,
            grid.GetCellCenter(27, 22), // disconnected walkable
            grid.GetCellCenter(25, 22), // blocked
            grid.GetCellCenter(10, 10)  // unknown in unbounded
        ];

        foreach (var pt in pts)
        {
            var expected = grid.ContainsConfirmedPhysicalFloor(pt, isArenaUnbounded: true, 0f)
                && grid.ContainsReachableWalkable(pt, isArenaUnbounded: true, 0f);
            Assert.Equal(expected, domain.ContainsConfirmedSlideLanding(pt, nowSec: 0f));
        }
    }

    [Fact]
    public void TryRaycastExitComposite_AnalyticRectHoleMatchesBruteForceSphereTrace()
    {
        var outer = ArenaBounds.CreateCircle(Vector2.Zero, 25f, playerEdgeInsetYalms: 0.5f);
        var rectHole = ArenaBounds.CreateRect(new Vector2(6f, 2f), halfWidthYalms: 2.5f, halfLengthYalms: 4.0f, rotationRadians: 0.45f, playerEdgeInsetYalms: 0f);
        var composite = ArenaBounds.CreateComposite(outer, [rectHole], overrideEdgeInsetYalms: 0.5f);

        (Vector2 Origin, Vector2 Dir, string Case)[] cases =
        [
            (new Vector2(-5f, -5f), Vector2.Normalize(new Vector2(-1f, -0.3f)), "miss"),
            (new Vector2(-2f, 2f), Vector2.Normalize(new Vector2(1f, 0f)), "flat-edge"),
            (new Vector2(0f, -4f), Vector2.Normalize(new Vector2(rectHole.Center.X + 2.8f, rectHole.Center.Y + 4.2f) - new Vector2(0f, -4f)), "corner-graze"),
            (rectHole.Center, Vector2.Normalize(new Vector2(1f, 0.5f)), "inside-origin"),
            (new Vector2(6f, 12f), Vector2.Normalize(new Vector2(0f, -1f)), "rotated-approach")
        ];

        foreach (var c in cases)
        {
            var analyticHit = composite.TryRaycastExit(c.Origin, c.Dir, 30f, out var analyticT, out _, applyPlayerInset: true, extraMargin: 0f);
            var outerHit = outer.TryRaycastExit(c.Origin, c.Dir, 30f, out var outerT, out _, applyPlayerInset: true, extraMargin: 0f);
            var holeHit = BruteForceEnterRectHole(in rectHole, c.Origin, c.Dir, outerHit ? outerT : 30f, 0.5f, out var holeT);
            var expectedHit = outerHit || holeHit;
            var expectedT = (outerHit && holeHit) ? MathF.Min(outerT, holeT) : (holeHit ? holeT : outerT);

            Assert.True(analyticHit == expectedHit, $"Case {c.Case}: expected hit={expectedHit}, got {analyticHit}.");
            if (expectedHit)
                Assert.True(MathF.Abs(analyticT - expectedT) <= 0.05f, $"Case {c.Case}: expected t={expectedT:F3}, got {analyticT:F3}.");
        }
    }

    [Fact]
    public void TryRaycastExitComposite_SixteenRectHolesRadialSweepIsFast()
    {
        var holes = new ArenaBounds[16];
        for (var i = 0; i < 16; i++)
        {
            var angle = i * (MathF.PI * 2f / 16f);
            var center = new Vector2(MathF.Cos(angle) * 10f, MathF.Sin(angle) * 10f);
            holes[i] = ArenaBounds.CreateRect(center, halfWidthYalms: 1.1f, halfLengthYalms: 1.5f, rotationRadians: angle, playerEdgeInsetYalms: 0f);
        }

        var composite = ArenaBounds.CreateComposite(ArenaBounds.CreateCircle(Vector2.Zero, 22f), holes);

        // Warmup JIT
        for (var i = 0; i < 32; i++)
        {
            var a = i * (MathF.PI * 2f / 32f);
            composite.TryRaycastExit(Vector2.Zero, new Vector2(MathF.Cos(a), MathF.Sin(a)), 25f, out _, out _);
        }

        var sw = Stopwatch.StartNew();
        const int rays = 4096;
        var hits = 0;
        for (var i = 0; i < rays; i++)
        {
            var a = i * (MathF.PI * 2f / rays);
            if (composite.TryRaycastExit(Vector2.Zero, new Vector2(MathF.Cos(a), MathF.Sin(a)), 25f, out _, out _))
                hits++;
        }
        sw.Stop();

        Assert.True(hits > 0);
        Assert.True(sw.ElapsedMilliseconds < 250, $"16-hole composite raycast sweep took {sw.ElapsedMilliseconds}ms for {rays} rays.");
    }

    [Fact]
    public void HybridAvoidanceSolver_BrokenFloorGridWithFutureHazardsSolvesFastAndSafely()
    {
        var grid = CreateAnchoredGrid(Vector2.Zero);
        FillRect(grid, 10, 10, 38, 38, DynamicFloorCellState.Walkable);
        // Carve several broken tiles forming narrow lanes.
        FillRect(grid, 22, 10, 23, 22, DynamicFloorCellState.Blocked);
        FillRect(grid, 25, 25, 27, 38, DynamicFloorCellState.Blocked);
        FillRect(grid, 16, 20, 18, 28, DynamicFloorCellState.Blocked);

        var playerPos = grid.GetCellCenter(20, 24);
        grid.RecomputeConnectivity(playerPos, isArenaUnbounded: false);

        var domain = new WalkableDomain(ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f), null, grid);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        ReadOnlySpan<HazardPrimitive> active =
        [
            HazardPrimitive.CreateCircle(playerPos, 4.0f, 1.5f, 3.0f, id: 1u)
        ];
        ReadOnlySpan<HazardPrimitive> future =
        [
            HazardPrimitive.CreateRect(new Vector2(-8f, 0f), 0f, 18f, 6f, 18f, 3.5f, 4.5f, id: 2u),
            HazardPrimitive.CreateRect(new Vector2(8f, 0f), 0f, 18f, 6f, 18f, 5.0f, 6.0f, id: 3u),
            HazardPrimitive.CreateCircle(new Vector2(0f, 6f), 5.0f, 6.2f, 7.0f, id: 4u)
        ];

        // Warmup JIT
        _ = solver.Solve(ws, in domain, active, HardConstraintBuffer.Empty, CombatValueField.None, in player, 0f, in cfg, future);
        solver.ResetHysteresis();

        var sw = Stopwatch.StartNew();
        const int iterations = 20;
        SolverResult last = default;
        for (var i = 0; i < iterations; i++)
        {
            last = solver.Solve(ws, in domain, active, HardConstraintBuffer.Empty, CombatValueField.None, in player, 0f, in cfg, future);
        }
        sw.Stop();

        Assert.NotEqual(SolveTier.Unavoidable, last.Tier);
        Assert.True(domain.ContainsWalkable(last.TargetPoint, 0f));
        Assert.True(sw.ElapsedMilliseconds < 500, $"20 solves with broken floor grid and future hazards took {sw.ElapsedMilliseconds}ms.");
    }

    [Fact]
    public void TacticalInputSlot_ClearForReusePreservesCachesWhileClearResetsEverything()
    {
        var slot = new TacticalInputSlot();
        slot.FloorGrid.SetAnchorCenteredAt(Vector2.Zero, 0f);
        slot.FloorGrid.SetCellState(24, 24, DynamicFloorCellState.Walkable);
        slot.FloorGrid.RecomputeConnectivity(Vector2.Zero, isArenaUnbounded: false);
        slot.CachedFloorTopologyVersion = slot.FloorGrid.TopologyVersion;
        slot.CachedFloorTopologyHash = slot.FloorGrid.TopologyHash;

        slot.CorridorPatch.UpdateAnchor(Vector2.Zero, sessionEpoch: 3UL);
        slot.CorridorPatch.ApplyProbeResult(Vector2.Zero, isWalkable: true);
        slot.CachedCorridorPatchVersion = slot.CorridorPatch.Version;

        slot.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f), HasFloorGrid = true, HasCorridorPatch = true };
        slot.HazardCount = 2;
        slot.HasPrecomputedEdgeHash = true;
        slot.PrecomputedEdgeHash = 123UL;
        slot.PrecomputedCoreEdgeHash = 456UL;

        slot.ClearForReuse();
        Assert.True(slot.FloorGrid.HasData);
        Assert.True(slot.CorridorPatch.HasAnchor);
        Assert.Equal(slot.FloorGrid.TopologyVersion, slot.CachedFloorTopologyVersion);
        Assert.Equal(slot.FloorGrid.TopologyHash, slot.CachedFloorTopologyHash);
        Assert.Equal(slot.CorridorPatch.Version, slot.CachedCorridorPatchVersion);
        Assert.True(slot.ArenaSummary.Arena.IsUnbounded);
        Assert.False(slot.ArenaSummary.HasFloorGrid);
        Assert.False(slot.ArenaSummary.HasCorridorPatch);
        Assert.Equal(0, slot.HazardCount);
        Assert.False(slot.HasPrecomputedEdgeHash);
        Assert.Equal(0UL, slot.PrecomputedEdgeHash);
        Assert.Equal(0UL, slot.PrecomputedCoreEdgeHash);

        slot.Clear();
        Assert.False(slot.FloorGrid.HasData);
        Assert.False(slot.CorridorPatch.HasAnchor);
        Assert.Equal(ulong.MaxValue, slot.CachedFloorTopologyVersion);
        Assert.Equal(0UL, slot.CachedFloorTopologyHash);
        Assert.Equal(int.MinValue, slot.CachedCorridorPatchVersion);
    }

    [Fact]
    public void AsyncTacticalComputeHost_FloorGridOnlyChangeDoesNotCancelInFlightP0_WhileCoreEdgeDoes()
    {
        var clock = new StubComputeClock();
        using var kernel = new BlockingKernel();
        using var host = new AsyncTacticalComputeHost(kernel, clock);
        host.Start();

        var gridA = CreateAnchoredGrid(Vector2.Zero);
        FillRect(gridA, 20, 20, 28, 28, DynamicFloorCellState.Walkable);
        gridA.RecomputeConnectivity(Vector2.Zero, isArenaUnbounded: false);

        var gridB = CreateAnchoredGrid(Vector2.Zero);
        FillRect(gridB, 20, 20, 28, 28, DynamicFloorCellState.Walkable);
        gridB.SetCellState(26, 26, DynamicFloorCellState.Blocked);
        gridB.RecomputeConnectivity(Vector2.Zero, isArenaUnbounded: false);
        Assert.NotEqual(gridA.TopologyHash, gridB.TopologyHash);

        // Initial P0 submit with gridA enters the blocking kernel.
        var s0 = host.BeginSubmit();
        s0.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f), HasFloorGrid = true };
        s0.FloorGrid.CopyFrom(gridA);
        s0.HazardCount = 1;
        s0.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(6f, 0f), 3f, 0f, 5f, id: 1u);
        var coreHash = s0.ComputePreemptionEdgeHash(includeFloorGrid: false);
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, 0L, 0f);

        try
        {
            Assert.True(kernel.WaitUntilEntered());
            Assert.True(host.IsP0InFlight);

            // Change ONLY FloorGrid.TopologyHash while P0 is in flight: must NOT cancel!
            var s1 = host.BeginSubmit();
            s1.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f), HasFloorGrid = true };
            s1.FloorGrid.CopyFrom(gridB);
            s1.HazardCount = 1;
            s1.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(6f, 0f), 3f, 0f, 5f, id: 1u);
            Assert.Equal(coreHash, s1.ComputePreemptionEdgeHash(includeFloorGrid: false));
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, 16L, 0.016f);

            Thread.Sleep(40);
            Assert.Equal(0, kernel.CancelObserved);
            Assert.Equal(0L, host.PreemptedSolveCount);

            // Change core topology (add a second hazard): MUST preempt in-flight P0!
            var s2 = host.BeginSubmit();
            s2.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f), HasFloorGrid = true };
            s2.FloorGrid.CopyFrom(gridB);
            s2.HazardCount = 2;
            s2.Hazards[0] = HazardPrimitive.CreateCircle(new Vector2(6f, 0f), 3f, 0f, 5f, id: 1u);
            s2.Hazards[1] = HazardPrimitive.CreateCircle(new Vector2(-6f, 0f), 3f, 0f, 5f, id: 2u);
            s2.HasPrecomputedEdgeHash = true;
            s2.PrecomputedEdgeHash = s2.ComputePreemptionEdgeHash(includeFloorGrid: true);
            s2.PrecomputedCoreEdgeHash = s2.ComputePreemptionEdgeHash(includeFloorGrid: false);
            host.CommitSubmit(ComputeTriggerPriority.P0Critical, 32L, 0.032f);
        }
        finally
        {
            kernel.Release();
        }

        Assert.True(SpinWait.SpinUntil(() => host.PreemptedSolveCount >= 1 && host.CompletedSolveCount >= 1, 5000));
        Assert.Equal(1, kernel.CancelObserved);
        host.Stop();
    }

    [Fact]
    public void RollingWalkablePatch_VersionIncrementsOnMutationsAndSkipsNoOps()
    {
        var patch = new RollingWalkablePatch();
        var v0 = patch.Version;

        patch.UpdateAnchor(Vector2.Zero, sessionEpoch: 1UL);
        Assert.True(patch.Version > v0);
        var vAfterAnchor = patch.Version;

        // Re-updating same anchor and epoch must not bump Version.
        patch.UpdateAnchor(Vector2.Zero, sessionEpoch: 1UL);
        Assert.Equal(vAfterAnchor, patch.Version);

        Assert.True(patch.ApplyProbeResult(Vector2.Zero, isWalkable: true));
        Assert.True(patch.Version > vAfterAnchor);
        var vAfterProbe = patch.Version;

        // Re-probing same state must not bump Version.
        Assert.True(patch.ApplyProbeResult(Vector2.Zero, isWalkable: true));
        Assert.Equal(vAfterProbe, patch.Version);

        Assert.True(patch.MarkBlockedAt(new Vector2(3f, 0f)));
        Assert.True(patch.Version > vAfterProbe);
        var vAfterBlock = patch.Version;

        ReadOnlySpan<Vector2> poly = [new Vector2(-3f, 0f), new Vector2(-3f, 3f)];
        Assert.True(patch.PrefillFromNavexPolyline(poly) > 0);
        Assert.True(patch.Version > vAfterBlock);
        var vAfterPrefill = patch.Version;

        patch.RecordFootprint(new Vector2(0f, 3f));
        Assert.True(patch.Version > vAfterPrefill);
        var vAfterFootprint = patch.Version;

        patch.UpdateFallbackEntityHull([Vector2.Zero, new Vector2(2f, 0f), new Vector2(0f, 2f)]);
        Assert.True(patch.Version > vAfterFootprint);
        var vAfterHull = patch.Version;

        patch.RecordBlockedDirection(Vector2.Zero, Vector2.UnitX, nowSec: 0f);
        Assert.True(patch.Version > vAfterHull);
        var vAfterDir = patch.Version;

        patch.HasNavexSupport = false;
        Assert.True(patch.Version > vAfterDir);
        var vAfterNavex = patch.Version;

        // Setting identical flag must not bump Version.
        patch.HasNavexSupport = false;
        Assert.Equal(vAfterNavex, patch.Version);

        var copy = new RollingWalkablePatch();
        var cv0 = copy.Version;
        copy.CopyFrom(patch);
        Assert.True(copy.Version > cv0);

        patch.Reset();
        Assert.True(patch.Version > vAfterNavex);
    }

    [Fact]
    public void ArenaBoundsSpec_GeometricallyEqualsComparesVerticesAndCutouts()
    {
        var polyA = ArenaBoundsSpec.ConvexPolygon([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]);
        var polyB = ArenaBoundsSpec.ConvexPolygon([new(0, 0), new(10, 0), new(10, 10), new(0, 10)]);
        var polyC = ArenaBoundsSpec.ConvexPolygon([new(0, 0), new(10, 0), new(10, 10), new(1, 10)]);
        Assert.True(polyA.GeometricallyEquals(in polyB));
        Assert.False(polyA.GeometricallyEquals(in polyC));

        Span<ArenaCutout> cutouts = stackalloc ArenaCutout[16];
        for (var i = 0; i < 16; i++)
            cutouts[i] = i % 2 == 0
                ? ArenaCutout.Circle(new Vector2(i, 0f), 1.5f)
                : ArenaCutout.Rect(new Vector2(i, 2f), 1.0f, 2.0f, 0.25f);

        var multiA = ArenaBoundsSpec.CustomMultiDiff(Vector2.Zero, 20f, 20f, cutouts, rotationRad: 0.1f);
        var multiB = ArenaBoundsSpec.CustomMultiDiff(Vector2.Zero, 20f, 20f, cutouts, rotationRad: 0.1f);
        Assert.True(multiA.GeometricallyEquals(in multiB));

        cutouts[15] = ArenaCutout.Rect(new Vector2(15f, 2f), 1.0f, 2.0f, 0.5f); // rotation changed
        var multiRot = ArenaBoundsSpec.CustomMultiDiff(Vector2.Zero, 20f, 20f, cutouts, rotationRad: 0.1f);
        Assert.False(multiA.GeometricallyEquals(in multiRot));

        cutouts[15] = ArenaCutout.Circle(new Vector2(15f, 2f), 1.0f); // IsRect changed
        var multiKind = ArenaBoundsSpec.CustomMultiDiff(Vector2.Zero, 20f, 20f, cutouts, rotationRad: 0.1f);
        Assert.False(multiA.GeometricallyEquals(in multiKind));

        Assert.False(ArenaBoundsSpec.Circle(Vector2.Zero, 10f).GeometricallyEquals(ArenaBoundsSpec.Circle(Vector2.Zero, 11f)));
        Assert.True(ArenaBoundsSpec.Unbounded().GeometricallyEquals(ArenaBoundsSpec.Unbounded()));
    }
}

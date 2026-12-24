using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>单阶段/多阶段战术求解管线内核（实现 <see cref="ITacticalSolveKernel"/>，零 Dalamud/Core 依赖）。</summary>
public sealed class TacticalPipelineKernel : ITacticalSolveKernel
{
    private readonly HybridAvoidanceSolver _solver = new();
    private readonly SolverWorkspace _workspace = new();
    private readonly IComputeClock _clock;

    /// <summary>构造战术求解管线内核。</summary>
    public TacticalPipelineKernel(IComputeClock? computeClock = null)
    {
        _clock = computeClock ?? StopwatchComputeClock.Shared;
    }

    /// <inheritdoc />
    public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (cancel.IsCancellationRequested)
        {
            output.WasPreempted = true;
            output.IsValid = false;
            return;
        }

        var domain = input.ArenaSummary.HasCorridorPatch && input.CorridorPatch.HasAnchor
            ? new WalkableDomain(input.ArenaSummary.Arena, input.CorridorPatch)
            : WalkableDomain.FromArena(input.ArenaSummary.Arena);
        var player = input.ToSolverPlayerState(useExtrapolatedPosition: true);
        var hazards = input.Hazards.AsSpan(0, Math.Clamp(input.HazardCount, 0, TacticalInputSlot.MaxHazards));
        var startSec = input.HasExplicitSolveOrigin ? input.SolveOriginTimeSec : input.NowSec;
        ReadOnlySpan<BranchSafeRegion> branches = input.BranchRegions;
        var res = _solver.Solve(
            _workspace,
            in domain,
            hazards,
            in input.Goal,
            in player,
            startSec,
            in input.SolverConfig,
            _clock,
            branches,
            input.ActiveBranchMask,
            input.ResolvedBranchId);

        if (cancel.IsCancellationRequested)
        {
            output.WasPreempted = true;
            output.IsValid = false;
            return;
        }

        output.Tier = res.Tier;
        output.NeedsMove = res.NeedsMove;
        output.PlanNeedsMove = res.PlanNeedsMove;
        output.MovePermittedNow = res.MovePermittedNow;
        output.Regime = res.Regime;
        output.SlidecastStepsPlanned = res.SlidecastStepsPlanned;
        output.TimeUntilMandatoryMoveSec = res.TimeUntilMandatoryMoveSec;
        output.SlackToDeadlineSec = res.SlackToDeadlineSec;
        output.RequiredMoveDistanceYalms = res.RequiredMoveDistanceYalms;
        output.PreferredSlidecastDir = res.PreferredSlidecastDir;
        output.StayedInLeyLines = res.StayedInLeyLines;
        output.HasStochasticPrior = res.HasStochasticPrior;
        output.StochasticMoveProb = res.StochasticMoveProb;
        output.StochasticMoveDistanceP95Yalms = res.StochasticMoveDistanceP95Yalms;
        output.StochasticMoveDemandCvarGcds = res.StochasticMoveDemandCvarGcds;
        output.StochasticLeyLinesDwellProb = res.StochasticLeyLinesDwellProb;
        output.ExpectedInstantDemandMeanGcds = res.ExpectedInstantDemandMeanGcds;
        output.TargetPointXZ = res.TargetPoint;
        output.NextWaypointXZ = res.NextWaypoint;
        output.HasSippWait = res.HasSippWait;
        output.WaitPointXZ = res.WaitPoint;
        output.WaitDurationSec = res.WaitDurationSec;
        output.TargetMinHazardSdf = res.TargetMinHazardSdf;
        output.EvaluatedCandidates = res.EvaluatedCandidates;
        output.ExpandedSippNodes = res.ExpandedSippNodes;
        output.NarrowGapRetries = res.NarrowGapRetries;
        output.CorridorCenterCount = _workspace.CopyCorridorCenters(output.CorridorCenters);
        output.WantSprint = res.WantSprint;
        output.WantAntiKnockback = res.WantAntiKnockback;
        output.MustInterruptCast = res.MustInterruptCast;
        output.StillnessWindow = input.StillnessWindow;
        output.ForbiddenArcCount = Math.Clamp(input.ForbiddenArcCount, 0, CommittedTrajectoryPlan.MaxForbiddenArcs);
        if (output.ForbiddenArcCount > 0)
            Array.Copy(input.ForbiddenArcs, output.ForbiddenArcs, output.ForbiddenArcCount);

        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : 6.0f;
        var prevPt = player.Position;
        var curSec = startSec;
        var segCount = 0;

        if (!res.NeedsMove)
        {
            output.Segments[segCount++] = new TrajectorySegment
            {
                StartXZ = prevPt, EndXZ = prevPt, ArriveAtSec = curSec, DepartAtSec = curSec + 0.5f,
                MoveMode = TrajectoryMoveMode.Stop
            };
        }
        else if (_workspace.WaypointCount == 0)
        {
            if (Vector2.Distance(prevPt, res.TargetPoint) > 1e-3f)
            {
                var dt = Vector2.Distance(prevPt, res.TargetPoint) / speed;
                var arriveSec = curSec + dt;
                output.Segments[segCount++] = new TrajectorySegment
                {
                    StartXZ = prevPt, EndXZ = res.TargetPoint, ArriveAtSec = arriveSec, DepartAtSec = arriveSec,
                    MoveMode = TrajectoryMoveMode.Run,
                    RequiresSprint = res.WantSprint
                };
            }
            else
            {
                output.Segments[segCount++] = new TrajectorySegment
                {
                    StartXZ = prevPt, EndXZ = prevPt, ArriveAtSec = curSec, DepartAtSec = curSec + 0.5f,
                    MoveMode = TrajectoryMoveMode.Stop
                };
            }
        }
        else
        {
            var wps = _workspace.RefinedWaypoints;
            for (var i = 0; i < wps.Length && segCount < CommittedTrajectoryPlan.MaxSegments; i++)
            {
                var wp = wps[i];
                var dt = Vector2.Distance(prevPt, wp) / speed;
                var arriveSec = curSec + dt;
                output.Segments[segCount++] = new TrajectorySegment
                {
                    StartXZ = prevPt, EndXZ = wp, ArriveAtSec = arriveSec, DepartAtSec = arriveSec,
                    MoveMode = TrajectoryMoveMode.Run,
                    RequiresSprint = res.WantSprint
                };
                prevPt = wp;
                curSec = arriveSec;
            }
        }

        output.SegmentCount = segCount;
        output.CommitAtSec = startSec;
        output.SolvedAtSec = input.NowSec;
        output.IsValid = segCount > 0;
    }
}

using System.Numerics;
using AEAssist4.Config;

namespace AEAssist4.Mechanics;

/// <summary>
/// Manages lazy initialization and shutdown of the tactical solver workspace,
/// <see cref="HybridAvoidanceSolver"/>, <see cref="SyncRealtimeGuard"/>, and optional
/// background <see cref="AsyncTacticalComputeHost"/> thread.
/// Zero background threads and zero large workspace allocations exist while disabled.
/// </summary>
public sealed class MechanicsSolveDispatcher : IDisposable
{
    private readonly Configuration _configuration;
    private readonly IComputeClock _computeClock;

    private SolverWorkspace? _workspace;
    private HybridAvoidanceSolver? _solver;
    private SyncRealtimeGuard? _guard;
    private TacticalPipelineKernel? _kernel;
    private AsyncTacticalComputeHost? _asyncHost;
    private bool _disposed;

    /// <summary>Constructs the lazy solve dispatcher.</summary>
    public MechanicsSolveDispatcher(Configuration configuration, IComputeClock computeClock)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _computeClock = computeClock ?? throw new ArgumentNullException(nameof(computeClock));
    }

    /// <summary>Whether the background tactical compute thread is currently running.</summary>
    public bool IsAsyncThreadRunning => _asyncHost?.IsRunning == true;

    /// <summary>Whether the solver workspace has been lazily allocated.</summary>
    public bool IsWorkspaceAllocated => _workspace is not null;

    /// <summary>Ensures solver primitives are allocated and starts the background thread only if enabled.</summary>
    public void EnsureStarted()
    {
        if (_disposed)
            return;

        _workspace ??= new SolverWorkspace();
        _solver ??= new HybridAvoidanceSolver();
        _guard ??= new SyncRealtimeGuard();

        if (_configuration.Mechanics.AsyncSolverEnabled)
        {
            _kernel ??= new TacticalPipelineKernel(_computeClock);
            _asyncHost ??= new AsyncTacticalComputeHost(_kernel, _computeClock);
            _asyncHost.Start();
        }
        else if (_asyncHost is { IsRunning: true })
        {
            _asyncHost.Stop();
        }
    }

    /// <summary>Executes single-frame avoidance solving (zero allocation after lazy initialization).</summary>
    public SolverResult SolveFrame(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec)
    {
        EnsureStarted();
        var config = _configuration.Mechanics.Coop.ToSolverConfig();
        return _solver!.Solve(_workspace!, in domain, hazards, in goal, in player, nowSec, in config, _computeClock);
    }

    /// <summary>Clears the guard circuit-breaker and invalidates any in-flight async epoch (called on wipe/zone change/strategy switch).</summary>
    public void ResetTransientAndInvalidateEpoch()
    {
        _guard?.Reset();
        _asyncHost?.InvalidateEpoch();
    }

    /// <summary>Stops background compute thread and drops allocated solver workspace when disabled.</summary>
    public void StopAndRelease()
    {
        _guard?.Reset();
        if (_asyncHost is not null)
        {
            _asyncHost.Stop();
            _asyncHost.Dispose();
            _asyncHost = null;
        }

        _kernel = null;
        _workspace = null;
        _solver = null;
        _guard = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopAndRelease();
    }
}

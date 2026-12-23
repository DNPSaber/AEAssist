using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace AEAssist4.Framework.MemApi;

/// <summary>
/// Navex IPC 导航网关适配器（集中管理全部 Navex.* 订阅器并缓存复用，未安装 Navex 时零异常降级）。
/// </summary>
[Service(typeof(IMemApiNavigation))]
internal sealed class MemApiNavigation : IMemApiNavigation, IDisposable
{
    private const string NavexInternalName = "Navex";
    private const int StateUnknown = 0;
    private const int StateNotLoaded = 1;
    private const int StateLoaded = 2;

    private readonly IDalamudPluginInterface _plugins;
    private readonly HashSet<string> _loggedErrorChannels = new(StringComparer.Ordinal);
    private string _lastIpcError = string.Empty;
    private int _loadedState;
    private bool _subscribed;
    private bool _disposed;

    // Nav.*
    private ICallGateSubscriber<long>? _sessionEpoch;
    private ICallGateSubscriber<bool>? _isGroundReady;

    // Query.Ground.*
    private ICallGateSubscriber<Vector3, float, bool>? _groundContains;
    private ICallGateSubscriber<Vector3, Vector3, Vector3?>? _groundNearestPoint;
    private ICallGateSubscriber<Vector3, Vector3, bool>? _groundIsConnected;
    private ICallGateSubscriber<Vector3, Vector3, bool>? _groundHasLineOfSight;

    // Plan.*
    private ICallGateSubscriber<Vector3, Vector3, int, float, ulong>? _planCreate;
    private ICallGateSubscriber<ulong, bool>? _planCancel;
    private ICallGateSubscriber<ulong, (int State, int PathStatus, int CurrentStep, int TotalSteps, int CurrentAction, Vector3? Destination, List<Vector3> Waypoints)>? _planGetInfo;
    private ICallGateSubscriber<ulong, object>? _planRelease;

    // Move.*
    private ICallGateSubscriber<Vector3, int, float, ulong>? _moveTo;
    private ICallGateSubscriber<ulong, bool>? _moveExecute;
    private ICallGateSubscriber<object>? _moveStop;
    private ICallGateSubscriber<bool, object>? _moveSetPaused;
    private ICallGateSubscriber<ulong>? _currentPlanId;

    public MemApiNavigation(IDalamudPluginInterface plugins)
    {
        _plugins = plugins;
        try
        {
            _plugins.ActivePluginsChanged += OnActivePluginsChanged;
            _subscribed = true;
        }
        catch (Exception)
        {
            // 离线或插件事件不可用时在首次访问按列表探测。
        }
    }

    public bool IsAvailable => !_disposed && IsNavexLoaded();

    public string LastIpcError => _lastIpcError;

    public long SessionEpoch =>
        IsAvailable ? InvokeFunc(ref _sessionEpoch, "Navex.Nav.SessionEpoch", 0L) : 0L;

    public bool IsGroundReady =>
        IsAvailable && InvokeFunc(ref _isGroundReady, "Navex.Nav.IsGroundReady", false);

    public ulong CurrentPlanId =>
        IsAvailable ? InvokeFunc(ref _currentPlanId, "Navex.Move.CurrentPlanID", 0UL) : 0UL;

    public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) =>
        IsAvailable && InvokeFunc(ref _groundContains, "Navex.Query.Ground.Contains", point, halfExtentY, false);

    public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) =>
        IsAvailable ? InvokeFunc(ref _groundNearestPoint, "Navex.Query.Ground.NearestPoint", point, halfExtents, (Vector3?)null) : null;

    public bool QueryGroundIsConnected(Vector3 from, Vector3 to) =>
        IsAvailable && InvokeFunc(ref _groundIsConnected, "Navex.Query.Ground.IsConnected", from, to, false);

    public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) =>
        IsAvailable && InvokeFunc(ref _groundHasLineOfSight, "Navex.Query.Ground.HasLineOfSight", from, to, false);

    public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) =>
        IsAvailable ? InvokeFunc(ref _planCreate, "Navex.Plan.Create", from, to, (int)mode, tolerance, 0UL) : 0UL;

    public bool PlanCancel(ulong planId) =>
        planId != 0 && IsAvailable && InvokeFunc(ref _planCancel, "Navex.Plan.Cancel", planId, false);

    public NavigationPlanInfo? PlanGetInfo(ulong planId)
    {
        if (planId == 0 || !IsAvailable)
            return null;

        try
        {
            const string channel = "Navex.Plan.GetInfo";
            _planGetInfo ??= _plugins.GetIpcSubscriber<ulong, (int, int, int, int, int, Vector3?, List<Vector3>)>(channel);
            if (_planGetInfo is not { HasFunction: true })
            {
                NoteIpcIssue(channel, "MissingChannel");
                return null;
            }

            var raw = _planGetInfo.InvokeFunc(planId);
            var state = raw.State is >= (int)NavigationPlanState.Invalid and <= (int)NavigationPlanState.StuckAborted
                ? (NavigationPlanState)raw.State
                : NavigationPlanState.Invalid;
            if (state == NavigationPlanState.Invalid)
                return null;

            IReadOnlyList<Vector3> waypoints = raw.Waypoints is { Count: > 0 } list ? list : Array.Empty<Vector3>();
            return new NavigationPlanInfo(
                state,
                raw.PathStatus,
                raw.CurrentStep,
                raw.TotalSteps,
                raw.CurrentAction,
                raw.Destination,
                waypoints);
        }
        catch (Exception ex)
        {
            NoteIpcIssue("Navex.Plan.GetInfo", ex.GetType().Name);
            return null;
        }
    }

    public void PlanRelease(ulong planId)
    {
        if (planId == 0 || !IsAvailable)
            return;

        try
        {
            const string channel = "Navex.Plan.Release";
            _planRelease ??= _plugins.GetIpcSubscriber<ulong, object>(channel);
            if (_planRelease is { HasAction: true })
                _planRelease.InvokeAction(planId);
            else
                NoteIpcIssue(channel, "MissingChannel");
        }
        catch (Exception ex)
        {
            NoteIpcIssue("Navex.Plan.Release", ex.GetType().Name);
        }
    }

    public ulong MoveTo(Vector3 destination, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) =>
        IsAvailable ? InvokeFunc(ref _moveTo, "Navex.Move.To", destination, (int)mode, tolerance, 0UL) : 0UL;

    public bool MoveExecute(ulong planId) =>
        planId != 0 && IsAvailable && InvokeFunc(ref _moveExecute, "Navex.Move.Execute", planId, false);

    public void MoveStop()
    {
        if (!IsAvailable)
            return;

        try
        {
            const string channel = "Navex.Move.Stop";
            _moveStop ??= _plugins.GetIpcSubscriber<object>(channel);
            if (_moveStop is { HasAction: true })
                _moveStop.InvokeAction();
            else
                NoteIpcIssue(channel, "MissingChannel");
        }
        catch (Exception ex)
        {
            NoteIpcIssue("Navex.Move.Stop", ex.GetType().Name);
        }
    }

    public void MoveSetPaused(bool paused)
    {
        if (!IsAvailable)
            return;

        try
        {
            const string channel = "Navex.Move.SetPaused";
            _moveSetPaused ??= _plugins.GetIpcSubscriber<bool, object>(channel);
            if (_moveSetPaused is { HasAction: true })
                _moveSetPaused.InvokeAction(paused);
            else
                NoteIpcIssue(channel, "MissingChannel");
        }
        catch (Exception ex)
        {
            NoteIpcIssue("Navex.Move.SetPaused", ex.GetType().Name);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_subscribed)
        {
            _subscribed = false;
            try
            {
                _plugins.ActivePluginsChanged -= OnActivePluginsChanged;
            }
            catch (Exception)
            {
                // 卸载阶段忽略宿主事件异常。
            }
        }
        Volatile.Write(ref _loadedState, StateUnknown);
    }

    private void OnActivePluginsChanged(IActivePluginsChangedEventArgs _)
    {
        Volatile.Write(ref _loadedState, StateUnknown);
        _lastIpcError = string.Empty;
        _loggedErrorChannels.Clear();
    }

    private void NoteIpcIssue(string channel, string detail)
    {
        _lastIpcError = $"{channel}: {detail}";
        if (_loggedErrorChannels.Add(channel))
            CoreLogger.Warning($"[NavexIPC] {channel}: {detail}");
    }

    private bool IsNavexLoaded()
    {
        var state = Volatile.Read(ref _loadedState);
        if (state != StateUnknown)
            return state == StateLoaded;

        var loaded = false;
        try
        {
            foreach (var plugin in _plugins.InstalledPlugins)
            {
                if (plugin.IsLoaded && string.Equals(plugin.InternalName, NavexInternalName, StringComparison.OrdinalIgnoreCase))
                {
                    loaded = true;
                    break;
                }
            }
        }
        catch (Exception)
        {
            loaded = false;
        }

        Volatile.Write(ref _loadedState, loaded ? StateLoaded : StateNotLoaded);
        return loaded;
    }

    private TResult InvokeFunc<TResult>(ref ICallGateSubscriber<TResult>? cache, string channel, TResult fallback)
    {
        try
        {
            cache ??= _plugins.GetIpcSubscriber<TResult>(channel);
            if (cache is not { HasFunction: true })
            {
                NoteIpcIssue(channel, "MissingChannel");
                return fallback;
            }
            return cache.InvokeFunc();
        }
        catch (Exception ex)
        {
            NoteIpcIssue(channel, ex.GetType().Name);
            return fallback;
        }
    }

    private TResult InvokeFunc<T1, TResult>(ref ICallGateSubscriber<T1, TResult>? cache, string channel, T1 arg1, TResult fallback)
    {
        try
        {
            cache ??= _plugins.GetIpcSubscriber<T1, TResult>(channel);
            if (cache is not { HasFunction: true })
            {
                NoteIpcIssue(channel, "MissingChannel");
                return fallback;
            }
            return cache.InvokeFunc(arg1);
        }
        catch (Exception ex)
        {
            NoteIpcIssue(channel, ex.GetType().Name);
            return fallback;
        }
    }

    private TResult InvokeFunc<T1, T2, TResult>(ref ICallGateSubscriber<T1, T2, TResult>? cache, string channel, T1 arg1, T2 arg2, TResult fallback)
    {
        try
        {
            cache ??= _plugins.GetIpcSubscriber<T1, T2, TResult>(channel);
            if (cache is not { HasFunction: true })
            {
                NoteIpcIssue(channel, "MissingChannel");
                return fallback;
            }
            return cache.InvokeFunc(arg1, arg2);
        }
        catch (Exception ex)
        {
            NoteIpcIssue(channel, ex.GetType().Name);
            return fallback;
        }
    }

    private TResult InvokeFunc<T1, T2, T3, TResult>(ref ICallGateSubscriber<T1, T2, T3, TResult>? cache, string channel, T1 arg1, T2 arg2, T3 arg3, TResult fallback)
    {
        try
        {
            cache ??= _plugins.GetIpcSubscriber<T1, T2, T3, TResult>(channel);
            if (cache is not { HasFunction: true })
            {
                NoteIpcIssue(channel, "MissingChannel");
                return fallback;
            }
            return cache.InvokeFunc(arg1, arg2, arg3);
        }
        catch (Exception ex)
        {
            NoteIpcIssue(channel, ex.GetType().Name);
            return fallback;
        }
    }

    private TResult InvokeFunc<T1, T2, T3, T4, TResult>(ref ICallGateSubscriber<T1, T2, T3, T4, TResult>? cache, string channel, T1 arg1, T2 arg2, T3 arg3, T4 arg4, TResult fallback)
    {
        try
        {
            cache ??= _plugins.GetIpcSubscriber<T1, T2, T3, T4, TResult>(channel);
            if (cache is not { HasFunction: true })
            {
                NoteIpcIssue(channel, "MissingChannel");
                return fallback;
            }
            return cache.InvokeFunc(arg1, arg2, arg3, arg4);
        }
        catch (Exception ex)
        {
            NoteIpcIssue(channel, ex.GetType().Name);
            return fallback;
        }
    }
}

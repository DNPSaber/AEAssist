using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 进本瞬间异步预热协调服务：
/// 作为顶层 <see cref="IFrameworkUpdate"/> 服务随宿主自动实例化并订阅 <see cref="IClientState.TerritoryChanged"/>，
/// 在切入副本的第一时刻（无需等待读图、过场动画或 <c>LocalPlayer != null</c>）统一触发机制脚本预编译、
/// 战术求解器 JIT 预热、时间轴发现/编译/计划提取、DutyFlow 流程脚本预编译、核心/ACR Tier-0 JIT 预热
/// 与 BossModReborn 反射委托预绑定。
/// </summary>
[Service]
public sealed class DutyEntryPrewarmService : IFrameworkUpdate, IDisposable
{
    private readonly IClientState _clientState;
    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly TimelineSessionCoordinator _timelineCoordinator;
    private readonly CombatJitPrewarmer _jitPrewarmer;
    private readonly DutyFlowScriptHost? _dutyFlowScriptHost;
    private readonly IServiceProvider? _services;
    private bool _startupChecked;
    private bool _subscribed;
    private bool _disposed;

    /// <inheritdoc />
    public int Priority => UpdatePriorities.LogSanitizerSync + 1;

    /// <summary>构造进本异步预热协调服务并挂接框架派发器与切图事件。</summary>
    [ActivatorUtilitiesConstructor]
    public DutyEntryPrewarmService(
        IClientState clientState,
        Configuration configuration,
        EncounterHost encounterHost,
        MechanicsSolveDispatcher solveDispatcher,
        TimelineSessionCoordinator timelineCoordinator,
        CombatJitPrewarmer jitPrewarmer,
        FrameworkDispatcher frameworkDispatcher,
        DutyFlowScriptHost? dutyFlowScriptHost = null,
        IServiceProvider? services = null)
    {
        _clientState = clientState ?? throw new ArgumentNullException(nameof(clientState));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _solveDispatcher = solveDispatcher ?? throw new ArgumentNullException(nameof(solveDispatcher));
        _timelineCoordinator = timelineCoordinator ?? throw new ArgumentNullException(nameof(timelineCoordinator));
        _jitPrewarmer = jitPrewarmer ?? throw new ArgumentNullException(nameof(jitPrewarmer));
        _dutyFlowScriptHost = dutyFlowScriptHost;
        _services = services;

        ArgumentNullException.ThrowIfNull(frameworkDispatcher);
        _encounterHost.AttachFrameworkDispatcher(frameworkDispatcher);

        try
        {
            _clientState.TerritoryChanged += OnTerritoryChanged;
            _subscribed = true;
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"DutyEntryPrewarmService failed to subscribe TerritoryChanged: {ex.Message}");
        }
    }

    /// <inheritdoc />
    public void OnFrameworkUpdate()
    {
        if (_startupChecked || _disposed)
            return;

        _startupChecked = true;
        try
        {
            var initialTerritory = _clientState.TerritoryType;
            if (initialTerritory != 0u && !_clientState.IsPvP)
                TriggerPrewarm(initialTerritory);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"DutyEntryPrewarmService initial territory prewarm failed: {ex.Message}");
        }
    }

    /// <summary>针对指定区域发起全部子系统的非阻塞异步预热（主线程入口，耗时亚毫秒级）。</summary>
    public void TriggerPrewarm(uint territoryId)
    {
        if (_disposed || territoryId == 0u)
            return;

        try
        {
            if (_clientState.IsPvP)
                return;
        }
        catch (Exception)
        {
            // 离线或替身环境中 IsPvP 若不可用，继续执行非阻塞预热。
        }

        if (_configuration.Mechanics.ComputeIsEffectivelyActive())
        {
            _encounterHost.PrewarmTerritoryAsync(territoryId);
            _solveDispatcher.PrewarmSolverAsync();
        }

        if (_configuration.DutyFlow.Enabled)
            _dutyFlowScriptHost?.PrewarmForTerritory(territoryId);

        var currentRotation = ResolveCurrentRotation();
        if (currentRotation is not null)
            _timelineCoordinator.PrewarmScope(territoryId, currentRotation);

        _jitPrewarmer.PrewarmCoreAsync();
        if (currentRotation is not null)
            _jitPrewarmer.PrewarmRotationAsync(currentRotation);

        var bmrIpc = ResolveBossModRebornIpc();
        var bmrFallback = BossModRebornReflectionFallback.TryGetFromIpc(bmrIpc);
        if (bmrFallback is not null)
            _jitPrewarmer.PrewarmBmrFallbackAsync(bmrFallback);
    }

    private void OnTerritoryChanged(uint territoryId)
    {
        if (_disposed || territoryId == 0u)
            return;
        TriggerPrewarm(territoryId);
    }

    private LoadedRotation? ResolveCurrentRotation()
    {
        try
        {
            return _services?.GetService<RotationManager>()?.Snapshot.CurrentRotation;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private BossModRebornIpc? ResolveBossModRebornIpc()
    {
        try
        {
            return _services?.GetService<BossModRebornIpc>();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_subscribed)
        {
            _subscribed = false;
            try { _clientState.TerritoryChanged -= OnTerritoryChanged; }
            catch (Exception) { }
        }
    }
}

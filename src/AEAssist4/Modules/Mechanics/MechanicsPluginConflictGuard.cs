using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;

namespace AEAssist4.Mechanics;

/// <summary>
/// 冲突避险插件守卫：检测 BossModReborn、BossMod 及同类插件是否已加载，
/// 并在检测到冲突时自动关闭机制避险与 2D 雷达开关、阻止其重新开启或继续运行。
/// </summary>
public sealed class MechanicsPluginConflictGuard : IDisposable
{
    private const int StateUnknown = 0;
    private const int StateClear = 1;
    private const int StateBlocked = 2;
    private const long RecheckIntervalMs = 1_000;

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IClock? _clock;

    private int _cacheState;
    private long _nextRecheckAtMs = long.MinValue;
    private string _conflictingPluginName = string.Empty;
    private string _lastLoggedConflictName = string.Empty;
    private bool _subscribed;
    private bool _disposed;

    /// <summary>构造冲突插件守卫，订阅插件列表变更事件以实现热装卸即时失效。</summary>
    public MechanicsPluginConflictGuard(IDalamudPluginInterface pluginInterface, IClock? clock = null)
    {
        _pluginInterface = pluginInterface ?? throw new ArgumentNullException(nameof(pluginInterface));
        _clock = clock;

        try
        {
            _pluginInterface.ActivePluginsChanged += OnActivePluginsChanged;
            _subscribed = true;
        }
        catch (Exception boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 离线替身或事件不可用时按定时重查/显式失效降级。
        }
    }

    /// <summary>当前是否检测到已启用的冲突避险插件。</summary>
    public bool IsBlocked
    {
        get
        {
            if (_disposed)
                return false;

            RefreshIfNeeded();
            return Volatile.Read(ref _cacheState) == StateBlocked;
        }
    }

    /// <summary>当前检测到的冲突插件显示名称（多个以逗号分隔；无冲突时为空串）。</summary>
    public string ConflictingPluginName
    {
        get
        {
            if (_disposed)
                return string.Empty;

            RefreshIfNeeded();
            return Volatile.Read(ref _cacheState) == StateBlocked
                ? Volatile.Read(ref _conflictingPluginName)
                : string.Empty;
        }
    }

    /// <summary>判定已安装的插件条目是否处于启用状态且属于冲突避险插件。</summary>
    internal static bool IsConflictingPlugin(IExposedPlugin? plugin) =>
        plugin is { IsLoaded: true } && IsConflictingInternalName(plugin.InternalName);

    /// <summary>判定插件 InternalName 是否属于 BossMod / BossModReborn 系列或 VBM。</summary>
    internal static bool IsConflictingInternalName(string? internalName)
    {
        if (string.IsNullOrWhiteSpace(internalName))
            return false;

        var span = internalName.AsSpan().Trim();
        return span.StartsWith("BossMod", StringComparison.OrdinalIgnoreCase)
            || span.Equals("VBM", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 若检测到冲突插件，自动关闭机制避险与 2D 雷达开关并可选落盘；
    /// 返回当前是否处于冲突阻塞态。
    /// </summary>
    public bool EnforceAutoDisableIfBlocked(Configuration configuration, bool saveIfChanged = true)
        => EnforceAutoDisableIfBlocked(configuration, out _, saveIfChanged);

    /// <summary>
    /// 若检测到冲突插件，自动关闭机制避险与 2D 雷达开关并可选落盘；
    /// 通过 <paramref name="disabledNow"/> 指示本次调用是否实际执行了自动关闭。
    /// </summary>
    public bool EnforceAutoDisableIfBlocked(
        Configuration configuration,
        out bool disabledNow,
        bool saveIfChanged = true)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        disabledNow = false;

        if (!IsBlocked)
        {
            _lastLoggedConflictName = string.Empty;
            return false;
        }

        var settings = configuration.Mechanics;
        var radar = settings.Radar;
        if (radar is null)
        {
            settings.Normalize();
            radar = settings.Radar!;
        }

        if (settings.Enabled || radar.Enabled)
        {
            settings.Enabled = false;
            radar.Enabled = false;
            settings.Normalize();
            disabledNow = true;

            var pluginName = Volatile.Read(ref _conflictingPluginName);
            if (!string.Equals(_lastLoggedConflictName, pluginName, StringComparison.Ordinal))
            {
                _lastLoggedConflictName = pluginName;
                CoreLogger.Warning($"Mechanics module automatically disabled due to conflicting plugin: {pluginName}");
            }

            if (saveIfChanged)
            {
                try
                {
                    configuration.Save(_pluginInterface);
                }
                catch (Exception ex)
                {
                    CoreLogger.Warning($"Failed to save configuration after disabling Mechanics due to plugin conflict: {ex.Message}");
                }
            }
        }

        return true;
    }

    /// <summary>使缓存失效，下次查询时重新枚举已安装插件列表。</summary>
    internal void InvalidateCache()
    {
        Volatile.Write(ref _nextRecheckAtMs, long.MinValue);
        Volatile.Write(ref _cacheState, StateUnknown);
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
            try
            {
                _pluginInterface.ActivePluginsChanged -= OnActivePluginsChanged;
            }
            catch (Exception)
            {
                // 卸载阶段忽略插件接口异常。
            }
        }

        InvalidateCache();
    }

    private void OnActivePluginsChanged(IActivePluginsChangedEventArgs _)
    {
        // 可能在非框架线程触发，仅做无锁缓存失效。
        Volatile.Write(ref _nextRecheckAtMs, long.MinValue);
        Volatile.Write(ref _cacheState, StateUnknown);
    }

    private void RefreshIfNeeded()
    {
        var state = Volatile.Read(ref _cacheState);
        if (_clock is not null)
        {
            var nowMs = _clock.ElapsedMs;
            if (state != StateUnknown && nowMs < Volatile.Read(ref _nextRecheckAtMs))
                return;

            ProbeInstalledPlugins(nowMs + RecheckIntervalMs);
            return;
        }

        if (state == StateUnknown)
            ProbeInstalledPlugins(long.MaxValue);
    }

    private void ProbeInstalledPlugins(long nextRecheckAtMs)
    {
        var detectedName = string.Empty;
        List<string>? extraNames = null;
        var blocked = false;

        try
        {
            var installed = _pluginInterface.InstalledPlugins;
            if (installed is not null)
            {
                foreach (var plugin in installed)
                {
                    if (!IsConflictingPlugin(plugin))
                        continue;

                    var displayName = !string.IsNullOrWhiteSpace(plugin.Name)
                        ? plugin.Name.Trim()
                        : plugin.InternalName.Trim();

                    if (!blocked)
                    {
                        detectedName = displayName;
                        blocked = true;
                    }
                    else if (!string.Equals(detectedName, displayName, StringComparison.OrdinalIgnoreCase))
                    {
                        if (extraNames is null)
                        {
                            extraNames = [detectedName, displayName];
                        }
                        else
                        {
                            var exists = false;
                            for (var i = 0; i < extraNames.Count; i++)
                            {
                                if (string.Equals(extraNames[i], displayName, StringComparison.OrdinalIgnoreCase))
                                {
                                    exists = true;
                                    break;
                                }
                            }

                            if (!exists)
                                extraNames.Add(displayName);
                        }
                    }
                }
            }
        }
        catch (Exception)
        {
            // 插件列表读取异常时按未冲突处理，避免瞬态故障误关模块，待下一周期重查。
            blocked = false;
            detectedName = string.Empty;
            extraNames = null;
        }

        if (extraNames is not null)
            detectedName = string.Join(", ", extraNames);

        // 先发布名称与重查截止时间，再发布状态，避免并发读者读到旧值。
        Volatile.Write(ref _conflictingPluginName, detectedName);
        Volatile.Write(ref _nextRecheckAtMs, nextRecheckAtMs);
        Volatile.Write(ref _cacheState, blocked ? StateBlocked : StateClear);
    }
}

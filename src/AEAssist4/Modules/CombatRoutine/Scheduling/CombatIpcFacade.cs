using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Modules;
using AEAssist4.TargetSelector;
using Dalamud.Plugin;

namespace AEAssist4.CombatRoutine;

// 将战斗循环与选敌两个 IPC 提供方作为一个整体注册与释放。
internal sealed class CombatIpcFacade : IDisposable
{
    private readonly CombatRoutineService _host;
    private readonly CombatRoutineIpcProvider _rotation;
    private readonly TargetSelectorIpcProvider _selection;

    internal CombatIpcFacade(
        CombatRoutineService host,
        IDalamudPluginInterface pluginInterface,
        Configuration configuration,
        ICombatFrameTargetSelector? targetSelector,
        Action<float> startNoCasting,
        Action endNoCasting,
        Action<float> startFaceAway,
        Action endFaceAway)
    {
        _host = host;
        _rotation = new(
            pluginInterface,
            () => host.IsAutorotationActive,
            startNoCasting,
            endNoCasting,
            startFaceAway,
            endFaceAway,
            () => host.IsProactiveAttackEnabled,
            enabled => host.IsProactiveAttackEnabled = enabled,
            BuildProactiveAttackStateJson);
        try
        {
            _selection = new(pluginInterface, configuration, targetSelector);
        }
        catch
        {
            _rotation.Dispose();
            throw;
        }
    }

    internal byte DesiredPositional => _rotation.DesiredPositional;

    internal void PublishDesiredPositional(byte positional) => _rotation.PublishDesiredPositional(positional);

    public void Dispose()
    {
        _rotation.Dispose();
        _selection.Dispose();
    }

    private string BuildProactiveAttackStateJson()
    {
        var enabled = _host.IsProactiveAttackEnabled;
        var autorotationActive = _host.IsAutorotationActive;
        var state = new JsonObject
        {
            ["enabled"] = enabled,
            ["autorotationActive"] = autorotationActive,
            ["isEnabled"] = _host.IsEnabled,
            ["isPaused"] = _host.IsPaused,
            ["isStopped"] = _host.IsStopped,
            ["isActive"] = enabled && autorotationActive,
        };
        return state.ToJsonString();
    }
}

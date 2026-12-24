using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using Dalamud.Game.Chat;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.Modules;

// 模块注册与选中状态管理，以及每帧绘制。
[Service]
public class ModuleManager : IFrameworkUpdate, IDisposable
{
    private readonly List<IModule> _modules = new();
    private readonly IChatGui _chatGui;
    private bool _disposed;

    public ModuleManager(IChatGui chatGui)
    {
        _chatGui = chatGui;
        _chatGui.ChatMessage += OnChatMessage;
    }

    public IReadOnlyList<IModule> Modules => _modules;

    public IModule? SelectedModule { get; private set; }
    public int SelectedIndex { get; private set; } = -1;

    int IFrameworkUpdate.Priority => UpdatePriorities.ModuleUpdate;

    public void Register(IModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (_modules.Exists(m => string.Equals(m.Info.Id, module.Info.Id, StringComparison.OrdinalIgnoreCase)))
        {
            Log.CoreLogger.Warning($"Duplicate module id '{module.Info.Id}' ignored.");
            return;
        }

        _modules.Add(module);
    }

    public void Initialize()
    {
        _modules.Sort((a, b) => a.Info.Order.CompareTo(b.Info.Order));
        if (_modules.Count > 0)
            SelectModule(0);
    }

    public void SelectModule(int index)
    {
        if (index < 0 || index >= _modules.Count) return;
        if (SelectedIndex == index) return;

        var previous = SelectedModule;
        if (previous is not null)
        {
            try
            {
                previous.OnDeselected();
            }
            catch (Exception ex)
            {
                Log.CoreLogger.Error($"Module {previous.Info.Id} OnDeselected failed: {ex}");
            }
        }

        SelectedModule = _modules[index];
        SelectedIndex = index;
        try
        {
            SelectedModule.OnSelected();
        }
        catch (Exception ex)
        {
            Log.CoreLogger.Error($"Module {SelectedModule.Info.Id} OnSelected failed: {ex}");
        }
    }

    public void SelectModule(string moduleId)
    {
        var idx = _modules.FindIndex(m => m.Info.Id.Equals(moduleId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) SelectModule(idx);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _chatGui.ChatMessage -= OnChatMessage;
    }

    void IFrameworkUpdate.OnFrameworkUpdate()
    {
        foreach (var module in _modules)
        {
            try
            {
                module.Update();
            }
            catch (Exception ex)
            {
                Log.CoreLogger.Error($"Module {module.Info.Id} Update failed: {ex}");
            }
        }
    }

    private void OnChatMessage(IHandleableChatMessage message)
    {
        var logKind = (int)message.LogKind;
        string? content = null;
        foreach (var module in _modules)
        {
            try
            {
                if (!module.WantsChatMessage(logKind))
                    continue;
                content ??= message.Message.ToString();
                module.OnChatMessage(logKind, content);
            }
            catch (Exception ex)
            {
                Log.CoreLogger.Error($"Module {module.Info.Id} ChatMessage failed: {ex}");
            }
        }
    }

}

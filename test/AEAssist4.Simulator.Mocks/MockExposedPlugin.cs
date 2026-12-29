using Dalamud.Plugin;
using Dalamud.Plugin.Internal.Types.Manifest;

namespace AEAssist4.Simulator.Mocks;

/// <summary>模拟已安装/已加载的 Dalamud 插件条目（供冲突检测单元测试与 UI 自动化使用）。</summary>
public sealed class MockExposedPlugin(string internalName, string? name = null, bool isLoaded = true) : IExposedPlugin
{
    public string Name { get; } = string.IsNullOrWhiteSpace(name) ? internalName : name;
    public string InternalName { get; } = internalName;
    public bool IsLoaded { get; } = isLoaded;
    public bool IsOutdated => false;
    public bool IsTesting => false;
    public bool IsOrphaned => false;
    public bool IsDecommissioned => false;
    public bool IsBanned => false;
    public bool IsDev => false;
    public bool IsThirdParty => true;
    public Version Version => new(1, 0, 0);
    public ILocalPluginManifest Manifest => null!;
    public bool HasMainUi => false;
    public bool HasConfigUi => false;

    public void OpenMainUi() { }

    public void OpenConfigUi() { }
}

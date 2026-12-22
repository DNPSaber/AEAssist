using System.Reflection;
using AEAssist4.Framework.Lifecycle;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 插件入口契约与可回收 ALC 共享程序集分类回归：验证 Plugin 直接实现 IDalamudPlugin、构造参数与 IDalamudHost 对齐且共享前缀正确。
public sealed class PluginEntryParityTests
{
    private delegate IDisposable CoreEntryInitializeDelegate(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IFramework framework,
        IClientState clientState,
        IPlayerState playerState,
        IDataManager dataManager,
        ITextureProvider textureProvider,
        IPluginLog log,
        IObjectTable objectTable,
        IPartyList partyList,
        ITargetManager targetManager,
        ICondition condition,
        IJobGauges jobGauges,
        IChatGui chatGui,
        IToastGui toastGui,
        IBuddyList buddyList,
        IKeyState keyState,
        IGameInteropProvider gameInteropProvider,
        IDutyState dutyState,
        IDtrBar dtrBar);

    [Fact]
    public void PluginImplementsIDalamudPluginWithConstructorMatchingIDalamudHost()
    {
        CoreEntryInitializeDelegate compileTimeAnchor = CoreEntry.Initialize;
        Assert.NotNull(compileTimeAnchor);

        Assert.True(typeof(IDalamudPlugin).IsAssignableFrom(typeof(Plugin)));

        var ctor = Assert.Single(typeof(Plugin).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
        var ctorParamTypes = ctor.GetParameters().Select(static p => p.ParameterType).ToArray();
        var hostPropertyTypes = typeof(IDalamudHost)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(static p => p.PropertyType)
            .Where(static t => t != typeof(IUiBuilder))
            .ToArray();

        Assert.Equal(hostPropertyTypes, ctorParamTypes);
    }

    [Fact]
    public void SharedAssemblyClassificationSharesSerilogExcludesCommonAndDropsPlaceholder()
    {
        Assert.True(CollectiblePluginLoadContextBase.IsSharedAssemblyName("Serilog"));
        Assert.True(CollectiblePluginLoadContextBase.IsSharedAssemblyName("Serilog.Sinks.File"));
        Assert.True(CollectiblePluginLoadContextBase.IsSharedAssemblyName("TerraFX.Interop.Windows"));
        Assert.False(CollectiblePluginLoadContextBase.IsSharedAssemblyName("Terrafx.Placeholder"));
        Assert.False(PackageAssemblyLoadContext.IsSharedAssemblyName("AEAssist4.ACR.Common"));
        Assert.True(PackageAssemblyLoadContext.IsSharedAssemblyName("AEAssist4.Jobs"));
    }
}

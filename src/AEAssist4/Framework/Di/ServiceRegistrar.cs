using AEAssist4.Config;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AEAssist4.Framework.Di;

// DI 组合根：串联源生成的 Dalamud 服务、业务服务与模块注册，并补充少量无法用特性声明的注册。
public static partial class ServiceRegistrar
{
    public static IServiceProvider Build(IDalamudHost host)
    {
        var services = new ServiceCollection();
        services.AddSingleton(host);
        AddCore(services);
        return services.BuildServiceProvider();
    }

    // Simulator 路径：仅注册 Core 服务到已有 collection，不 Build。
    // 调用方可在 Register 之后、Build 之前覆盖任意注册项。
    public static void Register(IServiceCollection services)
    {
        AddCore(services);
    }

    private static void AddCore(IServiceCollection services)
    {
        // 从 IDalamudHost 提取所有 Dalamud 单服务注册进 DI，使业务代码可直接构造注入。
        AddGeneratedDalamudServices(services);
        services.AddSingleton(CoreVersionInfo.Create());

        // Configuration 需先于 RuntimePathLayout 注册，以便将 DataRootOverride 注入统一路径布局。
        services.AddSingleton(sp =>
        {
            var pluginInterface = sp.GetRequiredService<IDalamudPluginInterface>();
            var log = sp.GetService<IPluginLog>();
            Configuration? configuration = null;
            try
            {
                configuration = pluginInterface.GetPluginConfig() as Configuration;
            }
            catch (Exception ex)
            {
                var message = $"Failed to load plugin configuration; falling back to defaults: {ex.Message}";
                log?.Warning(message);
                CoreLogger.Warning(message);
                TryBackupCorruptConfig(pluginInterface, log);
            }

            configuration = (configuration ?? new Configuration()).Normalize();
            // 旧配置按版本一次性迁移（默认开关随版本变化），并立刻落盘：迁移只该生效一次。
            if (configuration.Migrate())
            {
                var message = $"Plugin configuration migrated to v{Configuration.CurrentVersion}: "
                    + $"acrEnabled={configuration.CombatRoutine.IsEnabled} probeEnabled={configuration.Probe.Enabled}";
                log?.Info(message);
                CoreLogger.Info(message);
                configuration.Save(pluginInterface);
            }

            return configuration;
        });

        // 先于业务服务与模块注册 RuntimePathLayout，避免构造后手工修补路径。
        services.TryAddSingleton(sp =>
        {
            var pluginInterface = sp.GetRequiredService<IDalamudPluginInterface>();
            var configuration = sp.GetService<Configuration>();
            return RuntimePathLayout.Resolve(
                pluginInterface.AssemblyLocation?.Directory?.FullName,
                pluginInterface.GetPluginConfigDirectory(),
                configuration?.DataRootOverride);
        });

        // [Service] 标记的框架服务与 MemApi 适配器 → 源生成注册。
        AddGeneratedServices(services);

        // IClock（模拟器可替换为虚拟时钟）与 IComputeClock（计算预算，始终走真实时钟）必须指向同一 Clock 实例。
        services.AddSingleton<IClock>(static sp => sp.GetRequiredService<Clock>());
        services.AddSingleton<IComputeClock>(static sp => sp.GetRequiredService<Clock>());

        services.TryAddSingleton<ICombatRoutineService>(sp => sp.GetRequiredService<CombatRoutineService>());
        services.TryAddSingleton<IFaceAwayControl>(sp => sp.GetRequiredService<CombatRoutineService>());
        services.TryAddSingleton<AEAssist4.Movement.ICombatPositioningRangeFeedbackSource>(static sp => sp.GetRequiredService<CombatRoutineService>());
        services.TryAddSingleton<ICharacterIdentityProvider>(static sp => sp.GetRequiredService<CharacterIdentityService>());
        services.TryAddSingleton<IContentPackRuntime>(static sp => sp.GetRequiredService<ContentPackRuntimeService>());
        services.TryAddSingleton<IContentPackInstallService>(static sp => sp.GetRequiredService<ContentPackInstallService>());

        // IFrameworkUpdate 的多接口注册由 ServiceRegistrationGenerator 自动补齐，避免手工漏注册导致每帧回调静默缺失。

        // [Module] 标记的各模块 IModuleStartup / IModule → 源生成调用，注册模块自身服务/IModule
        AddGeneratedModules(services);
    }

    private static void TryBackupCorruptConfig(IDalamudPluginInterface pluginInterface, IPluginLog? log)
    {
        try
        {
            var configFile = pluginInterface.ConfigFile;
            if (configFile is { Exists: true })
            {
                var backupPath = $"{configFile.FullName}.corrupt-{Guid.NewGuid():N}.bak";
                File.Copy(configFile.FullName, backupPath, overwrite: false);
                log?.Warning($"Backed up unreadable plugin configuration to {backupPath}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            log?.Warning($"Failed to back up unreadable plugin configuration: {ex.Message}");
        }
    }

    static partial void AddGeneratedDalamudServices(IServiceCollection services);

    static partial void AddGeneratedServices(IServiceCollection services);

    static partial void AddGeneratedModules(IServiceCollection services);
}

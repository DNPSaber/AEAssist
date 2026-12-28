using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 配置加载与落盘加固：验证损坏配置回退、null 嵌套对象规范化、Save 异常隔离以及 CoreLogger 异步错误落盘。
[Collection("CoreLogger Dalamud sink")]
public sealed class ConfigurationHardeningTests
{
    [Fact]
    public void DockIconDefaultsTo48AndPersistsWithinBounds()
    {
        using var directory = new TemporaryDirectory();
        var plugin = new MockPluginInterface(null!, directory.Path);
        var config = new Configuration();
        Assert.Equal(48, config.DockIconSize);
        config.DockIconSize = -1;
        Assert.Equal(24, config.DockIconSize);
        config.DockIconSize = 1000;
        Assert.Equal(96, config.DockIconSize);
        config.DockIconSize = 57;
        config.Save(plugin);
        var loaded = Assert.IsType<Configuration>(new MockPluginInterface(null!, directory.Path).GetPluginConfig());
        Assert.Equal(57, loaded.Normalize().DockIconSize);
    }

    [Fact]
    public void CorruptPluginConfigFallsBackToNormalizedDefaultsAndLogsWarning()
    {
        var warnings = new List<string>();
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "GetPluginConfig" => throw new InvalidOperationException("corrupt config json"),
            "GetPluginConfigDirectory" => Path.GetTempPath(),
            "get_AssemblyLocation" => new FileInfo(typeof(CoreEntry).Assembly.Location),
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var pluginLog = DispatchProxyStub.Create<IPluginLog>((method, args) =>
        {
            if (method.Name == "Warning" && args is { Length: > 0 } && args[0] is string msg)
                warnings.Add(msg);
            return null;
        });

        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton(pluginInterface);
        services.AddSingleton(pluginLog);

        using var provider = services.BuildServiceProvider();
        var config = provider.GetRequiredService<Configuration>();

        Assert.NotNull(config);
        Assert.NotNull(config.CombatRoutine);
        Assert.NotNull(config.TargetSelector);
        Assert.NotNull(config.DutyActions);
        Assert.NotNull(config.DebugRpc);
        Assert.NotNull(config.Probe);
        Assert.NotNull(config.WaymarkPeerDiscovery);
        Assert.Contains(warnings, w => w.Contains("corrupt config json", StringComparison.Ordinal));
    }

    [Fact]
    public void NormalizeRepairsNullNestedConfigsAndCollectionsOnLoad()
    {
        var raw = new Configuration
        {
            CombatRoutine = null!,
            TargetSelector = null!,
            DutyActions = null!,
            DebugRpc = null!,
            Probe = null!,
            WaymarkPeerDiscovery = null!,
        };

        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "GetPluginConfig" => raw,
            "GetPluginConfigDirectory" => Path.GetTempPath(),
            "get_AssemblyLocation" => new FileInfo(typeof(CoreEntry).Assembly.Location),
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton(pluginInterface);

        using var provider = services.BuildServiceProvider();
        var loaded = provider.GetRequiredService<Configuration>();

        Assert.Same(raw, loaded);
        Assert.NotNull(loaded.CombatRoutine);
        Assert.NotNull(loaded.CombatRoutine.SelectedRotationKey);
        Assert.NotNull(loaded.CombatRoutine.SelectedRotationKeysByJob);
        Assert.NotNull(loaded.CombatRoutine.PreferredNormalRotations);
        Assert.NotNull(loaded.CombatRoutine.PreferredHighEndRotations);
        Assert.NotNull(loaded.CombatRoutine.LastReloadFolder);
        Assert.NotNull(loaded.CombatRoutine.PotionChoices);
        Assert.NotNull(loaded.TargetSelector);
        Assert.NotNull(loaded.DutyActions);
        Assert.NotNull(loaded.DutyActions.DisabledOccultCrescentActions);
        Assert.NotNull(loaded.DutyActions.DisabledVariantActions);
        Assert.NotNull(loaded.DutyActions.OccultCrescentConditions);
        Assert.NotNull(loaded.DebugRpc);
        Assert.NotNull(loaded.Probe);
        Assert.NotNull(loaded.WaymarkPeerDiscovery);
    }

    [Fact]
    public void NormalizeIgnoresMissingTimelineOptions()
    {
        var config = new Configuration();
        var settings = config.CombatRoutine;
        settings.TimelineOptions[CombatRoutineSettings.MakeTimelineOptionsKey(1, "acr", "timeline")] = null!;

        config.Normalize();

        Assert.False(settings.SetTimelineOption(1, "acr", "timeline", "phase", null));
        Assert.True(settings.SetTimelineOption(1, "acr", "timeline", "phase", "second"));
        Assert.Equal("second", settings.GetTimelineOptions(1, "acr", "timeline")!["phase"]);
    }

    [Fact]
    public void RotationPreferencesSurviveConfigRoundTripAndPreserveLegacySelection()
    {
        using var directory = new TemporaryDirectory();
        var config = new Configuration();
        config.CombatRoutine.SelectedRotationKey = "legacy::default";
        config.CombatRoutine.SelectedRotationKeysByJob = null!;
        config.Normalize();
        Assert.Equal("legacy::default", config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist));
        Assert.Empty(config.CombatRoutine.SelectedRotationKeysByJob);

        config.CombatRoutine.SelectedRotationKeysByJob[JobId.Machinist] = "custom::mch";
        config.CombatRoutine.SelectedRotationKeysByJob[JobId.Reaper] = "official::rpr";
        config.Save(new MockPluginInterface(null!, directory.Path));

        var restored = Assert.IsType<Configuration>(new MockPluginInterface(null!, directory.Path).GetPluginConfig());
        var settings = restored.Normalize().CombatRoutine;
        Assert.Equal("custom::mch", settings.GetPreferredRotationKey(JobId.Machinist));
        Assert.Equal("official::rpr", settings.GetPreferredRotationKey(JobId.Reaper));
        Assert.Equal("legacy::default", settings.GetPreferredRotationKey(JobId.Bard));
        Assert.DoesNotContain(JobId.Bard, settings.SelectedRotationKeysByJob.Keys);
    }

    [Fact]
    public void SaveSwallowsIoAndPermissionExceptionsWithoutThrowing()
    {
        var config = new Configuration();
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
        {
            if (method.Name == "SavePluginConfig")
                throw new UnauthorizedAccessException("read-only directory");
            return DispatchProxyStub.Default(method.ReturnType);
        });

        var ex = Record.Exception(() => config.Save(pluginInterface));
        Assert.Null(ex);
    }

    [Fact]
    public void CoreLoggerFlushesAsyncErrorSinkOnShutdown()
    {
        using var logDir = new TemporaryDirectory();
        CoreLogger.Initialize(logDir.Path);
        try
        {
            CoreLogger.Error("async-error-sink-check");
        }
        finally
        {
            CoreLogger.ResetMinimumLevel();
            CoreLogger.Shutdown();
        }

        var errorFiles = Directory.GetFiles(logDir.Path, "Error-*.log");
        Assert.NotEmpty(errorFiles);
        var content = File.ReadAllText(errorFiles[0]);
        Assert.Contains("async-error-sink-check", content, StringComparison.Ordinal);
    }

    [Fact]
    public void LaunchPackRecentLogsIsolatesShellMetacharactersWithManagedZipAndExplorerArgumentList()
    {
        using var root = new TemporaryDirectory();
        var evilDir = Path.Combine(root.Path, "logs&echo_pwned");
        var combatsDir = Path.Combine(evilDir, "combats");
        Directory.CreateDirectory(combatsDir);
        File.WriteAllText(Path.Combine(combatsDir, "fight-01.jsonl"), "{\"ok\":true}\n");

        System.Diagnostics.ProcessStartInfo? captured = null;
        var launcher = new AEAssist4.Framework.Log.CombatLogToolsLauncher(psi =>
        {
            captured = psi;
            return new System.Diagnostics.Process();
        });

        var result = launcher.LaunchPackRecentLogs(evilDir, null, null, count: 5);
        Assert.True(result.Ok, result.Error);
        Assert.NotNull(captured);
        Assert.Equal("explorer.exe", captured.FileName);
        Assert.False(captured.UseShellExecute);
        Assert.Equal(string.Empty, captured.Arguments);
        Assert.Equal(2, captured.ArgumentList.Count);
        Assert.Equal("/select,", captured.ArgumentList[0]);
        Assert.True(File.Exists(captured.ArgumentList[1]));

        var newlineResult = launcher.LaunchPackRecentLogs(evilDir + "\nwhoami", null, null, count: 5);
        Assert.False(newlineResult.Ok);
    }
}

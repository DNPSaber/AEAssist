using AEAssist4.CombatRoutine;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 核心运行时选项测试：验证无头模拟默认关闭文件日志与战斗日志落盘，同时保留 IPluginLog 转发与级别切换；显式开启时恢复落盘。
[Collection("CoreLogger Dalamud sink")]
public sealed class CoreRuntimeOptionsTests
{
    [Fact]
    public void SimulatorDefaultDisablesDiskLogsWhilePreservingDalamudSinkAndLevelSwitch()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var recordingLog = new RecordingPluginLog();
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);

        string logDirectory;
        var marker = $"headless-fast-boot-{Guid.NewGuid():N}";

        using (CoreEntry.Initialize(services, overrides =>
        {
            overrides.AddSingleton(world);
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton(recordingLog.Log);
        }))
        {
            logDirectory = App.LogDirectory;
            Assert.False(string.IsNullOrWhiteSpace(logDirectory));
            Assert.Equal(new CoreRuntimeOptions(EnableFileLogging: false, EnableCombatLog: false), App.Resolve<CoreRuntimeOptions>());
            Assert.Null(CombatLog.Current);
            Assert.False(CombatLog.IsActive);

            CoreLogger.Info(marker);
            CoreLogger.Error($"{marker}-error");
            Assert.NotEmpty(recordingLog.InfosMatching(marker));
            Assert.NotEmpty(recordingLog.ErrorsMatching($"{marker}-error"));

            CoreLogger.SetMinimumLevel(LogLevel.Warning);
            Assert.Equal(LogLevel.Warning, CoreLogger.MinimumLevel);
            Assert.False(CoreLogger.IsDebugEnabled);

            CoreLogger.SetMinimumLevel(LogLevel.Debug);
            Assert.Equal(LogLevel.Debug, CoreLogger.MinimumLevel);
            Assert.True(CoreLogger.IsDebugEnabled);

            CoreLogger.ResetMinimumLevel();

            // 模拟进入与退出战斗，确认未挂载 CombatLogSession 时不会生成 combats/*.jsonl。
            world.SetEncounter(world.Encounter with { InCombat = true });
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            world.SetEncounter(world.Encounter with { InCombat = false });
            world.Advance(100);
            host.MockFramework.TriggerFrame();
        }

        AssertNoDiskLogsCreated(logDirectory);
    }

    [Fact]
    public void EnablingFileLoggingWritesLogFilesAndBindsCombatLogSession()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);

        string logDirectory;
        var marker = $"file-logging-enabled-{Guid.NewGuid():N}";

        using (CoreEntry.Initialize(services, overrides =>
        {
            overrides.AddSingleton(world);
            SimulatorEnvironment.Apply(overrides, world, enableFileLogging: true);
        }))
        {
            logDirectory = App.LogDirectory;
            Assert.Equal(new CoreRuntimeOptions(EnableFileLogging: true, EnableCombatLog: true), App.Resolve<CoreRuntimeOptions>());
            Assert.NotNull(CombatLog.Current);
            CoreLogger.Info(marker);
            CoreLogger.Error($"{marker}-error");
        }

        Assert.True(Directory.Exists(logDirectory));
        var logFiles = Directory.GetFiles(logDirectory, "Log-*.log");
        var errorFiles = Directory.GetFiles(logDirectory, "Error-*.log");
        Assert.NotEmpty(logFiles);
        Assert.NotEmpty(errorFiles);
        Assert.Contains(marker, File.ReadAllText(logFiles[0]), StringComparison.Ordinal);
        Assert.Contains($"{marker}-error", File.ReadAllText(errorFiles[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void FirstFrameSkipsAutoReloadWhenReloadAllWasAlreadyCalled()
    {
        using var acrRoot = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(acrRoot.Path, "StubPackage"));

        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);

        using (CoreEntry.Initialize(services, overrides =>
        {
            overrides.AddSingleton(world);
            SimulatorEnvironment.Apply(overrides, world);
        }))
        {
            var manager = App.Resolve<RotationManager>();
            manager.SetAcrRootDirectory(acrRoot.Path);
            Assert.False(manager.HasLoadedOnce);

            manager.ReloadAll();
            Assert.True(manager.HasLoadedOnce);
            Assert.Single(manager.Snapshot.Records);

            // 首帧协调器看到 HasLoadedOnce == true 时不得重复触发 ReloadAll。
            host.MockFramework.TriggerFrame();
            host.MockFramework.TriggerFrame();
            Assert.Single(manager.Snapshot.Records);
        }
    }

    [Fact]
    public void FirstFrameAutoLoadsOnceWhenReloadAllWasNotCalledBeforehand()
    {
        using var acrRoot = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(acrRoot.Path, "StubPackage"));

        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);

        using (CoreEntry.Initialize(services, overrides =>
        {
            overrides.AddSingleton(world);
            SimulatorEnvironment.Apply(overrides, world);
        }))
        {
            var manager = App.Resolve<RotationManager>();
            manager.SetAcrRootDirectory(acrRoot.Path);
            Assert.False(manager.HasLoadedOnce);
            Assert.Empty(manager.Snapshot.Records);

            // 未显式重载时，首帧仍自动执行一次 ReloadAll；后续帧不再重复触发。
            host.MockFramework.TriggerFrame();
            Assert.True(manager.HasLoadedOnce);
            Assert.Single(manager.Snapshot.Records);

            host.MockFramework.TriggerFrame();
            Assert.Single(manager.Snapshot.Records);
        }
    }

    private static void AssertNoDiskLogsCreated(string logDirectory)
    {
        if (!Directory.Exists(logDirectory))
            return;

        Assert.Empty(Directory.GetFiles(logDirectory, "Log-*.log"));
        Assert.Empty(Directory.GetFiles(logDirectory, "Error-*.log"));

        var combatsDir = Path.Combine(logDirectory, "combats");
        if (Directory.Exists(combatsDir))
            Assert.Empty(Directory.GetFiles(combatsDir, "*.jsonl"));
    }
}

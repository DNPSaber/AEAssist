using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 调试 RPC 日志级别开关与详细日志联动测试。
// 同属 `CoreLogger Dalamud sink` 独占集合，避免初始化静态 logger 时与其他类并行冲突。
[Collection("CoreLogger Dalamud sink")]
public sealed class DebugRpcSettingsTests
{
    [Fact]
    public void SettingTheLevelToDebugAlsoTurnsOnVerboseLogAndViceVersa()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"aeassist4-debug-level-{Guid.NewGuid():N}");
        CoreLogger.Initialize(directory);
        try
        {
            var configuration = new Configuration();
            using var host = new MockDalamudHost(new AEAssist4.Simulation.SimulatedCombatWorld());
            var controller = new DebugLogLevelController(configuration, host.PluginInterface);

            // 断言"返回的是旧级别"而不是硬编码的起点：起点取决于编译配置（Debug 包收 Debug、
            // Release 包收 Information），把它写死会让这条测试只在一种构建下成立。
            var before = controller.Current;
            Assert.Equal(before, controller.Set("debug"));
            Assert.Equal("Debug", controller.Current);
            Assert.True(configuration.CombatRoutine.VerboseLog);

            var debug = controller.Current;
            Assert.Equal(debug, controller.Set("information"));
            Assert.Equal("Info", controller.Current);
            // 非 Debug 一律写回 false：`App.Initialize` 只有"verbose 为真就降级"这一条单向路径，
            // 不双向镜像的话下次启动会把级别悄悄改回去。
            Assert.False(configuration.CombatRoutine.VerboseLog);

            // 认不出的级别什么都不改。
            Assert.Null(controller.Set("loud"));
            Assert.Equal("Info", controller.Current);
            Assert.False(configuration.CombatRoutine.VerboseLog);
        }
        finally
        {
            CoreLogger.Shutdown();
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}

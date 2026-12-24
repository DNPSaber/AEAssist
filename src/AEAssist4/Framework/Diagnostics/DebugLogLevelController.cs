using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Diagnostics;

// IDebugLogLevelController 实现：把调试端点的 /loglevel 接到 CoreLogger，
// 并双向同步 Configuration.CombatRoutine.VerboseLog，确保重启后与 App.Initialize 的初始级别一致。
[Service(typeof(IDebugLogLevelController))]
public sealed class DebugLogLevelController(Configuration configuration, IDalamudPluginInterface pluginInterface) : IDebugLogLevelController
{
    // 返回的是 `LogLevel` 枚举名（`Debug` / `Info` / `Warning` / `Error`），不是 Serilog 的
    // `Information`——两端用同一套名字，读的人不必在两套词之间翻译。
    public string Current => CoreLogger.MinimumLevel.ToString();

    public string? Set(string level)
    {
        var parsed = Parse(level);
        if (parsed is null)
            return null;

        var previous = CoreLogger.MinimumLevel;
        var previousVerbose = configuration.CombatRoutine.VerboseLog;
        var nextVerbose = parsed.Value == LogLevel.Debug;
        configuration.CombatRoutine.VerboseLog = nextVerbose;

        try
        {
            pluginInterface.SavePluginConfig(configuration);
        }
        catch (Exception ex)
        {
            configuration.CombatRoutine.VerboseLog = previousVerbose;
            CoreLogger.Warning($"Failed to persist log level '{parsed.Value}': {ex.Message}");
            return null;
        }

        // 持久化成功后再切换运行期级别，确保内存与磁盘一致。
        CoreLogger.SetMinimumLevel(parsed.Value);
        return previous.ToString();
    }

    private static LogLevel? Parse(string? level)
    {
        if (string.IsNullOrWhiteSpace(level))
            return null;

        return level.Trim().ToLowerInvariant() switch
        {
            "debug" => LogLevel.Debug,
            // 两个名字都收：`Info` 是本仓的枚举名，`Information` 是 Serilog 的名字，而人两种都会敲。
            "info" or "information" => LogLevel.Info,
            "warning" or "warn" => LogLevel.Warning,
            "error" => LogLevel.Error,
            _ => null
        };
    }
}

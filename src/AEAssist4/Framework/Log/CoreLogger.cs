using System.Text;
using Dalamud.Plugin.Services;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.File;

namespace AEAssist4.Framework.Log;

// 日志级别（Debug 模式最低 Debug，Release 模式最低 Information）。
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error
}

// Core 日志门面（Serilog 文件日志 + Dalamud IPluginLog 双写）；sink 字段为 volatile 以保证跨线程可见性。
public static class CoreLogger
{
    // 编译期默认级别：Debug 构建收 Debug 及以上，Release 收 Information 及以上。
    private const LogEventLevel DefaultMinimumLevel =
#if DEBUG
        LogEventLevel.Debug;
#else
        LogEventLevel.Information;
#endif

    private static volatile Logger? _logger;
    private static volatile LoggingLevelSwitch? _levelSwitch;
    private static volatile IPluginLog? _dalamudLog;

    /// <summary>当前是否启用 Debug 日志；热路径应先用它拦截，避免在 Release 构建中白分配插值字符串。</summary>
    public static bool IsDebugEnabled => _levelSwitch is { } levelSwitch && levelSwitch.MinimumLevel <= LogEventLevel.Debug;

    /// <summary>
    /// 设置 Dalamud 插件日志 sink。设置后，所有 CoreLogger 输出也会写入 Dalamud 日志（在 PluginLog UI 与控制台可见）。
    /// </summary>
    public static void SetDalamudLog(IPluginLog pluginLog)
    {
        _dalamudLog = pluginLog;
    }

    /// <summary>
    /// 当前最低级别。`Initialize` 之前返回编译期默认。
    /// **别拿 <see cref="IsDebugEnabled"/> 当替代品**：它只有两档，会把 Warning/Error 说成 Info。
    /// </summary>
    public static LogLevel MinimumLevel => _levelSwitch is { } levelSwitch
        ? FromEventLevel(levelSwitch.MinimumLevel)
        : DefaultMinimumLevel == LogEventLevel.Debug ? LogLevel.Debug : LogLevel.Info;

    /// <summary>运行期改最低级别。Release 构建里想临时看到 Debug 细节时用它（不用重编 Debug 包）。在 <see cref="Initialize"/> 之前调用是空操作。</summary>
    public static void SetMinimumLevel(LogLevel level)
    {
        if (_levelSwitch is { } levelSwitch)
            levelSwitch.MinimumLevel = ToEventLevel(level);
    }

    /// <summary>把最低级别恢复到编译期默认（Debug 构建 Debug / Release 构建 Information）。</summary>
    public static void ResetMinimumLevel() => SetMinimumLevel(
        DefaultMinimumLevel == LogEventLevel.Debug ? LogLevel.Debug : LogLevel.Info);

    private static LogEventLevel ToEventLevel(LogLevel level) => level switch
    {
        LogLevel.Debug => LogEventLevel.Debug,
        LogLevel.Info => LogEventLevel.Information,
        LogLevel.Warning => LogEventLevel.Warning,
        _ => LogEventLevel.Error
    };

    // 反向映射。Serilog 的级别档比 `LogLevel` 细（多了 Verbose / Fatal），所以两头都要收敛：
    // 比 Debug 更细的一律当 Debug，比 Error 更粗的一律当 Error。
    private static LogLevel FromEventLevel(LogEventLevel level)
    {
        if (level <= LogEventLevel.Debug)
            return LogLevel.Debug;
        if (level == LogEventLevel.Information)
            return LogLevel.Info;
        if (level == LogEventLevel.Warning)
            return LogLevel.Warning;
        return LogLevel.Error;
    }

    public static void Initialize(string logDir) => Initialize(logDir, enableFileSinks: true, fileHeader: null);

    public static void Initialize(string logDir, bool enableFileSinks) => Initialize(logDir, enableFileSinks, fileHeader: null);

    public static void Initialize(string logDir, bool enableFileSinks, string? fileHeader)
    {
        var previousLogger = _logger;
        _levelSwitch = new LoggingLevelSwitch { MinimumLevel = DefaultMinimumLevel };

        if (!enableFileSinks)
        {
            _logger = null;
            (previousLogger as IDisposable)?.Dispose();
            return;
        }

        var effectiveHeader = string.IsNullOrWhiteSpace(fileHeader)
            ? CoreVersionInfo.Create().FormatLogHeader()
            : fileHeader;
        var sanitizedHeader = LogSanitizer.Sanitize(effectiveHeader);
        var headerHooks = new VersionHeaderFileHooks(sanitizedHeader);

        _logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(_levelSwitch)
            .WriteTo.Async(a => a.File(
                Path.Combine(logDir, "Log-.log"),
                rollingInterval: RollingInterval.Hour,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                retainedFileCountLimit: 30,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} | {Level:u3} | {Message:lj}{NewLine}{Exception}",
                hooks: headerHooks
            ))
            .WriteTo.Async(a => a.File(
                Path.Combine(logDir, "Error-.log"),
                restrictedToMinimumLevel: LogEventLevel.Error,
                rollingInterval: RollingInterval.Hour,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                retainedFileCountLimit: 30,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} | {Level:u3} | {Message:lj}{NewLine}{Exception}",
                hooks: headerHooks
            ))
            .CreateLogger();

        (previousLogger as IDisposable)?.Dispose();
    }

    // 新建小时滚动日志文件时在空文件首行写入版本头，确保脱战或长挂机场景也有版本证据。
    private sealed class VersionHeaderFileHooks(string headerLine) : FileLifecycleHooks
    {
        public override Stream OnFileOpened(string path, Stream underlyingStream, Encoding encoding)
        {
            if (!string.IsNullOrWhiteSpace(headerLine)
                && underlyingStream.CanWrite
                && underlyingStream.CanSeek
                && underlyingStream.Length == 0)
            {
                var bytes = encoding.GetBytes(headerLine + Environment.NewLine);
                underlyingStream.Write(bytes, 0, bytes.Length);
                underlyingStream.Flush();
            }

            return base.OnFileOpened(path, underlyingStream, encoding);
        }
    }

    public static void Debug(string message)
    {
        if (!IsDebugEnabled || (_logger is null && _dalamudLog is null))
            return;

        var sanitized = LogSanitizer.Sanitize(message);
        _logger?.Debug("{Message:l}", sanitized);
        _dalamudLog?.Debug(sanitized);
    }

    public static void Info(string message)
    {
        if (_logger is null && _dalamudLog is null)
            return;

        var sanitized = LogSanitizer.Sanitize(message);
        _logger?.Information("{Message:l}", sanitized);
        _dalamudLog?.Information(sanitized);
    }

    public static void Warning(string message)
    {
        if (_logger is null && _dalamudLog is null)
            return;

        var sanitized = LogSanitizer.Sanitize(message);
        _logger?.Warning("{Message:l}", sanitized);
        _dalamudLog?.Warning(sanitized);
    }

    public static void Error(string message)
    {
        if (_logger is null && _dalamudLog is null)
            return;

        var sanitized = LogSanitizer.Sanitize(message);
        _logger?.Error("{Message:l}", sanitized);
        _dalamudLog?.Error(sanitized);
    }

    public static void Shutdown()
    {
        var logger = _logger;
        _logger = null;
        _levelSwitch = null;
        _dalamudLog = null;
        (logger as IDisposable)?.Dispose();
        LogSanitizer.ClearRuntimeNames();
    }
}

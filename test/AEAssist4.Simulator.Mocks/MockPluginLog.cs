using Dalamud.Plugin.Services;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using DiagDebug = System.Diagnostics.Debug;

namespace AEAssist4.Simulator.Mocks;

// IPluginLog 的模拟实现（Debug.WriteLine）。
public class MockPluginLog : IPluginLog
{
    private readonly LoggingLevelSwitch _levelSwitch;
    private readonly ILogger _logger;

    /// <summary>Optional listener invoked for entries that pass <see cref="MinimumLogLevel"/>.</summary>
    public event Action<LogEventLevel, string>? MessageLogged;

    public MockPluginLog()
    {
        _levelSwitch = new LoggingLevelSwitch(LogEventLevel.Debug);
        _logger = new LoggerConfiguration().MinimumLevel.ControlledBy(_levelSwitch).CreateLogger();
    }

    public ILogger Logger => _logger;
    public LogEventLevel MinimumLogLevel { get => _levelSwitch.MinimumLevel; set => _levelSwitch.MinimumLevel = value; }

    public void Verbose(string messageTemplate, params object[] values) => Emit(LogEventLevel.Verbose, "VRB", null, messageTemplate, values);
    public void Verbose(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Verbose, "VRB", exception, messageTemplate, values);
    public void Debug(string messageTemplate, params object[] values) => Emit(LogEventLevel.Debug, "DBG", null, messageTemplate, values);
    public void Debug(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Debug, "DBG", exception, messageTemplate, values);
    public void Information(string messageTemplate, params object[] values) => Emit(LogEventLevel.Information, "INF", null, messageTemplate, values);
    public void Information(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Information, "INF", exception, messageTemplate, values);
    public void Info(string messageTemplate, params object[] values) => Emit(LogEventLevel.Information, "INF", null, messageTemplate, values);
    public void Info(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Information, "INF", exception, messageTemplate, values);
    public void Warning(string messageTemplate, params object[] values) => Emit(LogEventLevel.Warning, "WRN", null, messageTemplate, values);
    public void Warning(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Warning, "WRN", exception, messageTemplate, values);
    public void Error(string messageTemplate, params object[] values) => Emit(LogEventLevel.Error, "ERR", null, messageTemplate, values);
    public void Error(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Error, "ERR", exception, messageTemplate, values);
    public void Fatal(string messageTemplate, params object[] values) => Emit(LogEventLevel.Fatal, "FTL", null, messageTemplate, values);
    public void Fatal(Exception? exception, string messageTemplate, params object[] values) => Emit(LogEventLevel.Fatal, "FTL", exception, messageTemplate, values);

    public void Write(LogEventLevel level, Exception? exception, string messageTemplate, params object[] values)
        => Emit(level, level.ToString()[..3].ToUpperInvariant(), exception, messageTemplate, values);

    private void Emit(LogEventLevel level, string tag, Exception? exception, string template, object[] values)
    {
        if (level < _levelSwitch.MinimumLevel)
            return;
        var formatted = Format(template, values);
        MessageLogged?.Invoke(level, formatted);
        if (exception is null)
            DiagDebug.WriteLine($"[{tag}] {formatted}");
        else
            DiagDebug.WriteLine($"[{tag}] {formatted} {exception}");
    }

    private static string Format(string template, object[] values)
        => values.Length == 0 ? template : string.Format(template, values);
}

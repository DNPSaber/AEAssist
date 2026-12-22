namespace AEAssist4.Mechanics;

/// <summary>
/// 机制库诊断日志级别。
/// </summary>
public enum MechanicLogLevel : byte
{
    /// <summary>普通信息。</summary>
    Info = 0,
    /// <summary>非致命告警（如组件池扩容、规则缺省字段）。</summary>
    Warning = 1,
    /// <summary>错误（如 JSON 校验失败、池溢出无法激活）。</summary>
    Error = 2
}

/// <summary>
/// 可选的机制运行诊断回调接口（纯 ASCII 消息，零 Core/Dalamud 依赖）。
/// </summary>
public interface IMechanicLogger
{
    /// <summary>输出一条诊断日志。</summary>
    void Log(MechanicLogLevel level, string message);
}

/// <summary>
/// 静默丢弃日志的默认空实现。
/// </summary>
public sealed class NullMechanicLogger : IMechanicLogger
{
    /// <summary>共享单例实例。</summary>
    public static NullMechanicLogger Instance { get; } = new();

    /// <inheritdoc />
    public void Log(MechanicLogLevel level, string message) { }
}

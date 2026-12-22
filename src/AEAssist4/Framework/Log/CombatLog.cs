namespace AEAssist4.Framework.Log;

// 战斗日志静态门面（仿 CoreLogger）：热路径先以 volatile 会话门控零分配拦截，激活时转发到当前战斗会话。
public static partial class CombatLog
{
    private static volatile CombatLogSession? _current;

    public static CombatLogSession? Current => _current;

    public static bool IsActive => _current is { IsFightActive: true };

    public static void SetCurrent(CombatLogSession? session) => _current = session;

    public static void ClearCurrent() => _current = null;

    public static void Debug(CombatLogCategory category, string ev, string? src = null, string? msg = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Debug, category, ev, src, msg);
    }

    public static void Debug(
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        params ReadOnlySpan<CombatLogField> fields)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Debug, category, ev, src, msg, fields);
    }

    public static void Info(CombatLogCategory category, string ev, string? src = null, string? msg = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Info, category, ev, src, msg);
    }

    public static void Info(
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        params ReadOnlySpan<CombatLogField> fields)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Info, category, ev, src, msg, fields);
    }

    public static void Warning(CombatLogCategory category, string ev, string? src = null, string? msg = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Warning, category, ev, src, msg);
    }

    public static void Warning(
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        params ReadOnlySpan<CombatLogField> fields)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Warning, category, ev, src, msg, fields);
    }

    public static void Error(CombatLogCategory category, string ev, string? src = null, string? msg = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Error, category, ev, src, msg);
    }

    public static void Error(
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        params ReadOnlySpan<CombatLogField> fields)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(CombatLogLevel.Error, category, ev, src, msg, fields);
    }

    public static void Write(
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? src = null,
        string? msg = null)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(level, category, ev, src, msg);
    }

    public static void Write(
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        params ReadOnlySpan<CombatLogField> fields)
    {
        if (_current is not { IsFightActive: true } session)
            return;

        session.Write(level, category, ev, src, msg, fields);
    }

    public static CombatLogField Field(string key, string? value) => CombatLogField.Str(key, value);

    public static CombatLogField Field(string key, long value) => CombatLogField.Int(key, value);

    public static CombatLogField Field(string key, ulong value) => CombatLogField.UInt(key, value);

    public static CombatLogField Field(string key, double value) => CombatLogField.Float(key, value);

    public static CombatLogField Field(string key, bool value) => CombatLogField.Bool(key, value);

    public static CombatLogField FieldNull(string key) => CombatLogField.Null(key);

    public static CombatLogField FieldObj(string key, params CombatLogField[] fields) => CombatLogField.Obj(key, fields);

    public static CombatLogField FieldArr(string key, params CombatLogField[] items) => CombatLogField.Arr(key, items);
}

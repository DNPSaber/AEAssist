namespace AEAssist4.Framework.Log;

// 战斗日志级别。
public enum CombatLogLevel : byte
{
    Debug,
    Info,
    Warning,
    Error,
}

// 战斗日志分类。
public enum CombatLogCategory : byte
{
    Combat,
    Sched,
    Plan,
    Req,
    Target,
    Frame,
    Enc,
    Job,
    Acr,
    Trust,
}

// 战斗日志结束原因。
public enum CombatEndReason : byte
{
    CombatEnded,
    Wipe,
    CountdownCancelled,
    ScopeChanged,
    RotationUnloaded,
    Shutdown,
}

// 战斗日志触发方式。
public enum CombatStartTrigger : byte
{
    InCombat,
    Countdown,
    PullWindow,
}

// 战斗日志枚举到 schema v1 JSON 字符串值的零分配映射。
public static class CombatLogEnumExtensions
{
    public static string ToJsonValue(this CombatLogLevel level) => level switch
    {
        CombatLogLevel.Debug => "dbg",
        CombatLogLevel.Info => "inf",
        CombatLogLevel.Warning => "wrn",
        _ => "err",
    };

    public static string ToJsonValue(this CombatLogCategory category) => category switch
    {
        CombatLogCategory.Combat => "combat",
        CombatLogCategory.Sched => "sched",
        CombatLogCategory.Plan => "plan",
        CombatLogCategory.Req => "req",
        CombatLogCategory.Target => "target",
        CombatLogCategory.Frame => "frame",
        CombatLogCategory.Enc => "enc",
        CombatLogCategory.Job => "job",
        CombatLogCategory.Trust => "trust",
        _ => "acr",
    };

    public static string ToJsonValue(this CombatEndReason reason) => reason switch
    {
        CombatEndReason.CombatEnded => "combat_ended",
        CombatEndReason.Wipe => "wipe",
        CombatEndReason.CountdownCancelled => "countdown_cancelled",
        CombatEndReason.ScopeChanged => "scope_changed",
        CombatEndReason.RotationUnloaded => "rotation_unloaded",
        _ => "shutdown",
    };

    public static string ToJsonValue(this CombatStartTrigger trigger) => trigger switch
    {
        CombatStartTrigger.InCombat => "in_combat",
        CombatStartTrigger.Countdown => "countdown",
        _ => "pull_window",
    };
}

// 单场战斗日志的开场上下文元数据。
public sealed record CombatLogStartInfo(
    uint TerritoryId,
    uint? ContentId,
    string? DutyName,
    string JobId,
    string JobCode,
    string? RotationKey,
    string? RotationName,
    long RuntimeSessionId,
    CombatStartTrigger Trigger,
    string? EncounterTimeline,
    string? JobTimeline,
    bool VerboseLog,
    string? CoreVersion,
    long StartedAtMonoMs,
    long? CombatElapsedMs = null,
    long? CountdownRemainingMs = null,
    long FrameSeq = 0,
    string? PhaseId = null,
    long PhaseElapsedMs = 0,
    bool? AoeEnabled = null,
    bool? BurstEnabled = null,
    bool? AutoMitigationEnabled = null,
    bool? AutoInterruptEnabled = null,
    bool? ProactiveAttackEnabled = null,
    string? DutyMode = null,
    string? PartyPosition = null,
    byte? WeatherId = null);

// 结构化日志字段值的类型标记。
public enum CombatLogFieldKind : byte
{
    Null = 0,
    String = 1,
    Int64 = 2,
    UInt64 = 3,
    Double = 4,
    Bool = 5,
    Object = 6,
    Array = 7,
}

// 轻量无装箱结构化日志字段（支持基础标量、null、嵌套对象与数组）。
public readonly struct CombatLogField
{
    private CombatLogField(
        string key,
        CombatLogFieldKind kind,
        string? stringValue = null,
        long int64Value = 0,
        double doubleValue = 0,
        bool boolValue = false,
        IReadOnlyList<CombatLogField>? children = null)
    {
        Key = key;
        Kind = kind;
        StringValue = stringValue;
        Int64Value = int64Value;
        DoubleValue = doubleValue;
        BoolValue = boolValue;
        Children = children;
    }

    public string Key { get; }

    public CombatLogFieldKind Kind { get; }

    public string? StringValue { get; }

    public long Int64Value { get; }

    public ulong UInt64Value => unchecked((ulong)Int64Value);

    public double DoubleValue { get; }

    public bool BoolValue { get; }

    public IReadOnlyList<CombatLogField>? Children { get; }

    public static CombatLogField Null(string key) => new(key, CombatLogFieldKind.Null);

    public static CombatLogField Str(string key, string? value)
        => value is null
            ? new CombatLogField(key, CombatLogFieldKind.Null)
            : new CombatLogField(key, CombatLogFieldKind.String, stringValue: value);

    public static CombatLogField Int(string key, long value)
        => new(key, CombatLogFieldKind.Int64, int64Value: value);

    public static CombatLogField UInt(string key, ulong value)
        => value <= long.MaxValue
            ? new CombatLogField(key, CombatLogFieldKind.Int64, int64Value: (long)value)
            : new CombatLogField(key, CombatLogFieldKind.UInt64, int64Value: unchecked((long)value));

    public static CombatLogField Float(string key, double value)
        => new(key, CombatLogFieldKind.Double, doubleValue: value);

    public static CombatLogField Bool(string key, bool value)
        => new(key, CombatLogFieldKind.Bool, boolValue: value);

    public static CombatLogField Obj(string key, params CombatLogField[] fields)
        => Obj(key, (IReadOnlyList<CombatLogField>)fields);

    public static CombatLogField Obj(string key, IReadOnlyList<CombatLogField>? fields)
        => fields is null
            ? new CombatLogField(key, CombatLogFieldKind.Null)
            : new CombatLogField(key, CombatLogFieldKind.Object, children: fields);

    public static CombatLogField Arr(string key, params CombatLogField[] items)
        => Arr(key, (IReadOnlyList<CombatLogField>)items);

    public static CombatLogField Arr(string key, IReadOnlyList<CombatLogField>? items)
        => items is null
            ? new CombatLogField(key, CombatLogFieldKind.Null)
            : new CombatLogField(key, CombatLogFieldKind.Array, children: items);

    public static CombatLogField ItemNull() => Null(string.Empty);

    public static CombatLogField Item(string? value) => Str(string.Empty, value);

    public static CombatLogField Item(long value) => Int(string.Empty, value);

    public static CombatLogField Item(ulong value) => UInt(string.Empty, value);

    public static CombatLogField Item(double value) => Float(string.Empty, value);

    public static CombatLogField Item(bool value) => Bool(string.Empty, value);

    public static CombatLogField ItemObj(params CombatLogField[] fields) => Obj(string.Empty, fields);

    public static CombatLogField ItemObj(IReadOnlyList<CombatLogField>? fields) => Obj(string.Empty, fields);

    public static CombatLogField ItemArr(params CombatLogField[] items) => Arr(string.Empty, items);
}

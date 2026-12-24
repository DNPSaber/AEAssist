using AEAssist4.CombatRoutine.Contracts;


namespace AEAssist4.CombatRoutine;

/// <summary>
/// 一个包会话的命名事实表：ACR 每帧写入（经 <see cref="INamedValueSink"/>），时间轴条件按名字读取，
/// 并代理读取时间轴变量。未写过的事实返回 Unknown（不视为 false/0）；事实按 run generation
/// （<see cref="TimelineInterpreter.RunGeneration"/>）隔离，run 结束即全体作废，避免跨战斗残留。
/// </summary>
public sealed class RotationFactStore : INamedValueSink, ITimelineFactSource
{
    private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
    private readonly RotationFactKind[] _kinds;
    private readonly SettingValue[] _values;
    private readonly bool[] _written;
    // 三者不可合并：是否报过（_written）、值（_values）、写入代次（_writeGeneration），避免清值不清标记混淆未报与已知假。
    private readonly long[] _writeGeneration;
    // 与 RotationFactStore 共用容器里的 TimelineInterpreter 单例读取时间轴变量与 RunGeneration。
    private readonly TimelineInterpreter _timeline;

    public RotationFactStore(IReadOnlyList<RotationFactDeclaration> declarations, TimelineInterpreter timeline)
    {
        _timeline = timeline;
        Declarations = Array.AsReadOnly(declarations.ToArray());
        _kinds = new RotationFactKind[declarations.Count];
        _values = new SettingValue[declarations.Count];
        _written = new bool[declarations.Count];
        _writeGeneration = new long[declarations.Count];
        for (var index = 0; index < declarations.Count; index++)
        {
            _slots[declarations[index].Name] = index;
            _kinds[index] = declarations[index].Kind;
        }
    }

    /// <summary>声明的命名事实；时间轴加载期用它做引用白名单。</summary>
    public IReadOnlyList<RotationFactDeclaration> Declarations { get; }

    /// <summary>按名字取事实值；名字没声明过、或本次 run 还没报过它，返回 false（时间轴那边是 Unknown）。</summary>
    public bool TryGetFact(string name, out TimelineValue value)
    {
        if (!_slots.TryGetValue(name, out var slot) || !IsReportedThisRun(slot))
        {
            value = default;
            return false;
        }

        var stored = _values[slot];
        value = _kinds[slot] switch
        {
            RotationFactKind.Bool => TimelineValue.FromBool(stored.Bool),
            RotationFactKind.Int64 => TimelineValue.FromInt64(stored.Integer),
            RotationFactKind.Text => TimelineValue.FromUtf8String(stored.Text ?? string.Empty),
            RotationFactKind.FiniteDouble => TimelineValue.FromFiniteDouble(stored.Number),
            var unknown => throw new InvalidOperationException($"Unsupported RotationFactKind '{unknown}'.")
        };
        return true;
    }

    /// <summary>写入一条事实。名字没声明过或种类与声明不符时抛设置读取异常——和读设置同一种错误口径，作者写错要立刻可见。</summary>
    public void SetFact(string name, SettingValue value)
    {
        if (!_slots.TryGetValue(name, out var slot))
            throw new SettingAccessException(name, SettingValueKind.Bool, null);
        var expected = _kinds[slot] switch
        {
            RotationFactKind.Bool => SettingValueKind.Bool,
            RotationFactKind.Int64 => SettingValueKind.Int64,
            RotationFactKind.Text => SettingValueKind.Text,
            RotationFactKind.FiniteDouble => SettingValueKind.FiniteDouble,
            var unknown => throw new InvalidOperationException($"Unsupported RotationFactKind '{unknown}'.")
        };
        if (value.Kind != expected)
            throw new SettingAccessException(name, expected, value.Kind);
        _values[slot] = value;
        _written[slot] = true;
        _writeGeneration[slot] = _timeline.RunGeneration;
    }

    /// <summary>读命名值：先找本 rotation 本次 run 报过的事实，再找时间轴变量。都没有返回 false。</summary>
    public bool TryGet(string name, out SettingValue value)
    {
        if (_slots.TryGetValue(name, out var slot) && IsReportedThisRun(slot))
        {
            value = _values[slot];
            return true;
        }

        if (_timeline.Variables.TryGetValue(name, out var timelineValue))
        {
            value = ToSettingValue(timelineValue);
            return true;
        }

        value = default;
        return false;
    }

    // 仅当本次 run 内写过才视为有值。
    private bool IsReportedThisRun(int slot) => _written[slot] && _writeGeneration[slot] == _timeline.RunGeneration;

    private static SettingValue ToSettingValue(TimelineValue value) => value.Kind switch
    {
        TimelineValueKind.Bool => SettingValue.FromBool(value.Bool),
        TimelineValueKind.Int64 or TimelineValueKind.DurationMs => SettingValue.FromInt64(value.Int64),
        TimelineValueKind.FiniteDouble => SettingValue.FromFiniteDouble(value.FiniteDouble),
        _ => SettingValue.FromText(value.Utf8String ?? string.Empty)
    };
}

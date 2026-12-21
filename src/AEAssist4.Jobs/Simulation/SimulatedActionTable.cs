namespace AEAssist4.Jobs;

/// <summary>
/// 按等级懒加载缓存与过滤模拟动作表的共享辅助类型，消除各职业动作表中的重复缓存与筛选样板。
/// </summary>
public sealed class SimulatedActionTable
{
    private readonly byte _maxLevel;
    private readonly IReadOnlyList<SimulatedActionSpec>?[] _byLevel;
    private readonly Func<byte, IReadOnlyList<SimulatedActionSpec>> _build;

    /// <summary>使用自定义按等级构建回调创建懒加载动作表缓存。</summary>
    public SimulatedActionTable(byte maxLevel, Func<byte, IReadOnlyList<SimulatedActionSpec>> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        _maxLevel = maxLevel;
        _byLevel = new IReadOnlyList<SimulatedActionSpec>?[maxLevel + 1];
        _build = build;
    }

    /// <summary>获取指定等级（钳制到构造时的上限）的只读动作列表；无锁懒加载且并发安全。</summary>
    public IReadOnlyList<SimulatedActionSpec> ForLevel(byte level)
    {
        var clamped = Math.Min(level, _maxLevel);
        if (Volatile.Read(ref _byLevel[clamped]) is { } cached)
            return cached;

        var built = _build(clamped);
        return Interlocked.CompareExchange(ref _byLevel[clamped], built, null) ?? built;
    }

    /// <summary>筛选 <see cref="SimulatedActionSpec.Level"/> 不超过 <paramref name="level"/> 的动作并返回只读数组。</summary>
    public static IReadOnlyList<SimulatedActionSpec> FilterForLevel(
        IReadOnlyList<SimulatedActionSpec> rows,
        byte level)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var count = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Level <= level)
                count++;
        }

        var result = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Level <= level)
                result[cursor++] = rows[i];
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>筛选指定等级已解锁的动作，并逐条应用特性变换后返回只读数组。</summary>
    public static IReadOnlyList<SimulatedActionSpec> FilterForLevel(
        IReadOnlyList<SimulatedActionSpec> rows,
        byte level,
        Func<SimulatedActionSpec, int, SimulatedActionSpec> applyTraits)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(applyTraits);

        var count = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Level <= level)
                count++;
        }

        var result = new SimulatedActionSpec[count];
        var cursor = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Level <= level)
                result[cursor++] = applyTraits(rows[i], level);
        }

        return Array.AsReadOnly(result);
    }
}

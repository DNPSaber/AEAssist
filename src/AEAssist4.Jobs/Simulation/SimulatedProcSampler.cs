namespace AEAssist4.Jobs;

/// <summary>
/// 世界侧的确定性随机裁决器：按语义键 <c>(seed, 接缝, 绝对时刻, 同刻序号)</c> 计算固定哈希并转为布尔结果。
/// 不使用流式状态或 <c>Random</c>/<c>string.GetHashCode</c>，确保动作序列增减不平移后续判定且跨进程可复现。
/// </summary>
public static class SimulatedProcSampler
{
    /// <summary>未显式指定 seed 时的默认世界线 seed（保证不声明亦可复现）。</summary>
    public const ulong DefaultSeed = 1UL;

    /// <summary>千分比概率分母（与规划侧 <c>PlanRandomRequest.BernoulliScale</c> 一致）。</summary>
    public const int Permille = 1_000;

    /// <summary>执行一次伯努利判定：哈希落在 <c>[0, numerator)</c> 时返回 true。</summary>
    public static bool Judge(ulong seed, SimulatedProcSource source, long atMs, int ordinal, int numerator, int denominator)
    {
        if (denominator <= 0)
            throw new ArgumentOutOfRangeException(nameof(denominator), "The denominator must be positive.");

        var draw = (int)(Mix(seed, source, atMs, ordinal) % (ulong)denominator);
        return draw < numerator;
    }

    /// <summary>按通用 <see cref="SimulatedProcKind"/> 映射到采样源标识（保持与既有数值逐位一致）。</summary>
    public static SimulatedProcSource SourceFor(SimulatedProcKind kind) => kind switch
    {
        SimulatedProcKind.None => SimulatedProcSource.StatusProc,
        SimulatedProcKind.HawksEye => SimulatedProcSource.HawksEye,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown simulated proc kind.")
    };

    // splitmix64 的收尾混合：三个分量先折叠进同一个 64 位字，再走一次雪崩。
    private static ulong Mix(ulong seed, SimulatedProcSource source, long atMs, int ordinal)
    {
        var hash = seed;
        hash ^= (ulong)(byte)source + 0x9E3779B97F4A7C15UL + (hash << 6) + (hash >> 2);
        hash ^= (ulong)atMs + 0x9E3779B97F4A7C15UL + (hash << 6) + (hash >> 2);
        hash ^= (ulong)(uint)ordinal + 0x9E3779B97F4A7C15UL + (hash << 6) + (hash >> 2);

        hash += 0x9E3779B97F4A7C15UL;
        hash = (hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9UL;
        hash = (hash ^ (hash >> 27)) * 0x94D049BB133111EBUL;
        return hash ^ (hash >> 31);
    }
}

/// <summary>世界随机判定的采样接缝标识（数值需与规划侧 <c>PlanRandomSource</c> 一致）。</summary>
public enum SimulatedProcSource : byte
{
    /// <summary>没有判定。</summary>
    None = 0,

    /// <summary>战歌的诗心判定（挂歌自己的 3 秒计时器）。</summary>
    SongRepertoire = 1,

    /// <summary>通用状态 proc 采样通道（兼容既有数值 2）。</summary>
    StatusProc = 2,

    /// <summary>武器技能给鹰眼（与 <see cref="StatusProc"/> 同值）。</summary>
    HawksEye = 2
}

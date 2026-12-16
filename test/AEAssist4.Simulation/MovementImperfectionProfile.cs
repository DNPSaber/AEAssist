namespace AEAssist4.Simulation;

/// <summary>
/// 玩家不完美走位噪声配置（职能无关，可复用于近战身位走位与法师躲避/滑步模拟）。
/// 反应抖动、角度偏差与路径效率均按近似正态的钟形分布（三阶 Irwin-Hall）采样，
/// 配合确定性随机种子使用时，同一种子保证逐帧可复现，不同种子可做多种子鲁棒性评测。
/// </summary>
public readonly record struct MovementImperfectionProfile(
    long ReactionJitterMs,
    float AngleNoiseDegrees,
    double HesitationProbability,
    long HesitationDurationMs,
    float SpeedVarianceRatio,
    float RadialNoiseYalms = 0f)
{
    /// <summary>理想精确走位（零噪声，用于确定性基准回归）。</summary>
    public static MovementImperfectionProfile Ideal { get; } = new(
        ReactionJitterMs: 0,
        AngleNoiseDegrees: 0f,
        HesitationProbability: 0.0,
        HesitationDurationMs: 0,
        SpeedVarianceRatio: 0f,
        RadialNoiseYalms: 0f);

    /// <summary>
    /// 高难熟练玩家走位：钟形分布下约 95% 停步落在 ±7° 内稳稳命中身位，偶发 ~2% 尾部越过 135° 交界线，
    /// 附带小幅反应抖动、±0.35m 贴身距离波动、5% 短暂停顿与 ±10% 路径效率差异。
    /// </summary>
    public static MovementImperfectionProfile SavageRaider { get; } = new(
        ReactionJitterMs: 140,
        AngleNoiseDegrees: 11f,
        HesitationProbability: 0.05,
        HesitationDurationMs: 350,
        SpeedVarianceRatio: 0.12f,
        RadialNoiseYalms: 0.35f);

    /// <summary>开荒期不熟练玩家走位：更大反应抖动、±18° 钟形角度偏差、±0.7m 距离漂移与较频繁停顿犹豫。</summary>
    public static MovementImperfectionProfile ProgRaider { get; } = new(
        ReactionJitterMs: 280,
        AngleNoiseDegrees: 18f,
        HesitationProbability: 0.15,
        HesitationDurationMs: 600,
        SpeedVarianceRatio: 0.22f,
        RadialNoiseYalms: 0.70f);

    /// <summary>当前配置是否完全无噪声。</summary>
    public bool IsIdeal =>
        ReactionJitterMs <= 0
        && AngleNoiseDegrees <= 0f
        && HesitationProbability <= 0.0
        && SpeedVarianceRatio <= 0f
        && RadialNoiseYalms <= 0f;

    /// <summary>校验各噪声参数处于合法范围。</summary>
    public void Validate()
    {
        if (ReactionJitterMs < 0)
            throw new ArgumentOutOfRangeException(nameof(ReactionJitterMs), "ReactionJitterMs must be non-negative.");
        if (!float.IsFinite(AngleNoiseDegrees) || AngleNoiseDegrees is < 0f or > 90f)
            throw new ArgumentOutOfRangeException(nameof(AngleNoiseDegrees), "AngleNoiseDegrees must be within [0, 90].");
        if (!double.IsFinite(HesitationProbability) || HesitationProbability is < 0.0 or > 1.0)
            throw new ArgumentOutOfRangeException(nameof(HesitationProbability), "HesitationProbability must be within [0, 1].");
        if (HesitationDurationMs < 0)
            throw new ArgumentOutOfRangeException(nameof(HesitationDurationMs), "HesitationDurationMs must be non-negative.");
        if (!float.IsFinite(SpeedVarianceRatio) || SpeedVarianceRatio is < 0f or >= 0.9f)
            throw new ArgumentOutOfRangeException(nameof(SpeedVarianceRatio), "SpeedVarianceRatio must be within [0, 0.9).");
        if (!float.IsFinite(RadialNoiseYalms) || RadialNoiseYalms is < 0f or > 5f)
            throw new ArgumentOutOfRangeException(nameof(RadialNoiseYalms), "RadialNoiseYalms must be within [0, 5].");
    }
}

/// <summary>零外部依赖的确定性 SplitMix64 伪随机采样器，用于模拟世界内可复现的走位噪声。</summary>
internal struct DeterministicSimRng
{
    private ulong _state;

    public DeterministicSimRng(ulong seed)
    {
        // 避免全 0 初始态，混入黄金比例常数确保相邻种子（1, 2, 3...）首步即充分分散。
        _state = seed + 0x9E37_79B9_7F4A_7C15UL;
    }

    public ulong NextUInt64()
    {
        _state += 0x9E37_79B9_7F4A_7C15UL;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D0_49BB_1331_11EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>返回均匀分布在 [0, 1) 的双精度浮点数。</summary>
    public double NextUnitDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>返回均匀分布在 [-1, 1) 的单精度浮点数。</summary>
    public float NextSignedFloat() => (float)((NextUnitDouble() * 2.0) - 1.0);

    /// <summary>返回均值 0、范围 [-1, 1) 的三阶 Irwin-Hall 钟形分布采样（贴近真人反应/落点误差分布）。</summary>
    public float NextBellFloat() => (NextSignedFloat() + NextSignedFloat() + NextSignedFloat()) / 3f;
}

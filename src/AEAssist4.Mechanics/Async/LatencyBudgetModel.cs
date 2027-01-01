namespace AEAssist4.Mechanics;

/// <summary>150ms 紧致延迟预算模型（纯值类型，零堆分配）。</summary>
public readonly struct LatencyBudgetModel
{
    /// <summary>网络往返延迟硬封顶（毫秒）。</summary>
    public const float MaxNetworkRttMs = 150f;
    /// <summary>无采样时的默认网络往返估算（毫秒）。</summary>
    public const float DefaultNetworkRttMs = 150f;
    /// <summary>固定空间硬安全裕度（yalms）。</summary>
    public const float HardSpatialMarginYalms = 0.20f;
    /// <summary>单帧步进耗时（毫秒，约 60Hz）。</summary>
    public const float FramePeriodMs = 17f;
    /// <summary>终点急停位置包冲刷耗时（毫秒）。</summary>
    public const float StopFlushMs = 33f;
    /// <summary>客户端移动上报周期（毫秒，10Hz）。</summary>
    public const float PositionReportTickMs = 100f;
    /// <summary>预测穿尾服务端 tick 抖动余量（毫秒）。</summary>
    public const float PredictedTrailingServerJitterMs = 80f;
    /// <summary>预测穿尾网络抖动余量（毫秒）。</summary>
    public const float PredictedTrailingNetJitterMs = 40f;
    /// <summary>静止/热病/冻结提前截断时间上限（毫秒）。</summary>
    public const float MaxStillnessPreCutMs = 400f;
    /// <summary>静止/热病兜底解禁延后时长（秒）。</summary>
    public const float StillnessReleaseFallbackSec = 0.15f;
    /// <summary>转向生效裕度（毫秒）。</summary>
    public const float TurnCommitMs = 50f;
    /// <summary>回返定身前额外抖动裕度（毫秒）。</summary>
    public const float ReturnStunJitterMs = 50f;
    /// <summary>凝视与强移朝向预锁定时长下限（毫秒）：覆盖服务端快照提前量与至少 2 个朝向上报周期。</summary>
    public const float MinFacingPreLockMs = 650f;

    /// <summary>使用实测 P95 网络往返采样构造预算模型。</summary>
    public LatencyBudgetModel(float measuredRttP95Ms, bool hasRttSample = true)
    {
        if (!hasRttSample || !float.IsFinite(measuredRttP95Ms) || measuredRttP95Ms < 0f)
        {
            HasRttSample = false;
            MeasuredRttP95Ms = DefaultNetworkRttMs;
        }
        else
        {
            HasRttSample = true;
            MeasuredRttP95Ms = measuredRttP95Ms;
        }
    }

    /// <summary>默认预算模型。</summary>
    public static LatencyBudgetModel Default => new(DefaultNetworkRttMs, hasRttSample: false);
    /// <summary>是否拥有实测 RTT 采样。</summary>
    public bool HasRttSample { get; }
    /// <summary>原始实测 P95 RTT（毫秒）。</summary>
    public float MeasuredRttP95Ms { get; }
    /// <summary>硬封顶后的有效 RTT（毫秒）。</summary>
    public float EffectiveRttMs => HasRttSample && float.IsFinite(MeasuredRttP95Ms) && MeasuredRttP95Ms >= 0f
        ? Math.Clamp(MeasuredRttP95Ms, 0f, MaxNetworkRttMs) : MaxNetworkRttMs;
    /// <summary>有效 RTT（秒）。</summary>
    public float EffectiveRttSec => EffectiveRttMs * 0.001f;
    /// <summary>固定空间硬安全裕度（yalms）。</summary>
    public float SpatialMarginYalms => HardSpatialMarginYalms;

    /// <summary>计算离开危险区的时间提前量（秒）。</summary>
    public float ComputeExitMarginSec(bool willStopAtGoal) =>
        (willStopAtGoal ? EffectiveRttMs + FramePeriodMs + StopFlushMs : EffectiveRttMs + PositionReportTickMs + FramePeriodMs) * 0.001f;

    /// <summary>计算穿尾踏入已结算区的反向延迟余量（秒）。</summary>
    public float ComputeTrailingReentryMarginSec(bool confirmedByActionEffect) =>
        confirmedByActionEffect ? 0f : (PredictedTrailingServerJitterMs + PredictedTrailingNetJitterMs) * 0.001f;

    /// <summary>计算静止/热病/冻结提前截断时长（秒）。</summary>
    public float ComputeStillnessPreCutSec() =>
        MathF.Min(MaxStillnessPreCutMs, EffectiveRttMs + (2f * PositionReportTickMs) + FramePeriodMs) * 0.001f;

    /// <summary>判定静止/热病/冻结是否满足解禁红线。</summary>
    public bool ShouldReleaseStillness(bool statusRemovedOrResolved, float nowSec, float scheduledEndSec) =>
        statusRemovedOrResolved || (nowSec + 1e-5f >= scheduledEndSec + StillnessReleaseFallbackSec);

    /// <summary>计算凝视背对与回返定身前朝向提前锁定时长（秒）。</summary>
    public float ComputeFacingPreLockSec(bool isReturnStun)
    {
        var dynamicMs = EffectiveRttMs + (2f * PositionReportTickMs) + TurnCommitMs;
        var baseMs = MathF.Max(MinFacingPreLockMs, dynamicMs);
        return (baseMs + (isReturnStun ? ReturnStunJitterMs : 0f)) * 0.001f;
    }
}

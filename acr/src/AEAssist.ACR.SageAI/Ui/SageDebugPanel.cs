using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者调试面板的每帧只读指标快照。</summary>
internal readonly record struct SageDebugMetrics(
    byte Addersgall,
    byte Addersting,
    bool EukrasiaActive,
    long AddersgallTimerMs,
    uint PlayerMp,
    bool HasKardia,
    byte PhlegmaCharges,
    long PhlegmaNextChargeMs,
    long PsycheCooldownMs);

/// <summary>
/// 贤者独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示蛇胆与蛇刺进度条、
/// 均衡/心关/发炎/心神风息/MP 状态及近期优先级决策轨迹。
/// </summary>
internal sealed class SageDebugPanel : PriorityDebugPanelBase
{
    private readonly AcrDebugMonitor<SageDebugMetrics> _monitor;

    /// <summary>创建贤者调试面板实例。</summary>
    public SageDebugPanel(AcrDebugMonitor<SageDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <summary>无状态采样当前帧的贤者调试指标。</summary>
    public static SageDebugMetrics Sample(ICombatFrame frame)
    {
        var gauge = frame.JobGauge?.Sage;
        var self = frame.Player.ObjectId;
        var phlegma = FrameQuery.Action(frame, Phlegma.Key);
        return new SageDebugMetrics(
            Addersgall: gauge?.Addersgall ?? 0,
            Addersting: gauge?.Addersting ?? 0,
            EukrasiaActive: SagePolicy.IsEukrasiaActive(frame, gauge),
            AddersgallTimerMs: Math.Max(0, gauge?.AddersgallRemainingMs ?? 0),
            PlayerMp: frame.Player.CurrentMp ?? 0,
            HasKardia: FrameQuery.HasPlayerStatus(in frame, KardiaStatus),
            PhlegmaCharges: phlegma?.CurrentCharges ?? 0,
            PhlegmaNextChargeMs: Math.Max(0, phlegma?.NextChargeRemainingMs ?? 0),
            PsycheCooldownMs: Math.Max(0, FrameQuery.Action(frame, Psyche.Key)?.CooldownRemainingMs ?? 0));
    }

    /// <inheritdoc />
    public override string PanelKey => "sge.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.sge.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.sge.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.sge.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.sge.debug.switches";

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var metrics = _monitor.Metrics;

        var gallFraction = Math.Clamp(metrics.Addersgall / (float)AddersgallCap, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.sge.debug.bar_addersgall"),
            gallFraction,
            $"{metrics.Addersgall}/{AddersgallCap} ({metrics.AddersgallTimerMs / 1000.0:F1}s)"));

        var stingFraction = Math.Clamp(metrics.Addersting / (float)AdderstingCap, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.sge.debug.bar_addersting"),
            stingFraction,
            $"{metrics.Addersting}/{AdderstingCap}"));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sge.debug.eukrasia"),
            context.Resolve(metrics.EukrasiaActive ? "ai.sge.debug.active" : "ai.sge.debug.inactive"),
            metrics.EukrasiaActive));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sge.debug.kardia"),
            context.Resolve(metrics.HasKardia ? "ai.sge.debug.assigned" : "ai.sge.debug.missing"),
            metrics.HasKardia));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sge.debug.phlegma"),
            metrics.PhlegmaCharges >= 2
                ? context.Resolve("ai.sge.debug.charges_full", metrics.PhlegmaCharges)
                : context.Resolve("ai.sge.debug.charges_fmt", metrics.PhlegmaCharges, metrics.PhlegmaNextChargeMs / 1000.0),
            metrics.PhlegmaCharges >= 2));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sge.debug.psyche"),
            metrics.PsycheCooldownMs <= 0
                ? context.Resolve("ai.sge.debug.ready")
                : context.Resolve("ai.sge.debug.cd_sec", metrics.PsycheCooldownMs / 1000.0),
            metrics.PsycheCooldownMs <= 0));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sge.debug.mp"),
            $"{metrics.PlayerMp}/10000"));

        AddTraceSwitch(context, snapshot, _monitor, "sge-trace-capture", "ai.sge.debug.switch_trace");
    }
}

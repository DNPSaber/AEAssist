using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师调试面板冷路径指标快照。</summary>
internal readonly record struct BlackMageDebugMetrics(
    byte PolyglotStacks,
    byte MaxPolyglotStacks,
    byte UmbralIceStacks,
    byte AstralFireStacks,
    byte UmbralHearts,
    int AstralSoulStacks,
    long EnochianRemainingMs,
    bool ParadoxActive,
    bool ThunderheadActive,
    bool FirestarterActive,
    long LeyLinesRemainingMs,
    long LeyLinesCooldownMs,
    byte LeyLinesCharges);

/// <summary>
/// 黑魔法师独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示通晓/星极魂/灵极心进度、
/// 星极火与灵极冰状态、悖论/云砧/火苗、黑魔纹冷却及近期决策轨迹。
/// </summary>
internal sealed class BlackMageDebugPanel : PriorityDebugPanelBase
{
    private readonly AcrDebugMonitor<BlackMageDebugMetrics> _monitor;

    /// <summary>静态无分配调试采样委托。</summary>
    internal static readonly Func<ICombatFrame, BlackMageDebugMetrics> SampleMetrics = static frame =>
    {
        var gauge = frame.JobGauge?.BlackMage;
        var level = RoutineGuard.TryActiveLevel(
            frame, JobId.BlackMage, BlackMageJobFacts.MinLevel, BlackMageJobFacts.MaxLevel, out var resolved)
            ? resolved
            : BlackMageJobFacts.MaxLevel;
        var playerId = frame.Player.ObjectId;
        var ll = FrameQuery.Action(frame, BlackMageActions.LeyLines.Key);
        return new(
            gauge?.PolyglotStacks ?? 0,
            BlackMageJobFacts.MaxPolyglotForLevel(level),
            gauge?.UmbralIceStacks ?? 0,
            gauge?.AstralFireStacks ?? 0,
            gauge?.UmbralHearts ?? 0,
            gauge?.AstralSoulStacks ?? 0,
            gauge?.EnochianRemainingMs ?? 0,
            gauge?.IsParadoxActive == true,
            FrameQuery.Status(frame, playerId, BlackMageJobFacts.ThunderheadStatus) is { RemainingMs: null or >= 0 },
            FrameQuery.Status(frame, playerId, BlackMageJobFacts.FirestarterStatus) is { RemainingMs: null or >= 0 },
            Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, playerId, BlackMageJobFacts.LeyLinesStatus) ?? 0),
            Math.Max(0, ll?.CooldownRemainingMs ?? 0),
            ll?.CurrentCharges ?? 0);
    };

    /// <summary>创建黑魔法师调试面板实例。</summary>
    public BlackMageDebugPanel(AcrDebugMonitor<BlackMageDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <inheritdoc />
    public override string PanelKey => "blm.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.blm.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.blm.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.blm.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.blm.debug.switches";

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var metrics = _monitor.Metrics;
        var polyCap = Math.Max((byte)1, metrics.MaxPolyglotStacks);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.blm.debug.bar_polyglot"),
            Math.Clamp(metrics.PolyglotStacks / (float)polyCap, 0f, 1f),
            $"{metrics.PolyglotStacks}/{metrics.MaxPolyglotStacks}"));

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.blm.debug.bar_astral_soul"),
            Math.Clamp(metrics.AstralSoulStacks / (float)BlackMageJobFacts.AstralSoulCap, 0f, 1f),
            $"{metrics.AstralSoulStacks}/{BlackMageJobFacts.AstralSoulCap}"));

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.blm.debug.bar_umbral_hearts"),
            Math.Clamp(metrics.UmbralHearts / (float)BlackMageJobFacts.UmbralHeartCap, 0f, 1f),
            $"{metrics.UmbralHearts}/{BlackMageJobFacts.UmbralHeartCap}"));

        var elementText = metrics.AstralFireStacks > 0
            ? context.Resolve("ai.blm.debug.element_af", metrics.AstralFireStacks)
            : metrics.UmbralIceStacks > 0
                ? context.Resolve("ai.blm.debug.element_ui", metrics.UmbralIceStacks)
                : context.Resolve("ai.blm.debug.element_none");
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.blm.debug.element"),
            elementText,
            metrics.AstralFireStacks > 0));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.blm.debug.enochian"),
            context.Resolve("ai.blm.debug.sec_fmt", metrics.EnochianRemainingMs / 1000.0)));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.blm.debug.paradox"),
            context.Resolve(metrics.ParadoxActive ? "ai.blm.debug.state_on" : "ai.blm.debug.state_off"),
            metrics.ParadoxActive));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.blm.debug.procs"),
            context.Resolve(
                "ai.blm.debug.procs_fmt",
                metrics.ThunderheadActive ? 1 : 0,
                metrics.FirestarterActive ? 1 : 0),
            metrics.ThunderheadActive || metrics.FirestarterActive));

        string leyLinesText;
        bool leyLinesHighlight;
        if (metrics.LeyLinesRemainingMs > 0)
        {
            leyLinesText = context.Resolve("ai.blm.debug.active_sec", metrics.LeyLinesRemainingMs / 1000.0);
            leyLinesHighlight = true;
        }
        else if (metrics.LeyLinesCharges > 0)
        {
            leyLinesText = context.Resolve("ai.blm.debug.charges_ready", metrics.LeyLinesCharges);
            leyLinesHighlight = false;
        }
        else
        {
            leyLinesText = context.Resolve("ai.blm.debug.cd_sec", metrics.LeyLinesCooldownMs / 1000.0);
            leyLinesHighlight = false;
        }
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.blm.debug.ley_lines"), leyLinesText, leyLinesHighlight));

        AddTraceSwitch(context, snapshot, _monitor, "blm-trace-capture", "ai.blm.debug.switch_trace");
    }
}

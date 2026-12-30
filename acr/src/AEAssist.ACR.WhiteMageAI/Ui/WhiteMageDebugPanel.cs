using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.WhiteMage;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师调试面板的每帧只读指标快照。</summary>
internal readonly record struct WhiteMageDebugMetrics(
    byte Lily,
    byte BloodLily,
    long LilyTimerMs,
    uint PlayerMp,
    byte SacredSightStacks,
    long PresenceRemainingMs,
    long PresenceCooldownMs);

/// <summary>
/// 白魔法师独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示百合进度条、红花与神速咏唱/MP 状态、
/// 神圣视线层数及近期优先级决策轨迹。
/// </summary>
internal sealed class WhiteMageDebugPanel : PriorityDebugPanelBase
{
    private readonly AcrDebugMonitor<WhiteMageDebugMetrics> _monitor;

    /// <summary>创建白魔法师调试面板实例。</summary>
    public WhiteMageDebugPanel(AcrDebugMonitor<WhiteMageDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <summary>无状态采样当前帧的白魔法师调试指标。</summary>
    public static WhiteMageDebugMetrics Sample(ICombatFrame frame)
    {
        var gauge = frame.JobGauge?.WhiteMage;
        var self = frame.Player.ObjectId;
        var sightStacks = StatusQuery.TryGetActive(frame, self, SacredSightStatus, out var stacks, out _)
            ? (byte)Math.Clamp(stacks, 0, byte.MaxValue)
            : (byte)0;
        return new WhiteMageDebugMetrics(
            Lily: gauge?.Lily ?? 0,
            BloodLily: gauge?.BloodLily ?? 0,
            LilyTimerMs: Math.Max(0, gauge?.LilyRemainingMs ?? 0),
            PlayerMp: frame.Player.CurrentMp ?? 0,
            SacredSightStacks: sightStacks,
            PresenceRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, self, PresenceStatus) ?? 0),
            PresenceCooldownMs: Math.Max(0, FrameQuery.Action(frame, Presence.Key)?.CooldownRemainingMs ?? 0));
    }

    /// <inheritdoc />
    public override string PanelKey => "whm.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.whm.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.whm.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.whm.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.whm.debug.switches";

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var metrics = _monitor.Metrics;

        var lilyFraction = Math.Clamp(metrics.Lily / (float)LilyCap, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.whm.debug.bar_lily"),
            lilyFraction,
            $"{metrics.Lily}/{LilyCap} ({metrics.LilyTimerMs / 1000.0:F1}s)"));

        var bloodFraction = Math.Clamp(metrics.BloodLily / (float)LilyCap, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.whm.debug.bar_blood_lily"),
            bloodFraction,
            $"{metrics.BloodLily}/{LilyCap}"));

        AddActiveOrCooldownMetric(
            context,
            snapshot,
            "ai.whm.debug.presence",
            metrics.PresenceRemainingMs,
            metrics.PresenceCooldownMs,
            "ai.whm.debug.active_sec",
            "ai.whm.debug.ready",
            "ai.whm.debug.cd_sec");
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.whm.debug.sacred_sight"),
            context.Resolve("ai.whm.debug.stacks_fmt", metrics.SacredSightStacks)));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.whm.debug.mp"),
            $"{metrics.PlayerMp}/10000"));

        AddTraceSwitch(context, snapshot, _monitor, "whm-trace-capture", "ai.whm.debug.switch_trace");
    }
}

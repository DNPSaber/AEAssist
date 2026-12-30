using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;

namespace AEAssist.ACR.WarriorAI;

/// <summary>战士轻量调试遥测快照：记录兽魂、战场风暴、原初解放、战嚎与守护姿态状态。</summary>
internal readonly record struct WarriorDebugMetrics(
    byte Beast,
    long TempestRemainingMs,
    byte ReleaseStacks,
    long InnerReleaseCooldownMs,
    uint InfuriateCharges,
    bool HasDefiance);

/// <summary>
/// 战士独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示兽魂进度条、战场风暴、
/// 原初解放/战嚎/守护姿态及近期决策轨迹。
/// </summary>
internal sealed class WarriorDebugPanel : PriorityDebugPanelBase
{
    internal static readonly Func<ICombatFrame, WarriorDebugMetrics> Sampler = Sample;

    private readonly AcrDebugMonitor<WarriorDebugMetrics> _monitor;

    /// <summary>创建战士调试面板实例。</summary>
    public WarriorDebugPanel(AcrDebugMonitor<WarriorDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <inheritdoc />
    public override string PanelKey => "war.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.war.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.war.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.war.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.war.debug.switches";

    /// <summary>从当前战斗帧采样战士调试指标（零堆分配静态采样）。</summary>
    internal static WarriorDebugMetrics Sample(ICombatFrame frame)
    {
        var releaseStacks = StatusQuery.TryGetActive(frame, frame.Player.ObjectId, WarriorJobFacts.ReleaseStatus, out var stacks, out _)
            ? (byte)Math.Clamp(stacks, 0, byte.MaxValue)
            : (byte)0;
        return new(
            Beast: frame.JobGauge?.Warrior?.Beast ?? 0,
            TempestRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, WarriorJobFacts.TempestStatus) ?? 0),
            ReleaseStacks: releaseStacks,
            InnerReleaseCooldownMs: Math.Max(0, FrameQuery.Action(frame, WarriorActions.Burst.Key)?.CooldownRemainingMs ?? 0),
            InfuriateCharges: FrameQuery.Action(frame, WarriorActions.Infuriate.Key)?.CurrentCharges ?? 0,
            HasDefiance: FrameQuery.HasPlayerStatus(in frame, WarriorJobFacts.DefianceStatus));
    }

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var m = _monitor.Metrics;

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.war.debug.bar_beast"),
            Math.Clamp(m.Beast / (float)WarriorJobFacts.BeastCap, 0f, 1f),
            $"{m.Beast}/{WarriorJobFacts.BeastCap}"));

        var tempestText = m.TempestRemainingMs > 0
            ? context.Resolve("ai.war.debug.sec", m.TempestRemainingMs / 1000.0)
            : context.Resolve("ai.war.debug.inactive");
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.war.debug.tempest"), tempestText, m.TempestRemainingMs > 0));

        var releaseText = m.ReleaseStacks > 0
            ? context.Resolve("ai.war.debug.stacks", m.ReleaseStacks)
            : m.InnerReleaseCooldownMs <= 0
                ? context.Resolve("ai.war.debug.ready")
                : context.Resolve("ai.war.debug.cd_sec", m.InnerReleaseCooldownMs / 1000.0);
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.war.debug.release"), releaseText, m.ReleaseStacks > 0));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.war.debug.infuriate"),
            context.Resolve("ai.war.debug.charges_fmt", m.InfuriateCharges)));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.war.debug.defiance"),
            context.Resolve(m.HasDefiance ? "ai.war.debug.state_on" : "ai.war.debug.state_off"),
            m.HasDefiance));

        AddTraceSwitch(context, snapshot, _monitor, "war-trace-capture", "ai.war.debug.switch_trace");
    }
}

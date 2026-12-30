using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;

namespace AEAssist.ACR.PaladinAI;

/// <summary>骑士轻量调试遥测快照：记录忠义、战逃反应、安魂祈祷、神圣魔法效果提高、赎罪剑段数与钢铁信念。</summary>
internal readonly record struct PaladinDebugMetrics(
    byte Oath,
    long FightOrFlightRemainingMs,
    long FightOrFlightCooldownMs,
    byte RequiescatStacks,
    long RequiescatCooldownMs,
    long DivineMightRemainingMs,
    byte AtonementStep,
    bool HasIronWill);

/// <summary>
/// 骑士独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示忠义进度条、战逃反应、
/// 安魂祈祷/绝对统治、神圣魔法效果提高/赎罪剑段数/钢铁信念及近期决策轨迹。
/// </summary>
internal sealed class PaladinDebugPanel : PriorityDebugPanelBase
{
    internal static readonly Func<ICombatFrame, PaladinDebugMetrics> Sampler = Sample;

    private readonly AcrDebugMonitor<PaladinDebugMetrics> _monitor;

    /// <summary>创建骑士调试面板实例。</summary>
    public PaladinDebugPanel(AcrDebugMonitor<PaladinDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <inheritdoc />
    public override string PanelKey => "pld.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.pld.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.pld.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.pld.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.pld.debug.switches";

    /// <summary>从当前战斗帧采样骑士调试指标（零堆分配静态采样）。</summary>
    internal static PaladinDebugMetrics Sample(ICombatFrame frame)
    {
        var reqStacks = StatusQuery.TryGetActive(frame, frame.Player.ObjectId, PaladinJobFacts.RequiescatStatus, out var stacks, out _)
            ? (byte)Math.Clamp(stacks, 0, byte.MaxValue)
            : (byte)0;
        var atonementStep = FrameQuery.HasPlayerStatus(in frame, PaladinJobFacts.SepulchreReadyStatus)
            ? (byte)3
            : FrameQuery.HasPlayerStatus(in frame, PaladinJobFacts.SupplicationReadyStatus)
                ? (byte)2
                : FrameQuery.HasPlayerStatus(in frame, PaladinJobFacts.AtonementReadyStatus)
                    ? (byte)1
                    : (byte)0;

        return new(
            Oath: frame.JobGauge?.Paladin?.Oath ?? 0,
            FightOrFlightRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, PaladinJobFacts.FightOrFlightStatus) ?? 0),
            FightOrFlightCooldownMs: Math.Max(0, FrameQuery.Action(frame, PaladinActions.FightOrFlight.Key)?.CooldownRemainingMs ?? 0),
            RequiescatStacks: reqStacks,
            RequiescatCooldownMs: Math.Max(0, FrameQuery.Action(frame, PaladinActions.Requiescat.Key)?.CooldownRemainingMs ?? 0),
            DivineMightRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, PaladinJobFacts.DivineMightStatus) ?? 0),
            AtonementStep: atonementStep,
            HasIronWill: FrameQuery.HasPlayerStatus(in frame, PaladinJobFacts.IronWillStatus));
    }

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var m = _monitor.Metrics;

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.pld.debug.bar_oath"),
            Math.Clamp(m.Oath / (float)PaladinJobFacts.OathCap, 0f, 1f),
            $"{m.Oath}/{PaladinJobFacts.OathCap}"));

        AddActiveOrCooldownMetric(
            context,
            snapshot,
            "ai.pld.debug.fof",
            m.FightOrFlightRemainingMs,
            m.FightOrFlightCooldownMs,
            "ai.pld.debug.sec",
            "ai.pld.debug.ready",
            "ai.pld.debug.cd_sec");

        var reqText = m.RequiescatStacks > 0
            ? context.Resolve("ai.pld.debug.stacks", m.RequiescatStacks)
            : m.RequiescatCooldownMs <= 0
                ? context.Resolve("ai.pld.debug.ready")
                : context.Resolve("ai.pld.debug.cd_sec", m.RequiescatCooldownMs / 1000.0);
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.pld.debug.requiescat"), reqText, m.RequiescatStacks > 0));

        var dmText = m.DivineMightRemainingMs > 0
            ? context.Resolve("ai.pld.debug.sec", m.DivineMightRemainingMs / 1000.0)
            : context.Resolve("ai.pld.debug.inactive");
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.pld.debug.divine_might"), dmText, m.DivineMightRemainingMs > 0));

        var atonementText = m.AtonementStep switch
        {
            3 => context.Resolve("ai.pld.debug.atonement_sepulchre"),
            2 => context.Resolve("ai.pld.debug.atonement_supplication"),
            1 => context.Resolve("ai.pld.debug.atonement_atonement"),
            _ => context.Resolve("ai.pld.debug.inactive")
        };
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.pld.debug.atonement"), atonementText, m.AtonementStep > 0));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.pld.debug.iron_will"),
            context.Resolve(m.HasIronWill ? "ai.pld.debug.state_on" : "ai.pld.debug.state_off"),
            m.HasIronWill));

        AddTraceSwitch(context, snapshot, _monitor, "pld-trace-capture", "ai.pld.debug.switch_trace");
    }
}

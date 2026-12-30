using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>暗黑骑士轻量调试遥测快照：记录暗血、暗技、暗黑、掠影、血乱、暗影使者与深恶痛绝。</summary>
internal readonly record struct DarkKnightDebugMetrics(
    byte Blood,
    bool HasDarkArts,
    long DarksideRemainingMs,
    long ShadowRemainingMs,
    DarkKnightDeliriumStep DeliriumStep,
    byte DeliriumStacks,
    long DeliriumCooldownMs,
    long LivingShadowCooldownMs,
    uint ShadowbringerCharges,
    bool HasGrit);

/// <summary>
/// 暗黑骑士独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示暗血进度条、暗黑与掠影时长、
/// 血乱/暗技/暗影使者/深恶痛绝及近期决策轨迹。
/// </summary>
internal sealed class DarkKnightDebugPanel : PriorityDebugPanelBase
{
    internal static readonly Func<ICombatFrame, DarkKnightDebugMetrics> Sampler = Sample;

    private readonly AcrDebugMonitor<DarkKnightDebugMetrics> _monitor;

    /// <summary>创建暗黑骑士调试面板实例。</summary>
    public DarkKnightDebugPanel(AcrDebugMonitor<DarkKnightDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <inheritdoc />
    public override string PanelKey => "drk.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.drk.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.drk.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.drk.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.drk.debug.switches";

    /// <summary>从当前战斗帧采样暗黑骑士调试指标（零堆分配静态采样）。</summary>
    internal static DarkKnightDebugMetrics Sample(ICombatFrame frame)
    {
        var gauge = frame.JobGauge?.DarkKnight;
        var playerId = frame.Player.ObjectId;
        var deliriumStacks = StatusQuery.TryGetActive(frame, playerId, DarkKnightJobFacts.Delirium3836Status, out var stacks, out _)
            || StatusQuery.TryGetActive(frame, playerId, DarkKnightJobFacts.Delirium1972Status, out stacks, out _)
            ? (byte)Math.Clamp(stacks, 0, byte.MaxValue)
            : (byte)0;

        return new(
            Blood: gauge?.Blood ?? 0,
            HasDarkArts: gauge?.HasDarkArts ?? false,
            DarksideRemainingMs: Math.Max(0L, gauge?.DarksideRemainingMs ?? 0L),
            ShadowRemainingMs: Math.Max(0L, gauge?.ShadowRemainingMs ?? 0L),
            DeliriumStep: gauge?.DeliriumStep ?? DarkKnightDeliriumStep.ScarletDelirium,
            DeliriumStacks: deliriumStacks,
            DeliriumCooldownMs: Math.Max(0L, FrameQuery.Action(frame, DarkKnightActions.BloodWeapon.Key)?.CooldownRemainingMs ?? 0L),
            LivingShadowCooldownMs: Math.Max(0L, FrameQuery.Action(frame, DarkKnightActions.LivingShadow.Key)?.CooldownRemainingMs ?? 0L),
            ShadowbringerCharges: FrameQuery.Action(frame, DarkKnightActions.Shadowbringer.Key)?.CurrentCharges ?? 0u,
            HasGrit: FrameQuery.HasPlayerStatus(in frame, DarkKnightJobFacts.GritStatus));
    }

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var m = _monitor.Metrics;

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.drk.debug.bar_blood"),
            Math.Clamp(m.Blood / (float)DarkKnightJobFacts.BloodCap, 0f, 1f),
            $"{m.Blood}/{DarkKnightJobFacts.BloodCap}"));

        var darksideText = m.DarksideRemainingMs > 0
            ? context.Resolve("ai.drk.debug.sec", m.DarksideRemainingMs / 1000.0)
            : context.Resolve("ai.drk.debug.inactive");
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.drk.debug.darkside"), darksideText, m.DarksideRemainingMs > 0));

        AddActiveOrCooldownMetric(
            context,
            snapshot,
            "ai.drk.debug.living_shadow",
            m.ShadowRemainingMs,
            m.LivingShadowCooldownMs,
            "ai.drk.debug.sec",
            "ai.drk.debug.ready",
            "ai.drk.debug.cd_sec");

        var deliriumText = m.DeliriumStacks > 0
            ? context.Resolve("ai.drk.debug.stacks_step", m.DeliriumStacks, (byte)m.DeliriumStep)
            : m.DeliriumCooldownMs <= 0
                ? context.Resolve("ai.drk.debug.ready")
                : context.Resolve("ai.drk.debug.cd_sec", m.DeliriumCooldownMs / 1000.0);
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.drk.debug.delirium"), deliriumText, m.DeliriumStacks > 0));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.drk.debug.dark_arts"),
            context.Resolve(m.HasDarkArts ? "ai.drk.debug.state_on" : "ai.drk.debug.state_off"),
            m.HasDarkArts));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.drk.debug.shadowbringer"),
            context.Resolve("ai.drk.debug.charges_fmt", m.ShadowbringerCharges)));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.drk.debug.grit"),
            context.Resolve(m.HasGrit ? "ai.drk.debug.state_on" : "ai.drk.debug.state_off"),
            m.HasGrit));

        AddTraceSwitch(context, snapshot, _monitor, "drk-trace-capture", "ai.drk.debug.switch_trace");
    }
}

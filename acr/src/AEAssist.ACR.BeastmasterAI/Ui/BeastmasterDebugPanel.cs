using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师调试面板冷路径指标快照。</summary>
internal readonly record struct BeastmasterDebugMetrics(
    byte TpGauge,
    byte PetTpGauge,
    byte ActiveBattlehorn,
    BeastmasterAffinity CurrentAffinity,
    byte ChainCount,
    byte NaturalInstinct,
    byte MasteredInstinct,
    bool HasKinship);

/// <summary>
/// 驯兽师独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示 TP/魔兽 TP 进度条、
/// 活跃兽笛、兽心属性、协作连击与本能之心层数及近期决策轨迹。
/// </summary>
internal sealed class BeastmasterDebugPanel : PriorityDebugPanelBase
{
    private readonly AcrDebugMonitor<BeastmasterDebugMetrics> _monitor;

    /// <summary>静态无分配调试采样委托。</summary>
    internal static readonly Func<ICombatFrame, BeastmasterDebugMetrics> SampleMetrics = static frame =>
    {
        var gauge = frame.JobGauge?.Beastmaster;
        var hasKinship = FrameQuery.HasPlayerStatus(in frame, BeastmasterJobFacts.KinshipStatus);
        return new(
            gauge?.TpGauge ?? 0,
            gauge?.PetTpGauge ?? 0,
            gauge?.ActiveBattlehorn ?? 0,
            gauge?.CurrentAffinity ?? BeastmasterAffinity.None,
            gauge?.ChainCount ?? 0,
            gauge?.NaturalInstinct ?? 0,
            gauge?.MasteredInstinct ?? 0,
            hasKinship);
    };

    /// <summary>创建驯兽师调试面板实例。</summary>
    public BeastmasterDebugPanel(AcrDebugMonitor<BeastmasterDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <inheritdoc />
    public override string PanelKey => "bst.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.bst.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.bst.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.bst.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.bst.debug.switches";

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var metrics = _monitor.Metrics;
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.bst.debug.bar_tp"),
            Math.Clamp(metrics.TpGauge / (float)BeastmasterJobFacts.TpCap, 0f, 1f),
            $"{metrics.TpGauge}/{BeastmasterJobFacts.TpCap}"));

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.bst.debug.bar_pet_tp"),
            Math.Clamp(metrics.PetTpGauge / (float)BeastmasterJobFacts.PetTpCap, 0f, 1f),
            $"{metrics.PetTpGauge}/{BeastmasterJobFacts.PetTpCap}"));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.bst.debug.battlehorn"),
            metrics.ActiveBattlehorn > 0
                ? context.Resolve("ai.bst.debug.horn_fmt", metrics.ActiveBattlehorn)
                : context.Resolve("ai.bst.debug.inactive"),
            metrics.ActiveBattlehorn > 0));

        var affinityKey = metrics.CurrentAffinity switch
        {
            BeastmasterAffinity.Volant => "ai.bst.debug.affinity_volant",
            BeastmasterAffinity.Rampant => "ai.bst.debug.affinity_rampant",
            BeastmasterAffinity.Durant => "ai.bst.debug.affinity_durant",
            BeastmasterAffinity.Eldritch => "ai.bst.debug.affinity_eldritch",
            BeastmasterAffinity.Sunstrider => "ai.bst.debug.affinity_sunstrider",
            BeastmasterAffinity.Moonstalker => "ai.bst.debug.affinity_moonstalker",
            _ => "ai.bst.debug.inactive"
        };
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.bst.debug.affinity"),
            context.Resolve(affinityKey),
            metrics.CurrentAffinity != BeastmasterAffinity.None));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.bst.debug.chain"),
            context.Resolve("ai.bst.debug.chain_fmt", metrics.ChainCount, metrics.NaturalInstinct, metrics.MasteredInstinct)));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.bst.debug.kinship"),
            context.Resolve(metrics.HasKinship ? "ai.bst.debug.state_on" : "ai.bst.debug.state_off"),
            metrics.HasKinship));

        AddTraceSwitch(context, snapshot, _monitor, "bst-trace-capture", "ai.bst.debug.switch_trace");
    }
}

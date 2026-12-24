using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者调试面板的每帧只读指标快照。</summary>
internal readonly record struct ScholarDebugMetrics(
    byte Aetherflow,
    byte FairyGauge,
    long SeraphRemainingMs,
    uint PlayerMp,
    long AetherflowCooldownMs,
    long ChainCooldownMs,
    long ChainRemainingMs,
    bool ImpactImminent,
    bool SeraphismActive,
    int ReserveStacks = 0,
    ScholarAetherflowReserveReason ReserveReason = ScholarAetherflowReserveReason.Disabled,
    ScholarAetherflowReserveMode ReserveMode = ScholarAetherflowReserveMode.Auto,
    int ReserveBlockedEpisodes = 0,
    int EnergyDrainDecisions = 0,
    int AetherflowHealDecisions = 0);

/// <summary>
/// 学者独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示以太超流/异想以太/炽天召唤进度条、
/// 连环计/埋伏之毒/炽天附体/MP 状态与近期优先级决策轨迹。
/// </summary>
internal sealed class ScholarDebugPanel : PriorityDebugPanelBase
{
    private readonly AcrDebugMonitor<ScholarDebugMetrics> _monitor;

    /// <summary>创建学者调试面板实例。</summary>
    public ScholarDebugPanel(AcrDebugMonitor<ScholarDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <summary>无状态采样当前帧的学者调试指标。</summary>
    public static ScholarDebugMetrics Sample(ICombatFrame frame)
    {
        var gauge = frame.JobGauge?.Scholar;
        var self = frame.Player.ObjectId;
        var chainOnTarget = frame.CurrentTarget.ObjectId is { } tid
            ? FrameQuery.OwnedStatusRemaining(frame, tid, ChainStratagemStatus)
            : null;
        return new ScholarDebugMetrics(
            Aetherflow: gauge?.Aetherflow ?? 0,
            FairyGauge: gauge?.FairyGauge ?? 0,
            SeraphRemainingMs: Math.Max(0, gauge?.SeraphRemainingMs ?? 0),
            PlayerMp: frame.Player.CurrentMp ?? 0,
            AetherflowCooldownMs: Math.Max(0, FrameQuery.Action(frame, Aetherflow.Key)?.CooldownRemainingMs ?? 0),
            ChainCooldownMs: Math.Max(0, FrameQuery.Action(frame, ChainStratagem.Key)?.CooldownRemainingMs ?? 0),
            ChainRemainingMs: Math.Max(0,
                chainOnTarget
                ?? FrameQuery.OwnedStatusRemaining(frame, self, ChainStratagemAuraStatus)
                ?? 0),
            ImpactImminent: ScholarPolicy.HasStatus(frame, self, ImpactImminentStatus),
            SeraphismActive: ScholarPolicy.HasStatus(frame, self, SeraphismStatus));
    }

    /// <inheritdoc />
    public override string PanelKey => "sch.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.sch.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.sch.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.sch.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.sch.debug.switches";

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var metrics = _monitor.Metrics;

        var aetherFraction = Math.Clamp(metrics.Aetherflow / (float)AetherflowCap, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.sch.debug.bar_aetherflow"),
            aetherFraction,
            $"{metrics.Aetherflow}/{AetherflowCap}"));

        var fairyFraction = Math.Clamp(metrics.FairyGauge / (float)FairyGaugeCap, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.sch.debug.bar_fairy"),
            fairyFraction,
            $"{metrics.FairyGauge}/{FairyGaugeCap}"));

        var seraphFraction = Math.Clamp(metrics.SeraphRemainingMs / (float)SeraphMaxDurationMs, 0f, 1f);
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.sch.debug.bar_seraph"),
            seraphFraction,
            $"{metrics.SeraphRemainingMs / 1000.0:F1}s/{SeraphMaxDurationMs / 1000.0:F0}s"));

        var aetherText = metrics.AetherflowCooldownMs <= 0
            ? context.Resolve("ai.sch.debug.ready")
            : context.Resolve("ai.sch.debug.cd_sec", metrics.AetherflowCooldownMs / 1000.0);
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.aetherflow_cd"),
            aetherText,
            metrics.AetherflowCooldownMs <= 0));
        var reserveText = context.Resolve(
            "ai.sch.debug.reserve_format",
            metrics.ReserveStacks,
            context.Resolve(ReserveReasonKey(metrics.ReserveReason)),
            context.Resolve(ReserveModeKey(metrics.ReserveMode)));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.aetherflow_reserve"),
            reserveText,
            metrics.ReserveStacks > 0));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.reserve_blocked"),
            metrics.ReserveBlockedEpisodes.ToString()));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.ed_count"),
            $"{metrics.EnergyDrainDecisions}/{metrics.AetherflowHealDecisions}"));

        AddActiveOrCooldownMetric(
            context,
            snapshot,
            "ai.sch.debug.chain",
            metrics.ChainRemainingMs,
            metrics.ChainCooldownMs,
            "ai.sch.debug.active_sec",
            "ai.sch.debug.ready",
            "ai.sch.debug.cd_sec");
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.impact_imminent"),
            context.Resolve(metrics.ImpactImminent ? "ai.sch.debug.ready" : "ai.sch.debug.inactive"),
            metrics.ImpactImminent));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.seraphism"),
            context.Resolve(metrics.SeraphismActive ? "ai.sch.debug.ready" : "ai.sch.debug.inactive"),
            metrics.SeraphismActive));
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.sch.debug.mp"),
            $"{metrics.PlayerMp}/10000"));

        AddTraceSwitch(context, snapshot, _monitor, "sch-trace-capture", "ai.sch.debug.switch_trace");
    }

    private static string ReserveReasonKey(ScholarAetherflowReserveReason reason) => reason switch
    {
        ScholarAetherflowReserveReason.Disabled => "ai.sch.debug.reserve.disabled",
        ScholarAetherflowReserveReason.QuickDrain => "ai.sch.debug.reserve.quick_drain", // 无需等刷新
        ScholarAetherflowReserveReason.RaiseRecovery => "ai.sch.debug.reserve.raise_recovery", // 复活后恢复
        ScholarAetherflowReserveReason.FightEnding => "ai.sch.debug.reserve.ending",
        ScholarAetherflowReserveReason.RefreshSoon => "ai.sch.debug.reserve.refresh",
        ScholarAetherflowReserveReason.IncomingPartyDamage => "ai.sch.debug.reserve.raidwide",
        ScholarAetherflowReserveReason.IncomingTankBuster => "ai.sch.debug.reserve.buster",
        ScholarAetherflowReserveReason.GroupHurt => "ai.sch.debug.reserve.group",
        ScholarAetherflowReserveReason.TankLow => "ai.sch.debug.reserve.tank",
        ScholarAetherflowReserveReason.SingleLow => "ai.sch.debug.reserve.single",
        ScholarAetherflowReserveReason.FairyMissing => "ai.sch.debug.reserve.fairy",
        ScholarAetherflowReserveReason.LowMana => "ai.sch.debug.reserve.mana",
        ScholarAetherflowReserveReason.Emergency => "ai.sch.debug.reserve.emergency",
        _ => "ai.sch.debug.reserve.healthy",
    };

    private static string ReserveModeKey(ScholarAetherflowReserveMode mode) => mode switch
    {
        ScholarAetherflowReserveMode.Off => "ai.sch.debug.reserve_mode_off",
        ScholarAetherflowReserveMode.QuickDrain => "ai.sch.short.quick_energy_drain", // 快速清豆
        ScholarAetherflowReserveMode.One => "ai.sch.debug.reserve_mode_one",
        _ => "ai.sch.debug.reserve_mode_auto",
    };
}

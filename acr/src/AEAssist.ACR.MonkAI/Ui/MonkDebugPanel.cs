using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>武僧调试面板展示用的纯值遥测指标快照。</summary>
internal readonly record struct MonkDebugMetrics(
    byte Chakra,
    byte BeastChakraCountNow,
    bool LunarNadiOpen,
    bool SolarNadiOpen,
    int OpoOpoFury,
    int RaptorFury,
    int CoeurlFury,
    byte ActiveFormKind,
    byte PerfectBalanceStacksNow,
    long RiddleOfFireRemainingMs,
    long RiddleOfFireCooldownMs,
    long BrotherhoodRemainingMs,
    long BrotherhoodCooldownMs,
    long RiddleOfWindRemainingMs,
    long RiddleOfWindCooldownMs,
    uint PerfectBalanceCharges);

/// <summary>
/// 武僧独立调试面板：继承 <see cref="PriorityDebugPanelBase"/>，展示斗气与兽形查克拉进度条、
/// 命轮、三系功力、当前身形、红莲/金兰/疾风/震脚冷却及近期决策轨迹。
/// </summary>
internal sealed class MonkDebugPanel : PriorityDebugPanelBase
{
    private readonly AcrDebugMonitor<MonkDebugMetrics> _monitor;

    /// <summary>复用静态委托采样单帧武僧调试指标（零堆分配）。</summary>
    public static readonly Func<ICombatFrame, MonkDebugMetrics> Sample = SampleMetrics;

    /// <summary>创建武僧调试面板实例。</summary>
    public MonkDebugPanel(AcrDebugMonitor<MonkDebugMetrics> monitor)
        : base(traceCapacity: 24)
    {
        _monitor = monitor;
    }

    /// <inheritdoc />
    public override string PanelKey => "mnk.debug";

    /// <inheritdoc />
    public override string TitleKey => "ai.mnk.debug.title";

    /// <inheritdoc />
    protected override string MetricsHeaderKey => "ai.mnk.debug.metrics";

    /// <inheritdoc />
    protected override string TraceHeaderKey => "ai.mnk.debug.trace";

    /// <inheritdoc />
    protected override string SwitchesHeaderKey => "ai.mnk.debug.switches";

    private static MonkDebugMetrics SampleMetrics(ICombatFrame frame)
    {
        var gauge = frame.JobGauge?.Monk;
        byte beastCount = 0;
        if (gauge is { } g)
        {
            if (g.BeastChakra1 != MonkBeastChakra.None) beastCount++;
            if (g.BeastChakra2 != MonkBeastChakra.None) beastCount++;
            if (g.BeastChakra3 != MonkBeastChakra.None) beastCount++;
        }

        var blitzResolved = FrameQuery.Action(frame, MasterfulBlitz.Key)?.ResolvedId ?? 0;
        var bothNadi = blitzResolved is PhantomRushId or TornadoKickId;
        var nadi = gauge?.Nadi ?? MonkNadi.None;
        var pbStacks = StatusQuery.TryGetActive(frame, frame.Player.ObjectId, PerfectBalanceStatus, out var pbStacksInt, out _)
            ? (byte)Math.Clamp(pbStacksInt, 0, byte.MaxValue)
            : (byte)0;
        var activeForm = pbStacks > 0 ? (byte)5
            : MonkPolicy.HasStatus(frame, FormlessFistStatus) ? (byte)4
            : MonkPolicy.HasStatus(frame, CoeurlFormStatus) ? (byte)3
            : MonkPolicy.HasStatus(frame, RaptorFormStatus) ? (byte)2
            : MonkPolicy.HasStatus(frame, OpoOpoFormStatus) ? (byte)1
            : (byte)0;

        return new MonkDebugMetrics(
            Chakra: gauge?.Chakra ?? 0,
            BeastChakraCountNow: beastCount,
            LunarNadiOpen: bothNadi || (nadi & MonkNadi.Lunar) != 0,
            SolarNadiOpen: bothNadi || (nadi & MonkNadi.Solar) != 0,
            OpoOpoFury: gauge?.OpoOpoFury ?? 0,
            RaptorFury: gauge?.RaptorFury ?? 0,
            CoeurlFury: gauge?.CoeurlFury ?? 0,
            ActiveFormKind: activeForm,
            PerfectBalanceStacksNow: pbStacks,
            RiddleOfFireRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, RiddleOfFireStatus) ?? 0),
            RiddleOfFireCooldownMs: Math.Max(0, FrameQuery.Action(frame, RiddleOfFire.Key)?.CooldownRemainingMs ?? 0),
            BrotherhoodRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BrotherhoodStatus) ?? 0),
            BrotherhoodCooldownMs: Math.Max(0, FrameQuery.Action(frame, Brotherhood.Key)?.CooldownRemainingMs ?? 0),
            RiddleOfWindRemainingMs: Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, RiddleOfWindStatus) ?? 0),
            RiddleOfWindCooldownMs: Math.Max(0, FrameQuery.Action(frame, RiddleOfWind.Key)?.CooldownRemainingMs ?? 0),
            PerfectBalanceCharges: FrameQuery.Action(frame, PerfectBalance.Key)?.CurrentCharges ?? 0);
    }

    /// <inheritdoc />
    protected override void PopulateSnapshot(IAcrPanelContext context, PriorityDebugSnapshot snapshot)
    {
        var m = _monitor.Metrics;
        var chakraCap = m.BrotherhoodRemainingMs > 0 || m.Chakra > ChakraCap ? BrotherhoodChakraCap : ChakraCap;
        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.mnk.debug.bar_chakra"),
            Math.Clamp(m.Chakra / (float)chakraCap, 0f, 1f),
            $"{m.Chakra}/{chakraCap}"));

        snapshot.Bars.Add(new ProgressEntry(
            context.Resolve("ai.mnk.debug.bar_beast"),
            Math.Clamp(m.BeastChakraCountNow / (float)BeastChakraCount, 0f, 1f),
            $"{m.BeastChakraCountNow}/{BeastChakraCount}"));

        var nadiKey = (m.LunarNadiOpen, m.SolarNadiOpen) switch
        {
            (true, true) => "ai.mnk.debug.nadi_both",
            (true, false) => "ai.mnk.debug.nadi_lunar",
            (false, true) => "ai.mnk.debug.nadi_solar",
            _ => "ai.mnk.debug.nadi_none"
        };
        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.mnk.debug.nadi"),
            context.Resolve(nadiKey),
            m.LunarNadiOpen || m.SolarNadiOpen));

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.mnk.debug.fury"),
            context.Resolve("ai.mnk.debug.fury_fmt", m.OpoOpoFury, m.RaptorFury, m.CoeurlFury)));

        var formText = m.ActiveFormKind switch
        {
            5 => context.Resolve("ai.mnk.debug.form_pb", m.PerfectBalanceStacksNow),
            4 => context.Resolve("ai.mnk.debug.form_formless"),
            3 => context.Resolve("ai.mnk.debug.form_coeurl"),
            2 => context.Resolve("ai.mnk.debug.form_raptor"),
            1 => context.Resolve("ai.mnk.debug.form_opo"),
            _ => context.Resolve("ai.mnk.debug.form_none")
        };
        snapshot.Metrics.Add(new MetricEntry(context.Resolve("ai.mnk.debug.form"), formText, m.ActiveFormKind > 0));

        AddActiveOrCooldownMetric(context, snapshot, "ai.mnk.debug.rof", m.RiddleOfFireRemainingMs, m.RiddleOfFireCooldownMs,
            "ai.mnk.debug.active_sec", "ai.mnk.debug.ready", "ai.mnk.debug.cd_sec");
        AddActiveOrCooldownMetric(context, snapshot, "ai.mnk.debug.brotherhood", m.BrotherhoodRemainingMs, m.BrotherhoodCooldownMs,
            "ai.mnk.debug.active_sec", "ai.mnk.debug.ready", "ai.mnk.debug.cd_sec");
        AddActiveOrCooldownMetric(context, snapshot, "ai.mnk.debug.row", m.RiddleOfWindRemainingMs, m.RiddleOfWindCooldownMs,
            "ai.mnk.debug.active_sec", "ai.mnk.debug.ready", "ai.mnk.debug.cd_sec");

        snapshot.Metrics.Add(new MetricEntry(
            context.Resolve("ai.mnk.debug.pb"),
            context.Resolve("ai.mnk.debug.charges_fmt", m.PerfectBalanceCharges),
            m.PerfectBalanceCharges > 0));

        AddTraceSwitch(context, snapshot, _monitor, "mnk-trace-capture", "ai.mnk.debug.switch_trace");
    }
}

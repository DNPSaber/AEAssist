using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>先裁决治疗与驱散，再把空余 GCD 和插槽交给输出策略，并零分配维护时间轴视图。</summary>
internal sealed class WhiteMagePolicy
{
    private readonly ICombatTimeline? _timelineSource;
    private readonly AcrTimelineView _timeline = new();
    private readonly HealerPartySnapshot _party = new(HealRange);
    private readonly WhiteMageTracker _tracker = new();

    public WhiteMageHealing Healing { get; } = new();

    public WhiteMagePolicy(ICombatTimeline? timelineSource = null)
    {
        _timelineSource = timelineSource;
        _timeline.Refresh(_timelineSource);
    }

    public void Reset()
    {
        _tracker.Reset();
        Healing.Reset();
        _party.Invalidate();
        _timeline.Reset();
        _timeline.Refresh(_timelineSource);
    }

    public void ObserveFrame(ICombatFrame frame)
    {
        _timeline.Refresh(_timelineSource);
        if (!_tracker.Observe(frame, _timeline))
            return;

        if (frame.Encounter.InCombat == true)
            Healing.StackPlenary.Observe(frame);
        else
            Healing.Reset();
    }

    private readonly ref struct AdviceEvalState(WhiteMagePolicy policy, ICallbackContext context)
    {
        public readonly WhiteMagePolicy Policy = policy;
        public readonly ICallbackContext Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, observe: false, candidate, out ruleId);

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext context, out string? ruleId)
    {
        ObserveFrame(frame);
        var state = new AdviceEvalState(this, context);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in state,
                GcdAdviceEvaluator,
                out var suggested,
                out ruleId))
        {
            return suggested;
        }

        return EvaluateGcdCore(frame, context, observe: false, aimedAt: null, out ruleId);
    }

    internal ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext context,
        bool observe,
        EntitySnapshot? aimedAt,
        out string? ruleId)
    {
        if (observe)
            ObserveFrame(frame);
        if (!TryLevel(frame, out var level))
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }

        _party.Refresh(frame);
        var heal = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.Heal, true);
        var delayCaress = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.DelayCaress, false);
        var esuna = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.Esuna, true);
        var spendLily = FrameQuery.CannotHardcast(frame)
            ? SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.MovingLily, true)
            : SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.BuildBloodLily, true);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.DungeonSaveBurst, true);
        var potion = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.Potion, false);
        var countdownPull = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.CountdownPull, true);
        var lilies = frame.JobGauge?.WhiteMage;
        var tracker = _tracker.CaptureSnapshot();
        // 输出开关关闭时仅提前一轮防溢出，不为填补空转额外消耗蓝花。
        var allowLilyForDamage = !(heal && Healing.StackPlenary.Active)
            && (spendLily || WhiteMageDamage.NeedsLilyCapProtection(lilies, frame.ExecutionWindow.GcdRemainingMs ?? 0));

        var ctx = new WhiteMageContext(
            Healing,
            frame,
            level,
            _party,
            lilies,
            _timeline,
            tracker,
            heal,
            delayCaress,
            esuna,
            allowLilyForDamage,
            dungeonSaveBurst,
            potion,
            aimedAt,
            countdownPull);

        return WhiteMageGcdRules.Evaluate(in ctx, out ruleId);
    }

    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext context, out string? ruleId)
    {
        ObserveFrame(frame);
        if (!TryLevel(frame, out var level))
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }

        _party.Refresh(frame);
        var tracker = _tracker.CaptureSnapshot();
        var heal = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.Heal, true);
        var delayCaress = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.DelayCaress, false);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.DungeonSaveBurst, true);
        var potion = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.Potion, false);

        var ctx = new WhiteMageContext(
            Healing,
            frame,
            level,
            _party,
            frame.JobGauge?.WhiteMage,
            _timeline,
            tracker,
            heal,
            delayCaress,
            esuna: false,
            allowLilyForDamage: false,
            dungeonSaveBurst,
            potion);

        return WhiteMageOgcdRules.Evaluate(in ctx, out ruleId);
    }

    internal static bool HasStatus(ICombatFrame frame, ulong target, uint id, long afterMs = 0) =>
        FrameQuery.Status(frame, target, id) is { } status && (status.RemainingMs is null || status.RemainingMs > afterMs);

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry entry) =>
        ActionReadyQuery.IsReady(frame, entry);

    internal static bool CanCast(ICombatFrame frame, ActionCatalogEntry entry) =>
        Ready(frame, entry) && (!FrameQuery.CannotHardcast(frame)
            || FrameQuery.Action(frame, entry.Key) is { CastTimeMs: 0 }
            || HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus));

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.WhiteMage, 1, 100, out level);
}

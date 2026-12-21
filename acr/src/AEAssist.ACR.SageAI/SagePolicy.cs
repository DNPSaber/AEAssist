using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Sage;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者主调度策略：先裁决治疗与驱散，再把余下 GCD 与插槽交给输出策略，并零分配同步时间轴视图。</summary>
internal sealed class SagePolicy
{
    private readonly ICombatTimeline? _timelineSource;
    private readonly AcrTimelineView _timeline = new();
    private readonly HealerPartySnapshot _party = new(HealRange);
    private readonly SageTracker _tracker = new();

    public SagePolicy(ICombatTimeline? timelineSource = null)
    {
        _timelineSource = timelineSource;
        _timeline.Refresh(_timelineSource);
    }

    public void Reset()
    {
        _party.Invalidate();
        _timeline.Reset();
        _timeline.Refresh(_timelineSource);
        _tracker.Reset();
    }

    public void ObserveFrame(ICombatFrame frame)
    {
        _timeline.Refresh(_timelineSource);
        _tracker.Observe(frame, _timeline);
    }

    private readonly ref struct AdviceEvalState(SagePolicy policy, ICallbackContext context)
    {
        public readonly SagePolicy Policy = policy;
        public readonly ICallbackContext Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, observe: false, candidate, out ruleId);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateOgcdCore(frame, state.Context, observe: false, candidate, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => SageTargeting.CanAim(frame, in candidate, key);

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
                out ruleId,
                AdviceCanAim))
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
        var heal = SettingQuery.ReadBoolOrDefault(context, SageSettings.Heal, true);
        var autoKardia = SettingQuery.ReadBoolOrDefault(context, SageSettings.AutoKardia, true);
        var esuna = SettingQuery.ReadBoolOrDefault(context, SageSettings.Esuna, true);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, SageSettings.DungeonSaveBurst, true);
        var potion = SettingQuery.ReadBoolOrDefault(context, SageSettings.Potion, false);
        var countdownPull = SettingQuery.ReadBoolOrDefault(context, SageSettings.CountdownPull, true);
        var gauge = frame.JobGauge?.Sage;

        var ctx = new SageContext(
            frame,
            level,
            _party,
            gauge,
            _timeline,
            _tracker.Snapshot,
            heal,
            autoKardia,
            esuna,
            dungeonSaveBurst,
            potion,
            aimedAt,
            countdownPull);

        return SageGcdRules.Evaluate(in ctx, out ruleId);
    }

    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext context, out string? ruleId)
    {
        ObserveFrame(frame);
        var state = new AdviceEvalState(this, context);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                AttackRange,
                in state,
                OgcdAdviceEvaluator,
                out var suggested,
                out ruleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateOgcdCore(frame, context, observe: false, aimedAt: null, out ruleId);
    }

    internal ResolverResult EvaluateOgcdCore(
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
        var heal = SettingQuery.ReadBoolOrDefault(context, SageSettings.Heal, true);
        var autoKardia = SettingQuery.ReadBoolOrDefault(context, SageSettings.AutoKardia, true);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, SageSettings.DungeonSaveBurst, true);
        var potion = SettingQuery.ReadBoolOrDefault(context, SageSettings.Potion, false);
        var gauge = frame.JobGauge?.Sage;

        var ctx = new SageContext(
            frame,
            level,
            _party,
            gauge,
            _timeline,
            _tracker.Snapshot,
            heal,
            autoKardia,
            esuna: false,
            dungeonSaveBurst,
            potion,
            aimedAt);

        return SageOgcdRules.Evaluate(in ctx, out ruleId);
    }

    private static readonly uint[] EukrasianFollowUpIds =
    [
        EukrasianDosis.CanonicalId,
        24308u,
        24314u,
        EukrasianDyskrasia.CanonicalId,
        EukrasianDiagnosis.CanonicalId,
        EukrasianPrognosis.CanonicalId,
        37034u,
    ];

    private static readonly ActionCatalogKey[] AddersgallSpenderKeys =
    [
        Druochole.Key,
        Kerachole.Key,
        Ixochole.Key,
        Taurochole.Key,
    ];

    internal static bool IsEukrasiaActive(ICombatFrame frame, SageGauge? gauge) =>
        gauge?.Eukrasia == true || HasStatus(frame, frame.Player.ObjectId, EukrasiaStatus);

    internal static bool IsEukrasiaPending(ICombatFrame frame, SageGauge? gauge) =>
        IsEukrasiaActive(frame, gauge)
        || PendingEffectQuery.IsTransitionPending(frame, Eukrasia.Key, 1_200, EukrasianFollowUpIds);

    internal static bool CanStartEukrasia(ICombatFrame frame, bool eukrasia) =>
        !eukrasia
        && !PendingEffectQuery.IsTransitionPending(frame, Eukrasia.Key, 1_200, EukrasianFollowUpIds)
        && CanCast(frame, Eukrasia);

    internal static byte EffectiveAddersgall(ICombatFrame frame, SageGauge? gauge)
    {
        var raw = gauge?.Addersgall ?? 0;
        if (raw == 0)
            return 0;

        var inFlight = CountInFlightActions(frame, AddersgallSpenderKeys, 1_500);
        return raw > inFlight ? (byte)(raw - inFlight) : (byte)0;
    }

    internal static int CountInFlightActions(
        ICombatFrame frame,
        ReadOnlySpan<ActionCatalogKey> actionKeys,
        long windowMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty || actionKeys.IsEmpty || windowMs < 0)
            return 0;

        var sinceMs = frame.Header.SampledAtMs - windowMs;
        var count = 0;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.State != ExecutionHistoryState.Submitted || entry.OccurredAtMs < sinceMs)
                continue;
            if (!ContainsKey(actionKeys, entry.ActionKey))
                continue;

            var attemptId = entry.AttemptId;
            var sequence = entry.Sequence;
            var resolved = false;
            for (var j = 0; j < entries.Length; j++)
            {
                if (j == i)
                    continue;
                ref readonly var other = ref entries[j];
                if (other.AttemptId == attemptId
                    && other.State != ExecutionHistoryState.Submitted
                    && (attemptId != default || other.Sequence > sequence))
                {
                    resolved = true;
                    break;
                }
            }

            if (!resolved)
                count++;
        }

        return count;
    }

    private static bool ContainsKey(ReadOnlySpan<ActionCatalogKey> keys, ActionCatalogKey target)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            if (keys[i] == target)
                return true;
        }

        return false;
    }

    internal static bool HasStatus(ICombatFrame frame, ulong target, uint id, long afterMs = 0) =>
        FrameQuery.Status(frame, target, id) is { } status && (status.RemainingMs is null || status.RemainingMs > afterMs);

    internal static bool HasOwnedStatus(ICombatFrame frame, ulong targetObjectId, uint statusId)
    {
        if (FrameQuery.OwnedStatusRemaining(frame, targetObjectId, statusId) is not null)
            return true;

        var player = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;
                if (statuses[current].SourceObjectId == player)
                    return true;
            }

            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;
        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId && status.StatusId == statusId && status.SourceObjectId == player)
                return true;
        }

        return false;
    }

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry entry) =>
        ActionReadyQuery.IsReady(frame, entry);

    internal static bool CanCast(ICombatFrame frame, ActionCatalogEntry entry) =>
        Ready(frame, entry) && (!FrameQuery.CannotHardcast(frame)
            || FrameQuery.Action(frame, entry.Key) is { CastTimeMs: 0 }
            || HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus));

    // 真机上由 GetAdjustedActionId 将基础技替换为均衡变招，离线模拟器则使用显式变招条目。
    internal static ResolverResult? CastEukrasianDosis(ICombatFrame frame, ActionTarget target, ulong? nativeTarget)
    {
        if ((frame.Player.CurrentMp ?? 10_000u) < 400u)
            return null;

        var baseState = FrameQuery.Action(frame, Dosis.Key);
        if (baseState is { ResolvedId: 24293u or 24308u or 24314u }
            && CanCast(frame, Dosis)
            && ActionReadyQuery.AcceptsNativeTarget(baseState, nativeTarget))
        {
            return IntentBuild.Gcd(Dosis.Key, target);
        }

        if (CanCast(frame, EukrasianDosis)
            && ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, EukrasianDosis.Key), nativeTarget))
        {
            return IntentBuild.Gcd(EukrasianDosis.Key, target);
        }

        return null;
    }

    internal static ResolverResult? CastEukrasianDyskrasia(ICombatFrame frame)
    {
        if ((frame.Player.CurrentMp ?? 10_000u) < 400u)
            return null;

        if (FrameQuery.Action(frame, Dyskrasia.Key) is { ResolvedId: 37032u } && CanCast(frame, Dyskrasia))
            return IntentBuild.Gcd(Dyskrasia.Key, ActionTarget.Self);
        if (CanCast(frame, EukrasianDyskrasia))
            return IntentBuild.Gcd(EukrasianDyskrasia.Key, ActionTarget.Self);
        return null;
    }

    internal static ResolverResult? CastEukrasianDiagnosis(ICombatFrame frame, ActionTarget target)
    {
        if ((frame.Player.CurrentMp ?? 10_000u) < 900u)
            return null;

        if (FrameQuery.Action(frame, Diagnosis.Key) is { ResolvedId: 24291u } && CanCast(frame, Diagnosis))
            return IntentBuild.Gcd(Diagnosis.Key, target);
        if (CanCast(frame, EukrasianDiagnosis))
            return IntentBuild.Gcd(EukrasianDiagnosis.Key, target);
        return null;
    }

    internal static ResolverResult? CastEukrasianPrognosis(ICombatFrame frame)
    {
        if ((frame.Player.CurrentMp ?? 10_000u) < 900u)
            return null;

        if (FrameQuery.Action(frame, Prognosis.Key) is { ResolvedId: 24292u or 37034u } && CanCast(frame, Prognosis))
            return IntentBuild.Gcd(Prognosis.Key, ActionTarget.Self);
        if (CanCast(frame, EukrasianPrognosis))
            return IntentBuild.Gcd(EukrasianPrognosis.Key, ActionTarget.Self);
        return null;
    }

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Sage, 1, 100, out level);
}

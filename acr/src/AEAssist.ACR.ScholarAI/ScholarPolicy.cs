using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>先裁决紧急治疗、驱散与朝日小仙女补充，再把空余 GCD 与插槽交给输出策略，并零分配维护时间轴视图。</summary>
internal sealed class ScholarPolicy
{
    private readonly ICombatTimeline? _timelineSource;
    private readonly AcrTimelineView _timeline = new();
    private readonly HealerPartySnapshot _party = new(HealRange);
    private readonly HealerPartySnapshot _previewParty = new(HealRange);
    private readonly ScholarTracker _tracker = new();
    private readonly ScholarRuntimeCounters _counters = new();
    private ScholarAetherflowReserveDecision _debugReserve;
    private ScholarAetherflowReserveMode _debugReserveMode = ScholarAetherflowReserveMode.Auto;

    public ScholarPolicy(ICombatTimeline? timelineSource = null)
    {
        _timelineSource = timelineSource;
        _timeline.Refresh(_timelineSource);
    }

    public void Reset()
    {
        _party.Invalidate();
        _previewParty.Invalidate();
        _timeline.Reset();
        _timeline.Refresh(_timelineSource);
        _tracker.Reset();
        _counters.Reset();
        _debugReserve = default;
        _debugReserveMode = ScholarAetherflowReserveMode.Auto;
    }

    public void ObserveUpdate(ICombatFrame frame, ICallbackContext? context = null)
    {
        _timeline.Refresh(_timelineSource);
        _tracker.ObserveUpdate(frame, _timeline);
        if (context is null)
            return;

        _party.Refresh(frame);
        var mode = ScholarSettings.ReadAetherflowReserveMode(context);
        _debugReserveMode = mode;
        var now = _tracker.Snapshot(frame).TimelineNowMs(frame);
        var hasAttackableTarget = TargetQuery.TryAttackTarget(frame, out _, out _, AttackRange);
        _debugReserve = ScholarAetherflowReserve.Evaluate(
            frame,
            _party,
            mode,
            EffectiveAetherflow(frame, frame.JobGauge?.Scholar),
            _timeline,
            now,
            ScholarAetherflowReserve.CooldownMs(frame),
            _timeline.FightRemainingMs(frame, now),
            _timeline.EffectiveDowntimeInMs(frame, now, hasAttackableTarget));
    }

    public ScholarDebugMetrics SampleDebugMetrics(ICombatFrame frame) =>
        ScholarDebugPanel.Sample(frame) with
        {
            ReserveStacks = _debugReserve.Stacks,
            ReserveReason = _debugReserve.Reason,
            ReserveMode = _debugReserveMode,
            ReserveBlockedEpisodes = _counters.ReserveBlockedEpisodes,
            EnergyDrainDecisions = _counters.EnergyDrainDecisions,
            AetherflowHealDecisions = _counters.AetherflowHealDecisions,
        };

    public void ObserveFrame(ICombatFrame frame)
    {
        _timeline.Refresh(_timelineSource);
        _tracker.ObserveFrame(frame, _timeline);
    }

    private readonly ref struct AdviceEvalState(ScholarPolicy policy, ICallbackContext context)
    {
        public readonly ScholarPolicy Policy = policy;
        public readonly ICallbackContext Context = context;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> IdleOgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, observe: false, candidate, out ruleId);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateOgcdCore(frame, state.Context, observe: false, recordCounters: false, candidate, out ruleId);

    public ResolverResult Pull(ICombatFrame frame, ICallbackContext context, out string? ruleId)
    {
        ObserveFrame(frame);
        ruleId = null;
        if (!TryLevel(frame, out var level)
            || frame.Encounter.InCombat == true
            || frame.Player.IsDead == true
            || frame.Encounter.DutyState == DutyState.Complete
            || frame.ExecutionWindow.PrePullOpenMs is > 0 and <= 3_500
            || frame.Encounter.CountdownRemainingMs is > 0 and <= 3_500
            || FrameQuery.CannotHardcast(frame))
        {
            return ResolverResult.NoDecision;
        }

        if (IsFairyMissing(frame, level, frame.JobGauge?.Scholar) && CanCast(frame, SummonEos))
        {
            ruleId = "sch.pull.summon-eos";
            return IntentBuild.Gcd(SummonEos.Key, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext context, out string? ruleId)
    {
        ObserveFrame(frame);
        return ProbeGcd(frame, context, out ruleId);
    }

    internal ResolverResult ProbeGcd(ICombatFrame frame, ICallbackContext context, out string? ruleId)
    {
        if (frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false })
        {
            var state = new AdviceEvalState(this, context);
            if (AoeTargetingHelper.TryResolveAdvice(
                    frame,
                    AttackRange,
                    in state,
                    IdleOgcdAdviceEvaluator,
                    out var suggested,
                    out ruleId))
            {
                return suggested;
            }
        }

        return EvaluateGcdCore(frame, context, observe: false, aimedAt: null, out ruleId);
    }

    private ResolverResult EvaluateGcdCore(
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

        var party = frame is GcdPreviewFrame ? _previewParty : _party;
        party.Refresh(frame);
        var heal = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Heal, true);
        var dungeonSaveBurst = !frame.DungeonSaveBurstDisabled;
        var reserveMode = ScholarSettings.ReadAetherflowReserveMode(context);
        var potion = frame.AutoPotionEnabled;
        var gauge = frame.JobGauge?.Scholar;

        var ctx = new ScholarContext(
            frame,
            level,
            party,
            gauge,
            _timeline,
            _tracker.Snapshot(frame),
            heal,
            autoFairy: true,
            dungeonSaveBurst,
            reserveMode,
            aimedAt.HasValue || frame is GcdPreviewFrame ? null : _counters,
            potion,
            aimedAt);

        return ScholarGcdRules.Evaluate(in ctx, out ruleId);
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
                out ruleId))
        {
            return suggested;
        }

        return EvaluateOgcdCore(frame, context, observe: false, recordCounters: true, aimedAt: null, out ruleId);
    }

    internal ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext context,
        bool observe,
        bool recordCounters,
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
        var heal = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Heal, true);
        var dungeonSaveBurst = !frame.DungeonSaveBurstDisabled;
        var reserveMode = ScholarSettings.ReadAetherflowReserveMode(context);
        var potion = frame.AutoPotionEnabled;
        var gauge = frame.JobGauge?.Scholar;

        var ctx = new ScholarContext(
            frame,
            level,
            _party,
            gauge,
            _timeline,
            _tracker.Snapshot(frame),
            heal,
            autoFairy: false,
            dungeonSaveBurst,
            reserveMode,
            recordCounters ? _counters : null,
            potion,
            aimedAt);

        var result = ScholarOgcdRules.Evaluate(in ctx, out ruleId);
        if (recordCounters && result.Outcome == ResolverOutcome.Execute)
        {
            var actionKey = result.Intent.ActionKey;
            if (actionKey == EnergyDrain.Key)
                _counters.CountEnergyDrain();
            else if (actionKey == Lustrate.Key || actionKey == SacredSoil.Key
                || actionKey == Indomitability.Key || actionKey == Excogitation.Key)
                _counters.CountAetherflowHeal();
        }

        return result;
    }

    private static readonly uint[] RecitationFollowUpIds =
    [
        Indomitability.CanonicalId,
        Excogitation.CanonicalId,
        Adloquium.CanonicalId,
        Succor.CanonicalId,
        ConcitationId,
        ManifestationId,
        AccessionId,
    ];

    private static readonly ActionCatalogKey[] AlwaysSpendAetherflowKeys =
    [
        EnergyDrain.Key,
        Lustrate.Key,
        SacredSoil.Key,
    ];

    private static readonly ActionCatalogKey[] RecitationOrAetherflowKeys =
    [
        Indomitability.Key,
        Excogitation.Key,
    ];

    private static readonly ActionCatalogKey[] RecitationGcdKeys =
    [
        Adloquium.Key,
        Succor.Key,
    ];

    internal static bool IsRecitationPending(ICombatFrame frame, ulong self) =>
        !HasStatus(frame, self, RecitationStatus)
        && PendingEffectQuery.IsTransitionPending(frame, Recitation.Key, 1_500, RecitationFollowUpIds);

    internal static bool HasUsableRecitation(ICombatFrame frame, ulong self) =>
        HasStatus(frame, self, RecitationStatus)
        && CountInFlightActions(frame, RecitationOrAetherflowKeys, 1_500) == 0
        && CountInFlightActions(frame, RecitationGcdKeys, 1_500) == 0;

    internal static byte EffectiveAetherflow(ICombatFrame frame, ScholarGauge? gauge)
    {
        var raw = gauge?.Aetherflow ?? 0;
        if (raw == 0)
            return 0;

        var inFlight = CountInFlightActions(frame, AlwaysSpendAetherflowKeys, 1_500);
        var freeOrFlowInFlight = CountInFlightActions(frame, RecitationOrAetherflowKeys, 1_500);
        if (HasStatus(frame, frame.Player.ObjectId, RecitationStatus))
        {
            var gcdConsumingRecitation = CountInFlightActions(frame, RecitationGcdKeys, 1_500);
            var freeAllowance = gcdConsumingRecitation > 0 ? 0 : 1;
            if (freeOrFlowInFlight > freeAllowance)
                inFlight += freeOrFlowInFlight - freeAllowance;
        }
        else
        {
            inFlight += freeOrFlowInFlight;
        }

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

    internal static bool IsFairyMissing(ICombatFrame frame, byte level, ScholarGauge? gauge)
    {
        if (level < SummonEosLevel || FrameQuery.RecentlyUsedAction(frame, SummonEos.Key, 2000))
            return false;
        // 只在明确无宠时补召；遣散记录和妖精技能冷却都不能证明在场状态。
        return gauge is { HasPet: false, SeraphRemainingMs: <= 0 }
            && !HasStatus(frame, frame.Player.ObjectId, DissipationStatus);
    }

    internal static bool HasStatus(ICombatFrame frame, ulong target, uint id, long afterMs = 0) =>
        afterMs <= 0
            ? StatusQuery.HasAnyStatus(frame, target, id)
            : StatusQuery.HasActiveStatus(frame, target, id, afterMs);

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry entry) =>
        ActionReadyQuery.IsReady(frame, entry);

    internal static bool CanCast(ICombatFrame frame, ActionCatalogEntry entry) =>
        Ready(frame, entry) && (!FrameQuery.CannotHardcast(frame)
            || FrameQuery.Action(frame, entry.Key) is { CastTimeMs: 0 }
            || ((entry == Adloquium || entry == Succor) && HasStatus(frame, frame.Player.ObjectId, SeraphismStatus))
            || HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus));

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Scholar, MinLevel, MaxLevel, out level);
}

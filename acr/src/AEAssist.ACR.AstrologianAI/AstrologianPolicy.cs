using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>先裁决治疗、驱散与减伤，再将空余 GCD 与能力技窗口交给输出及发卡策略（零分配）。</summary>
internal sealed class AstrologianPolicy
{
    private const long TrashDungeonSettledMs = 1_000;
    private const long CollectiveUnconsciousStartGraceMs = 1_200;
    private static readonly ActionCatalogKey[] CollectiveUnconsciousKeys = [CollectiveUnconscious.Key];
    private readonly ICombatTimeline? _timelineSource;
    private readonly AcrTimelineView _timeline = new();
    private readonly HealerPartySnapshot _party = new(HealRange);
    private readonly HealerPartySnapshot _previewParty = new(HealRange);
    private readonly AstrologianTracker _tracker = new();

    public AstrologianPolicy(ICombatTimeline? timelineSource = null)
    {
        _timelineSource = timelineSource;
        _timeline.Refresh(_timelineSource);
    }

    private AstrologianStar Star(
        ICombatFrame frame,
        ICallbackContext context,
        MotionStateTracker? motion,
        in AstrologianTrackerSnapshot tracker) =>
        new(
            SettingQuery.ReadBoolOrDefault(context, AstrologianSettings.DivinationStar, false),
            tracker.GiantRemainingMs,
            ShouldWaitOnTrash(frame, motion, tracker.WaitOnTrash));

    private static bool ShouldWaitOnTrash(ICombatFrame frame, MotionStateTracker? motion, bool waitOnTrash)
    {
        if (frame.Encounter.IsHighEndDuty == true || frame.Encounter.InBossBattle == true)
            return false;

        if (waitOnTrash)
            return true;

        return motion is not null
            && TargetQuery.TryHostileTarget(frame, out var target, out _, HealRange)
            && DungeonTrashQuery.IsDungeonTrash(frame, in target)
            && !motion.IsSettled(frame, TrashDungeonSettledMs);
    }

    public NamedCommandResult PlaceOrDetonateStar(ICombatFrame frame, INamedCommandContext context)
    {
        ObserveFrame(frame);
        return AstrologianCommands.MitPartyEarthlyStar(frame, context, waitOnTrash: false);
    }

    public ResolverResult Pull(ICombatFrame frame, ICallbackContext context, out string? ruleId)
    {
        _ = context;
        ObserveFrame(frame);
        ruleId = null;
        if (!TryLevel(frame, out _)
            || frame.Encounter.InCombat == true
            || frame.Player.IsDead == true
            || frame.Encounter.DutyState == DutyState.Complete
            || frame.ExecutionWindow.PrePullOpenMs is > 0 and <= 2_500
            || frame.Encounter.CountdownRemainingMs is > 0 and <= 2_500
            || IsCollectiveUnconsciousPending(frame))
        {
            return ResolverResult.NoDecision;
        }

        if (Ready(frame, AstralDraw)
            && !Ready(frame, PlayI)
            && frame.JobGauge?.Astrologian is not { CrownCard: AstrologianCard.Lord })
        {
            ruleId = "ast.pull.astral-draw";
            var intent = IntentBuild.Ogcd(AstralDraw.Key, target: ActionTarget.Self);
            return ResolverResult.Execute(intent.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        }

        return ResolverResult.NoDecision;
    }

    public ResolverResult Countdown(ICombatFrame frame, IResolverContext context)
    {
        var countdown = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs ?? 0;
        if (countdown is <= 0 or > 10_000 || frame.Encounter.InCombat == true
            || !SettingQuery.ReadBoolOrDefault(context, AstrologianSettings.DivinationStar, false))
            return ResolverResult.NoDecision;

        ObserveFrame(frame);
        if (IsCollectiveUnconsciousPending(frame))
            return ResolverResult.StopLane;

        var cooldown = FrameQuery.Action(frame, Divination.Key)?.CooldownRemainingMs ?? 0;
        return AstrologianStar.Preplace(frame, _timeline, 0, Math.Max(AstrologianDamage.OpenerDivinationMs, cooldown - countdown), countdown)
            ?? ResolverResult.NoDecision;
    }

    public void Reset()
    {
        _tracker.Reset();
        _party.Invalidate();
        _previewParty.Invalidate();
        _timeline.Reset();
        _timeline.Refresh(_timelineSource);
    }

    public void ObserveFrame(ICombatFrame frame)
    {
        _timeline.Refresh(_timelineSource);
        _tracker.Observe(frame, _timeline);
    }

    private readonly ref struct AdviceEvalState(
        AstrologianPolicy policy,
        ICallbackContext context,
        MotionStateTracker? motion)
    {
        public readonly AstrologianPolicy Policy = policy;
        public readonly ICallbackContext Context = context;
        public readonly MotionStateTracker? Motion = motion;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateGcdCore(frame, state.Context, state.Motion, observe: false, candidate, out ruleId);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            state.Policy.EvaluateOgcdCore(frame, state.Context, state.Motion, observe: false, candidate, out ruleId);

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext context, MotionStateTracker? motion, out string? ruleId)
    {
        ObserveFrame(frame);
        return ProbeGcd(frame, context, motion, out ruleId);
    }

    internal ResolverResult ProbeGcd(ICombatFrame frame, ICallbackContext context, MotionStateTracker? motion, out string? ruleId)
    {
        var state = new AdviceEvalState(this, context, motion);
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

        return EvaluateGcdCore(frame, context, motion, observe: false, aimedAt: null, out ruleId);
    }

    internal ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext context,
        MotionStateTracker? motion,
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
        var tracker = _tracker.CaptureSnapshot();
        var star = Star(frame, context, motion, in tracker);
        var heal = SettingQuery.ReadBoolOrDefault(context, AstrologianSettings.Heal, true);
        var saveDungeonBurst = !frame.DungeonSaveBurstDisabled;
        var potion = frame.AutoPotionEnabled;
        var holdDungeonBurst = IsDyingDungeonPack(frame, saveDungeonBurst);

        var ctx = new AstrologianContext(
            frame,
            level,
            party,
            star,
            _timeline,
            tracker,
            heal,
            saveDungeonBurst,
            holdDungeonBurst,
            potion,
            aimedAt);

        return AstrologianGcdRules.Evaluate(in ctx, out ruleId);
    }

    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext context, MotionStateTracker? motion, out string? ruleId)
    {
        ObserveFrame(frame);
        var state = new AdviceEvalState(this, context, motion);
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

        return EvaluateOgcdCore(frame, context, motion, observe: false, aimedAt: null, out ruleId);
    }

    internal ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext context,
        MotionStateTracker? motion,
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
        var tracker = _tracker.CaptureSnapshot();
        var star = Star(frame, context, motion, in tracker);
        var heal = SettingQuery.ReadBoolOrDefault(context, AstrologianSettings.Heal, true);
        var saveDungeonBurst = !frame.DungeonSaveBurstDisabled;
        var potion = frame.AutoPotionEnabled;
        var holdDungeonBurst = IsDyingDungeonPack(frame, saveDungeonBurst);

        var ctx = new AstrologianContext(
            frame,
            level,
            _party,
            star,
            _timeline,
            tracker,
            heal,
            saveDungeonBurst,
            holdDungeonBurst,
            potion,
            aimedAt);

        return AstrologianOgcdRules.Evaluate(in ctx, out ruleId);
    }

    private static bool IsDyingDungeonPack(ICombatFrame frame, bool saveDungeonBurst) =>
        saveDungeonBurst
        && TargetQuery.TryHostileTarget(frame, out var target, out _, HealRange)
        && DungeonTrashQuery.Measure(frame, in target).IsDyingPack();

    // 命运之轮只等首次生效。战果确认和自身状态可能先后到达，任一到达即可恢复循环。
    internal static bool IsCollectiveUnconsciousPending(ICombatFrame frame) =>
        FrameQuery.TryFindLatestActiveAction(in frame, CollectiveUnconsciousKeys, CollectiveUnconsciousStartGraceMs, out var latest)
        && latest.State == ExecutionHistoryState.Submitted
        && latest.ActorObjectId == frame.Player.ObjectId
        && !HasCollectiveUnconsciousEffect(frame);

    // 冷却读数滞后时，只防止重复开轮，不挡其他技能。
    internal static bool CanStartCollectiveUnconscious(ICombatFrame frame) =>
        Ready(frame, CollectiveUnconscious) && !HasCollectiveUnconsciousEffect(frame);

    // 其他占星提供的减伤或持续治疗不能确认自己的提交。
    private static bool HasCollectiveUnconsciousEffect(ICombatFrame frame) =>
        FrameQuery.HasOwnedPlayerStatus(in frame, CollectiveUnconsciousStatus)
        || FrameQuery.HasOwnedPlayerStatus(in frame, CollectiveUnconsciousMitStatus)
        || FrameQuery.HasOwnedPlayerStatus(in frame, WheelOfFortuneStatus);

    internal static bool IsLightspeedPending(ICombatFrame frame) =>
        !HasStatus(frame, frame.Player.ObjectId, LightspeedStatus)
        && PendingEffectQuery.IsTransitionPending(frame, Lightspeed.Key, 1_500);

    internal static bool IsDivinationInFlight(ICombatFrame frame) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DivinationStatus) is not > 0
        && PendingEffectQuery.IsTransitionPending(frame, Divination.Key, 1_500);

    internal static bool HasStatus(ICombatFrame frame, ulong target, uint id, long afterMs = 0) =>
        StatusQuery.HasActiveStatus(frame, target, id, afterMs);

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry entry) =>
        ActionReadyQuery.IsReady(frame, entry);

    internal static bool CanCast(ICombatFrame frame, ActionCatalogEntry entry) =>
        Ready(frame, entry) && (!FrameQuery.CannotHardcast(frame)
            || FrameQuery.Action(frame, entry.Key) is { CastTimeMs: 0 }
            || HasStatus(frame, frame.Player.ObjectId, LightspeedStatus)
            || HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus));

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Astrologian, 1, 100, out level);
}

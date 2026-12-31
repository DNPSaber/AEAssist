using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>Runs the job's read-only GCD priority chain against a bounded cast window.</summary>
public sealed class CasterWindow(CasterWindow.Probe probe, CasterWindow.Record record, Predicate<string>? isSupport = null)
{
    public delegate ResolverResult Probe(ICombatFrame frame, ICallbackContext context, out string? ruleId);
    public delegate void Record(long atMs, ResolverLane lane, string ruleId, in ResolverResult result);

    private readonly GcdPreviewFrame _preview = new();

    public OutlookPlan BuildOutlook(ICombatFrame frame, in DecisionView view)
    {
        if (!CanProbe(frame, in view) || frame.Player.IsCasting == true
            || frame.ExecutionWindow.GcdRemainingMs is not { } remaining
            || remaining > OutlookPlan.MaxHorizonMs
            || frame.CurrentTarget.ObjectId is not > 0
            || !FrameQuery.TryFindEntity(frame, frame.CurrentTarget.ObjectId.Value, out var target)
            || target.IsDead == true || target.IsHostile == false || target.IsTargetable == false || target.IsInvincible)
            return default;

        var delay = (int)Math.Max(0L, remaining);
        _preview.Bind(frame, in view);
        try
        {
            var result = probe(_preview, _preview, out _);
            if (result.Outcome == ResolverOutcome.NoDecision && frame.Player.IsMoving == true)
            {
                _preview.PredictStop = true;
                result = probe(_preview, _preview, out _);
            }

            var intent = result.Intent;
            if (!TryReadCast(frame, in result, out var castMs) || castMs == 0
                || !TargetsCurrent(intent.Target, target.ObjectId)
                || !Fits(_preview, in view, delay, castMs)
                || view.Forecast.IsTargetableAt(target.ObjectId, frame.Header.SampledAtMs + delay + castMs) == ForecastAnswer.Blocked)
                return default;

            return new OutlookPlan
            {
                HorizonMs = OutlookPlan.MaxHorizonMs,
                Gcd = Plan(intent with { Target = ActionTarget.CurrentTarget }, delay, castMs)
            };
        }
        finally
        {
            _preview.Reset();
        }
    }

    public void BuildCandidates(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
    {
        if (!CanProbe(frame, in view) || !frame.ExecutionWindow.CanSubmitGcd)
            return;

        var constraints = view.Constraints;
        var held = FrameQuery.CannotHardcast(frame) || (constraints.IsAvailable && constraints.HoldCasts);
        if (!held && !view.Forecast.IsAvailable
            && (!constraints.IsAvailable || (constraints.MaxStationaryMs is null && constraints.MaxCastTimeMs is null))
            && frame.WorldHints.MaxStationaryMs is null && frame.WorldHints.MaxCastTimeMs is null)
            return;

        _preview.Bind(frame, in view);
        try
        {
            var result = probe(_preview, _preview, out var originalRule);
            if (!TryReadCast(frame, in result, out var castMs))
                return;

            if (castMs == 0)
            {
                if (!held)
                    return;
            }
            else
            {
                var delay = Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
                if (Fits(frame, in view, delay, castMs))
                    return;

                // A self-targeted primer can lead to either a shield or a damage spell.
                _preview.RequireInstant = true;
                result = probe(_preview, _preview, out var instantRule);
                if (!TryReadCast(frame, in result, out var fallbackCast) || fallbackCast != 0)
                    return;
                if (isSupport is not null && (originalRule is null || instantRule is null
                    || isSupport(originalRule) && !isSupport(instantRule)))
                    return;
            }

            writer.TryAdd(1, result.Intent, Plan(result.Intent, 0, 0));
        }
        finally
        {
            _preview.Reset();
        }
    }

    public void OnAccepted(in AcceptedCandidate accepted)
    {
        if (accepted.Plan is not { } plan || !plan.TryGetStep(0, out var step))
            return;

        // Only record acceptance. Effects and proc consumption are observed by each job.
        var result = IntentBuild.Gcd(step.ActionKey, step.Target);
        record(accepted.SubmittedAtMs, ResolverLane.Gcd, "movement-window", in result);
    }

    private static bool CanProbe(ICombatFrame frame, in DecisionView view) =>
        frame.Encounter.InCombat == true && !frame.IsProactiveAttack && frame.Player.IsDead != true
        && (!view.Constraints.IsAvailable || !view.Constraints.ActionLocked);

    private static bool TargetsCurrent(ActionTarget target, ulong id) =>
        target.Kind == ActionTargetKind.CurrentTarget || (target.Kind == ActionTargetKind.ObjectId && target.Value == id);

    private static bool TryReadCast(ICombatFrame frame, in ResolverResult result, out int castMs)
    {
        castMs = 0;
        if (result.Outcome != ResolverOutcome.Execute
            || result.Intent is not { Kind: ActionKind.Gcd, Lane: ActionLane.Gcd, PrePull: false }
            || FrameQuery.Action(frame, result.Intent.ActionKey) is not { CastTimeMs: >= 0 and var actual } action
            || actual > int.MaxValue - OutlookPlan.MaxHorizonMs
            || action.IsUnlocked == false || action.IsResourceSufficient == false)
            return false;

        // The sampler publishes the effective duration after job-specific instant effects.
        castMs = (int)actual;
        return true;
    }

    private static bool Fits(ICombatFrame frame, in DecisionView view, long delayMs, int castMs)
    {
        // The shared budget does not distinguish slidecast time from an external hard limit.
        var limits = view.Constraints;
        if (HardcastGuard.CannotHardcast(frame, castMs)
            || frame.WorldHints.MaxStationaryMs is { } dwell && dwell - castMs < delayMs
            || limits.IsAvailable && (limits.HoldCasts
                || limits.MaxStationaryMs is { } stationary && stationary - castMs < delayMs
                || limits.MaxCastTimeMs is { } cap && cap < castMs))
            return false;

        return view.Forecast.CanHardcastAt(frame.Header.SampledAtMs + delayMs, castMs) != ForecastAnswer.Blocked;
    }

    private static PlannedGcdPlan Plan(ActionIntent intent, int delayMs, int castMs) =>
        PlannedGcdPlan.Create([new PlannedGcdStep
        {
            ActionKey = intent.ActionKey,
            Target = intent.Target,
            StartOffsetMs = delayMs,
            EffectOffsetMs = delayMs + castMs,
            CastTimeMs = castMs
        }]);
}

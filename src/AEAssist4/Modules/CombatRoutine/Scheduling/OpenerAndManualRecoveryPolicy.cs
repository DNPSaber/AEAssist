using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

// Each activation owns its manual receipts. Rejection and cancellation never advance a step.
internal struct OpenerAndManualRecoveryPolicy
{
    private struct ManualSlot
    {
        public AttemptId? Pending;
        public ActionCatalogKey Key;
        public uint ActualId;
        public ulong? TargetId;
        public Vector3? Location;
        public long ConfirmedAtMs;

        public bool HasRecentConfirmation(long nowMs, long windowMs)
        {
            if (ActualId == 0)
                return false;

            var age = nowMs - ConfirmedAtMs;
            if (age >= 0 && age <= windowMs)
                return true;

            ClearConfirmation();
            return false;
        }

        // A newer submission on this lane may still be waiting for its own receipt.
        public void ClearConfirmation() => this = new ManualSlot { Pending = this.Pending };
    }

    private ManualSlot _gcd;
    private ManualSlot _weave;
    private ActionIntent? _lastPlanned;

    public static bool PullAlreadyStarted(in CombatFrame frame) =>
        frame.Encounter.InCombat == true
        || (FrameQuery.TryCurrentEntity(frame, out var target) && target.IsHostile == true && target.InCombat == true);

    public void Submitted(AttemptId id, ActionLane lane)
    {
        if (lane == ActionLane.Gcd)
            _gcd.Pending = id;
        else if (lane == ActionLane.Ogcd)
            _weave.Pending = id;
    }

    public void Observe(in ActionAttempt attempt, ActionAttemptState state, long nowMs)
    {
        ref var slot = ref (attempt.Lane == ActionLane.Gcd ? ref _gcd : ref _weave);
        if (slot.Pending != attempt.Id)
            return;

        slot.Pending = null;
        // The ledger correlates a frame's events before expiring overdue attempts.
        if (state != ActionAttemptState.Confirmed || nowMs > attempt.DeadlineMs)
            return;

        slot.Key = attempt.ActionKey;
        slot.ActualId = attempt.ActualId;
        slot.TargetId = attempt.TargetObjectId;
        slot.Location = attempt.TargetLocationYalms;
        slot.ConfirmedAtMs = nowMs;
    }

    // Both pending and settled receipts belong to the step that submitted them.
    public bool HasExpectedAction => _lastPlanned.HasValue;

    private bool Pending => _gcd.Pending.HasValue || _weave.Pending.HasValue;

    public bool Settling(long nowMs) => Pending
        || (_gcd.ActualId != 0 && _gcd.ConfirmedAtMs == nowMs)
        || (_weave.ActualId != 0 && _weave.ConfirmedAtMs == nowMs);

    public void StepChanged() => this = default;

    public bool Recover(ActivePlan plan, in CombatFrame frame, in PlanStepResult result, ActionCatalog catalog)
    {
        // A confirmed cooldown can change the callback's choice on this same frame.
        var expected = _lastPlanned;
        if (result.Outcome == PlanStepOutcome.Execute && (!Pending || !expected.HasValue))
            _lastPlanned = result.Intent;
        expected ??= _lastPlanned;

        if (result.Outcome is not (PlanStepOutcome.Execute or PlanStepOutcome.Wait))
            return false;

        var now = frame.Header.SampledAtMs;
        var windowMs = Math.Clamp(frame.ExecutionWindow.GcdDurationMs ?? 2_500L, 1_000L, 3_000L);
        if (_gcd.HasRecentConfirmation(now, windowMs))
        {
            var completed = expected is { Lane: ActionLane.Gcd } gcd && Matches(in frame, in _gcd, in gcd, catalog);
            _gcd.ClearConfirmation();
            if (completed)
                plan.Skip(now);
            else
                plan.HandBackToRotation(now);
            return true;
        }

        if (!_weave.HasRecentConfirmation(now, windowMs)
            || expected is not { Lane: ActionLane.Ogcd } weave
            || !Matches(in frame, in _weave, in weave, catalog))
            return false;

        _weave.ClearConfirmation();
        plan.Skip(now);
        return true;
    }

    private static bool Matches(in CombatFrame frame, in ManualSlot slot, in ActionIntent intent, ActionCatalog catalog)
    {
        var state = FrameQuery.Action(frame, intent.ActionKey);
        if (slot.Key != intent.ActionKey && state?.CanonicalId != slot.ActualId && state?.ResolvedId != slot.ActualId
            && (!catalog.TryGetEntry(intent.ActionKey, out var action) || action.CanonicalId != slot.ActualId))
            return false;

        var target = ActionTargetResolver.DeclaredTarget(state, intent.Target);
        if (target.Kind == ActionTargetKind.Location)
            return slot.Location is { } location && Vector3.DistanceSquared(location, target.Location) <= 0.01f * 0.01f;
        if (slot.TargetId is not > 0 || slot.Location.HasValue)
            return false;

        return target.Kind switch
        {
            ActionTargetKind.Self => frame.Player.ObjectId == slot.TargetId,
            ActionTargetKind.CurrentTarget => frame.CurrentTarget.ObjectId == slot.TargetId,
            ActionTargetKind.ObjectId => target.Value == slot.TargetId,
            _ => ActionTargetResolver.Resolve(in frame, target,
                state?.TargetCompatibility == ActionTargetCompatibility.DeadPartyMember).Target?.ObjectId == slot.TargetId
        };
    }
}

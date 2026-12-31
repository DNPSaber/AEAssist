using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>Read-only decisions shared by countdown plans and manual action recovery.</summary>
public static class OpenerAndManualRecoveryPolicy
{
    public static bool PullAlreadyStarted(ICombatFrame frame) =>
        frame.Encounter.InCombat == true
        || (FrameQuery.TryCurrentEntity(frame, out var target) && target.IsHostile == true && target.InCombat == true);

    public static bool WaitingForPull(ICombatFrame frame) =>
        TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown && !PullAlreadyStarted(frame);

    public static bool ShouldDelayPrecast(ICombatFrame frame, long castMs, long maxLeadMs)
    {
        var remaining = frame.Encounter.CountdownRemainingMs ?? frame.ExecutionWindow.PrePullOpenMs;
        var latency = Math.Max(0L, frame.ExecutionWindow.EstimatedLatencyMs ?? 0);
        var lead = Math.Min(maxLeadMs, Math.Max(0L, castMs) + latency);
        return remaining > lead;
    }

    public static bool CanPullAtZero(ICombatFrame frame, bool allowEarlyPull, long leadMs) =>
        (frame.ExecutionWindow.PullWindowOpen && frame.ExecutionWindow.PrePullOpenMs is not > 0)
        || (allowEarlyPull && frame.Encounter.CountdownRemainingMs is >= 0 and var remaining && remaining <= leadMs);

    public static bool IsManual(in ExecutionHistoryEntry entry) =>
        entry.ActionKey.Value is { } key && (key.StartsWith("host.manual.", StringComparison.Ordinal)
            || key.StartsWith("host.custom-hotkey.", StringComparison.Ordinal));

    public static bool Matches(in ExecutionHistoryEntry entry, in ActionCatalogEntry action) =>
        entry.ActionKey == action.Key || (entry.ActualId == action.CanonicalId && IsManual(in entry));

    // The combo snapshot can trail the server effect by a frame. Only trust the latest
    // confirmed link from this job. Failed and unconfirmed attempts leave the snapshot intact.
    public static uint ComboAction(ICombatFrame frame, ReadOnlySpan<uint> links)
    {
        var current = frame.Player.Combo is { RemainingMs: > 0 } combo ? combo.LastActionId : 0u;
        var entries = frame.ExecutionHistory.Entries.Span;
        var now = frame.Header.SampledAtMs;
        for (var i = entries.Length - 1; i >= 0; --i)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < now - 500)
                break;
            if (entry.ActorObjectId != frame.Player.ObjectId || entry.OccurredAtMs > now
                || !links.Contains(entry.ActualId))
                continue;

            return entry.State == ExecutionHistoryState.Confirmed && IsManual(in entry)
                ? entry.ActualId
                : current;
        }
        return current;
    }

    // Cooldown evidence is limited to opted-in single-charge actions. A later spender or
    // a failed attempt always takes precedence over a newly observed cooldown.
    public static bool AwaitingFollowUp(
        ICombatFrame frame,
        in ActionCatalogEntry trigger,
        long graceMs,
        ReadOnlySpan<uint> spenders,
        bool allowCooldown = false)
    {
        var key = trigger.Key;
        var resolvedId = FrameQuery.Action(frame, key)?.ResolvedId;
        var entries = frame.ExecutionHistory.Entries.Span;
        var now = frame.Header.SampledAtMs;
        for (var i = entries.Length - 1; i >= 0; --i)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < now - graceMs)
                break;
            if (entry.ActorObjectId != frame.Player.ObjectId || entry.OccurredAtMs > now)
                continue;
            if (!Matches(in entry, in trigger)
                && !(resolvedId is > 0 && entry.ActualId == resolvedId && IsManual(in entry)))
                continue;

            return entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed
                && (spenders.IsEmpty || !FrameQuery.HasActiveActionSince(frame, entry.Sequence, spenders));
        }

        return allowCooldown && PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(
            frame, key, graceMs, [trigger.CanonicalId]);
    }
}

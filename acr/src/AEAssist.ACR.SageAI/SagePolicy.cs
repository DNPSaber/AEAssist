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
        if (!_tracker.Observe(frame))
            return;

        _timeline.Refresh(_timelineSource);
    }

    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext context, out string? ruleId)
    {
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
            potion);

        return SageGcdRules.Evaluate(in ctx, out ruleId);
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
            potion);

        return SageOgcdRules.Evaluate(in ctx, out ruleId);
    }

    internal static bool IsEukrasiaActive(ICombatFrame frame, SageGauge? gauge) =>
        gauge?.Eukrasia == true || HasStatus(frame, frame.Player.ObjectId, EukrasiaStatus);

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
        if (FrameQuery.Action(frame, Dyskrasia.Key) is { ResolvedId: 37032u } && CanCast(frame, Dyskrasia))
            return IntentBuild.Gcd(Dyskrasia.Key, ActionTarget.Self);
        if (CanCast(frame, EukrasianDyskrasia))
            return IntentBuild.Gcd(EukrasianDyskrasia.Key, ActionTarget.Self);
        return null;
    }

    internal static ResolverResult? CastEukrasianDiagnosis(ICombatFrame frame, ActionTarget target)
    {
        if (FrameQuery.Action(frame, Diagnosis.Key) is { ResolvedId: 24291u } && CanCast(frame, Diagnosis))
            return IntentBuild.Gcd(Diagnosis.Key, target);
        if (CanCast(frame, EukrasianDiagnosis))
            return IntentBuild.Gcd(EukrasianDiagnosis.Key, target);
        return null;
    }

    internal static ResolverResult? CastEukrasianPrognosis(ICombatFrame frame)
    {
        if (FrameQuery.Action(frame, Prognosis.Key) is { ResolvedId: 24292u or 37034u } && CanCast(frame, Prognosis))
            return IntentBuild.Gcd(Prognosis.Key, ActionTarget.Self);
        if (CanCast(frame, EukrasianPrognosis))
            return IntentBuild.Gcd(EukrasianPrognosis.Key, ActionTarget.Self);
        return null;
    }

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Sage, 1, 100, out level);
}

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
    private readonly ScholarTracker _tracker = new();

    public ScholarPolicy(ICombatTimeline? timelineSource = null)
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

    public void ObserveUpdate(ICombatFrame frame)
    {
        if (_tracker.ObserveUpdate(frame))
            _timeline.Refresh(_timelineSource);
    }

    public void ObserveFrame(ICombatFrame frame)
    {
        if (_tracker.ObserveFrame(frame))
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
        var heal = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Heal, true);
        var esuna = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Esuna, true);
        var autoFairy = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.AutoFairy, true);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.DungeonSaveBurst, true);
        var potion = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Potion, false);
        var gauge = frame.JobGauge?.Scholar;

        var ctx = new ScholarContext(
            frame,
            level,
            _party,
            gauge,
            _timeline,
            _tracker.Snapshot(frame),
            heal,
            esuna,
            autoFairy,
            dungeonSaveBurst,
            potion);

        return ScholarGcdRules.Evaluate(in ctx, out ruleId);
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
        var heal = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Heal, true);
        var dungeonSaveBurst = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.DungeonSaveBurst, true);
        var potion = SettingQuery.ReadBoolOrDefault(context, ScholarSettings.Potion, false);
        var gauge = frame.JobGauge?.Scholar;

        var ctx = new ScholarContext(
            frame,
            level,
            _party,
            gauge,
            _timeline,
            _tracker.Snapshot(frame),
            heal,
            esuna: false,
            autoFairy: false,
            dungeonSaveBurst,
            potion);

        return ScholarOgcdRules.Evaluate(in ctx, out ruleId);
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
        FrameQuery.Status(frame, target, id) is { } status && (status.RemainingMs is null || status.RemainingMs > afterMs);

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

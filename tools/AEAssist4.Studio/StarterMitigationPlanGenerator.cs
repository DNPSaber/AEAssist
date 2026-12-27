using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Studio;

/// <summary>减伤技能作用类别（对应 BMR <c>MitigationCatalog.Kind</c>）。</summary>
public enum MitigationKind : byte
{
    /// <summary>非减伤技能。</summary>
    None = 0,
    /// <summary>个人减伤（主要覆盖死刑）。</summary>
    Personal = 1,
    /// <summary>团队减伤（覆盖团伤/多段/流血等）。</summary>
    Party = 2,
}

/// <summary>减伤模板生成器使用的玩家职能。</summary>
public enum MitigationRole : byte
{
    /// <summary>防护职业（坦克）。</summary>
    Tank = 0,
    /// <summary>治疗职业。</summary>
    Healer = 1,
    /// <summary>近战输出。</summary>
    Melee = 2,
    /// <summary>远程输出。</summary>
    Ranged = 3,
}

/// <summary>可参与贪心排轴的减伤技能候选。</summary>
public sealed record MitigationCandidate(
    string TrackKey,
    uint ActionId,
    string Name,
    float CooldownSec,
    float DurationSec,
    MitigationKind Kind,
    int MinLevel = 1,
    int MaxLevel = 100);

/// <summary>待覆盖的副本机制事件。</summary>
public sealed record TimelineMechanicEvent(
    string MechanicId,
    float TimeSec,
    string Name,
    bool IsTankBuster,
    bool IsRaidwide,
    bool IsMultiHit = false,
    bool IsBleed = false,
    bool IsEnrage = false);

/// <summary>已有减伤排轴条目（用于避开冲突并复用已覆盖时间窗）。</summary>
public sealed record ExistingMitigationEntry(
    string TrackKey,
    float TimeSec,
    float DurationSec,
    MitigationKind Kind,
    bool Disabled = false);

/// <summary>贪心算法生成的单条初始减伤排轴建议。</summary>
public sealed record PlannedMitigationEntry(
    string TrackKey,
    uint ActionId,
    string Name,
    string MechanicId,
    float PressTimeSec,
    float MechanicTimeSec,
    float WindowLengthSec,
    float DurationSec,
    MitigationKind Kind);

/// <summary>
/// 移植自 BMR <c>PlanTemplates</c> 的贪心降序冷却时间初始减伤排轴生成器：
/// 按冷却时间从长到短优先安排大减伤，为 <c>.job.json</c> 时间轴生成无冲突初始减伤草稿。
/// </summary>
public static class StarterMitigationPlanGenerator
{
    /// <summary>默认提前按下减伤的前置时间（秒）。</summary>
    public const float DefaultLeadTimeSec = 2.0f;

    /// <summary>基于副本机制事件列表生成初始减伤排轴建议。</summary>
    public static IReadOnlyList<PlannedMitigationEntry> Generate(
        IReadOnlyList<TimelineMechanicEvent> mechanics,
        IReadOnlyList<MitigationCandidate> candidates,
        MitigationRole role,
        int level,
        IReadOnlyList<ExistingMitigationEntry>? existing = null,
        float leadTimeSec = DefaultLeadTimeSec,
        float fightStartSec = 0f)
    {
        ArgumentNullException.ThrowIfNull(mechanics);
        ArgumentNullException.ThrowIfNull(candidates);

        var effLeadTime = MathF.Max(0f, leadTimeSec);
        var eligible = new List<NormalizedCandidate>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c.Kind == MitigationKind.None || level < c.MinLevel || level > c.MaxLevel)
                continue;
            eligible.Add(new NormalizedCandidate(
                c,
                MathF.Max(c.CooldownSec, 1.0f),
                MathF.Max(c.DurationSec, 0.0f)));
        }

        eligible.Sort(static (a, b) =>
        {
            var byCd = b.CooldownSec.CompareTo(a.CooldownSec);
            if (byCd != 0)
                return byCd;
            var byAction = a.Source.ActionId.CompareTo(b.Source.ActionId);
            return byAction != 0 ? byAction : StringComparer.Ordinal.Compare(a.Source.TrackKey, b.Source.TrackKey);
        });

        var usesByTrack = new Dictionary<string, List<float>>(StringComparer.Ordinal);
        var coveredWindows = new List<CoverageWindow>();
        if (existing is not null)
        {
            for (var i = 0; i < existing.Count; i++)
            {
                var e = existing[i];
                if (e.Disabled)
                    continue;
                GetOrCreateUses(usesByTrack, e.TrackKey).Add(e.TimeSec);
                if (e.Kind != MitigationKind.None)
                    coveredWindows.Add(new CoverageWindow(e.TimeSec, e.TimeSec + MathF.Max(0f, e.DurationSec), e.Kind));
            }
        }

        var orderedMechanics = new List<TimelineMechanicEvent>(mechanics.Count);
        for (var i = 0; i < mechanics.Count; i++)
            orderedMechanics.Add(mechanics[i]);
        orderedMechanics.Sort(static (a, b) =>
        {
            var byTime = a.TimeSec.CompareTo(b.TimeSec);
            return byTime != 0 ? byTime : StringComparer.Ordinal.Compare(a.MechanicId, b.MechanicId);
        });

        var planned = new List<PlannedMitigationEntry>();
        var isTank = role == MitigationRole.Tank;

        for (var i = 0; i < orderedMechanics.Count; i++)
        {
            var mech = orderedMechanics[i];
            if (!IsRelevantMechanic(mech, isTank))
                continue;

            var press = MathF.Max(mech.TimeSec - effLeadTime, fightStartSec);
            var wantPersonal = mech.IsTankBuster && isTank;

            if (IsAlreadyCovered(coveredWindows, mech.TimeSec, wantPersonal))
                continue;

            for (var ci = 0; ci < eligible.Count; ci++)
            {
                var cand = eligible[ci];
                var kindMatches = wantPersonal
                    ? cand.Source.Kind == MitigationKind.Personal
                    : cand.Source.Kind == MitigationKind.Party;
                if (!kindMatches)
                    continue;

                if (usesByTrack.TryGetValue(cand.Source.TrackKey, out var used) && HasCooldownConflict(used, press, cand.CooldownSec))
                    continue;

                var windowLen = MathF.Max(mech.TimeSec - press, 0.5f);
                var coverEnd = press + MathF.Max(mech.TimeSec - press, cand.DurationSec);

                planned.Add(new PlannedMitigationEntry(
                    cand.Source.TrackKey,
                    cand.Source.ActionId,
                    cand.Source.Name,
                    mech.MechanicId,
                    press,
                    mech.TimeSec,
                    windowLen,
                    cand.DurationSec,
                    cand.Source.Kind));

                GetOrCreateUses(usesByTrack, cand.Source.TrackKey).Add(press);
                coveredWindows.Add(new CoverageWindow(press, coverEnd, cand.Source.Kind));
                break;
            }
        }

        return planned;
    }

    /// <summary>直接从 <see cref="TimelineSchedule"/> 机制事件列表生成初始减伤排轴建议。</summary>
    public static IReadOnlyList<PlannedMitigationEntry> GenerateFromSchedule(
        TimelineSchedule schedule,
        IReadOnlyList<MitigationCandidate> candidates,
        MitigationRole role,
        int level,
        IReadOnlyList<ExistingMitigationEntry>? existing = null,
        float leadTimeSec = DefaultLeadTimeSec)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var mechanics = new List<TimelineMechanicEvent>(schedule.Events.Count);
        for (var i = 0; i < schedule.Events.Count; i++)
        {
            var ev = schedule.Events[i];
            var isTankBuster = ev.Kind == TimelineEncounterEventKind.TankBuster;
            var isRaidwide = ev.Kind is TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.Stack or TimelineEncounterEventKind.Spread;
            var isMultiHit = ev.Kind == TimelineEncounterEventKind.MultiHit;
            var isBleed = ev.Kind == TimelineEncounterEventKind.Bleed;
            var isEnrage = ev.Kind == TimelineEncounterEventKind.Enrage;
            if (!isTankBuster && !isRaidwide && !isMultiHit && !isBleed)
                continue;

            var impactMs = ev.OffsetMs + ev.ImpactOffsetMs;
            mechanics.Add(new TimelineMechanicEvent(
                ev.Id,
                impactMs * 0.001f,
                ev.Name ?? ev.Id,
                isTankBuster,
                isRaidwide,
                isMultiHit,
                isBleed,
                isEnrage));
        }

        return Generate(mechanics, candidates, role, level, existing, leadTimeSec, fightStartSec: 0f);
    }

    private static bool IsRelevantMechanic(TimelineMechanicEvent mech, bool isTank)
    {
        if (mech.IsEnrage)
            return false;
        if (mech.IsTankBuster && isTank)
            return true;
        return mech.IsRaidwide || mech.IsMultiHit || mech.IsBleed;
    }

    private static bool IsAlreadyCovered(List<CoverageWindow> windows, float mechTimeSec, bool wantPersonal)
    {
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w.StartSec <= mechTimeSec && mechTimeSec <= w.EndSec && (wantPersonal || w.Kind == MitigationKind.Party))
                return true;
        }
        return false;
    }

    private static bool HasCooldownConflict(List<float> usedTimes, float pressTimeSec, float cooldownSec)
    {
        for (var i = 0; i < usedTimes.Count; i++)
        {
            if (MathF.Abs(pressTimeSec - usedTimes[i]) < cooldownSec)
                return true;
        }
        return false;
    }

    private static List<float> GetOrCreateUses(Dictionary<string, List<float>> map, string key)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }
        return list;
    }

    private readonly record struct NormalizedCandidate(MitigationCandidate Source, float CooldownSec, float DurationSec);
    private readonly record struct CoverageWindow(float StartSec, float EndSec, MitigationKind Kind);
}

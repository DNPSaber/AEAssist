namespace AEAssist4.CombatReplay.Data;

/// <summary>标准团辅状态定义（纯确定性倍率，零随机数）。</summary>
public readonly record struct RaidBuffDefinition(
    uint StatusId,
    uint ActionId,
    string Name,
    float DamageMultiplier,
    long DefaultDurationMs,
    bool IsTargetDebuff = false);

/// <summary>
/// 全职业核心团辅与目标易伤状态目录：
/// 用于从 FFLogs 事件流提取 7 名真实队友开出的团辅窗口（含实战漂移），
/// 注入无伤害闭环仿真与标准威力账本。
/// </summary>
public static class RaidBuffCatalog
{
    private static readonly RaidBuffDefinition[] Definitions =
    [
        // Tanks / Melee
        new(1185u, 7396u, "Brotherhood", 1.05f, 20_000L),
        new(1864u, 3557u, "Battle Litany", 1.045f, 20_000L),
        new(2599u, 24405u, "Arcane Circle", 1.03f, 20_000L),
        new(638u, 2258u, "Trick Attack", 1.05f, 15_000L, IsTargetDebuff: true),
        new(3849u, 36957u, "Dokumori", 1.05f, 20_000L, IsTargetDebuff: true),
        // Physical Ranged
        new(141u, 118u, "Battle Voice", 1.04f, 20_000L),
        new(2964u, 25785u, "Radiant Finale", 1.06f, 20_000L),
        new(1822u, 16004u, "Technical Finish", 1.05f, 20_000L),
        // Casters
        new(1297u, 7520u, "Embolden", 1.05f, 20_000L),
        new(2703u, 25801u, "Searing Light", 1.05f, 20_000L),
        new(3685u, 34675u, "Starry Muse", 1.05f, 20_000L),
        // Healers
        new(1221u, 7436u, "Chain Stratagem", 1.045f, 20_000L, IsTargetDebuff: true),
        new(1878u, 16552u, "Divination", 1.06f, 20_000L),
    ];

    private static readonly Dictionary<uint, RaidBuffDefinition> ByStatusId =
        Definitions.ToDictionary(static d => d.StatusId);

    private static readonly Dictionary<uint, RaidBuffDefinition> ByActionId =
        Definitions.ToDictionary(static d => d.ActionId);

    /// <summary>尝试按状态 ID 解析团辅定义。</summary>
    public static bool TryGetByStatusId(uint statusId, out RaidBuffDefinition def) =>
        ByStatusId.TryGetValue(statusId, out def);

    /// <summary>尝试按动作 ID 解析团辅定义。</summary>
    public static bool TryGetByActionId(uint actionId, out RaidBuffDefinition def) =>
        ByActionId.TryGetValue(actionId, out def);

    /// <summary>
    /// 从回放时间线事件中提取 7 名队友（排除 <paramref name="excludedActorId"/>）的真实团辅窗口。
    /// 支持 StatusApplied/StatusRemoved 配对，及无 remove 事件时按默认持续时长封口。
    /// </summary>
    public static IReadOnlyList<RaidBuffWindow> ExtractPartyRaidBuffs(
        ReplayFightTimeline timeline,
        long? excludedActorId = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        var actorById = new Dictionary<long, ReplayActorTrack>(timeline.Actors.Count);
        foreach (var a in timeline.Actors)
            actorById[a.ActorId] = a;

        var open = new Dictionary<(long SourceId, long TargetId, uint StatusId), RaidBuffWindow>();
        var rawWindows = new List<RaidBuffWindow>(64);

        foreach (var ev in timeline.Events)
        {
            if (excludedActorId.HasValue && ev.SourceActorId == excludedActorId.Value)
                continue;

            if (ev.Kind == ReplayTimelineEventKind.StatusApplied && TryGetByStatusId(ev.ActionId, out var buffDef))
            {
                if (!actorById.TryGetValue(ev.SourceActorId, out var src) || src.Kind != ReplayEntityKind.Player)
                    continue;

                var targetId = ev.TargetActorId ?? 0L;
                var key = (ev.SourceActorId, targetId, ev.ActionId);
                if (open.TryGetValue(key, out var prev))
                {
                    rawWindows.Add(prev with { EndMs = Math.Max(prev.StartMs + 500L, Math.Min(prev.EndMs, ev.AtMs)) });
                }

                var dur = ev.DurationMs is > 0 ? ev.DurationMs.Value : buffDef.DefaultDurationMs;
                open[key] = new RaidBuffWindow(
                    buffDef.StatusId,
                    buffDef.ActionId,
                    buffDef.Name,
                    ev.SourceActorId,
                    src.PartyPosition.ToString(),
                    ev.AtMs,
                    ev.AtMs + dur,
                    buffDef.DamageMultiplier,
                    buffDef.IsTargetDebuff);
            }
            else if (ev.Kind == ReplayTimelineEventKind.StatusRemoved
                && open.Remove((ev.SourceActorId, ev.TargetActorId ?? 0L, ev.ActionId), out var closed))
            {
                rawWindows.Add(closed with { EndMs = Math.Max(closed.StartMs + 500L, ev.AtMs) });
            }
            else if (ev.Kind == ReplayTimelineEventKind.ActionEffect && TryGetByActionId(ev.ActionId, out var actionBuff))
            {
                if (!actorById.TryGetValue(ev.SourceActorId, out var src) || src.Kind != ReplayEntityKind.Player)
                    continue;

                var hasOpen = false;
                foreach (var k in open.Keys)
                {
                    if (k.SourceId == ev.SourceActorId && k.StatusId == actionBuff.StatusId)
                    {
                        hasOpen = true;
                        break;
                    }
                }
                if (hasOpen)
                    continue;

                // 仅在附近 2s 内无同来源同团辅时补记，防止与 StatusApplied 双记。
                var duplicate = false;
                for (var i = rawWindows.Count - 1; i >= 0 && ev.AtMs - rawWindows[i].StartMs <= 2_000L; i--)
                {
                    if (rawWindows[i].SourceActorId == ev.SourceActorId && rawWindows[i].StatusId == actionBuff.StatusId)
                    {
                        duplicate = true;
                        break;
                    }
                }

                if (!duplicate)
                {
                    rawWindows.Add(new RaidBuffWindow(
                        actionBuff.StatusId,
                        actionBuff.ActionId,
                        actionBuff.Name,
                        ev.SourceActorId,
                        src.PartyPosition.ToString(),
                        ev.AtMs,
                        ev.AtMs + actionBuff.DefaultDurationMs,
                        actionBuff.DamageMultiplier,
                        actionBuff.IsTargetDebuff));
                }
            }
        }

        foreach (var remaining in open.Values)
            rawWindows.Add(remaining);

        // 合并同来源同状态的重叠窗口（单次全队团辅 8 名成员的 StatusApplied 收敛为 1 条完整窗口）。
        if (rawWindows.Count == 0)
            return rawWindows;

        rawWindows.Sort(static (a, b) =>
        {
            var c = a.SourceActorId.CompareTo(b.SourceActorId);
            if (c != 0) return c;
            c = a.StatusId.CompareTo(b.StatusId);
            if (c != 0) return c;
            return a.StartMs.CompareTo(b.StartMs);
        });

        var result = new List<RaidBuffWindow>(rawWindows.Count);
        var current = rawWindows[0];
        for (var i = 1; i < rawWindows.Count; i++)
        {
            var next = rawWindows[i];
            if (next.SourceActorId == current.SourceActorId
                && next.StatusId == current.StatusId
                && next.StartMs <= current.EndMs)
            {
                if (next.EndMs > current.EndMs)
                    current = current with { EndMs = next.EndMs };
            }
            else
            {
                result.Add(current);
                current = next;
            }
        }
        result.Add(current);

        result.Sort(static (a, b) => a.StartMs.CompareTo(b.StartMs));
        return result;
    }

    /// <summary>计算指定时刻生效的叠乘团辅倍率（同一状态不重复叠乘）。</summary>
    public static float ComputeCombinedMultiplier(
        IReadOnlyList<RaidBuffWindow> windows,
        long atMs,
        out int activeCount)
    {
        activeCount = 0;
        if (windows.Count == 0)
            return 1.0f;

        var mult = 1.0f;
        Span<uint> seen = stackalloc uint[16];
        var seenCount = 0;

        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (atMs < w.StartMs || atMs > w.EndMs)
                continue;

            var dup = false;
            for (var s = 0; s < seenCount; s++)
            {
                if (seen[s] == w.StatusId)
                {
                    dup = true;
                    break;
                }
            }

            if (dup)
                continue;

            if (seenCount < seen.Length)
                seen[seenCount++] = w.StatusId;
            mult *= w.DamageMultiplier;
            activeCount++;
        }

        return mult;
    }
}

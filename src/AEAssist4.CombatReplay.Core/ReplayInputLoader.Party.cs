using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>Selects the local alliance party and assigns raid slots.</summary>
public static partial class ReplayInputLoader
{
    /// <summary>
    /// 24 人团队副本（如 <c>ch01</c>）切分本地玩家所在的单支 8 人联盟小队：
    /// 1. 优先保留显式标注站位的玩家；无显式标注时以首位 0 死亡活跃玩家为锚点；
    /// 2. 按队伍内 <c>heal</c> / <c>applybuff</c> 交互权重贪心吸纳同小队成员至 8 人；
    /// 3. 交互稀疏时按标准 2T/2H/2M/1R/1C 职能配额补齐 8 人，避免跨队溢流与站位错配。
    /// </summary>
    private static List<FflogsEncounterActor> SelectAlliancePartySlice(
        List<FflogsEncounterActor> players,
        List<FflogsEncounterEvent> sortedEvents,
        Dictionary<long, string>? explicitMap,
        out HashSet<long> excludedPlayerIds)
    {
        const int TargetPartySize = 8;
        var playerIdSet = new HashSet<long>(players.Count);
        for (var i = 0; i < players.Count; i++)
            playerIdSet.Add(players[i].Id);

        var deathCounts = new Dictionary<long, int>(players.Count);
        var pairWeights = new Dictionary<(long A, long B), int>();
        for (var i = 0; i < sortedEvents.Count; i++)
        {
            var ev = sortedEvents[i];
            var typeSpan = (ev.Type ?? string.Empty).AsSpan().Trim();
            if (EqualsIgnoreCase(typeSpan, "death"))
            {
                if (ev.TargetId is { } deadId && playerIdSet.Contains(deadId))
                    deathCounts[deadId] = deathCounts.GetValueOrDefault(deadId) + 1;
                continue;
            }

            if ((EqualsIgnoreCase(typeSpan, "heal")
                    || EqualsIgnoreCase(typeSpan, "applybuff")
                    || EqualsIgnoreCase(typeSpan, "applybuffstack"))
                && ev.SourceId is { } sId
                && ev.TargetId is { } tId
                && sId != tId
                && playerIdSet.Contains(sId)
                && playerIdSet.Contains(tId))
            {
                var key = sId < tId ? (sId, tId) : (tId, sId);
                pairWeights[key] = pairWeights.GetValueOrDefault(key) + 1;
            }
        }

        var selectedIds = new HashSet<long>(TargetPartySize);
        for (var i = 0; i < players.Count && selectedIds.Count < TargetPartySize; i++)
        {
            var p = players[i];
            var hint = explicitMap is not null && explicitMap.TryGetValue(p.Id, out var m)
                ? m
                : p.PartyPositionHint;
            if (ParsePartyPosition(hint) != PartyPosition.None)
                selectedIds.Add(p.Id);
        }

        if (selectedIds.Count == 0 && players.Count > 0)
        {
            long anchorId = players[0].Id;
            for (var i = 0; i < players.Count; i++)
            {
                if (deathCounts.GetValueOrDefault(players[i].Id) == 0)
                {
                    anchorId = players[i].Id;
                    break;
                }
            }
            selectedIds.Add(anchorId);
        }

        // 1. 按同队治疗/增益亲和度贪心吸纳真实联盟小队队友。
        while (selectedIds.Count < TargetPartySize)
        {
            long bestId = 0L;
            var bestWeight = 0;
            for (var i = 0; i < players.Count; i++)
            {
                var candId = players[i].Id;
                if (selectedIds.Contains(candId))
                    continue;

                var weight = 0;
                foreach (var selId in selectedIds)
                {
                    var key = candId < selId ? (candId, selId) : (selId, candId);
                    if (pairWeights.TryGetValue(key, out var w))
                        weight += w;
                }

                if (weight > bestWeight)
                {
                    bestWeight = weight;
                    bestId = candId;
                }
            }

            if (bestWeight <= 0)
                break;

            selectedIds.Add(bestId);
        }

        // 2. 亲和事件不足时按标准 2T/2H/2M/1R/1C 职能配额补齐 8 人小队。
        if (selectedIds.Count < TargetPartySize)
        {
            var tanks = 0;
            var healers = 0;
            var melees = 0;
            var rangeds = 0;
            var magics = 0;
            for (var i = 0; i < players.Count; i++)
            {
                if (!selectedIds.Contains(players[i].Id))
                    continue;
                switch (ResolveJobRole(ParseJobId(players[i].SubType)))
                {
                    case JobRole.Tank: tanks++; break;
                    case JobRole.Healer: healers++; break;
                    case JobRole.MeleeDps: melees++; break;
                    case JobRole.RangedDps: rangeds++; break;
                    case JobRole.MagicDps: magics++; break;
                }
            }

            for (var i = 0; i < players.Count && selectedIds.Count < TargetPartySize; i++)
            {
                var p = players[i];
                if (selectedIds.Contains(p.Id))
                    continue;
                var role = ResolveJobRole(ParseJobId(p.SubType));
                var fits = role switch
                {
                    JobRole.Tank => tanks < 2,
                    JobRole.Healer => healers < 2,
                    JobRole.MeleeDps => melees < 2,
                    JobRole.RangedDps => rangeds < 1,
                    JobRole.MagicDps => magics < 1,
                    _ => false,
                };
                if (!fits)
                    continue;
                selectedIds.Add(p.Id);
                switch (role)
                {
                    case JobRole.Tank: tanks++; break;
                    case JobRole.Healer: healers++; break;
                    case JobRole.MeleeDps: melees++; break;
                    case JobRole.RangedDps: rangeds++; break;
                    case JobRole.MagicDps: magics++; break;
                }
            }

            // 仍不足 8 人时优先补剩余 DPS（最多 4 名 DPS），再按顺序兜底补满。
            var dpsCount = melees + rangeds + magics;
            for (var i = 0; i < players.Count && selectedIds.Count < TargetPartySize && dpsCount < 4; i++)
            {
                var p = players[i];
                if (selectedIds.Contains(p.Id))
                    continue;
                var role = ResolveJobRole(ParseJobId(p.SubType));
                if (role is JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps)
                {
                    selectedIds.Add(p.Id);
                    dpsCount++;
                }
            }

            for (var i = 0; i < players.Count && selectedIds.Count < TargetPartySize; i++)
                selectedIds.Add(players[i].Id);
        }

        var sliced = new List<FflogsEncounterActor>(selectedIds.Count);
        excludedPlayerIds = new HashSet<long>(Math.Max(0, players.Count - selectedIds.Count));
        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (selectedIds.Contains(p.Id))
                sliced.Add(p);
            else
                excludedPlayerIds.Add(p.Id);
        }

        return sliced;
    }

    private static Dictionary<long, PartyPosition> AssignPartyPositions(
        List<FflogsEncounterActor> players,
        Dictionary<long, string>? explicitMap)
    {
        var result = new Dictionary<long, PartyPosition>();
        var used = new HashSet<PartyPosition>();

        // 1. 优先应用增补文件与 Actor 自身显式标注。
        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            var hint = explicitMap is not null && explicitMap.TryGetValue(p.Id, out var m)
                ? m
                : p.PartyPositionHint;
            var pos = ParsePartyPosition(hint);
            if (pos != PartyPosition.None && used.Add(pos))
                result[p.Id] = pos;
        }

        // 2. 两阶段确定性分配剩余小队站位：
        //    Pass 1 仅做精确职能匹配，禁止提前溢流进 MT/ST/H1/H2；
        //    Pass 2 先让多余 DPS 在 D1..D4 内跨子职能补位，最后仍有空槽才回退 allOrder。
        PartyPosition[] tankOrder = [PartyPosition.MT, PartyPosition.ST];
        PartyPosition[] healerOrder = [PartyPosition.H1, PartyPosition.H2];
        PartyPosition[] meleeOrder = [PartyPosition.D1, PartyPosition.D2];
        PartyPosition[] rangedOrder = [PartyPosition.D3, PartyPosition.D4];
        PartyPosition[] magicOrder = [PartyPosition.D4, PartyPosition.D3];
        PartyPosition[] dpsOrder = [PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4];
        PartyPosition[] allOrder =
        [
            PartyPosition.MT, PartyPosition.ST,
            PartyPosition.H1, PartyPosition.H2,
            PartyPosition.D1, PartyPosition.D2,
            PartyPosition.D3, PartyPosition.D4,
        ];

        // Pass 1：精确职能匹配。
        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (result.ContainsKey(p.Id))
                continue;

            var role = ResolveJobRole(ParseJobId(p.SubType));
            var preferred = role switch
            {
                JobRole.Tank => tankOrder,
                JobRole.Healer => healerOrder,
                JobRole.MeleeDps => meleeOrder,
                JobRole.RangedDps => rangedOrder,
                JobRole.MagicDps => magicOrder,
                _ => null,
            };
            if (preferred is null)
                continue;

            var assigned = TryPickFirstFree(preferred, used);
            if (assigned != PartyPosition.None)
                result[p.Id] = assigned;
        }

        // Pass 2a：未分配 DPS 优先补空余 D1..D4 槽位（不侵占坦克/治疗槽）。
        if (used.Count < allOrder.Length)
        {
            for (var i = 0; i < players.Count && used.Count < allOrder.Length; i++)
            {
                var p = players[i];
                if (result.ContainsKey(p.Id))
                    continue;

                var role = ResolveJobRole(ParseJobId(p.SubType));
                if (role is not (JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps))
                    continue;

                var assigned = TryPickFirstFree(dpsOrder, used);
                if (assigned != PartyPosition.None)
                    result[p.Id] = assigned;
            }
        }

        // Pass 2b：仅当仍有未满站位（如非常规 1T5D 阵容或 4 人本）时回退全槽兜底。
        if (used.Count < allOrder.Length)
        {
            for (var i = 0; i < players.Count && used.Count < allOrder.Length; i++)
            {
                var p = players[i];
                if (result.ContainsKey(p.Id))
                    continue;

                var assigned = TryPickFirstFree(allOrder, used);
                if (assigned != PartyPosition.None)
                    result[p.Id] = assigned;
            }
        }

        return result;
    }

    private static PartyPosition TryPickFirstFree(PartyPosition[] order, HashSet<PartyPosition> used)
    {
        for (var i = 0; i < order.Length; i++)
        {
            if (used.Add(order[i]))
                return order[i];
        }

        return PartyPosition.None;
    }
}

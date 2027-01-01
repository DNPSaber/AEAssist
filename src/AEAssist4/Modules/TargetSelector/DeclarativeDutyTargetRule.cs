using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

/// <summary>
/// 纯 C# 副本选敌规则适配器：直接消费 <see cref="DutyTargetRuleSpec"/>（无磁盘 IO、无 JSON 反序列化），
/// 统一求值状态偏移配对、DataId 优先级/状态门控、BNpcName 连续顺位与牢狱刑具归属四类规则原语。
/// </summary>
internal sealed class DeclarativeDutyTargetRule : IDutyTargetRule
{
    private readonly DutyTargetRuleSpec _spec;
    private readonly uint _scriptTerritoryId;
    private readonly uint[] _territoryIds;
    private readonly DutyTargetRuleInfo? _info;

    /// <summary>使用指定的纯 C# 副本选敌规则规约构造适配器。</summary>
    public DeclarativeDutyTargetRule(DutyTargetRuleSpec spec, uint scriptTerritoryId = 0)
    {
        _spec = spec ?? throw new ArgumentNullException(nameof(spec));
        _scriptTerritoryId = scriptTerritoryId;

        var seen = new HashSet<uint>();
        var territories = new List<uint>(spec.Scopes.Length);
        for (var i = 0; i < spec.Scopes.Length; i++)
        {
            var tid = spec.Scopes[i].TerritoryId;
            if (tid != 0u && seen.Add(tid))
                territories.Add(tid);
        }
        for (var i = 0; i < spec.NameOrderRules.Count; i++)
        {
            var map = spec.NameOrderRules[i].TerritoryFirstNameIds;
            for (var j = 0; j < map.Length; j++)
            {
                if (map[j].TerritoryId != 0u && seen.Add(map[j].TerritoryId))
                    territories.Add(map[j].TerritoryId);
            }
        }
        _territoryIds = territories.Count == 0 ? [] : [.. territories];

        if (spec.Metadata is { } meta && !string.IsNullOrWhiteSpace(meta.RuleId))
        {
            _info = new DutyTargetRuleInfo(
                meta.RuleId,
                meta.NameKey,
                meta.CategoryKey,
                meta.ScopeKey,
                meta.DescKey,
                meta.DetailDescKey,
                meta.DisplayOrder);
        }
    }

    public IReadOnlyCollection<uint> TerritoryIds => _territoryIds;

    public DutyTargetRuleInfo? Info => _info;

    public bool IsMechanicTarget(in CombatFrame frame, in EntitySnapshot candidate)
    {
        if (!Applies(in frame) || candidate.ObjectId == 0)
            return false;

        if (candidate.ObjectId != frame.Player.ObjectId)
        {
            for (var i = 0; i < _spec.StatusPairs.Count; i++)
            {
                var rule = _spec.StatusPairs[i];
                if (TryFindPlayerStatusOffset(in frame, rule.PlayerStatusStart, rule.RangeLen, out var offset)
                    && FrameQuery.HasStatus(in frame, candidate.ObjectId, rule.EnemyStatusStart + offset))
                {
                    return true;
                }
            }
        }

        for (var i = 0; i < _spec.DataIdRules.Count; i++)
        {
            var rule = _spec.DataIdRules[i];
            if ((rule.IsMechanicTarget && candidate.DataId == rule.DataId)
                || IsReplacementAdd(in frame, rule, candidate.DataId))
                return true;
        }

        for (var i = 0; i < _spec.NameOrderRules.Count; i++)
        {
            var rule = _spec.NameOrderRules[i];
            if (rule.IsMechanicTarget
                && TryGetFirstNameId(rule, frame.Header.TerritoryId, out var firstNameId)
                && MatchCrewNameId(in candidate, firstNameId, rule.CrewSize).HasValue)
            {
                return true;
            }
        }

        for (var i = 0; i < _spec.StatusToDataIdCellRules.Count; i++)
        {
            var rule = _spec.StatusToDataIdCellRules[i];
            if (rule.ProximityAddDataId != 0u && candidate.DataId == rule.ProximityAddDataId)
                return true;
        }

        return false;
    }

    public bool CanReplaceLockedTarget(in CombatFrame frame)
    {
        if (!Applies(in frame)
            || frame.CurrentTarget.ObjectId is not { } currentId || currentId == 0UL
            || !TargetSelection.TryFindEntity(frame, currentId, out var current)
            || current.IsDead != false || current.CurrentHp == 0)
            return false;

        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;
        for (var i = 0; i < _spec.StatusPairs.Count; i++)
        {
            var rule = _spec.StatusPairs[i];
            if (rule.MatchedDirective != TargetDirectiveKind.Exclusive
                && rule.UnmatchedWhenActive != TargetDirectiveKind.Forbidden)
            {
                continue;
            }

            if (!TryFindPlayerStatusOffset(in frame, rule.PlayerStatusStart, rule.RangeLen, out var offset))
                continue;

            var wantedEnemyStatus = rule.EnemyStatusStart + offset;
            if (FrameQuery.HasStatus(in frame, currentId, wantedEnemyStatus))
                continue;

            if (HasEligibleStatusTarget(in frame, wantedEnemyStatus, rule.ExcludeAtOneHp))
                return true;
        }

        for (var i = 0; i < _spec.DataIdRules.Count; i++)
        {
            var rule = _spec.DataIdRules[i];
            if (rule.ReplacementAddDataIds.Length > 0 && IsReplacementSource(in frame, rule, in current))
                return true;
            if (inCombat && rule.IsMechanicTarget && rule.Priority > 0 && rule.DataId != current.DataId
                && HasEligibleMechanicTarget(in frame, rule))
                return true;
        }

        foreach (var rule in _spec.StatusToDataIdCellRules)
        {
            if (!rule.AllowProximityAddWhileTargetLocked || rule.ProximityAddDataId == 0u
                || rule.BypassAllPlayerStatusId != 0u && FrameQuery.HasPlayerStatus(frame, rule.BypassAllPlayerStatusId))
                continue;

            var index = IndexOfDataId(rule.PairedDataIds, current.DataId);
            if (index < 0 || !FrameQuery.HasPlayerStatus(frame, rule.PlayerStatusStart + (uint)index))
                continue;
            for (var i = 0; i < rule.PairedDataIds.Length; i++)
                if (i != index && FrameQuery.HasPlayerStatus(frame, rule.PlayerStatusStart + (uint)i))
                    return false;

            return true;
        }
        return false;
    }

    private static bool HasEligibleStatusTarget(in CombatFrame frame, uint requiredEnemyStatusId, bool excludeAtOneHp)
    {
        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            var targetId = status.TargetObjectId;
            if (targetId == 0UL || targetId == playerId || status.StatusId != requiredEnemyStatusId)
                continue;
            if (!TargetSelection.TryFindEntity(frame, targetId, out var entity))
                continue;
            if (entity.IsDead != false || entity.CurrentHp == 0 || entity.IsTargetable != true || entity.IsInvincible)
                continue;
            if (excludeAtOneHp && entity.CurrentHp == 1)
                continue;
            return true;
        }
        return false;
    }

    private static bool IsReplacementAdd(in CombatFrame frame, DataIdTargetRule rule, uint dataId) =>
        rule.ReplacementAddDataIds.AsSpan().Contains(dataId)
        && frame.CurrentTarget.ObjectId is > 0 and var currentId
        && TargetSelection.TryFindEntity(frame, currentId, out var current)
        && IsReplacementSource(in frame, rule, in current);

    private static bool IsReplacementSource(in CombatFrame frame, DataIdTargetRule rule, in EntitySnapshot current) =>
        current.DataId == rule.DataId && current.IsDead == false && current.CurrentHp != 0
        && (frame.Encounter.InCombat ?? frame.Player.InCombat) == true
        && rule.ExcludeIfTargetHasStatusId != 0u
        && FrameQuery.HasStatus(in frame, current.ObjectId, rule.ExcludeIfTargetHasStatusId);

    private static bool HasEligibleMechanicTarget(in CombatFrame frame, DataIdTargetRule rule)
    {
        if (rule.RequirePlayerStatusId != 0u
            && !FrameQuery.HasStatus(in frame, frame.Player.ObjectId, rule.RequirePlayerStatusId))
            return false;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == 0 || entity.ObjectId == frame.Player.ObjectId || entity.DataId != rule.DataId)
                continue;
            if (entity.IsDead != false || entity.CurrentHp == 0 || entity.IsTargetable != true || entity.IsInvincible)
                continue;
            if (rule.ExcludeAtOneHp && entity.CurrentHp == 1)
                continue;
            if (rule.ExcludeIfTargetHasStatusId != 0u
                && FrameQuery.HasStatus(in frame, entity.ObjectId, rule.ExcludeIfTargetHasStatusId))
                continue;
            return true;
        }
        return false;
    }

    public ulong? GetExclusiveTarget(in CombatFrame frame)
    {
        if (!Applies(in frame))
            return null;

        var playerId = frame.Player.ObjectId;
        for (var r = 0; r < _spec.StatusPairs.Count; r++)
        {
            var rule = _spec.StatusPairs[r];
            if (rule.MatchedDirective != TargetDirectiveKind.Exclusive)
                continue;
            if (!TryFindPlayerStatusOffset(in frame, rule.PlayerStatusStart, rule.RangeLen, out var offset))
                continue;

            var wantedEnemyStatus = rule.EnemyStatusStart + offset;
            ulong? bestId = null;
            foreach (ref readonly var status in frame.Statuses.Span)
            {
                var targetId = status.TargetObjectId;
                if (targetId == 0 || targetId == playerId || status.StatusId != wantedEnemyStatus)
                    continue;

                if (!TargetSelection.TryFindEntity(frame, targetId, out var entity)
                    || entity.IsDead == true
                    || entity.CurrentHp == 0
                    || (rule.ExcludeAtOneHp && entity.CurrentHp == 1))
                {
                    continue;
                }

                if (bestId is null || targetId < bestId.Value)
                    bestId = targetId;
            }

            if (bestId.HasValue)
                return bestId;
        }

        for (var r = 0; r < _spec.NameOrderRules.Count; r++)
        {
            var rule = _spec.NameOrderRules[r];
            if (!TryGetFirstNameId(rule, frame.Header.TerritoryId, out var firstNameId))
                continue;

            ulong? best = null;
            var bestNameId = firstNameId + rule.CrewSize;
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (entity.ObjectId == 0 || entity.IsDead == true || entity.CurrentHp == 0
                    || MatchCrewNameId(in entity, firstNameId, rule.CrewSize) is not { } nameId)
                {
                    continue;
                }

                if (nameId < bestNameId || (nameId == bestNameId && entity.ObjectId < best))
                    (best, bestNameId) = (entity.ObjectId, nameId);
            }

            if (best.HasValue)
                return best;
        }

        return null;
    }

    public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate)
    {
        if (!Applies(in frame))
            return 0;

        for (var r = 0; r < _spec.StatusPairs.Count; r++)
        {
            var rule = _spec.StatusPairs[r];
            if (TryFindPlayerStatusOffset(in frame, rule.PlayerStatusStart, rule.RangeLen, out var offset))
            {
                if (FrameQuery.HasStatus(in frame, candidate.ObjectId, rule.EnemyStatusStart + offset))
                    return 1;
                return rule.UnmatchedWhenActive == TargetDirectiveKind.Forbidden ? null : 0;
            }

            if (rule.ExcludeWhenInactive
                && HasAnyStatusInRange(in frame, candidate.ObjectId, rule.EnemyStatusStart, rule.RangeLen))
            {
                return null;
            }
        }

        for (var r = 0; r < _spec.StatusToDataIdCellRules.Count; r++)
        {
            var rule = _spec.StatusToDataIdCellRules[r];
            var isProximity = rule.ProximityAddDataId != 0u && candidate.DataId == rule.ProximityAddDataId;
            var pairIdx = IndexOfDataId(rule.PairedDataIds, candidate.DataId);
            if (!isProximity && pairIdx < 0)
                continue;

            var playerId = frame.Player.ObjectId;
            if (rule.BypassAllPlayerStatusId != 0u
                && FrameQuery.HasStatus(in frame, playerId, rule.BypassAllPlayerStatusId))
            {
                return isProximity ? null : 0;
            }

            var hasAssignment = TryFindPlayerStatusOffset(
                in frame,
                rule.PlayerStatusStart,
                (uint)rule.PairedDataIds.Length,
                out var assignmentOffset);

            if (isProximity)
            {
                return hasAssignment
                    && IsInAssignedCell(in frame, in candidate, rule.PairedDataIds[assignmentOffset], rule.ProximityRangeYalms)
                    ? rule.ProximityAddPriority
                    : null;
            }

            if (hasAssignment)
                return assignmentOffset == (uint)pairIdx ? 0 : null;

            // 开场未分配状态前：若处刑人尚未带捉拿标记可攻击，已带标记则等待自身状态或破狱。
            if (pairIdx < rule.EnemyCaptorStatusIds.Length
                && rule.EnemyCaptorStatusIds[pairIdx] != 0u
                && FrameQuery.HasStatus(in frame, candidate.ObjectId, rule.EnemyCaptorStatusIds[pairIdx]))
            {
                return null;
            }

            return 0;
        }

        int? directPriority = null;
        var matchedReplacementAdd = false;
        for (var r = 0; r < _spec.DataIdRules.Count; r++)
        {
            var rule = _spec.DataIdRules[r];
            if (IsReplacementAdd(in frame, rule, candidate.DataId))
                matchedReplacementAdd = true;
            if (directPriority.HasValue || candidate.DataId != rule.DataId)
                continue;

            if (rule.ExcludeAtOneHp && candidate.CurrentHp == 1)
                return null;
            if (rule.ExcludeIfTargetHasStatusId != 0u
                && FrameQuery.HasStatus(in frame, candidate.ObjectId, rule.ExcludeIfTargetHasStatusId))
            {
                return null;
            }
            if (rule.RequirePlayerStatusId != 0u
                && !FrameQuery.HasStatus(in frame, frame.Player.ObjectId, rule.RequirePlayerStatusId))
            {
                return null;
            }

            directPriority = rule.Priority;
        }

        if (directPriority is { } resolvedPriority)
            return matchedReplacementAdd ? Math.Max(resolvedPriority, 1) : resolvedPriority;
        if (matchedReplacementAdd)
            return 1;

        return 0;
    }

    public bool BypassStatusDamageGate(in CombatFrame frame, in EntitySnapshot candidate)
    {
        if (!Applies(in frame))
            return false;

        for (var r = 0; r < _spec.StatusPairs.Count; r++)
        {
            var rule = _spec.StatusPairs[r];
            if (!rule.BypassStatusDamageGate)
                continue;
            if (TryFindPlayerStatusOffset(in frame, rule.PlayerStatusStart, rule.RangeLen, out var offset)
                && FrameQuery.HasStatus(in frame, candidate.ObjectId, rule.EnemyStatusStart + offset))
            {
                return true;
            }
        }

        for (var r = 0; r < _spec.StatusToDataIdCellRules.Count; r++)
        {
            var rule = _spec.StatusToDataIdCellRules[r];
            if (!rule.BypassStatusDamageGateForMatched)
                continue;

            var isProximity = rule.ProximityAddDataId != 0u && candidate.DataId == rule.ProximityAddDataId;
            var pairIdx = IndexOfDataId(rule.PairedDataIds, candidate.DataId);
            if (!isProximity && pairIdx < 0)
                continue;

            var playerId = frame.Player.ObjectId;
            if (rule.BypassAllPlayerStatusId != 0u
                && FrameQuery.HasStatus(in frame, playerId, rule.BypassAllPlayerStatusId))
            {
                return true;
            }

            if (!TryFindPlayerStatusOffset(in frame, rule.PlayerStatusStart, (uint)rule.PairedDataIds.Length, out var assignmentOffset))
                continue;

            if (isProximity)
                return IsInAssignedCell(in frame, in candidate, rule.PairedDataIds[assignmentOffset], rule.ProximityRangeYalms);

            return assignmentOffset == (uint)pairIdx;
        }

        for (var r = 0; r < _spec.DataIdRules.Count; r++)
        {
            var rule = _spec.DataIdRules[r];
            if (!rule.BypassStatusDamageGate || candidate.DataId != rule.DataId)
                continue;
            if (rule.ExcludeAtOneHp && candidate.CurrentHp == 1)
                continue;
            if (rule.ExcludeIfTargetHasStatusId != 0u
                && FrameQuery.HasStatus(in frame, candidate.ObjectId, rule.ExcludeIfTargetHasStatusId))
            {
                continue;
            }
            if (rule.RequirePlayerStatusId != 0u
                && !FrameQuery.HasStatus(in frame, frame.Player.ObjectId, rule.RequirePlayerStatusId))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private bool Applies(in CombatFrame frame) =>
        _spec.Scopes.Length == 0 && _scriptTerritoryId != 0
            ? _scriptTerritoryId == frame.Header.TerritoryId
            : _spec.MatchesScope(frame.Header.TerritoryId, frame.Encounter.ContentId);

    private static bool TryFindPlayerStatusOffset(in CombatFrame frame, uint startId, uint rangeLen, out uint offset)
    {
        offset = 0u;
        var playerId = frame.Player.ObjectId;
        if (playerId == 0UL || startId == 0u || rangeLen == 0u)
            return false;

        for (uint off = 0; off < rangeLen; off++)
        {
            if (FrameQuery.HasStatus(in frame, playerId, startId + off))
            {
                offset = off;
                return true;
            }
        }
        return false;
    }

    private static bool HasAnyStatusInRange(in CombatFrame frame, ulong objectId, uint startId, uint rangeLen)
    {
        if (objectId == 0UL || startId == 0u || rangeLen == 0u)
            return false;

        for (uint off = 0; off < rangeLen; off++)
        {
            if (FrameQuery.HasStatus(in frame, objectId, startId + off))
                return true;
        }
        return false;
    }

    private static bool TryGetFirstNameId(BattleNpcNameOrderRule rule, uint territoryId, out uint firstNameId)
    {
        var map = rule.TerritoryFirstNameIds;
        for (var i = 0; i < map.Length; i++)
        {
            if (map[i].TerritoryId == territoryId)
            {
                firstNameId = map[i].FirstNameId;
                return true;
            }
        }

        firstNameId = 0u;
        return false;
    }

    private static uint? MatchCrewNameId(in EntitySnapshot entity, uint firstNameId, uint crewSize) =>
        entity.Category is CombatEntityCategory.Hostile or CombatEntityCategory.Friendly
        && entity.BattleNpcNameId is { } nameId
        && nameId >= firstNameId
        && nameId < firstNameId + crewSize
            ? nameId
            : null;

    private static int IndexOfDataId(uint[] dataIds, uint target)
    {
        for (var i = 0; i < dataIds.Length; i++)
        {
            if (dataIds[i] == target)
                return i;
        }
        return -1;
    }

    private static bool IsInAssignedCell(in CombatFrame frame, in EntitySnapshot hellmaker, uint pairedDataId, float rangeYalms)
    {
        // 刑具没有分配状态，用对应处刑人的位置区分同场多只刑具，玩家走位时归属不变。
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.DataId == pairedDataId
                && entity.IsDead == false
                && FrameQuery.HitboxDistanceYalms(entity, hellmaker) is { } dist
                && dist <= rangeYalms)
            {
                return true;
            }
        }
        return false;
    }
}

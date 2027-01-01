using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Modules;

namespace AEAssist4.TargetSelector;

// 在已有帧快照上做线性匹配和选优，工作表复用且只在框架线程使用。
internal sealed partial class EnemyTargetRanker(IEnumerable<IDutyTargetRule> dutyRules, Func<ulong, uint, bool>? canAttackUnflaggedBattleNpc = null)
{
    private const float SelectionRangeYalms = 30f;
    internal const float NearestHysteresisYalms = 1.5f;
    private const float MeleeEffectiveRangeYalms = 3.5f;
    private const float RangedEffectiveRangeYalms = 25f;
    private const long TimelineFocusPriorityBoost = 100L;
    internal const long StatusMatchedPriorityBoost = 200L;
    internal const long TimelineTargetDriftToleranceMs = 2_000L;

    private readonly Dictionary<uint, IDutyTargetRule[]> _dutyRules = dutyRules
        .SelectMany(rule => rule.TerritoryIds.Select(territoryId => (territoryId, rule)))
        .GroupBy(entry => entry.territoryId, entry => entry.rule)
        .ToDictionary(group => group.Key, group => group.ToArray());

    // 与生产帧分区容量一致：不会为了给敌人补齐血量而逐个线扫实体快照。
    private readonly HashSet<ulong> _listed = new(64);
    private readonly HashSet<ulong> _blocked = new(16);
    private readonly List<TimelineTarget> _activeTimelineFocusTargets = new(8);
    private readonly EntitySnapshot[] _enemies = new EntitySnapshot[256];
    private readonly EntitySnapshot[] _excluded = new EntitySnapshot[256];
    private readonly AoeTargetCandidate[] _candidates = new AoeTargetCandidate[256];

    public EntitySnapshot? Pick(in CombatFrame frame, TargetSelectorSettings settings, bool preserveCurrent) =>
        Pick(frame, settings, preserveCurrent, out _);

    public EntitySnapshot? Pick(in CombatFrame frame, TargetSelectorSettings settings, bool preserveCurrent,
        out AoeTargetingDecision aoeDecision, IAoeTargetingProvider? aoe = null, long epoch = 0,
        IReadOnlySet<ulong>? excludedTargets = null, SmartTargetContext? targetingContext = null, bool treasureHuntOnly = false,
        ulong? automaticTargetId = null, IReadOnlyList<TimelineTarget>? timelineTargets = null,
        TargetSelectorPriority? priorityOverride = null, IReadOnlySet<ulong>? blockedTargets = null,
        IReadOnlySet<ulong>? parriedTargets = null, IReadOnlySet<ulong>? preferredTargets = null,
        bool suppressTimelineFocusOverride = false) =>
        Pick(frame, settings, preserveCurrent, out aoeDecision, out _, aoe, epoch, excludedTargets, targetingContext,
            treasureHuntOnly, automaticTargetId, timelineTargets, priorityOverride, blockedTargets, parriedTargets,
            preferredTargets, suppressTimelineFocusOverride);

    public EntitySnapshot? Pick(in CombatFrame frame, TargetSelectorSettings settings, bool preserveCurrent,
        out AoeTargetingDecision aoeDecision, out IDutyTargetRule? triggeredDutyRule, IAoeTargetingProvider? aoe = null, long epoch = 0,
        IReadOnlySet<ulong>? excludedTargets = null, SmartTargetContext? targetingContext = null, bool treasureHuntOnly = false,
        ulong? automaticTargetId = null, IReadOnlyList<TimelineTarget>? timelineTargets = null,
        TargetSelectorPriority? priorityOverride = null, IReadOnlySet<ulong>? blockedTargets = null,
        IReadOnlySet<ulong>? parriedTargets = null, IReadOnlySet<ulong>? preferredTargets = null,
        bool suppressTimelineFocusOverride = false, IDutyTargetRule? lockedTargetReplacementRule = null,
        bool scriptedTargetsOnly = false, bool allowBossAcquisition = false)
    {
        aoeDecision = default;
        triggeredDutyRule = null;
        var context = targetingContext ?? SmartTargetContext.Resolve(frame);
        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;
        var enemyList = frame.EnemyList;
        var ordinaryField = context.Scene == SmartTargetScene.Field;
        var fieldTreasureHuntArea = SmartTargetContext.IsFieldTreasureHuntArea(frame);
        var inActiveFixedDuty = context.Scene == SmartTargetScene.Fixed
            && frame.Encounter is { IsDutyStarted: not false, DutyState: not DutyState.Complete };
        var inDutyCombat = inActiveFixedDuty && inCombat;
        var allowBossArenaUnlisted = inDutyCombat
            && !fieldTreasureHuntArea
            && frame.Encounter.InBossBattle == true
            && frame.Encounter.IsDungeon != true
            && !HasOtherAlliancePlayers(frame);
        if (ordinaryField && settings.ExcludeTrainingDummies && (!enemyList.IsAvailable || enemyList.Entries.IsEmpty))
            return null;

        var restrictToList = enemyList.IsAvailable && (inCombat || !enemyList.Entries.IsEmpty);
        TryGetRules(frame.Header.TerritoryId, out var rules);
        var exclusiveTarget = GetExclusiveTarget(rules, frame, out var exclusiveRule);
        IDutyTargetRule? anyExcludingRule = null;

        _listed.Clear();
        if (restrictToList)
            foreach (ref readonly var entry in enemyList.Entries.Span)
                _listed.Add(entry.ObjectId);

        IReadOnlySet<ulong> blocked;
        if (blockedTargets is not null)
        {
            blocked = blockedTargets;
        }
        else
        {
            _blocked.Clear();
            foreach (ref readonly var entry in frame.BlockedTargets.Span)
                if (entry.ExpiresAtMs > frame.Header.SampledAtMs)
                    _blocked.Add(entry.ObjectId);
            blocked = _blocked;
        }

        _activeTimelineFocusTargets.Clear();
        if (timelineTargets is { Count: > 0 })
        {
            var combatElapsedMs = frame.Encounter.CombatElapsedMs;
            for (var t = 0; t < timelineTargets.Count; t++)
            {
                var target = timelineTargets[t];
                if (target.Role == TimelineTargetRole.Focus && IsTimelineTargetActive(target, combatElapsedMs))
                    _activeTimelineFocusTargets.Add(target);
            }
        }

        var entities = frame.Entities.Span;
        var current = frame.CurrentTarget.ObjectId ?? 0;
        var keepCurrent = settings.KeepCurrentTarget && current != 0;
        var allowUnengaged = context.Scene == SmartTargetScene.DeepDungeon && settings.AllowUnengagedInDeepDungeon;
        var fallbackIndex = -1;
        float? currentFallbackDistance = null;
        (float Distance, bool NotCurrent, ulong ObjectId) fallbackRank = default;
        var bestIndex = -1;
        (int Parry, long RuleDuty, long BoostPriority, int AttackMarker, int Activity, double Score, bool Current, float Distance, ulong ObjectOrder) bestRank = default;
        var hasCurrentCandidate = false;
        var currentDistance = 0f;
        (int Parry, long RuleDuty, long BoostPriority, int AttackMarker, int Activity, double Score, bool Current, float Distance, ulong ObjectOrder) currentRank = default;
        var priority = priorityOverride ?? (context.Scene switch
        {
            SmartTargetScene.Fixed => settings.Priority,
            SmartTargetScene.Fate => TargetSelectorPriority.LowestCurrentHp,
            _ => TargetSelectorPriority.Nearest
        });
        var enemyCount = 0;
        var excludedCount = 0;
        var candidateCount = 0;
        var canUseAoe = aoe is not null && CanScoreAoe(frame);
        (long RuleDuty, long BoostPriority) candidatePriority = (long.MinValue, long.MinValue);
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            var id = entity.ObjectId;
            if (id == 0)
                continue;

            var other = id != frame.Player.ObjectId;
            var hostile = other && entity.Category == CombatEntityCategory.Hostile && entity.IsHostile == true;
            var mechanicTarget = other && entity.Category is CombatEntityCategory.Friendly or CombatEntityCategory.Hostile
                && IsMechanicTarget(rules, frame, entity);
            var alive = entity.IsDead == false && entity.CurrentHp != 0 && entity.IsTargetable == true;
            var onEnemyList = _listed.Contains(id);
            var attackableNpc = !scriptedTargetsOnly && other && inDutyCombat && !fieldTreasureHuntArea && (!hostile || !onEnemyList) && !mechanicTarget && alive
                && entity is { Category: CombatEntityCategory.Friendly or CombatEntityCategory.Hostile, BattleNpcNameId: not null, CurrentHp: > 1 }
                && canAttackUnflaggedBattleNpc?.Invoke(id, entity.DataId) == true;
            var unlistedAttackableNpc = attackableNpc && !onEnemyList;
            var canSelect = hostile || mechanicTarget || unlistedAttackableNpc;
            var isParried = parriedTargets?.Contains(id) == true;
            var excluded = entity.IsInvincible || blocked.Contains(id)
                || entity.CurrentHp == 1
                || excludedTargets?.Contains(id) == true;
            if (id == current)
            {
                // 保留玩家选中的队友、友方或交互物，也不为它们推送AoE建议。
                if (!canSelect && automaticTargetId != id)
                    return null;
                // 手动点选保留仅适用于存活、可伤且未被副本规则排除或定向格挡的目标，不阻塞强制转火。
                if (preserveCurrent && alive && !excluded && !isParried && TryGetDutyPriority(rules, frame, entity, out _, out _, out _))
                    keepCurrent = true;
            }

            if ((!hostile && !mechanicTarget && !attackableNpc) || !alive)
                continue;
            // 四人本等固定副本中，即使本地玩家尚未进战（如 NPC 队友先行接敌），正在与小队交战的敌对单位也应纳入候选；
            // 24 人大型任务中正在与其他联盟玩家交战的敌人同样应在脱战优先排序中高于未开怪目标。
            var partyCombatTarget = inActiveFixedDuty && !onEnemyList && hostile && entity.InCombat == true
                && IsPartyTarget(frame, entity.CurrentTargetObjectId);
            var allianceCombatTarget = inActiveFixedDuty && !fieldTreasureHuntArea && !onEnemyList && hostile && entity.InCombat == true
                && !partyCombatTarget && IsAlliancePlayerTarget(frame, entity.CurrentTargetObjectId);
            var friendlyNpcCombatTarget = inDutyCombat && !fieldTreasureHuntArea && !onEnemyList && hostile
                && entity.InCombat == true
                && IsFriendlyBattleNpcTarget(frame, entity.CurrentTargetObjectId);
            var bossArenaUnlistedTarget = allowBossArenaUnlisted && !onEnemyList && hostile;
            var treasureEnemy = SmartTargetContext.IsFieldTreasureHuntEnemy(frame, entity);
            var preDutyExcluded = excluded
                || settings.ExcludeTrainingDummies && entity.IsDummy == true
                || exclusiveTarget is { } required && id != required
                || !treasureEnemy && treasureHuntOnly;
            if (!preDutyExcluded && !treasureEnemy && !context.Allows(frame, entity))
            {
                // 未进战的敌人仅作为硬目标备选，仍从 AoE 选优中排除。
                if (allowUnengaged && !keepCurrent && bestIndex < 0
                    && UnengagedDistance(frame, entity) is { } idleDistance
                    && TryGetDutyPriority(rules, frame, entity, out _, out _, out _))
                {
                    if (id == current)
                        currentFallbackDistance = idleDistance;
                    var idleRank = (idleDistance, id != current, id);
                    if (fallbackIndex < 0 || idleRank.CompareTo(fallbackRank) < 0)
                    {
                        fallbackIndex = i;
                        fallbackRank = idleRank;
                    }
                }
                preDutyExcluded = true;
            }
            long ruleDutyPriority = 0;
            IDutyTargetRule? excludingRule = null;
            if (preDutyExcluded || !TryGetDutyPriority(rules, frame, entity, out ruleDutyPriority, out _, out excludingRule))
            {
                if (!preDutyExcluded)
                    anyExcludingRule ??= excludingRule;
                if (canUseAoe && excludedCount < _excluded.Length)
                    _excluded[excludedCount++] = entity;
                else
                    canUseAoe = false;
                continue;
            }
            long boostPriority = 0;
            if (!scriptedTargetsOnly && preferredTargets is { Count: > 0 } && preferredTargets.Contains(id))
                boostPriority += StatusMatchedPriorityBoost;
            if (_activeTimelineFocusTargets.Count > 0 && !(suppressTimelineFocusOverride && current != 0))
                boostPriority += GetTimelineTargetPriority(_activeTimelineFocusTargets, in entity);
            if (scriptedTargetsOnly && _scriptBlueprint is not null && _scriptTerritoryId == frame.Header.TerritoryId
                && _scriptBlueprint.TryFindOid(entity.DataId, out var fact))
            {
                if (fact.PriorityHint > 0)
                    ruleDutyPriority += fact.PriorityHint;
                else if (fact.IsBoss && allowBossAcquisition && inCombat && timelineTargets is not { Count: > 0 })
                    ruleDutyPriority++;
            }
            if (canUseAoe && enemyCount < _enemies.Length)
                _enemies[enemyCount++] = entity;
            else
                canUseAoe = false;

            // 仇恨列表限制自动锁定的主目标。已经通过副本规则的敌人仍可被溅射命中。
            // 野外挖宝触发无 ContentId 的副本绑定时，非宝箱怪同样受仇恨列表约束，避免收尾、间隙或列表不可用时误切野怪。
            if (!canSelect
                || ordinaryField && !onEnemyList && !SmartTargetContext.CanSelectUnlistedFieldTarget(frame, entity)
                || !treasureEnemy && !mechanicTarget && !unlistedAttackableNpc && !partyCombatTarget
                    && !friendlyNpcCombatTarget && !bossArenaUnlistedTarget
                    && context.Scene == SmartTargetScene.Fixed
                    && (fieldTreasureHuntArea || restrictToList ? !onEnemyList : inCombat && entity.InCombat != true))
                continue;

            if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance
                || !float.IsFinite(distance) || distance > SelectionRangeYalms)
                continue;

            var score = scriptedTargetsOnly && priorityOverride is null ? 0d : Score(priority, entity, distance);
            var attackMarkerPriority = !scriptedTargetsOnly && settings.PrioritizeAttackMarkers && entity.AttackMarkerNumber is >= 1 and <= 8 and { } marker
                ? 9 - marker : 0;
            var activityPriority = scriptedTargetsOnly ? 0 : context.PriorityOf(frame, entity, onEnemyList);
            if (!scriptedTargetsOnly && !inCombat && inActiveFixedDuty)
            {
                if (partyCombatTarget || onEnemyList)
                    activityPriority += 2;
                else if (allianceCombatTarget)
                    activityPriority += 1;
            }
            else if (bossArenaUnlistedTarget && !partyCombatTarget && !friendlyNpcCombatTarget && entity.InCombat != true)
            {
                activityPriority -= 1;
            }
            // 可计入溅射的额外单位仍要通过敌对动作的准入条件，才能成为 AoE 主目标；
            // 副本内正在与小队交战的未入表敌人允许进入 AoE 候选，便于玩家建立群体仇恨前即选出最优溅射中心。
            var isAoeCandidate = canUseAoe
                && (!unlistedAttackableNpc || id == current)
                && (context.Scene != SmartTargetScene.DeepDungeon || id == current || hostile && (!enemyList.IsAvailable || onEnemyList));
            if (isAoeCandidate)
            {
                var entityPriority = (ruleDutyPriority, boostPriority);
                var priorityCompare = entityPriority.CompareTo(candidatePriority);
                if (priorityCompare > 0)
                {
                    candidatePriority = entityPriority;
                    candidateCount = 0;
                }

                if (priorityCompare >= 0)
                {
                    if (candidateCount < _candidates.Length)
                        _candidates[candidateCount++] = new(entity, score);
                    else
                        canUseAoe = false;
                }
            }
            // Restrict only the hard target after normal admission and AoE scoring.
            // AoE advice is independent of hard target selection.
            if (scriptedTargetsOnly && ruleDutyPriority <= 0 && boostPriority <= 0 && exclusiveTarget != id
                && (priorityOverride is null || timelineTargets is { Count: > 0 }))
                continue;
            if (keepCurrent && (!mechanicTarget || isParried || lockedTargetReplacementRule is null
                || !lockedTargetReplacementRule.IsMechanicTarget(in frame, in entity)))
                continue;

            // 同分时先保留当前目标。处于定向格挡扇区内的目标降权但不硬排除，避免单 Boss 战清掉唯一目标。
            var parryPriority = isParried ? -1 : 0;
            var rank = (parryPriority, ruleDutyPriority, boostPriority, attackMarkerPriority,
                activityPriority, score, id == current, context.Scene == SmartTargetScene.Fixed ? 0f : -distance, ulong.MaxValue - id);
            if (id == current)
            {
                hasCurrentCandidate = true;
                currentDistance = distance;
                currentRank = rank;
            }
            if (bestIndex >= 0 && rank.CompareTo(bestRank) <= 0)
                continue;
            bestIndex = i;
            bestRank = rank;
        }

        if (canUseAoe && candidateCount > 1 && enemyCount > 1)
        {
            var aoeContext = new AoeTargetingContext(_candidates.AsMemory(0, candidateCount), _enemies.AsMemory(0, enemyCount),
                _excluded.AsMemory(0, excludedCount), frame.CurrentTarget.ObjectId);
            var decision = aoe!.SelectAoeTarget(frame, aoeContext, epoch);
            if (decision.IsValid)
                for (var i = 0; i < candidateCount; i++)
                    if (_candidates[i].Entity.ObjectId == decision.ObjectId)
                    {
                        aoeDecision = decision;
                        break;
                    }
        }
        // 硬目标继续按用户和副本的优先级排序；AoE建议只供对应技能指定目标。
        if (keepCurrent && (lockedTargetReplacementRule is null || bestIndex < 0))
            return null;
        if (bestIndex < 0)
        {
            if (fallbackIndex < 0 || fallbackRank.ObjectId == current
                || currentFallbackDistance is { } previous && KeepNearest(frame.Player.Role, previous, fallbackRank.Distance))
                return null;
            return entities[fallbackIndex];
        }
        if (entities[bestIndex].ObjectId == current)
            return null;

        // 最近优先策略加入距离滞回，防止两个移动中的小怪距离微弱交错时高频来回切目标；
        // 若当前目标超出职业有效射程而新候选处于射程内，则立即切换。
        if ((!scriptedTargetsOnly || priorityOverride.HasValue) && priority == TargetSelectorPriority.Nearest
            && hasCurrentCandidate
            && bestRank.Parry == currentRank.Parry
            && bestRank.RuleDuty == currentRank.RuleDuty
            && bestRank.BoostPriority == currentRank.BoostPriority
            && bestRank.AttackMarker == currentRank.AttackMarker
            && bestRank.Activity == currentRank.Activity
            && KeepNearest(frame.Player.Role, currentDistance, (float)-bestRank.Score))
            return null;

        var selected = entities[bestIndex];
        if (rules is not null)
        {
            if (exclusiveTarget is { } requiredId && selected.ObjectId == requiredId)
                triggeredDutyRule = exclusiveRule;
            else if (IsMechanicTarget(rules, frame, selected, out var mechanicRule))
                triggeredDutyRule = mechanicRule;
            else if (TryGetDutyPriority(rules, frame, selected, out var ruleDutyPriority, out var priorityRule, out _) && ruleDutyPriority != 0)
                triggeredDutyRule = priorityRule;
            else
                triggeredDutyRule = anyExcludingRule;
        }
        return selected;
    }

    public static bool CanScoreAoe(in CombatFrame frame) =>
        frame.Encounter is { InCombat: true, DutyState: DutyState.InProgress } && frame.Player.IsCasting != true;

    private static bool IsPartyTarget(in CombatFrame frame, ulong? targetId)
    {
        if (targetId is not > 0)
            return false;
        if (targetId == frame.Player.ObjectId)
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == targetId)
                return true;
        return false;
    }

    private static bool IsAlliancePlayerTarget(in CombatFrame frame, ulong? targetId) =>
        targetId is > 0 and var id
        && TargetSelection.TryFindEntity(frame, id, out var target)
        && target is { IsPlayerCharacter: true, Category: CombatEntityCategory.Friendly };

    private static bool HasOtherAlliancePlayers(in CombatFrame frame)
    {
        var selfId = frame.Player.ObjectId;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0UL || entity.ObjectId == selfId)
                continue;
            if (entity.IsAllianceMember == true
                || (entity.IsPlayerCharacter == true && entity.Category == CombatEntityCategory.Friendly))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsFriendlyBattleNpcTarget(in CombatFrame frame, ulong? targetId) =>
        targetId is > 0 and var id
        && TargetSelection.TryFindEntity(frame, id, out var target)
        && target is { Category: CombatEntityCategory.Friendly, IsPlayerCharacter: not true, ObjectKind: EntityObjectKind.BattleNpc };

    public bool IsAllowedByDuty(in CombatFrame frame, ulong objectId) =>
        !TryGetRules(frame.Header.TerritoryId, out var rules)
        || ((GetExclusiveTarget(rules, frame, out _) is not { } required || required == objectId)
            && TargetSelection.TryFindEntity(frame, objectId, out var entity)
            && TryGetDutyPriority(rules, frame, entity, out _, out _, out _));

    public ulong? GetExclusiveTarget(in CombatFrame frame) =>
        TryGetRules(frame.Header.TerritoryId, out var rules) ? GetExclusiveTarget(rules, frame, out _) : null;

    public IDutyTargetRule? GetLockedTargetReplacementRule(in CombatFrame frame)
    {
        if (TryGetRules(frame.Header.TerritoryId, out var rules))
            foreach (var rule in rules)
                if (rule.CanReplaceLockedTarget(in frame))
                    return rule;
        return null;
    }

    internal bool ShouldBypassStatusDamageGate(in CombatFrame frame, in EntitySnapshot candidate)
    {
        if (!TryGetRules(frame.Header.TerritoryId, out var rules))
            return false;
        for (var i = 0; i < rules.Length; i++)
        {
            if (rules[i].BypassStatusDamageGate(in frame, in candidate))
                return true;
        }
        return false;
    }

    internal static bool IsTimelineTargetActiveForSelector(TimelineTarget target, long? combatElapsedMs) =>
        IsTimelineTargetActive(target, combatElapsedMs);

    internal bool IsMechanicTargetEntity(in CombatFrame frame, in EntitySnapshot entity) =>
        TryGetRules(frame.Header.TerritoryId, out var rules) && IsMechanicTarget(rules, frame, entity);

    private static ulong? GetExclusiveTarget(IDutyTargetRule[]? rules, in CombatFrame frame, out IDutyTargetRule? matchedRule)
    {
        if (rules is not null)
            foreach (var rule in rules)
                if (rule.GetExclusiveTarget(frame) is { } target)
                {
                    matchedRule = rule;
                    return target;
                }
        matchedRule = null;
        return null;
    }

    private static bool IsMechanicTarget(IDutyTargetRule[]? rules, in CombatFrame frame, in EntitySnapshot entity) =>
        IsMechanicTarget(rules, frame, entity, out _);

    private static bool IsMechanicTarget(IDutyTargetRule[]? rules, in CombatFrame frame, in EntitySnapshot entity, out IDutyTargetRule? matchedRule)
    {
        if (rules is not null)
            foreach (var rule in rules)
                if (rule.IsMechanicTarget(frame, entity))
                {
                    matchedRule = rule;
                    return true;
                }
        matchedRule = null;
        return false;
    }

    private static bool TryGetDutyPriority(
        IDutyTargetRule[]? rules,
        in CombatFrame frame,
        in EntitySnapshot entity,
        out long priority,
        out IDutyTargetRule? nonZeroRule,
        out IDutyTargetRule? excludingRule)
    {
        priority = 0;
        nonZeroRule = null;
        excludingRule = null;
        if (rules is not null)
            foreach (var rule in rules)
            {
                if (rule.GetPriority(frame, entity) is not { } value)
                {
                    excludingRule = rule;
                    return false;
                }
                if (value != 0 && nonZeroRule is null)
                    nonZeroRule = rule;
                priority += value;
            }
        return true;
    }

    private static long GetTimelineTargetPriority(List<TimelineTarget> activeFocusTargets, in EntitySnapshot entity)
    {
        for (var i = 0; i < activeFocusTargets.Count; i++)
        {
            var target = activeFocusTargets[i];
            var matched = target.ObjectId != 0
                ? target.ObjectId == entity.ObjectId
                : target.DataId == entity.DataId
                  && (target.BnpcNameId is null || target.BnpcNameId == entity.BattleNpcNameId);
            if (matched)
                return TimelineFocusPriorityBoost;
        }
        return 0L;
    }

    // 仅在目标声明的存活期与可选中区间内提权（带 ±2s 战斗节奏漂移容差）；未声明边界的条目保持常驻生效。
    private static bool IsTimelineTargetActive(TimelineTarget target, long? combatElapsedMs)
    {
        var targetable = target.Targetable;
        if (target.SpawnMs == 0 && target.DespawnMs is null && targetable.Count == 0)
            return true;

        if (combatElapsedMs is not { } nowMs)
            return false;

        if (nowMs < target.SpawnMs - TimelineTargetDriftToleranceMs)
            return false;
        if (target.DespawnMs is { } despawnMs && nowMs > despawnMs + TimelineTargetDriftToleranceMs)
            return false;

        if (targetable.Count == 0)
            return true;

        for (var i = 0; i < targetable.Count; i++)
        {
            var interval = targetable[i];
            if (nowMs >= interval.StartMs - TimelineTargetDriftToleranceMs
                && nowMs <= interval.EndMs + TimelineTargetDriftToleranceMs)
            {
                return true;
            }
        }

        return false;
    }

    // 选中与保留备选目标共用同一条件，进战状态未知时不主动拉怪。
    internal static float? UnengagedDistance(in CombatFrame frame, in EntitySnapshot entity) =>
        entity is { InCombat: false, Category: CombatEntityCategory.Hostile, IsHostile: true,
                IsDead: false, IsTargetable: true, CurrentHp: not (0 or 1) }
            && FrameQuery.HitboxDistanceYalms(frame.Player, entity) is { } distance
            && float.IsFinite(distance) && distance <= SelectionRangeYalms ? distance : null;

    private static bool KeepNearest(JobRole? role, float currentDistance, float bestDistance)
    {
        var roleRange = EffectiveRoleRangeYalms(role);
        var bestBringsIntoRange = roleRange > 0f && currentDistance > roleRange && bestDistance <= roleRange;
        return !bestBringsIntoRange && currentDistance - bestDistance < NearestHysteresisYalms;
    }

    private static float EffectiveRoleRangeYalms(JobRole? role) => role switch
    {
        JobRole.Tank or JobRole.MeleeDps => MeleeEffectiveRangeYalms,
        JobRole.RangedDps or JobRole.Healer or JobRole.MagicDps => RangedEffectiveRangeYalms,
        _ => 0f
    };

    private static double Score(TargetSelectorPriority priority, in EntitySnapshot entity, float distance) => priority switch
    {
        TargetSelectorPriority.HighestMaxHp => entity.MaxHp is > 0 and { } maximum ? maximum : double.NegativeInfinity,
        TargetSelectorPriority.LowestMaxHp => entity.MaxHp is > 0 and { } maximum ? -(double)maximum : double.NegativeInfinity,
        TargetSelectorPriority.HighestCurrentHp => entity.CurrentHp is { } current ? current : double.NegativeInfinity,
        TargetSelectorPriority.LowestCurrentHp => entity.CurrentHp is { } current ? -(double)current : double.NegativeInfinity,
        _ => -distance
    };
}

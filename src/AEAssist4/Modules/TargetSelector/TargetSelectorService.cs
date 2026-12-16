using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;

namespace AEAssist4.TargetSelector;

// 按战斗帧评估 AoE 建议，按用户设置自动切换或清除硬目标。
[Service(typeof(ICombatFrameTargetSelector))]
internal sealed class TargetSelectorService(
    Configuration configuration,
    IMemApiTarget targets,
    IEnumerable<IDutyTargetRule> dutyRules,
    OnlineDataCenter? onlineData = null) : ICombatFrameTargetSelector
{
    private const long EvaluationIntervalMs = 150;
    private const long ManualSelectionHoldMs = 1_200;

    private readonly EnemyTargetRanker _ranker = new(dutyRules, targets.CanAttackUnflaggedBattleNpc);
    private readonly Func<IReadOnlySet<uint>?>? _invincibleStatus = onlineData is null ? null : () => onlineData.InvincibleStatus;
    private HashSet<ulong> _excludedTargets = [];
    private HashSet<ulong> _nextExcludedTargets = [];
    private HashSet<ulong> _blockedTargets = new(16);
    private HashSet<ulong> _nextBlockedTargets = new(16);
    private (uint TerritoryId, ulong RuntimeSessionId, ulong PlayerId)? _scope;
    private ulong? _observedTarget;
    private (ulong ObjectId, uint DataId)? _automaticTarget;
    private (bool AutoSelectEnabled, bool PrioritizeAttackMarkers, TargetSelectorPriority Priority,
        ushort? ActiveFateId, bool InDeepDungeon, bool WaitingForDuty) _strategy;
    private long _nextEvaluationAtMs;
    private long _preserveCurrentUntilMs;
    // AoE提供者是否在场。它在启用/暂停/停止/计划切换时会变，而"没有提供者"的那一帧
    // 仍然是一次评估——会把 `_nextEvaluationAtMs` 往后推 150ms。提供者刚上线的那一帧
    // 若被这段间隔压掉，首发 GCD 就用旧目标出手（机工 2870/2866 用例）。
    private (bool Available, long Epoch) _aoeProvider;
    private AoeTargetingDecision _aoeDecision;
    private int _aoeHostileCount;

    internal TargetSelectorService(Configuration configuration, IMemApiTarget targets, IEnumerable<IDutyTargetRule> dutyRules,
        Func<IReadOnlySet<uint>?> invincibleStatus) : this(configuration, targets, dutyRules)
        => _invincibleStatus = invincibleStatus;

    public bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId) =>
        TrySelectTarget(frame, null, 0, out selectedObjectId, out _);

    public bool TrySelectTarget(in CombatFrame frame, IAoeTargetingProvider? aoe, long epoch, out ulong selectedObjectId,
        out AoeTargetingDecision aoeDecision)
    {
        selectedObjectId = 0;
        aoeDecision = default;
        var inDeepDungeon = frame.Encounter.InDeepDungeon == true;
        // 通用副本等待起始圈解开。深层迷宫检查敌人自身的进战状态。
        var waitingForDuty = frame.Encounter.IsDutyStarted == false && !inDeepDungeon;
        var canScoreAoe = !waitingForDuty && aoe is not null && EnemyTargetRanker.CanScoreAoe(frame);
        if (configuration.TargetSelector is not { } settings
            || (!settings.Enabled && !canScoreAoe)
            || frame.Header.TerritoryId == 0
            || frame.Encounter.IsPvp != false
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown)
        {
            _scope = null;
            _blockedTargets.Clear();
            _aoeDecision = default;
            _aoeHostileCount = 0;
            return false;
        }

        var scope = (frame.Header.TerritoryId, frame.Header.RuntimeSessionId, frame.Player.ObjectId);
        var now = frame.Header.SampledAtMs;
        var current = frame.CurrentTarget.ObjectId;
        if (_scope != scope)
        {
            _scope = scope;
            _observedTarget = current;
            _automaticTarget = null;
            _nextEvaluationAtMs = now;
            _preserveCurrentUntilMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
        }
        else if (current != _observedTarget)
        {
            _observedTarget = current;
            _automaticTarget = null;
            _preserveCurrentUntilMs = current is > 0 ? now + ManualSelectionHoldMs : now;
            _nextEvaluationAtMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
        }

        if (waitingForDuty && !SmartTargetContext.IsFieldTreasureHuntArea(frame))
        {
            _nextEvaluationAtMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
            return false;
        }

        if (!settings.Enabled)
            _automaticTarget = null;

        var provider = (canScoreAoe, canScoreAoe ? epoch : 0);
        var strategy = (settings.Enabled, settings.PrioritizeAttackMarkers, settings.Priority,
            frame.Encounter.ActiveFateId, inDeepDungeon, waitingForDuty);
        if (provider != _aoeProvider || strategy != _strategy)
        {
            _aoeProvider = provider;
            _strategy = strategy;
            _nextEvaluationAtMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
        }

        if (settings.KeepCurrentTarget && current is > 0 && !canScoreAoe)
            return false;

        // 脱战且视野内没有任何敌对实体时，跳过全量 512 状态与 256 实体的排除扫描。
        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;
        var exclusionsChanged = false;
        if (inCombat || HasHostileEntity(frame.Entities.Span))
        {
            // 排除目标变化后立即重评硬目标和上一发 AoE 的覆盖范围。
            exclusionsChanged = RefreshExcludedTargets(frame, settings);
        }
        else if (_excludedTargets.Count > 0)
        {
            _excludedTargets.Clear();
            exclusionsChanged = true;
        }
        var blockedChanged = RefreshBlockedTargets(frame, now);
        var currentBlocked = !settings.KeepCurrentTarget && current is > 0 and var currentId && _blockedTargets.Contains(currentId);
        var aoeTargetBlocked = _aoeDecision.IsValid && _blockedTargets.Contains(_aoeDecision.ObjectId);
        var automaticTargetDisengaged = inDeepDungeon && !settings.KeepCurrentTarget
            && _automaticTarget is { } tracked && tracked.ObjectId == current && !IsEngaged(frame, tracked.ObjectId);
        var liveHostileCount = canScoreAoe ? CountLiveHostileEntities(frame.Entities.Span) : 0;
        var aoeDecisionStale = _aoeDecision.IsValid
            && (liveHostileCount < _aoeHostileCount
                || liveHostileCount <= 1
                || !IsCachedAoeActionReady(frame, _aoeDecision.ActionKey));
        // 副本状态、视线拒绝记忆、存活敌人数下降或原技能不再就绪可能在节流期内使当前目标或 AoE 决策失效。
        if (!exclusionsChanged && !blockedChanged && !currentBlocked && !aoeTargetBlocked && !automaticTargetDisengaged && !aoeDecisionStale && now < _nextEvaluationAtMs
            && (!_aoeDecision.IsValid
                || (!inDeepDungeon || IsEngaged(frame, _aoeDecision.ObjectId))
                    && _ranker.IsAllowedByDuty(frame, _aoeDecision.ObjectId)))
        {
            if (_aoeDecision.IsValid && TargetSelection.Admit(frame, _aoeDecision.ObjectId) == TargetAdmission.Admitted)
                aoeDecision = _aoeDecision;
            return false;
        }

        _nextEvaluationAtMs = now + EvaluationIntervalMs;
        _aoeDecision = default;
        _aoeHostileCount = 0;
        var context = SmartTargetContext.Resolve(frame);
        var ranked = _ranker.Pick(frame, settings, preserveCurrent: now < _preserveCurrentUntilMs,
            out aoeDecision, canScoreAoe ? aoe : null, epoch, _excludedTargets, context, treasureHuntOnly: waitingForDuty,
            automaticTargetId: _automaticTarget?.ObjectId);
        _aoeDecision = aoeDecision;
        _aoeHostileCount = aoeDecision.IsValid ? liveHostileCount : 0;
        if (!settings.Enabled)
            return false;

        if (ranked is not { } candidate)
        {
            // 没有替代目标时，只释放选择器自己留下的已被排除或超出活动范围的目标。
            if (settings.KeepCurrentTarget || _automaticTarget is not { } automatic || automatic.ObjectId != current)
                return false;

            var excluded = automaticTargetDisengaged || _excludedTargets.Contains(automatic.ObjectId)
                || _ranker.GetExclusiveTarget(frame) is { } required && required != automatic.ObjectId
                || context.Scene == SmartTargetScene.Field && frame.EnemyList.IsAvailable && !frame.EnemyList.Contains(automatic.ObjectId)
                    && (!TargetSelection.TryFindEntity(frame, automatic.ObjectId, out var fieldTarget)
                        || !SmartTargetContext.CanSelectUnlistedFieldTarget(frame, fieldTarget))
                || (context.Scene is SmartTargetScene.Fate or SmartTargetScene.Hunt
                    && TargetSelection.TryFindEntity(frame, automatic.ObjectId, out var entity)
                    && !SmartTargetContext.IsFieldTreasureHuntEnemy(frame, entity)
                    && !context.Allows(frame, entity));
            if (!excluded || !targets.TryClearTarget(automatic.ObjectId, automatic.DataId))
                return false;

            _observedTarget = null;
            _automaticTarget = null;
            if (CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Target,
                    "target.switch",
                    nameof(TargetSelectorService),
                    null,
                    CombatLog.Field("kind", "clear"),
                    CombatLog.Field("previousId", current ?? 0UL),
                    CombatLog.Field("selectedId", 0UL));
            }
            return true;
        }
        // 副本规则或客户端的攻击判定允许部分战斗 NPC 绕过敌对标志。
        var selected = candidate is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            ? targets.TrySetHostileTarget(candidate.ObjectId, candidate.DataId, current)
            : targets.TrySetMechanicTarget(candidate.ObjectId, candidate.DataId, current);
        if (!selected)
            return false;

        _observedTarget = selectedObjectId = candidate.ObjectId;
        _automaticTarget = (candidate.ObjectId, candidate.DataId);
        _preserveCurrentUntilMs = now;
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Target,
                "target.switch",
                nameof(TargetSelectorService),
                null,
                CombatLog.Field("kind", "select"),
                CombatLog.Field("previousId", current ?? 0UL),
                CombatLog.Field("selectedId", candidate.ObjectId),
                CombatLog.Field("dataId", candidate.DataId),
                CombatLog.Field("aoeValid", aoeDecision.IsValid));
        }
        return true;
    }

    private static bool IsEngaged(in CombatFrame frame, ulong objectId) =>
        TargetSelection.TryFindEntity(frame, objectId, out var entity) && entity.InCombat == true;

    private static bool IsCachedAoeActionReady(in CombatFrame frame, ActionCatalogKey actionKey)
    {
        if (string.IsNullOrEmpty(actionKey.Value) || FrameQuery.Action(frame, actionKey) is not { } state)
            return true;
        if (state.Availability != Availability.Available || state.IsUnlocked != true || state.IsResourceSufficient == false)
            return false;
        var gcdRemainingMs = Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        return state.CooldownRemainingMs is not > 0 || state.CooldownRemainingMs <= gcdRemainingMs + 50L;
    }

    private static int CountLiveHostileEntities(ReadOnlySpan<EntitySnapshot> entities)
    {
        var count = 0;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity is { ObjectId: > 0, Category: CombatEntityCategory.Hostile, IsHostile: true, IsDead: false, CurrentHp: not 0, IsTargetable: true })
                count++;
        }
        return count;
    }

    private static bool HasHostileEntity(ReadOnlySpan<EntitySnapshot> entities)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true)
                return true;
        }
        return false;
    }

    private bool RefreshExcludedTargets(in CombatFrame frame, TargetSelectorSettings settings)
    {
        _nextExcludedTargets.Clear();
        if (_invincibleStatus?.Invoke() is { } statusIds)
            foreach (ref readonly var status in frame.Statuses.Span)
                if (statusIds.Contains(status.StatusId))
                    _nextExcludedTargets.Add(status.TargetObjectId);
        foreach (ref readonly var entity in frame.Entities.Span)
            if (entity.CurrentHp == 1 || settings.ExcludeIgnoreMarkedTargets && entity.HasIgnoreMarker
                || settings.ExcludeTrainingDummies && entity.IsDummy == true)
                _nextExcludedTargets.Add(entity.ObjectId);

        if (_excludedTargets.SetEquals(_nextExcludedTargets))
            return false;

        (_excludedTargets, _nextExcludedTargets) = (_nextExcludedTargets, _excludedTargets);
        return true;
    }

    private bool RefreshBlockedTargets(in CombatFrame frame, long now)
    {
        _nextBlockedTargets.Clear();
        foreach (ref readonly var entry in frame.BlockedTargets.Span)
            if (entry.ExpiresAtMs > now)
                _nextBlockedTargets.Add(entry.ObjectId);

        if (_blockedTargets.SetEquals(_nextBlockedTargets))
            return false;

        (_blockedTargets, _nextBlockedTargets) = (_nextBlockedTargets, _blockedTargets);
        return true;
    }
}

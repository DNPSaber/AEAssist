using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>校验解析后的动作 ID 是否属于指定坦克动作条目的合法升级或替换形态。</summary>
public delegate bool TankActionAcceptPredicate(ActionCatalogEntry entry, uint resolvedId);

/// <summary>迷宫道中自动拉怪与补仇恨所需的坦克职业动作及射程配置。</summary>
public readonly record struct TankEnmitySpec(
    JobId JobId,
    byte MinLevel,
    byte MaxLevel,
    string AutoPullSettingKey,
    ActionCatalogEntry Melee,
    ActionCatalogEntry Ranged,
    byte RangedLevel,
    ActionCatalogEntry AreaFirst,
    ActionCatalogEntry AreaSecond,
    ActionCatalogEntry Provoke,
    float MeleeRange,
    float RangedReach,
    float ProvokeRange,
    float CircleRadius,
    TankActionAcceptPredicate Accepts,
    uint ChannelGuardStatusId = 0,
    ActionCatalogKey? ChannelActionKey = null);

/// <summary>迷宫道中全坦克共用的开怪拉怪与一仇补仇恨查询（零堆分配）。</summary>
public static class TankDungeonEnmity
{
    private const long ProvokeDebounceMs = 650;

    /// <summary>在拉怪阶段优先使用近身范围 GCD 或远程投掷开怪，其次在可用能力技窗口补挑衅。</summary>
    public static ResolverResult Pull(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec)
    {
        if (HoldIfChanneling(frame, in spec) is { } channelHold)
            return channelHold;

        if (!Enabled(frame, context, in spec)
            || !RoutineGuard.TryActiveLevel(frame, spec.JobId, spec.MinLevel, spec.MaxLevel, out var level))
        {
            return ResolverResult.NoDecision;
        }

        if (frame.ExecutionWindow.CanSubmitGcd && PickGcd(frame, level, in spec) is { Outcome: ResolverOutcome.Execute } attack)
            return attack;

        return frame.ExecutionWindow.CanSubmitOgcd || frame.ExecutionWindow.CanSubmitIdleOgcd
            ? PickProvoke(frame, in spec)
            : ResolverResult.NoDecision;
    }

    /// <summary>在道中 GCD 阶段挑选近身范围技、远程开怪技或近战单体技维持一仇。</summary>
    public static ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec) =>
        HoldIfChanneling(frame, in spec) is { } channelHold
            ? channelHold
            : Enabled(frame, context, in spec)
              && RoutineGuard.TryActiveLevel(frame, spec.JobId, spec.MinLevel, spec.MaxLevel, out var level)
                ? PickGcd(frame, level, in spec)
                : ResolverResult.NoDecision;

    /// <summary>在脱离 GCD 的空闲能力技窗口对超出远程射程的失仇敌人施放挑衅。</summary>
    public static ResolverResult IdleOgcd(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec) =>
        HoldIfChanneling(frame, in spec) is { } channelHold
            ? channelHold
            : frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false }
                ? PickOgcd(frame, context, in spec, beyondRanged: true)
                : ResolverResult.NoDecision;

    /// <summary>在常规能力技窗口对未持有一仇的迷宫小怪补挑衅。</summary>
    public static ResolverResult Ogcd(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec) =>
        HoldIfChanneling(frame, in spec) is { } channelHold
            ? channelHold
            : PickOgcd(frame, context, in spec, beyondRanged: false);

    private static ResolverResult? HoldIfChanneling(ICombatFrame frame, in TankEnmitySpec spec)
    {
        if (spec.ChannelGuardStatusId == 0)
            return null;

        return spec.ChannelActionKey is { } channelActionKey
            ? ChannelGuard.HoldIfChannelingOrStarting(frame, spec.ChannelGuardStatusId, channelActionKey)
            : ChannelGuard.HoldIfChanneling(frame, spec.ChannelGuardStatusId);
    }

    /// <summary>当自动拉怪开启时，返回已持有一仇的最近合法迷宫小怪，作为无显式目标时的攻击回退。</summary>
    public static EntitySnapshot? OwnedTarget(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec)
    {
        if (!Enabled(frame, context, in spec) || !frame.EnemyList.IsAvailable)
            return null;

        EntitySnapshot? best = null;
        var bestDistance = float.PositiveInfinity;
        foreach (ref readonly var entry in frame.EnemyList.Entries.Span)
        {
            if (entry.HasTopEnmity != true || !TargetSelection.TryFindEntity(frame, entry.ObjectId, out var enemy)
                || enemy.IsInvincible || !TargetSelection.IsDungeonTrash(enemy)
                || TargetSelection.Admit(frame, entry.ObjectId) != TargetAdmission.Admitted
                || FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is not { } distance
                || !float.IsFinite(distance)
                || distance > bestDistance
                || (distance == bestDistance && best is { } previous && enemy.ObjectId >= previous.ObjectId))
            {
                continue;
            }

            best = enemy;
            bestDistance = distance;
        }

        return best;
    }

    private static ResolverResult PickOgcd(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec, bool beyondRanged)
    {
        if (!Enabled(frame, context, in spec)
            || !RoutineGuard.TryActiveLevel(frame, spec.JobId, spec.MinLevel, spec.MaxLevel, out var level))
        {
            return ResolverResult.NoDecision;
        }

        var provoke = PickProvoke(frame, in spec, beyondRanged);
        return beyondRanged && provoke.Outcome == ResolverOutcome.Execute && frame.ExecutionWindow.CanSubmitGcd
            && PickGcd(frame, level, in spec).Outcome == ResolverOutcome.Execute
            ? ResolverResult.NoDecision
            : provoke;
    }

    private static bool Enabled(ICombatFrame frame, ICallbackContext? context, in TankEnmitySpec spec) =>
        SettingQuery.ReadBoolOrDefault(context, spec.AutoPullSettingKey, false)
        && TargetSelection.IsDungeonTrashPhase(frame.Encounter);

    private static ResolverResult PickGcd(ICombatFrame frame, byte level, in TankEnmitySpec spec)
    {
        var area = AreaAction(frame, in spec);
        var canRanged = TargetedReady(frame, spec.Ranged, spec.Accepts);
        var canMelee = TargetedReady(frame, spec.Melee, spec.Accepts);
        if (area is null && !canRanged && !canMelee)
            return ResolverResult.NoDecision;

        var best = ResolverResult.NoDecision;
        (int Priority, bool Area, float Distance, ulong Id) bestRank = default;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy.IsInvincible || !TargetSelection.IsDungeonTrash(enemy))
                continue;

            var nearby = IsNearby(frame, enemy, spec.CircleRadius);
            var priority = Priority(frame, enemy, nearby);
            if (priority == 0 || priority < bestRank.Priority
                || FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is not { } distance || !float.IsFinite(distance)
                || TargetSelection.AdmitDungeonTrash(frame, enemy.ObjectId) != TargetAdmission.Admitted)
            {
                continue;
            }

            var rangedAvailable = canRanged && !ActionReadyQuery.IsGcdRetryDeferred(frame, spec.Ranged, enemy.ObjectId);
            var meleeAvailable = canMelee && !ActionReadyQuery.IsGcdRetryDeferred(frame, spec.Melee, enemy.ObjectId);
            var rangedInRange = distance <= spec.RangedReach
                && (rangedAvailable || area is not null && nearby && level >= spec.RangedLevel)
                && frame.IsActionTargetReachable(spec.Ranged.Key, enemy.ObjectId) == true;
            var useArea = area is not null && nearby && (level < spec.RangedLevel || rangedInRange);
            var rank = (priority, useArea, -distance, ulong.MaxValue - enemy.ObjectId);
            if (rank.CompareTo(bestRank) <= 0)
                continue;

            if (useArea && area is { } aoe)
                best = ResolverResult.Execute(new(aoe.Key, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self) { DungeonTrash = true });
            else if (rangedAvailable && rangedInRange)
                best = TargetedIntent(spec.Ranged, enemy.ObjectId);
            else if (meleeAvailable && distance <= spec.MeleeRange && frame.IsActionTargetReachable(spec.Melee.Key, enemy.ObjectId) == true)
                best = TargetedIntent(spec.Melee, enemy.ObjectId);
            else
                continue;

            bestRank = rank;
        }

        return best;
    }

    private static ResolverResult PickProvoke(ICombatFrame frame, in TankEnmitySpec spec, bool beyondRanged = false)
    {
        if (!TargetedReady(frame, spec.Provoke, spec.Accepts))
            return ResolverResult.NoDecision;

        // 给刚交出去的武器技/魔法留出敌人列表更新的时间，不对同一只怪紧接着交挑衅。
        var since = frame.Header.SampledAtMs - ProvokeDebounceMs;
        var recentThrow = RecentActionUse.Find(frame.ExecutionHistory, spec.Ranged.Key, since);
        var recentArea = RecentActionUse.Find(frame.ExecutionHistory, spec.AreaFirst.Key, since) is { Submitted: not null } or { Confirmed: not null }
            || RecentActionUse.Find(frame.ExecutionHistory, spec.AreaSecond.Key, since) is { Submitted: not null } or { Confirmed: not null };
        var bestId = 0UL;
        (bool OutsideArea, float Distance, ulong Id) bestRank = default;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            var nearby = IsNearby(frame, enemy, spec.CircleRadius);
            if (!TargetSelection.IsDungeonTrash(enemy) || Priority(frame, enemy, near: false) != 2
                || recentArea && nearby
                || recentThrow.Submitted?.TargetObjectId == enemy.ObjectId || recentThrow.Confirmed?.TargetObjectId == enemy.ObjectId
                || FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is not { } distance
                || !float.IsFinite(distance) || distance > spec.ProvokeRange || beyondRanged && distance <= spec.RangedReach)
            {
                continue;
            }

            var rank = (!nearby, -distance, ulong.MaxValue - enemy.ObjectId);
            if (bestId != 0 && rank.CompareTo(bestRank) <= 0
                || TargetSelection.AdmitDungeonTrash(frame, enemy.ObjectId) != TargetAdmission.Admitted
                || frame.IsActionTargetReachable(spec.Provoke.Key, enemy.ObjectId) != true)
            {
                continue;
            }

            bestId = enemy.ObjectId;
            bestRank = rank;
        }

        return bestId != 0 ? TargetedIntent(spec.Provoke, bestId, allowInvincibleTarget: true) : ResolverResult.NoDecision;
    }

    private static int Priority(ICombatFrame frame, in EntitySnapshot enemy, bool near)
    {
        if (frame.EnemyList.TryGetEntry(enemy.ObjectId, out var entry) && entry.HasTopEnmity is { } top)
            return top ? 0 : 2;

        // 队友被打而这只怪还没进入本地敌人列表时，也要能补到它。
        if (enemy is { InCombat: true, CurrentTargetObjectId: > 0 and var victim } && victim != frame.Player.ObjectId)
        {
            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId == victim && member.IsDead == false)
                    return 2;
            }
        }

        return enemy.InCombat == false && (near || enemy.ObjectId == frame.CurrentTarget.ObjectId) ? 1 : 0;
    }

    private static ActionCatalogEntry? AreaAction(ICombatFrame frame, in TankEnmitySpec spec)
    {
        if (!Ready(frame, spec.AreaFirst, spec.Accepts) || AreaHitsProtectedTarget(frame, spec.CircleRadius))
            return null;

        return frame.Player.Combo is { LastActionId: var previous, RemainingMs: > 0 }
            && previous == spec.AreaFirst.CanonicalId
            && Ready(frame, spec.AreaSecond, spec.Accepts)
            ? spec.AreaSecond
            : spec.AreaFirst;
    }

    private static bool AreaHitsProtectedTarget(ICombatFrame frame, float circleRadius)
    {
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is { IsDead: false, IsTargetable: true }
                && (enemy.IsDummy == true || enemy.IsHostile == true && (enemy.IsBoss != false || enemy.HasIgnoreMarker))
                && IsNearby(frame, enemy, circleRadius))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNearby(ICombatFrame frame, in EntitySnapshot enemy, float circleRadius) =>
        frame.Player.PositionYalms is { } center && enemy.PositionYalms is { } position
        && MathF.Abs(center.Y - position.Y) <= circleRadius
        && new AoeCircle(center, circleRadius).Contains(enemy);

    private static bool Ready(ICombatFrame frame, in ActionCatalogEntry action, TankActionAcceptPredicate accepts, ulong? targetObjectId = null) =>
        ActionReadyQuery.TryReadyResolved(frame, FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id, targetObjectId: targetObjectId)
        && accepts(action, id);

    // 当前没有硬目标时，动作采样可能报不可用。显式目标仍走原生射程和宿主提交时的就绪复检。
    private static bool TargetedReady(ICombatFrame frame, in ActionCatalogEntry action, TankActionAcceptPredicate accepts) =>
        FrameQuery.Action(frame, action.Key) is
        {
            Availability: Availability.Available,
            IsUnlocked: true,
            IsResourceSufficient: not false,
            ResolvedId: { } id
        } state
        && accepts(action, id)
        && (state.IsUsable == true
            || state.IsOffCooldown == true
            || (action.Kind == ActionKind.Gcd
                && state.CooldownRemainingMs is >= 0 and { } remaining
                && remaining <= frame.ExecutionWindow.GcdQueueOpenMs));

    private static ResolverResult TargetedIntent(in ActionCatalogEntry action, ulong id, bool allowInvincibleTarget = false) =>
        ResolverResult.Execute(new(
            action.Key,
            action.Kind,
            action.Kind == ActionKind.Gcd ? ActionLane.Gcd : ActionLane.Ogcd,
            ActionTarget.ForObjectId(id))
        {
            DungeonTrash = true,
            AllowInvincibleTarget = allowInvincibleTarget,
            OgcdWeavePolicy = action.Kind == ActionKind.Ogcd ? OgcdWeavePolicy.AllowIdle : OgcdWeavePolicy.Standard
        });
}

using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 帧内 O(1)/零分配查询扩展（不保留 span 或帧引用）。
/// 帧参数采用 <c>in TFrame</c> 泛型约束以避免 <see cref="CombatFrame"/> 经接口传参时发生装箱。
/// </summary>
public static class FrameQuery
{
    private const ulong EnvironmentSourceObjectId = 0xE0000000UL;

    /// <summary>玩家当前选中的实体是否已进入战斗；目标缺失或战斗状态未知时返回 false。</summary>
    public static bool IsCurrentTargetInCombat<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => TryCurrentEntity(frame, out var target) && target.InCombat == true;

    /// <summary>按 catalog key 查找动作状态。未命中返回 null（调用方视为 not-ready）。</summary>
    public static ActionStateSnapshot? Action<TFrame>(in TFrame frame, ActionCatalogKey key) where TFrame : ICombatFrame
        => FindAction(frame.ActionStates.Span, frame.ActionIndex, key);

    // Reading interface properties through an in TFrame constraint copies the full value-type frame.
    internal static ActionStateSnapshot? Action(in CombatFrame frame, ActionCatalogKey key)
        => FindAction(frame.ActionStates.Span, frame.ActionIndex, key);

    private static ActionStateSnapshot? FindAction(ReadOnlySpan<ActionStateSnapshot> states, ActionStateIndex index, ActionCatalogKey key)
    {
        var slot = FindActionSlot(states, index, key);
        if (slot >= 0)
            return states[slot];
        return null;
    }

    // Only manually constructed frames without an index use a linear fallback.
    internal static int FindActionSlot(ReadOnlySpan<ActionStateSnapshot> states, ActionStateIndex index, ActionCatalogKey key)
    {
        if (!index.IsEmpty)
            return index.IndexOf(states, key);

        for (var slot = 0; slot < states.Length; slot++)
            if (states[slot].ActionKey == key) return slot;
        return -1;
    }

    /// <summary>按目标 ObjectId + statusId 查找状态快照。未命中返回 null。同键有多条时取槽位最小的那条。</summary>
    public static StatusSnapshot? Status<TFrame>(in TFrame frame, ulong targetObjectId, uint statusId) where TFrame : ICombatFrame
    {
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
            return statuses[slot];
        if (!frame.StatusIndex.IsEmpty)
            return null;
        foreach (ref readonly var status in statuses)
            if (status.TargetObjectId == targetObjectId && status.StatusId == statusId) return status;
        return null;
    }

    /// <summary>状态快照是否仍有效（剩余时间未知或 &gt;= 0ms；实机常驻与临期状态会报告 0ms）。</summary>
    public static bool IsStatusActive(in StatusSnapshot status) => status.RemainingMs is null or >= 0;

    /// <summary>目标身上是否存在指定的有效状态；同键多条时沿索引链扫描以避免过期条目遮蔽。零分配。</summary>
    public static bool HasStatus<TFrame>(in TFrame frame, ulong targetObjectId, uint statusId) where TFrame : ICombatFrame
        => HasStatusCore(in frame, targetObjectId, statusId, ownedOrSentinelByPlayer: false);

    /// <summary>玩家自身是否存在指定的有效状态；零分配。</summary>
    public static bool HasPlayerStatus<TFrame>(in TFrame frame, uint statusId) where TFrame : ICombatFrame
        => HasStatus(in frame, frame.Player.ObjectId, statusId);

    /// <summary>
    /// 玩家自身是否存在由自己（或未知/环境哨兵来源）施加的有效状态；
    /// 沿索引链扫描以避免其他施法者的同 ID 状态排在前面造成遮蔽。零分配。
    /// </summary>
    public static bool HasOwnedPlayerStatus<TFrame>(in TFrame frame, uint statusId) where TFrame : ICombatFrame
        => HasStatusCore(in frame, frame.Player.ObjectId, statusId, ownedOrSentinelByPlayer: true);

    private static bool HasStatusCore<TFrame>(in TFrame frame, ulong targetObjectId, uint statusId, bool ownedOrSentinelByPlayer) where TFrame : ICombatFrame
    {
        if (targetObjectId == 0 || statusId == 0)
            return false;
        var player = ownedOrSentinelByPlayer ? frame.Player.ObjectId : 0UL;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;
                ref readonly var s = ref statuses[current];
                if (IsStatusActive(in s)
                    && (!ownedOrSentinelByPlayer || s.SourceObjectId is null or 0 or EnvironmentSourceObjectId || s.SourceObjectId == player))
                    return true;
            }
            return false;
        }
        if (!frame.StatusIndex.IsEmpty)
            return false;
        foreach (ref readonly var s in statuses)
        {
            if (s.TargetObjectId == targetObjectId
                && s.StatusId == statusId
                && IsStatusActive(in s)
                && (!ownedOrSentinelByPlayer || s.SourceObjectId is null or 0 or EnvironmentSourceObjectId || s.SourceObjectId == player))
                return true;
        }
        return false;
    }

    /// <summary>动作是否就绪：条目可用 + 解锁 + 可用 + 有 resolved id。</summary>
    public static bool ActionReady<TFrame>(in TFrame frame, ActionCatalogKey key) where TFrame : ICombatFrame
    {
        return Action(frame, key) is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true, ResolvedId: not null };
    }

    /// <summary>为显式友方目标检查动作与复唱。动作对该目标的实际可用性由宿主在提交时检查。</summary>
    public static bool ActionReadyForExplicitTarget<TFrame>(in TFrame frame, ActionCatalogKey key) where TFrame : ICombatFrame
        => Action(frame, key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0 } action
            && (action.IsUsable == true || action.IsOffCooldown == true && action.IsResourceSufficient != false);

    /// <summary>动作即将就绪：条目可用 + 解锁 + 冷却剩余 ≤ withinMs（不要求已解析 <c>ResolvedId</c>，供冷却预检使用）。</summary>
    public static bool ActionReadySoon<TFrame>(in TFrame frame, ActionCatalogKey key, long withinMs) where TFrame : ICombatFrame
    {
        return Action(frame, key) is { } state
            && state.Availability == Availability.Available
            && state.IsUnlocked == true
            && state.CooldownRemainingMs is { } remaining
            && remaining >= 0
            && remaining <= withinMs;
    }

    /// <summary>玩家自身是否有由自己施加的状态。</summary>
    public static bool HasOwnedStatus<TFrame>(in TFrame frame, uint statusId) where TFrame : ICombatFrame
    {
        return OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) is not null;
    }

    /// <summary>目标身上由玩家施加的状态剩余时间（ms）；未命中返回 null。零分配。</summary>
    public static long? OwnedStatusRemaining<TFrame>(in TFrame frame, ulong targetObjectId, uint statusId) where TFrame : ICombatFrame
        => OwnedStatusRemainingCore(frame, targetObjectId, statusId);

    /// <summary>两个状态 id 的重载（如双 DoT 一族的新旧 id）：按传入顺序取第一个命中的。零分配，热路径用这个。</summary>
    public static long? OwnedStatusRemaining<TFrame>(in TFrame frame, ulong targetObjectId, uint firstStatusId, uint secondStatusId) where TFrame : ICombatFrame
        => OwnedStatusRemainingCore(frame, targetObjectId, firstStatusId)
           ?? OwnedStatusRemainingCore(frame, targetObjectId, secondStatusId);

    /// <summary>任意个状态 id。params 每次调用都要分配一个数组，只在非热路径上用；热路径用上面两个重载。</summary>
    public static long? OwnedStatusRemaining<TFrame>(in TFrame frame, ulong targetObjectId, params uint[] statusIds) where TFrame : ICombatFrame
    {
        ArgumentNullException.ThrowIfNull(statusIds);
        foreach (var id in statusIds)
        {
            if (OwnedStatusRemainingCore(frame, targetObjectId, id) is { } remaining)
                return remaining;
        }
        return null;
    }

    // 单个状态 id 的查询内核。施加者条件放进扫描里——先取首条再判施加者会漏掉玩家自己那条：
    // 同一个 (目标, 状态) 允许有多条（施加者不同），别人施加的那条可能排在前面。
    private static long? OwnedStatusRemainingCore<TFrame>(in TFrame frame, ulong targetObjectId, uint statusId) where TFrame : ICombatFrame
    {
        var player = frame.Player.ObjectId;
        if (player == 0 || targetObjectId == 0 || statusId == 0)
            return null;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            // 索引在：沿同键链往下找玩家自己那条有效的记录。
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;
                ref readonly var candidate = ref statuses[current];
                if (candidate.SourceObjectId == player && IsStatusActive(in candidate))
                    return candidate.RemainingMs;
            }
            return null;
        }
        if (!frame.StatusIndex.IsEmpty)
            return null;
        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && status.SourceObjectId == player
                && IsStatusActive(in status))
                return status.RemainingMs;
        }
        return null;
    }

    /// <summary>近期是否有该动作的活跃提交/确认记录（避免短时重复）。同键最新状态为拒绝/超时/取消时返回 false。</summary>
    public static bool RecentlyUsedAction<TFrame>(in TFrame frame, ActionCatalogKey key, long windowMs) where TFrame : ICombatFrame
        => HasRecentActiveAction(in frame, key, windowMs);

    /// <summary>窗口内指定动作键（可选匹配目标 ObjectId）是否存在尚未被同一 <see cref="AttemptId"/> 终态失败覆盖的活跃记录；零堆分配。</summary>
    public static bool HasRecentActiveAction<TFrame>(in TFrame frame, ActionCatalogKey key, long windowMs, ulong? targetObjectId = null) where TFrame : ICombatFrame
        => TryFindLatestActiveEntryForKey(in frame, frame.ExecutionHistory.Entries.Span, key, frame.Header.SampledAtMs - windowMs, targetObjectId, out _);

    /// <summary>在窗口内查找多个动作键中各自最新且仍活跃（Submitted/Confirmed，未被同一 <see cref="AttemptId"/> 终态失败覆盖）的记录里序号最大者；零堆分配。</summary>
    public static bool TryFindLatestActiveAction<TFrame>(in TFrame frame, ReadOnlySpan<ActionCatalogKey> keys, long windowMs, out ExecutionHistoryEntry entry) where TFrame : ICombatFrame
    {
        entry = default;
        if (keys.IsEmpty)
            return false;

        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - windowMs;
        var found = false;
        for (var i = 0; i < keys.Length; i++)
        {
            if (!TryFindLatestActiveEntryForKey(in frame, entries, keys[i], sinceMs, targetObjectId: null, out var candidate))
                continue;
            if (!found || candidate.Sequence > entry.Sequence)
            {
                entry = candidate;
                found = true;
            }
        }
        return found;
    }

    /// <summary>检查序号严格大于 <paramref name="afterSequence"/> 的记录中，是否存在未被同一 <see cref="AttemptId"/> 终态失败覆盖的活跃指定实际动作 ID；零堆分配。</summary>
    public static bool HasActiveActionSince<TFrame>(in TFrame frame, long afterSequence, ReadOnlySpan<uint> actualActionIds) where TFrame : ICombatFrame
    {
        if (actualActionIds.IsEmpty)
            return false;

        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = 0; i < actualActionIds.Length; i++)
        {
            var actionId = actualActionIds[i];
            if (actionId == 0)
                continue;
            if (TryFindLatestActiveEntryForActionIdAfter(entries, actionId, afterSequence, out _))
                return true;
        }
        return false;
    }

    private static bool IsActiveHistoryState(ExecutionHistoryState state)
        => state is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed;

    /// <summary>Recognizes host hotbar and custom hotkey submissions.</summary>
    internal static bool IsManualActionKey(ActionCatalogKey actionKey)
        => actionKey.Value is { } value && (value.StartsWith("host.manual.", StringComparison.Ordinal)
            || value.StartsWith("host.custom-hotkey.", StringComparison.Ordinal));

    /// <summary>
    /// 判断执行历史条目是否匹配指定目录动作键：
    /// 除精确键匹配外，也允许 <c>host.manual.&lt;actualId&gt;</c> 手动提交按当前帧 <see cref="ActionStateSnapshot"/> 的
    /// <see cref="ActionStateSnapshot.CanonicalId"/> 或 <see cref="ActionStateSnapshot.ResolvedId"/> 命中对应目录键。
    /// </summary>
    public static bool MatchesHistoryActionKey<TFrame>(in TFrame frame, ActionCatalogKey key, in ExecutionHistoryEntry entry) where TFrame : ICombatFrame
    {
        if (entry.ActionKey == key)
            return true;

        if (entry.ActualId == 0 || !IsManualActionKey(entry.ActionKey))
            return false;

        if (Action(frame, key) is not { } state)
            return false;

        return entry.ActualId == state.CanonicalId || (state.ResolvedId is > 0 and var resolvedId && entry.ActualId == resolvedId);
    }

    private static bool TryFindLatestActiveEntryForKey<TFrame>(
        in TFrame frame,
        ReadOnlySpan<ExecutionHistoryEntry> entries,
        ActionCatalogKey key,
        long sinceMs,
        ulong? targetObjectId,
        out ExecutionHistoryEntry latest) where TFrame : ICombatFrame
    {
        latest = default;
        uint canonicalId = 0;
        uint resolvedId = 0;
        if (Action(frame, key) is { } actionState)
        {
            canonicalId = actionState.CanonicalId;
            resolvedId = actionState.ResolvedId ?? 0;
        }

        var found = false;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var candidate = ref entries[i];
            if (candidate.OccurredAtMs < sinceMs)
                continue;
            var matchesKey = candidate.ActionKey == key
                || (candidate.ActualId != 0
                    && (candidate.ActualId == canonicalId || candidate.ActualId == resolvedId)
                    && IsManualActionKey(candidate.ActionKey));
            if (!matchesKey)
                continue;
            if (targetObjectId is { } expectedTarget && candidate.TargetObjectId != expectedTarget)
                continue;
            if (!found || candidate.Sequence > latest.Sequence)
            {
                latest = candidate;
                found = true;
            }
        }

        if (!found || !IsActiveHistoryState(latest.State))
            return false;

        return !RecentActionUse.HasLaterFailureForAttempt(entries, latest.AttemptId, latest.ActionKey, latest.Sequence);
    }

    private static bool TryFindLatestActiveEntryForActionIdAfter(
        ReadOnlySpan<ExecutionHistoryEntry> entries,
        uint actualActionId,
        long afterSequence,
        out ExecutionHistoryEntry latest)
    {
        latest = default;
        var found = false;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var candidate = ref entries[i];
            if (candidate.Sequence <= afterSequence || candidate.ActualId != actualActionId)
                continue;
            if (!found || candidate.Sequence > latest.Sequence)
            {
                latest = candidate;
                found = true;
            }
        }

        if (!found || !IsActiveHistoryState(latest.State))
            return false;

        return !RecentActionUse.HasLaterFailureForAttempt(entries, latest.AttemptId, latest.ActualId, latest.Sequence);
    }

    /// <summary>按 ObjectId 查找实体快照；有索引时 O(1)，手工帧无索引时回退线扫。</summary>
    public static bool TryFindEntity<TFrame>(in TFrame frame, ulong objectId, out EntitySnapshot entity) where TFrame : ICombatFrame
    {
        if (objectId == 0)
        {
            entity = default;
            return false;
        }

        return TryFindEntity(frame.Entities.Span, frame.EntityIndex, objectId, out entity);
    }

    internal static bool TryFindEntity(in CombatFrame frame, ulong objectId, out EntitySnapshot entity)
    {
        if (objectId == 0)
        {
            entity = default;
            return false;
        }
        return TryFindEntity(frame.Entities.Span, frame.EntityIndex, objectId, out entity);
    }

    private static bool TryFindEntity(ReadOnlySpan<EntitySnapshot> entities, EntityIndex index, ulong objectId, out EntitySnapshot entity)
    {
        var slot = FindEntitySlot(entities, index, objectId);
        if (slot >= 0)
        {
            entity = entities[slot];
            return true;
        }
        entity = default;
        return false;
    }

    internal static int FindEntitySlot(ReadOnlySpan<EntitySnapshot> entities, EntityIndex index, ulong objectId)
    {
        if (objectId == 0)
            return -1;
        if (!index.IsEmpty)
            return index.IndexOf(entities, objectId);

        for (var slot = 0; slot < entities.Length; slot++)
            if (entities[slot].ObjectId == objectId) return slot;
        return -1;
    }

    /// <summary>Checks whether the current hostile target can take damage.</summary>
    public static bool HasAttackableTarget<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => HasAttackableTarget(in frame, includeInvincible: false);

    public static bool HasAttackableTarget<TFrame>(in TFrame frame, bool includeInvincible) where TFrame : ICombatFrame
        => TryCurrentEntity(frame, out var entity) && IsEligibleHostile(in entity, includeInvincible);

    private static bool IsEligibleHostile(in EntitySnapshot entity, bool includeInvincible)
        => entity is { IsTargetable: true, IsHostile: true, IsDead: false }
            && (includeInvincible || !entity.IsInvincible);

    /// <summary>按实际形状统计命中的可攻击敌对实体数量（位置或 hitbox 缺失不计入）。</summary>
    public static int CountHostileHits<TFrame, TShape>(in TFrame frame, in TShape shape)
        where TFrame : ICombatFrame
        where TShape : struct, IAoeShape
        => CountHostileHits(in frame, in shape, includeInvincible: false);

    public static int CountHostileHits<TFrame, TShape>(in TFrame frame, in TShape shape, bool includeInvincible)
        where TFrame : ICombatFrame
        where TShape : struct, IAoeShape
    {
        var count = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!IsEligibleHostile(in entity, includeInvincible)) continue;
            if (shape.Contains(entity)) count++;
        }
        return count;
    }

    /// <summary>当前目标周围（半径 yalms 内）的敌对实体数量。</summary>
    public static int CountNearTarget<TFrame>(in TFrame frame, float radiusYalms) where TFrame : ICombatFrame
    {
        if (!float.IsFinite(radiusYalms) || radiusYalms < 0f) return 0;
        if (!TryCurrentEntity(frame, out var center)) return 0;
        if (center.PositionYalms is not { } position || !Geometry.IsFinite(position)) return 0;
        var count = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!IsEligibleHostile(in entity, includeInvincible: false)) continue;
            if (entity.PositionYalms is not { } other || !Geometry.IsFinite(other)) continue;
            if (entity.HitboxRadiusYalms is not { } radius || !float.IsFinite(radius) || radius < 0f) continue;
            var dx = position.X - other.X;
            var dz = position.Z - other.Z;
            var reach = radiusYalms + radius;
            if ((dx * dx) + (dz * dz) <= reach * reach) count++;
        }
        return count;
    }

    /// <summary>获取当前目标实体。未命中返回 false。</summary>
    public static bool TryCurrentEntity<TFrame>(in TFrame frame, out EntitySnapshot entity) where TFrame : ICombatFrame
        => TryFindEntity(frame, frame.CurrentTarget.ObjectId ?? 0, out entity);

    /// <summary>玩家当前读条剩余毫秒；没在读条返回 null。
    /// 对敌对目标则读 <see cref="EntitySnapshot.CastRemainingMs"/>——那是打断窗口的依据。</summary>
    public static long? PlayerCastRemainingMs<TFrame>(in TFrame frame) where TFrame : ICombatFrame => frame.Player.CastRemainingMs;

    /// <summary>外部世界提示当前脚下站位是否不安全；未提供判定或安全时返回 false。</summary>
    public static bool IsPositionUnsafe<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => frame.WorldHints.IsPositionSafe == false;

    /// <summary>当前帧是否禁止发起普通读条（正在移动、被宿主断条防抖/机制锁读条、世界机制允许读条上限 &lt;= 0，或脚下危险且未提供读条时间上限）。</summary>
    public static bool CannotHardcast<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => frame.Player.IsMoving == true || frame.HoldCasts || frame.WorldHints.MaxCastTimeMs is <= 0
            || frame.WorldHints is { IsPositionSafe: false, MaxCastTimeMs: null };

    /// <summary>指定实体当前读条剩余毫秒；没在读条或实体不存在返回 null。</summary>
    public static long? CastRemainingMs<TFrame>(in TFrame frame, ulong objectId) where TFrame : ICombatFrame
        => TryFindEntity(frame, objectId, out var entity) ? entity.CastRemainingMs : null;

    /// <summary>当前目标是不是训练假人。读不到（不是角色/未采样）返回 null。</summary>
    public static bool? CurrentTargetIsDummy<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => TryCurrentEntity(frame, out var entity) ? entity.IsDummy : null;

    /// <summary>动作冷却是否转好（含滑步窗口）。条目不可用或读不到返回 null。</summary>
    public static bool? ActionOffCooldown<TFrame>(in TFrame frame, ActionCatalogKey key) where TFrame : ICombatFrame
        => Action(frame, key) is { Availability: Availability.Available } state ? state.IsOffCooldown : null;

    /// <summary>动作资源是否够。条目不可用或读不到返回 null。</summary>
    public static bool? ActionResourceSufficient<TFrame>(in TFrame frame, ActionCatalogKey key) where TFrame : ICombatFrame
        => Action(frame, key) is { Availability: Availability.Available } state ? state.IsResourceSufficient : null;

    /// <summary>诊断动作当前不可用的首要原因，供决定等待或切换动作。</summary>
    public static ActionBlockReason ActionBlockedBy<TFrame>(in TFrame frame, ActionCatalogKey key) where TFrame : ICombatFrame
    {
        if (Action(frame, key) is not { Availability: Availability.Available } state)
            return ActionBlockReason.NotDeclared;
        if (state.IsUnlocked == false) return ActionBlockReason.Locked;
        if (state.IsOffCooldown == false) return ActionBlockReason.OnCooldown;
        if (state.IsResourceSufficient == false) return ActionBlockReason.InsufficientResource;
        return state.IsUsable == false ? ActionBlockReason.Other : ActionBlockReason.None;
    }

    // ───────────── 帧内纯函数派生量（零分配、单一口径，不保留帧引用） ─────────────

    /// <summary>玩家血量百分比（0-100，向下取整）。最大值缺失或 &lt;= 0 时返回 null——不是 0，0 会被读成"濒死"。</summary>
    public static int? HpPercent(in PlayerSnapshot player) => Percent(player.CurrentHp, player.MaxHp);

    /// <summary>队友血量百分比（0-100，向下取整）。最大值缺失或 &lt;= 0 时返回 null。</summary>
    public static int? HpPercent(in PartyMemberSnapshot member) => Percent(member.CurrentHp, member.MaxHp);

    /// <summary>实体血量百分比（0-100，向下取整）。最大值缺失或 &lt;= 0 时返回 null。</summary>
    public static int? HpPercent(in EntitySnapshot entity) => Percent(entity.CurrentHp, entity.MaxHp);

    /// <summary>玩家有效生命百分比（HP% + 护盾%，夹在 0-200）；HP 读不到时返回 null。</summary>
    public static int? EffectiveHpPercent(in PlayerSnapshot player) => EffectiveHpPercent(HpPercent(in player), player.ShieldPercent);

    /// <summary>队友有效生命百分比（HP% + 护盾%，夹在 0-200）；HP 读不到时返回 null。</summary>
    public static int? EffectiveHpPercent(in PartyMemberSnapshot member) => EffectiveHpPercent(HpPercent(in member), member.ShieldPercent);

    /// <summary>实体有效生命百分比（HP% + 护盾%，夹在 0-200）；HP 读不到时返回 null。</summary>
    public static int? EffectiveHpPercent(in EntitySnapshot entity) => EffectiveHpPercent(HpPercent(in entity), entity.ShieldPercent);

    private static int? EffectiveHpPercent(int? hpPercent, uint? shieldPercent) =>
        hpPercent is { } hp ? Math.Clamp(hp + (int)Math.Clamp(shieldPercent ?? 0u, 0u, 100u), 0, 200) : null;

    /// <summary>玩家魔力百分比（0-100，向下取整）。最大值缺失或 &lt;= 0 时返回 null。</summary>
    public static int? MpPercent(in PlayerSnapshot player) => Percent(player.CurrentMp, player.MaxMp);

    /// <summary>队友魔力百分比（0-100，向下取整）。最大值缺失或 &lt;= 0 时返回 null。</summary>
    public static int? MpPercent(in PartyMemberSnapshot member) => Percent(member.CurrentMp, member.MaxMp);

    /// <summary>实体魔力百分比（0-100，向下取整）。最大值缺失或 &lt;= 0 时返回 null。</summary>
    public static int? MpPercent(in EntitySnapshot entity) => Percent(entity.CurrentMp, entity.MaxMp);

    /// <summary>玩家到队友的 hitbox-aware 距离（yalms，下限 0）；位置或 hitbox 读不到返回 null。</summary>
    public static float? HitboxDistanceYalms(in PlayerSnapshot player, in PartyMemberSnapshot member)
        => HitboxDistance(player.PositionYalms, player.HitboxRadiusYalms, member.PositionYalms, member.HitboxRadiusYalms);

    /// <summary>玩家到实体的 hitbox-aware 距离（yalms，下限 0）；位置或 hitbox 读不到返回 null。</summary>
    public static float? HitboxDistanceYalms(in PlayerSnapshot player, in EntitySnapshot entity)
        => HitboxDistance(player.PositionYalms, player.HitboxRadiusYalms, entity.PositionYalms, entity.HitboxRadiusYalms);

    /// <summary>两个实体之间的 hitbox-aware 距离（yalms，下限 0）；位置或 hitbox 读不到返回 null。</summary>
    public static float? HitboxDistanceYalms(in EntitySnapshot first, in EntitySnapshot second)
        => HitboxDistance(first.PositionYalms, first.HitboxRadiusYalms, second.PositionYalms, second.HitboxRadiusYalms);

    /// <summary>检查对象身上是否存在有效的可驱散减益（仅判定明确标记 <c>CanDispel == true</c> 的条目）。</summary>
    public static bool HasDispellableDebuff<TFrame>(in TFrame frame, ulong targetObjectId) where TFrame : ICombatFrame
    {
        if (targetObjectId == 0) return false;
        if (frame.HasAnyDispellableStatus == false) return false;
        foreach (ref readonly var status in frame.Statuses.Span)
            if (status.TargetObjectId == targetObjectId && status.CanDispel == true && IsStatusActive(in status)) return true;
        return false;
    }

    /// <summary>当前帧是否允许读条职业继续站桩读条（无提示或处于原地/滑步棘轮档位时为 true）。</summary>
    public static bool IsTurretCastAllowed<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => !frame.WorldHints.CasterMobility.IsAvailable
           || frame.WorldHints.CasterMobility.Regime is CasterMovementRegime.TurretHold
               or CasterMovementRegime.SlidecastRatchet;

    /// <summary>按小队成员反查对应实体快照（含位置与 hitbox 等完整字段）；未命中返回 false。</summary>
    public static bool TryPartyEntity<TFrame>(in TFrame frame, in PartyMemberSnapshot member, out EntitySnapshot entity)
        where TFrame : ICombatFrame
        => TryFindEntity(frame, member.ObjectId, out entity);

    // 水平距离（X/Z），与 Geometry/ 的形状判定口径一致；中心距减去双方 hitbox 半径，下限 0。
    private static float? HitboxDistance(Vector3? firstPosition, float? firstRadius, Vector3? secondPosition, float? secondRadius)
    {
        if (firstPosition is not { } a || secondPosition is not { } b || !Geometry.IsFinite(a) || !Geometry.IsFinite(b))
            return null;
        var r1 = firstRadius ?? 0f;
        var r2 = secondRadius ?? 0f;
        if (!float.IsFinite(r1) || r1 < 0f || !float.IsFinite(r2) || r2 < 0f)
            return null;
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        var centerDistance = MathF.Sqrt((dx * dx) + (dz * dz));
        return float.IsFinite(centerDistance) ? MathF.Max(0f, centerDistance - (r1 + r2)) : null;
    }

    private static int? Percent(uint? value, uint? maximum)
        => value is not { } current || maximum is not > 0 ? null : (int)Math.Min(100UL, (ulong)current * 100UL / maximum.Value);
}

/// <summary>动作当前不能用时的首要原因。</summary>
public enum ActionBlockReason : byte
{
    /// <summary>能用。</summary>
    None,
    /// <summary>这个动作没在 catalog 里声明，或条目整体不可用。</summary>
    NotDeclared,
    /// <summary>还没解锁。</summary>
    Locked,
    /// <summary>冷却没好（含滑步窗口）。</summary>
    OnCooldown,
    /// <summary>资源不够。</summary>
    InsufficientResource,
    /// <summary>以上都不是，但游戏仍然判定不可用（如目标条件不满足）。</summary>
    Other
}

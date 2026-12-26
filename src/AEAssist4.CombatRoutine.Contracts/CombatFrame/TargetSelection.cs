namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 目标选择阶段。只由帧事实推出，不读宿主状态、不看墙钟。
/// 只有"倒计时"与"默认"两档；加模式只是加一档枚举，提交路径与帧事实都不用改。
/// </summary>
public enum TargetSelectionPhase : byte
{
    /// <summary>倒计时期间（与调度器 countdownRunning 同口径）：敌对意图只允许玩家当前选中的目标。</summary>
    Countdown,
    /// <summary>其余时间（默认模式）：敌对列表成员，或玩家当前选中的目标。</summary>
    Default
}

/// <summary>
/// 一个 ObjectId 作为敌对意图目标的准入结论。判定顺序与 <see cref="TargetSelection.Admit{TFrame}"/> 一致；
/// 默认值取 Missing（拒绝），避免"忘判就是放行"。
/// </summary>
public enum TargetAdmission : byte
{
    /// <summary>不允许：帧里找不到同 ObjectId 的实体。</summary>
    Missing,
    /// <summary>不允许：目标已死。</summary>
    Dead,
    /// <summary>不允许：目标不可选中。</summary>
    NotTargetable,
    /// <summary>不允许：刚被游戏以视线阻挡拒绝过，仍在冷却里。</summary>
    Blocked,
    /// <summary>不允许：倒计时期间它不是玩家当前选中的目标。</summary>
    NotCurrentTarget,
    /// <summary>不允许：不是敌对目标（队友永远不是合法攻击目标）。</summary>
    NotHostile,
    /// <summary>不允许：默认阶段它不在敌对列表里，也不是当前选中目标。</summary>
    NotListed,
    /// <summary>允许。</summary>
    Admitted
}

/// <summary>
/// 目标选择法则：只读一个不可变帧，确定性、零分配、绝不回退（无候选就返回无候选，不退回当前目标或记忆）。
/// 宿主在提交路径上用它做**否决**（只否掉同一个 ObjectId，不换目标），ACR 用同一份实现过滤候选。
/// </summary>
public static class TargetSelection
{
    /// <summary>倒计时判据：与调度器 <c>countdownRunning</c> 同口径，含归零那一格。</summary>
    public static TargetSelectionPhase PhaseOf<TFrame>(in TFrame frame) where TFrame : ICombatFrame
        => frame.Encounter.CountdownRemainingMs is >= 0 ? TargetSelectionPhase.Countdown : TargetSelectionPhase.Default;

    /// <summary>
    /// 判定 ObjectId 能否作为敌对意图目标（顺序：实体缺失 → 已死 → 不可选中 → 视线冷却 → 阶段规则）。
    /// 倒计时阶段仅允许玩家当前选中目标（不要求敌对分类）；默认阶段要求在敌对列表内或为当前选中目标（PvP 无仇恨列表或列表不可用时降级为可选中+存活+敌对）。
    /// </summary>
    public static TargetAdmission Admit<TFrame>(in TFrame frame, ulong objectId) where TFrame : ICombatFrame
    {
        if (!TryFindEntity(frame, objectId, out var entity))
            return TargetAdmission.Missing;
        return AdmitEntity(frame, entity);
    }

    /// <summary>迷宫里的仇恨技能也可以锁定尚未进入敌人列表的小怪。</summary>
    public static TargetAdmission AdmitDungeonTrash<TFrame>(in TFrame frame, ulong objectId) where TFrame : ICombatFrame
    {
        if (!IsDungeonTrashPhase(frame.Encounter))
            return TargetAdmission.NotListed;
        if (!TryFindEntity(frame, objectId, out var entity))
            return TargetAdmission.Missing;
        var admission = AdmitEntity(frame, entity);
        return admission is TargetAdmission.Admitted or TargetAdmission.NotListed
            ? IsDungeonTrash(entity) ? TargetAdmission.Admitted : TargetAdmission.NotHostile
            : admission;
    }

    /// <summary>小怪仇恨决策只在已经开场的 PvE 迷宫中运行。</summary>
    public static bool IsDungeonTrashPhase(in EncounterSnapshot encounter) =>
        encounter is { IsDungeon: true, IsDutyStarted: true, IsPvp: false, DutyState: not DutyState.Complete,
            CountdownRemainingMs: null or < 0 };

    /// <summary>确认是可主动拉的小怪，排除首领、训练假人、禁止标记和特殊血量目标。</summary>
    public static bool IsDungeonTrash(in EntitySnapshot entity) =>
        entity is { Category: CombatEntityCategory.Hostile, IsHostile: true, IsBoss: false, IsDummy: false,
            CurrentHp: > 1, HasIgnoreMarker: false };

    private static TargetAdmission AdmitEntity<TFrame>(in TFrame frame, in EntitySnapshot entity, bool listed = false) where TFrame : ICombatFrame
    {
        var objectId = entity.ObjectId;
        if (entity.IsDead != false)
            return TargetAdmission.Dead;
        if (entity.IsTargetable != true)
            return TargetAdmission.NotTargetable;
        if (IsBlocked(frame, objectId))
            return TargetAdmission.Blocked;

        var isCurrent = frame.CurrentTarget.ObjectId == objectId;
        var isPvp = frame.Encounter.IsPvp == true;
        if (PhaseOf(frame) == TargetSelectionPhase.Countdown)
            return !isCurrent ? TargetAdmission.NotCurrentTarget : CurrentTargetAdmission(entity, isPvp);

        // 默认阶段：当前目标即使未入表也放行；其余须为敌对且在列表可用时位于表内（PvP 无仇恨列表或列表不可用时降级为可选中+存活+敌对）。
        if (isCurrent)
            return CurrentTargetAdmission(entity, isPvp);
        if (entity.IsHostile != true)
            return TargetAdmission.NotHostile;
        if (listed || isPvp)
            return TargetAdmission.Admitted;
        var enemyList = frame.EnemyList;
        if (!enemyList.IsAvailable)
            return TargetAdmission.Admitted;
        return enemyList.Contains(objectId) ? TargetAdmission.Admitted : TargetAdmission.NotListed;
    }

    /// <summary>
    /// 按规范顺序收集当前允许攻击的敌对目标：先当前目标，再敌对列表（仇恨降序、ObjectId 升序决胜），
    /// 列表来源不支持时补上其余敌对实体（ObjectId 升序）。写满即止，返回写入条数。
    /// 顺序由显式完整排序决定，与列表的存储顺序无关。
    /// </summary>
    public static int Collect<TFrame>(in TFrame frame, Span<ulong> destination) where TFrame : ICombatFrame
    {
        if (destination.IsEmpty) return 0;

        var count = 0;
        if (frame.CurrentTarget.ObjectId is { } current && TryFindEntity(frame, current, out var target)
            && CanAttackEntity(frame, in target))
        {
            destination[count++] = current;
            if (count == destination.Length) return count;
        }

        if (PhaseOf(frame) == TargetSelectionPhase.Countdown)
            return count;

        var enemyList = frame.EnemyList;
        count = enemyList.IsAvailable && frame.Encounter.IsPvp != true
            ? AppendByEnmity(frame, enemyList, destination, count)
            : AppendByObjectId(frame, destination, count);
        return count;
    }

    private static bool CanAttackEntity<TFrame>(in TFrame frame, in EntitySnapshot entity, bool listed = false)
        where TFrame : ICombatFrame =>
        !entity.IsInvincible && AdmitEntity(frame, in entity, listed) == TargetAdmission.Admitted;

    // 列表成员的写入顺序：仇恨降序，同仇恨以 ObjectId 升序决胜。选择排序，n 最多 32（游戏上限），O(n²) 换零分配。
    private static int AppendByEnmity<TFrame>(in TFrame frame, in EnemyListSnapshot enemyList, Span<ulong> destination, int count)
        where TFrame : ICombatFrame
    {
        var entries = enemyList.Entries.Span;
        while (count < destination.Length)
        {
            var best = -1;
            for (var index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                if (entry.ObjectId == 0) continue;
                if (best >= 0 && !Precedes(entry, entries[best])) continue;
                if (AlreadyCollected(destination, count, entry.ObjectId)) continue;
                if (!TryFindEntity(frame, entry.ObjectId, out var entity)
                    || !CanAttackEntity(frame, in entity, listed: true)) continue;
                best = index;
            }

            if (best < 0) break;
            destination[count++] = entries[best].ObjectId;
        }

        return count;
    }

    // 列表来源不支持时的降级路径：单次遍历帧内实体，向 destination[startCount..] 做升序插入（保留最小的 K 个 ObjectId，零分配）。
    private static int AppendByObjectId<TFrame>(in TFrame frame, Span<ulong> destination, int count)
        where TFrame : ICombatFrame
    {
        var startCount = count;
        var entities = frame.Entities.Span;
        for (var index = 0; index < entities.Length; index++)
        {
            ref readonly var entity = ref entities[index];
            var objectId = entity.ObjectId;
            if (objectId == 0) continue;
            if (count == destination.Length && objectId >= destination[count - 1]) continue;
            if (AlreadyCollected(destination, count, objectId)) continue;
            if (!CanAttackEntity(frame, in entity)) continue;

            // 插入到 destination[startCount..count] 并保持升序。
            var insertAt = count < destination.Length ? count++ : count - 1;
            while (insertAt > startCount && destination[insertAt - 1] > objectId)
            {
                destination[insertAt] = destination[insertAt - 1];
                insertAt--;
            }
            destination[insertAt] = objectId;
        }

        return count;
    }

    private static bool Precedes(in EnemyListEntry candidate, in EnemyListEntry incumbent)
        => candidate.Enmity != incumbent.Enmity
            ? candidate.Enmity > incumbent.Enmity
            : candidate.ObjectId < incumbent.ObjectId;

    private static bool AlreadyCollected(ReadOnlySpan<ulong> collected, int count, ulong objectId)
    {
        for (var index = 0; index < count; index++)
            if (collected[index] == objectId)
                return true;
        return false;
    }

    // 当前选中目标的路径：同样不要求敌对分类，但队友（以及 PvP 中非敌对的玩家/同联盟友军）永远不是合法攻击目标。
    private static TargetAdmission CurrentTargetAdmission(in EntitySnapshot entity, bool isPvp)
        => entity.Category == CombatEntityCategory.PartyMember
            || (isPvp && entity.IsPlayerCharacter == true && entity.IsHostile != true)
            ? TargetAdmission.NotHostile
            : TargetAdmission.Admitted;

    /// <summary>在当前帧里按 ObjectId 找实体；找不到就返回 false，不猜、不按 DataId 兜底。</summary>
    public static bool TryFindEntity<TFrame>(in TFrame frame, ulong objectId, out EntitySnapshot entity)
        where TFrame : ICombatFrame
        => FrameQuery.TryFindEntity(frame, objectId, out entity);

    private static bool IsBlocked<TFrame>(in TFrame frame, ulong objectId) where TFrame : ICombatFrame
    {
        var blocked = frame.BlockedTargets.Span;
        var nowMs = frame.Header.SampledAtMs;
        for (var index = 0; index < blocked.Length; index++)
            if (blocked[index].ObjectId == objectId && blocked[index].ExpiresAtMs > nowMs)
                return true;
        return false;
    }
}

using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 动作提交与失败路径：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // ── 动作机制 ─────────────────────────────────────────────────────

    /// <summary>提交过的动作次数与最近一次的 id。只服务面板读数，换场景时由 `ClearSubmissionCounters` 归零
    /// （这正是事件来源不能用它、而要另记一个 `_lastAdvanceActionId` 的原因）。</summary>
    public int ActionRequests { get; private set; }

    public uint LastActionId { get; private set; }

    /// <summary>
    /// 最近一次成功提交的动作 id；一次都没成功过（或刚被 <see cref="ClearSubmissionCounters"/>
    /// 归零）时报 0。
    ///
    /// 与 <see cref="LastActionId"/> 是两个不同的事实，别合并：那个是"给界面看的最近一次动作"，
    /// 它不区分成功与失败；这一位只在成功路径上写，因为按它查技能表要得到"这一发到底发出去了"
    /// 这个结论（`CombatRunCheck` 的逐发轨迹就是这么把提交分类成 GCD / oGCD 的）。
    /// 一次成功的提交必然把 `ActionRequests` +1——两个读数一起看才分得出"这一发成功了吗"与
    /// "成功的是哪一发"，这也是"连续两次提交同一个动作"（GCD 填充技之间的换手）不会漏记的原因。
    /// </summary>
    public uint LastSuccessfulActionId { get; private set; }

    /// <summary>最近一次提交失败的类别与原因；成功一次就清掉。面板据此当场看出"少声明了哪个动作"。</summary>
    public uint LastFailureActionId { get; private set; }

    public string? LastFailureReason { get; private set; }

    /// <summary>已声明的动作规格条数。</summary>
    public int DeclaredActionCount => _specCount;

    /// <summary>
    /// 某个动作 id 在技能表里声明的类别（按解析之后的形态查，与提交走同一条替换链）。
    /// 表里没有时报 false。
    ///
    /// 读它的用处是"按类别给成功提交分类"：`--combat-run` 的"GCD lane 与 oGCD lane 都出过手"
    /// 靠它把 `CopyUsedActions` 给出的 id 分成两边。
    /// </summary>
    public bool IsDeclared(uint actionId, out SimulatedActionKind kind)
    {
        if (TryFindSpec(actionId, out var spec))
        {
            kind = spec.Kind;
            return true;
        }

        kind = default;
        return false;
    }

    /// <summary>把给界面看的三个计数归零。不碰动作序号——那是帧侧事件来源，见 `Reset` 的注释。</summary>
    public void ClearSubmissionCounters()
    {
        ActionRequests = 0;
        LastActionId = 0;
        LastSuccessfulActionId = 0;
        LastFailureActionId = 0;
        LastFailureReason = null;
    }

    /// <summary>读取动作序号，并在序号推进时给出这一次动作的实际 id。语义与真实适配器一致
    /// （首次观测只播种不报推进；`Available = false` 表示来源读不到，而不是"没有动作"）。</summary>
    public ActionSequenceRead ReadActionSequence()
    {
        if (!_sequenceInitialized)
        {
            _sequenceInitialized = true;
            _observedSequence = _actionSequence;
            return new(true, false, _actionSequence, 0);
        }

        if (_actionSequence == _observedSequence)
            return new(true, false, _actionSequence, 0);

        _observedSequence = _actionSequence;
        return new(true, true, _actionSequence, _lastAdvanceActionId);
    }

    /// <summary>道具自身状态：背包里一直有（模拟器不模拟背包），复唱由"有没有用掉"决定——
    /// 用下去就进复唱，这正是宿主确认通道要找的证据（提交后看到复唱起转 = 这一口喝成了）。
    /// 未声明的道具与未声明的动作一个口径：报"没有"（`Owned = false`），于是宿主的
    /// `ValidateLive` 会报 `ItemUnavailable`，技能表里少一条当场可见。</summary>
    public ItemStateRead ReadItemState(uint itemId)
    {
        if (!TryFindSpec(itemId, out var spec) || spec.Kind is not (SimulatedActionKind.Item or SimulatedActionKind.Potion))
            return default;

        // 道具复唱是真机上那种普通倒计时（不像动作那样是充能条）：Elapsed 从 0 涨到 Total，涨满就转好。
        var elapsed = ItemRecastElapsedMs(itemId);
        return elapsed is { } value
            ? new ItemStateRead(true, true, spec.RecastMs, value)
            : new ItemStateRead(true, false, spec.RecastMs, spec.RecastMs);
    }

    // ── IMemApiAction ───────────────────────────────────────────────
    // 与帧动作状态分区共享同一份内部状态；未声明动作就绪读数返回 false，冷却时长返回正无穷（避免 0 被误判为就绪）。

    /// <summary>"读不到"的时长读数。正无穷是"等不到"，语义上明确；0 是"现在就行"，是最危险的错答案。</summary>
    private const float UnavailableDurationMs = float.PositiveInfinity;

    public float AnimationLock => _animationLockMs;

    // 返回世界配置的速度属性；未声明速度覆盖时为 null，避免把"未配置"伪装成 0。
    public uint? SkillSpeed => _skillSpeed;

    public uint? SpellSpeed => _spellSpeed;

    // 暴击/直击/信念是世界建模的面板输入（`SetCombatStats`，等价于真机的 PlayerState.Attributes），
    // 所以报实际值：模拟器面板与 `stats` section 读到的就是这一场推演用的属性。
    public uint? CriticalHit => _combatStats.CriticalHit;

    public uint? DirectHit => _combatStats.DirectHit;

    public uint? Determination => _combatStats.Determination;

    // 等级谓词的唯一出处：`IsUnlocked`、`IsReady` 与帧里的 `IsUnlocked` 全走它。三处各写一遍
    // 比较的是同步后的有效等级，与替换链共用一份读数。
    //
    // 收的是已经找到的 spec 而不是 id：手上已经有 spec 时不该再解析一次 id（`IsUnlocked(id)`
    // 内部要再走一遍替换解析与二分查找）。链在走完、遇到等级门或即将重复访问动作时停止。
    private bool IsLevelEnoughFor(in SimulatedActionSpec spec) => EffectivePlayerLevel >= spec.Level;

    // 已学会判定：规格存在（含替换解析）且满足等级门槛（对应 `MemApiAction.IsUnlocked` 的 `GetActionStatus != 559` 语义）。
    public bool IsUnlocked(uint spellId) => TryFindSpec(spellId, out var spec) && IsLevelEnoughFor(spec);

    // 模拟环境下 `IsLevelEnough` 与 `IsUnlocked` 同源（均由规格存在性 + 等级门槛决定）。
    public bool IsLevelEnough(uint spellId) => IsUnlocked(spellId);

    public bool IsActionOffCooldown(uint spellId) => TryFindSpec(spellId, out var spec) && RecastReadyInMs(spec) <= 0;

    public bool IsResourceSufficient(uint spellId) =>
        TryFindSpec(spellId, out var spec) && _player.CurrentMp >= ResourceCostOf(spec);


    private ActionUseResult Fail(uint actionId, ActionUseFailureKind kind, string reason)
    {
        LastFailureActionId = actionId;
        LastFailureReason = reason;
        return ActionUseResult.Fail(kind, reason);
    }

    // 目标校验：解析不到、已死亡或不可选中 → 失败（与宿主 ValidateLive 的 TargetUnavailable 同一口径）。
    // 射程单独一档报出来，因为"太远了"与"目标没了"是作者要分开处理的两件事。
    private bool TryValidateTarget(in SimulatedActionSpec spec, ResolvedActionTarget target, out string failureReason)
    {
        var targetsDead = spec.RequiresDeadPartyMember || spec.RequiresDeadPlayer;
        if (targetsDead && target.Kind != ResolvedActionTargetKind.ObjectId)
        {
            failureReason = "需要倒地的玩家";
            return false;
        }

        if (target.Kind == ResolvedActionTargetKind.ObjectId)
        {
            if (target.ObjectId == 0)
            {
                failureReason = "目标的 object id 是 0";
                return false;
            }

            if (!TryReadLiveEntity(target.ObjectId, out var entity) || entity.IsTargetable != true
                || entity.IsDead != targetsDead
                || (spec.RequiresDeadPartyMember && entity.Category != CombatEntityCategory.PartyMember)
                || (spec.RequiresDeadPlayer && !CanRaiseEntity(entity)))
            {
                failureReason = $"目标 {target.ObjectId} 已死亡或不可选中";
                return false;
            }
        }

        switch (CheckActionRange(spec.ActionId, target))
        {
            case ActionRangeCheck.Ok:
                failureReason = string.Empty;
                return true;
            case ActionRangeCheck.OutOfRange:
                OutOfRangeFailureCount++;
                failureReason = $"目标超出动作 {spec.ActionId} 的射程";
                return false;
            case ActionRangeCheck.LineOfSightBlocked:
                failureReason = $"Target {target.ObjectId} is not in line of sight for action {spec.ActionId}";
                return false;
            default:
                failureReason = $"动作 {spec.ActionId} 的目标解析不到";
                return false;
        }
    }

    private static bool CanRaiseEntity(in EntitySnapshot entity) =>
        (entity.Category == CombatEntityCategory.PartyMember && entity.IsPlayerCharacter != false)
        || entity is { Category: CombatEntityCategory.Friendly, IsPlayerCharacter: true, IsHostile: false };
}


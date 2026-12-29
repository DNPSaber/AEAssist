using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.MemApi;

// 动作执行 MemApi 接口及伴生纯值类型（动作类别、失败类别、道具状态、动作序号、使用结果）。
public interface IMemApiAction
{
    void ScheduleOwnedStatusRemoval(uint statusId, long delayMs) { }
    // ── 技能释放追踪 ────────────────────────────────────────────────

    /// <summary>当前动画锁剩余时间 (ms)</summary>
    float AnimationLock { get; }

    // ── 玩家速度属性（GCD 的输入） ──────────────────────────────────

    /// <summary>当前技能速度（`PlayerState.Attributes[45]`）；读不到为 null。</summary>
    uint? SkillSpeed { get; }

    /// <summary>当前咏唱速度（`PlayerState.Attributes[46]`）；读不到为 null。</summary>
    uint? SpellSpeed { get; }

    // ── 玩家战斗属性（伤害判定与调试读数的输入） ─────────────────────

    /// <summary>当前暴击（`PlayerState.Attributes[27]`，即 `PlayerAttribute.CriticalHit`）；读不到为 null。</summary>
    uint? CriticalHit { get; }

    /// <summary>当前直击（`PlayerState.Attributes[22]`，即 `PlayerAttribute.DirectHitRate`）；读不到为 null。</summary>
    uint? DirectHit { get; }

    /// <summary>当前信念（`PlayerState.Attributes[44]`，即 `PlayerAttribute.Determination`）；读不到为 null。</summary>
    uint? Determination { get; }

    // ── 可用性 ──────────────────────────────────────────────────────

    /// <summary>技能是否已解锁（按传入的原始动作 ID 查询原生状态 != 559；等级同步判定请同时调用 <see cref="IsLevelEnough"/>）。</summary>
    bool IsUnlocked(uint spellId);
    /// <summary>技能是否可用 (CD 就绪且资源足够；按传入 ID 直接查询原生状态)。</summary>
    bool IsReady(uint spellId);
    /// <summary>技能使用条件是否满足（按替换后动作 ID 检查资源、连击、状态等前置条件）；忽略复唱计时与读条/动画锁。
    /// <paramref name="targetSelf"/> 为 true 时以本地玩家自身为目标检查。</summary>
    bool AreUseConditionsMet(uint spellId, bool targetSelf = false);

    /// <summary>以指定对象检查就绪（按传入 ID 直接查询），用于目标状态参与原生判定的动作。</summary>
    bool IsReadyOnTarget(uint spellId, ulong targetObjectId) => IsReady(spellId);
    /// <summary>读取新月岛当前已解锁的辅助技能槽，来源不可用时返回全空。</summary>
    PhantomActionSlots ReadPhantomActions() => default;
    /// <summary>按槽位独立读取当前副本特殊动作（Duty Action）快照写入目标缓冲区；来源不可用时返回 0。</summary>
    int ReadDutyActions(Span<DutyActionSlotSnapshot> destination) => 0;
    /// <summary>目标型 GCD 能否在复唱结束前进入游戏队列；读不到时为 false。</summary>
    bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId = 0xE000_0000) => false;
    /// <summary>目标型 GCD 能否在复唱结束前进入游戏队列；<paramref name="ignoreActionQueued"/> 为 true 时允许覆盖已有原生队列。</summary>
    bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId, bool ignoreActionQueued)
        => CanQueueGcd(spellId, cooldownRemainingMs, targetObjectId);
    /// <summary>等级是否满足技能要求</summary>
    bool IsLevelEnough(uint spellId);
    /// <summary>技能冷却是否已转好 (含滑步窗口, 由游戏判定)</summary>
    bool IsActionOffCooldown(uint spellId);
    /// <summary>技能资源是否够 (MP/职业资源等); 只看资源, 不含冷却与目标条件</summary>
    bool IsResourceSufficient(uint spellId);

    // ── GCD ──────────────────────────────────────────────────────────

    /// <summary>获取 GCD 总时长 (ms)</summary>
    float GetGCDDurationMs();
    /// <summary>获取 GCD 剩余时间 (ms)</summary>
    float GetRemainingGCDMs();

    /// <summary>读取游戏的连击动作与剩余时间；读不到为 null，没有连击为空快照。</summary>
    ComboSnapshot? ReadCombo() => null;

    // ── 冷却 ─────────────────────────────────────────────────────────

    /// <summary>技能还要多久能用 (ms)；还有充能层时是 0 (多充能技能不是"攒满才算好")</summary>
    float GetCooldownMs(uint spellId);
    /// <summary>下一层充能还要多久 (ms)；已满充能或无充能技能是 0</summary>
    float GetNextChargeMs(uint spellId);
    /// <summary>获取技能复唱总时长 (不是剩余)</summary>
    TimeSpan GetRecastTime(uint spellId);

    // ── 充能 ────────────────────────────────────────────────────────

    /// <summary>当前充能层数（按传入 ID 直接查询）。</summary>
    uint CurrentCharges(uint spellId);
    /// <summary>最大充能层数（按替换后动作 ID 及有效等级查询）。</summary>
    int MaxCharges(uint spellId);

    // ── 连击 ────────────────────────────────────────────────────────

    /// <summary>检查技能是否会因连击而变化, 返回变化后的技能 ID</summary>
    uint CheckActionChange(uint spellId);

    // ── 射程 / 视线 ─────────────────────────────────────────────────

    /// <summary>检查技能的射程与视线。两者分开报，因为宿主的错误码也分开——
    /// 合成一个 bool 会让"视线被挡"永远显示成"超出射程"。</summary>
    ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget);
    /// <summary>获取技能射程</summary>
    float GetActionRange(uint spellId);
    /// <summary>
    /// 动作所在的复唱组下标（按传入 ID 直接查询）；读不到时为 null。同组动作共用复唱计时，作者据此判断"这一发和刚才那发
    /// 是不是同一个"（帧里的 ActionStateSnapshot.RecastGroup 就是它）。
    /// </summary>
    ushort? RecastGroup(uint spellId);

    /// <summary>判断动作是否属于公共 GCD 通道（主复唱组或附加复唱组为公共 GCD 组）；不可判定时返回 null。</summary>
    bool? IsGcdAction(uint spellId)
        => RecastGroup(spellId) is { } group ? group == 57 : null;

    // ── 咏唱 ────────────────────────────────────────────────────────

    /// <summary>当前正在咏唱的技能 ID, 0 表示无</summary>
    uint CurrentCastingActionId();
    /// <summary>读取当前读条动作、类别与目标；未读条时返回 null。</summary>
    BattleCastRead? ReadCurrentCast() => CurrentCastingActionId() is var id and > 0 ? new BattleCastRead(id, 1, 0, false) : null;
    /// <summary>为仍匹配的本地玩家撤掉动作队列、取消当前读条并关闭自动攻击。来源不可用时跳过对应步骤。</summary>
    void SuppressCombatActions(ulong expectedPlayerId) { }
    /// <summary>Clear the action queue and stop auto-attacks without interrupting the current cast.</summary>
    void SuppressPendingCombatActions(ulong expectedPlayerId) => SuppressAutoAttack(expectedPlayerId);
    /// <summary>为仍匹配的本地玩家关闭自动攻击（不取消读条、不清空队列）。来源不可用时跳过。</summary>
    void SuppressAutoAttack(ulong expectedPlayerId) { }
    /// <summary>为仍匹配的本地玩家取消当前读条并清掉原生待发队列（不关闭自动攻击，忽略坐骑与任务道具读条）。实际触发取消时返回 true。</summary>
    bool TryCancelCast(ulong expectedPlayerId) => false;
    /// <summary>动作咏唱时长毫秒; 瞬发动作是 0 (真实事实, 不是缺失)</summary>
    long GetCastTimeMs(uint spellId);

    // ── 道具 / 药水 ───────────────────────────────────────────────────

    /// <summary>读取道具自身状态 (背包是否持有 + 道具复唱)。
    /// 物品不进动作采样表, 也不产生动作事件, 所以这两个事实是它唯一的来源。</summary>
    ItemStateRead ReadItemState(uint itemId);

    /// <summary>按背包实际持有解析可提交的物品 ID：HQ 优先，只有 NQ 时回退基础 ID。</summary>
    uint ResolveUsableItemId(uint itemId) => itemId;

    /// <summary>收集背包四页（不含装备栏与军械库）当前持有的全部物品基础 ID（去重写入 <paramref name="destination"/>）。
    /// 返回 <c>true</c> 表示底层已完成单次容器扫描；返回 <c>false</c> 表示不支持或内存不可读，调用方应回退按物品查询。</summary>
    bool TryCollectOwnedInventoryItemIds(ISet<uint> destination) => false;

    /// <summary>读取玩家动作序号, 并在序号推进时给出这一次动作的实际 id。
    /// 这是"动作真的发出去了"的唯一真实来源: 序号由游戏自己维护, 不是宿主推断出来的。</summary>
    ActionSequenceRead ReadActionSequence();

    /// <summary>读取游戏技能队列和当前动作序号；空队列的技能 ID 为 0，读不到为 null。</summary>
    ActionQueueRead? ReadActionQueue() => null;

    /// <summary>清空游戏原生单槽动作队列（用于手动 GCD 覆盖 ACR 预排队的原生队列，不打断当前读条）。</summary>
    void ClearActionQueue() { }

    /// <summary>对显示此技能的可见热栏槽（普通热栏、十字热键栏与 W 十字热键栏）触发原生按压动画；热栏不可用时跳过。</summary>
    void PulseHotbarAction(uint actionId) { }

    // ── 执行 ───────────────────────────────────────────────────────────

    /// <summary>单次批采样热键/支援技能 UI 状态，避免同一技能每帧多次调用原生动作管理器。</summary>
    HotkeyActionUiSnapshot SampleHotkeyUiState(
        uint spellId,
        bool checkActionChange = false,
        bool includeConditionChecks = true,
        bool targetSelfForConditions = false)
    {
        var actualId = checkActionChange ? CheckActionChange(spellId) : spellId;
        if (actualId == 0)
            actualId = spellId;
        var cooldownMs = GetCooldownMs(actualId);
        var nextChargeMs = GetNextChargeMs(actualId);
        var currentCharges = CurrentCharges(actualId);
        var maxCharges = MaxCharges(actualId);
        var unlocked = includeConditionChecks && IsUnlocked(actualId);
        var levelEnough = includeConditionChecks && IsLevelEnough(actualId);
        var resourceOk = includeConditionChecks && unlocked && IsResourceSufficient(actualId);
        var conditionsMet = includeConditionChecks && AreUseConditionsMet(actualId, targetSelfForConditions);
        return new HotkeyActionUiSnapshot(
            actualId, cooldownMs, nextChargeMs, currentCharges, maxCharges,
            unlocked, levelEnough, resourceOk, conditionsMet);
    }

    /// <summary>执行动作</summary>
    ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target);
}

/// <summary>单个副本特殊动作（Duty Action）槽位的只读快照（零分配纯值）。</summary>
public readonly record struct DutyActionSlotSnapshot(
    uint ActionId,
    uint AdjustedActionId,
    bool IsActive,
    byte CurrentCharges,
    byte MaxCharges,
    float CooldownRemainingMs,
    float CastTimeMs,
    bool IsGcd,
    bool IsTargetArea,
    float RangeYalms);

/// <summary>当前本地玩家原生读条快照（零分配纯值）。</summary>
public readonly record struct BattleCastRead(uint ActionId, byte ActionType, ulong TargetObjectId, bool IsMountOrEventItem);

/// <summary>射程/视线检查结果。</summary>
public enum ActionRangeCheck : byte
{
    /// <summary>在射程内且视线通畅。</summary>
    Ok,
    /// <summary>超出技能距离。</summary>
    OutOfRange,
    /// <summary>距离够但视线被地形挡住。</summary>
    LineOfSightBlocked,
    /// <summary>目标解析不到（对象不存在或已失效）。</summary>
    TargetUnresolved
}

/// <summary>原生动作类别及技能 ID 约束。</summary>
public enum NativeActionKind
{
    /// <summary>技能动作。</summary>
    Action,
    /// <summary>物品。</summary>
    Item,
    /// <summary>药水。</summary>
    Potion,
    /// <summary>仅提交与请求 ID 一致的实时技能。</summary>
    ExactAction
}
/// <summary>动作使用失败的类别。</summary>
public enum ActionUseFailureKind
{
    /// <summary>无失败。</summary>
    None,
    /// <summary>动作管理不可用（如未登录/受限环境）。</summary>
    ActionManagerUnavailable,
    /// <summary>目标解析失败。</summary>
    TargetResolutionFailed,
    /// <summary>底层使用动作调用失败。</summary>
    UseActionFailed,
    /// <summary>精确提交的实时技能 ID 与请求 ID 不一致。</summary>
    ActionIdChanged
}

/// <summary>道具自身状态：背包里有没有, 以及道具自己的复唱(CD)转没转。</summary>
public readonly record struct ItemStateRead(
    // 背包中是否持有该道具。
    bool Owned,
    // 复唱计时是否在转。
    bool RecastActive,
    // 复唱总时长毫秒。
    float RecastTotalMs,
    // 复唱已过去毫秒。
    float RecastElapsedMs)
{
    /// <summary>复唱剩余毫秒; 没在复唱时为 0。</summary>
    public float RecastRemainingMs => RecastActive ? MathF.Max(0f, RecastTotalMs - RecastElapsedMs) : 0f;
}

/// <summary>玩家动作序号的一次观测。
/// Available 为 false 表示来源整体读不到, 此时绝不能当成"这帧没有动作"。
/// Advanced 为 true 表示序号相对上一次观测推进了, 即这期间确实用掉了一个动作。</summary>
public readonly record struct ActionSequenceRead(
    // 来源是否可读 (ActionManager 可用)。
    bool Available,
    // 序号是否相对上一次读取推进了。
    bool Advanced,
    // 当前序号; 序号绕回时也跟着绕回, 调用方只做相等比较。
    ushort Sequence,
    // 这次动作的实际 id; 0 表示序号推进了但没能确定是哪一个动作。
    uint ActionId)
{
    /// <summary>来源不可读。</summary>
    public static ActionSequenceRead Unavailable { get; } = new(false, false, 0, 0);
}

/// <summary>游戏技能队列的只读快照；动作序号用于区分排队与实际出手。</summary>
public readonly record struct ActionQueueRead(uint ActionId, ulong TargetObjectId, ushort Sequence);

/// <summary>动作使用结果的纯值：成功与否 + 失败类别与原因。</summary>
public sealed record ActionUseResult(
    // 是否成功执行。
    bool Succeeded,
    // 失败类别（成功时为 None）。
    ActionUseFailureKind FailureKind,
    // 失败原因说明（成功时为 null）。
    string? FailureReason)
{
    /// <summary>实际传入原生 UseAction/UseActionLocation 的 ID。未调用或复用未调整的成功结果时为空。</summary>
    public uint? NativeSubmittedActionId { get; init; }

    /// <summary>精确提交被拦截时读取到的调整后 ID，未观测时为空。</summary>
    public uint? ObservedAdjustedActionId { get; init; }

    /// <summary>未调整 ID 的共享成功结果。</summary>
    public static ActionUseResult Success { get; } = new(true, ActionUseFailureKind.None, null);

    /// <summary>按失败类别与原因构造失败结果。</summary>
    public static ActionUseResult Fail(ActionUseFailureKind failureKind, string failureReason) => new(false, failureKind, failureReason);

    /// <summary>精确提交遇到 ID 变化时返回失败；无需拦截时返回 null。</summary>
    public static ActionUseResult? CheckExactActionId(NativeActionKind kind, uint requestedId, uint adjustedId) =>
        kind == NativeActionKind.ExactAction && requestedId != adjustedId
            ? new ActionUseResult(false, ActionUseFailureKind.ActionIdChanged, $"Action ID changed from {requestedId} to {adjustedId}")
                { ObservedAdjustedActionId = adjustedId }
            : null;
}

/// <summary>HQ/NQ 物品 ID 的纯解析规则，供原生背包读取与单测共用。</summary>
public static class ItemIdResolver
{
    public const uint HqOffset = 1_000_000;

    public static uint BaseItemId(uint itemId) => itemId >= HqOffset ? itemId - HqOffset : itemId;

    public static uint Resolve(uint itemId, int nqCount, int hqCount)
    {
        if (itemId == 0)
            return 0;
        var baseItemId = BaseItemId(itemId);
        if (hqCount > 0)
            return baseItemId + HqOffset;
        return baseItemId;
    }
}

/// <summary>热键与支援技能 UI 单次批采样快照（零堆分配）。</summary>
public readonly record struct HotkeyActionUiSnapshot(
    uint ActualActionId,
    float CooldownMs,
    float NextChargeMs,
    uint CurrentCharges,
    int MaxCharges,
    bool IsUnlocked,
    bool IsLevelEnough,
    bool IsResourceSufficient,
    bool AreConditionsMet);

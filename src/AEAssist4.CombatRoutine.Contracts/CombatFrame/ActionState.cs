using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
// ─────────────────────────── 动作状态与事件 ───────────────────────────

/// <summary>单个声明动作在采样时刻的可用状态。</summary>
public readonly record struct ActionStateSnapshot(
    // 声明键（来自 ActionCatalog）。
    ActionCatalogKey ActionKey,
    // 该动作条目的可用性。
    Availability Availability,
    // 规范动作 id，原样来自 ActionCatalog 声明。Potion 可以是 0，表示物品 id 由宿主按用户配置解析。
    uint CanonicalId,
    // 解析后的实际 id（动作变换结果或宿主解析出的药水物品 id）；null 表示无法解析或无需变换，宿主不提交。
    uint? ResolvedId,
    // 是否已解锁。
    bool? IsUnlocked,
    // 当前是否可用（CD/资源充足）。
    bool? IsUsable,
    // 冷却总时长毫秒。
    long? CooldownDurationMs,
    // 冷却剩余毫秒。
    long? CooldownRemainingMs,
    // 当前充能数。
    byte? CurrentCharges,
    // 最大充能数。
    byte? MaximumCharges,
    // 下一层充能剩余毫秒。
    long? NextChargeRemainingMs,
    // 咏唱时间毫秒。
    long? CastTimeMs,
    // 后摇动画锁毫秒。
    long? AnimationLockMs,
    // 复唱组：同组的动作共用复唱计时，作者据此判断"这一发和刚才那发是不是同一个（该不该去重）"。
    ushort? RecastGroup,
    // 射程（yalms）。
    float? RangeYalms,
    // 目标兼容性（自目标/敌人/地面等）。
    ActionTargetCompatibility? TargetCompatibility,
    // 冷却是否已转好（含滑步窗口，由游戏判定）；null 表示这一项读不到。
    bool? IsOffCooldown = null,
    // 资源是否充足（MP/职业资源）；与 IsOffCooldown 配合区分不可用原因，null 表示不可读。
    bool? IsResourceSufficient = null)
{
    /// <summary>当前目标缺少敌对标记时，游戏确认此动作接受的目标 ID。未确认时为 null。</summary>
    public ulong? NativeAcceptedTargetObjectId { get; init; }
}

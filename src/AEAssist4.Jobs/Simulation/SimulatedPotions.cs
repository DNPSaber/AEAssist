namespace AEAssist4.Jobs;

/// <summary>
/// 共享 100 级爆发药（4 级宝药 HQ）模拟动作规格与「强化药」状态增伤修正。
/// </summary>
public static class SimulatedPotions
{
    /// <summary>「强化药」状态 ID。</summary>
    public const uint MedicatedStatusId = 49;

    /// <summary>「强化药」持续时长（毫秒）。</summary>
    public const long MedicatedDurationMs = 30_000;

    /// <summary>HQ 宝药复唱时长（毫秒，4 分 30 秒）。</summary>
    public const float PotionRecastMs = 270_000f;

    /// <summary>喝药动画锁（毫秒；按国服 7.58 FFLogs Enc 102 实测双插众数对齐 800ms 档）。</summary>
    public const float PotionAnimationLockMs = 800f;

    /// <summary>「强化药」模拟增伤倍率。</summary>
    public const float MedicatedDamageMultiplier = 1.10f;

    /// <summary>4 级刚力之宝药物品 ID。</summary>
    public const uint StrengthPotionItemId = 49234;

    /// <summary>4 级巧力之宝药物品 ID。</summary>
    public const uint DexterityPotionItemId = 49235;

    /// <summary>4 级意力之宝药物品 ID。</summary>
    public const uint IntelligencePotionItemId = 49237;

    /// <summary>4 级意念之宝药物品 ID。</summary>
    public const uint MindPotionItemId = 49238;

    /// <summary>刚力之宝药模拟规格（坦克 / 近战力量系）。</summary>
    public static SimulatedActionSpec Strength { get; } = Create(StrengthPotionItemId);

    /// <summary>巧力之宝药模拟规格（远敏 / 忍者 / 蝰蛇敏捷系）。</summary>
    public static SimulatedActionSpec Dexterity { get; } = Create(DexterityPotionItemId);

    /// <summary>意力之宝药模拟规格（法系智力系）。</summary>
    public static SimulatedActionSpec Intelligence { get; } = Create(IntelligencePotionItemId);

    /// <summary>意念之宝药模拟规格（治疗精神系）。</summary>
    public static SimulatedActionSpec Mind { get; } = Create(MindPotionItemId);

    /// <summary>通用的「强化药」自身定时增伤修正。</summary>
    public static SimulatedDamageModifier MedicatedModifier { get; } =
        new(MedicatedStatusId, SimulatedDamageSide.Player, MedicatedDamageMultiplier);

    private static SimulatedActionSpec Create(uint itemId) =>
        SimulatedActionSpec.Item(itemId, recastMs: PotionRecastMs, animationLockMs: PotionAnimationLockMs) with
        {
            AppliedStatuses =
            [
                new SimulatedAppliedStatus(MedicatedStatusId, MedicatedDurationMs, Side: SimulatedStatusSide.Self)
            ]
        };
}

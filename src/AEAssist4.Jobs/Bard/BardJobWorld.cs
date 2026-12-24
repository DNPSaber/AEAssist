using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Bard;

// 诗人的世界侧数据：动作表、药水、时间口径、量谱规则与增伤/概率/威力缩放表。
// 世界只读这些数据，不认职业；这里的表都来自本包的 `BardActionTable`。
public sealed class BardJobWorld : IJobWorld
{
    private static readonly SimulatedActionTable LevelCache = new(
        100,
        static level => BuildForLevel(level));

    private static IReadOnlyList<SimulatedActionSpec> BuildForLevel(byte level)
    {
        var filtered = SimulatedActionTable.FilterForLevel(BardActionTable.BardDefaults, level);
        if (level >= BardGaugeFacts.EnhancedEmpyrealArrowLevel)
            return filtered;

        // 68 级特性解锁前，九天连箭不赋予诗心。
        var adjusted = new SimulatedActionSpec[filtered.Count];
        for (var i = 0; i < filtered.Count; i++)
        {
            var spec = filtered[i];
            adjusted[i] = spec.ActionId == 3558 ? spec with { GaugeEffects = null } : spec;
        }

        return Array.AsReadOnly(adjusted);
    }

    public IReadOnlyList<SimulatedActionSpec> Actions => BardActionTable.Actions;

    /// <summary>按动画锁档位取动作表：`Default` 档与 <see cref="Actions"/> 是同一份表。</summary>
    public static IReadOnlyList<SimulatedActionSpec> ActionsForLockProfile(BardLockProfileKind profile) =>
        BardLockProfile.Apply(BardActionTable.Actions, profile);

    public SimulatedActionSpec? Potion => BardActionTable.BardPotion;

    /// <summary>时间口径：诗人各项都取职业中立默认值。</summary>
    public JobWorldTiming Timing { get; } = new();

    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => BardActionTable.BardGaugeRules;

    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => BardActionTable.BardDamageModifiers;

    public IReadOnlyList<SimulatedRateModifier> RateModifiers => BardActionTable.BardRateModifiers;

    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => BardActionTable.BardPotencyScalings;

    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => BardActionTable.BardLinearPotencyScalings;

    public IReadOnlyList<SimulatedHitScaling> HitScalings => BardActionTable.BardHitScalings;

    /// <summary>每个世界实例新建一份可变模型，不共享状态。</summary>
    public JobGaugeModel CreateGaugeModel() => BardGaugeModel.CreateDefault();

    /// <summary>从诗人载荷里读字段；载荷不是诗人量谱时返回 false 并给 0。</summary>
    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        if (gauge.Kind != JobGaugeKind.Bard)
        {
            value = 0;
            return false;
        }

        return BardGaugeModel.TryReadFieldOf(gauge.Bard, field, out value);
    }

    /// <summary>该等级下可用的动作表：等级不够的行被滤掉。</summary>
    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => LevelCache.ForLevel(level);

    /// <summary>按 catalog key 取动作 id；不在表里返回 false。</summary>
    public bool TryGetActionId(string catalogKey, out uint? actionId) =>
        BardActionTable.TryGetActionId(catalogKey, out actionId);
}

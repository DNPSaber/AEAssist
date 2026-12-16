using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Machinist;

// 机工的世界侧数据：动作表、药水、增伤修正与时间口径。
public sealed class MachinistJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = MachinistActions.Catalog.Entries
        .ToFrozenDictionary(entry => entry.Key.Value, entry => entry.CanonicalId, StringComparer.OrdinalIgnoreCase);

    /// <summary>动作表。</summary>
    public IReadOnlyList<SimulatedActionSpec> Actions => MachinistActionTable.Actions;

    /// <summary>100 级爆发药（4 级巧力之宝药 HQ）。</summary>
    public SimulatedActionSpec? Potion => MachinistActionTable.Potion;

    /// <summary>时间口径：机工各项都是职业中立默认值。</summary>
    public JobWorldTiming Timing { get; } = new();

    /// <summary>量谱累积规则。</summary>
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];

    /// <summary>定时/常驻增伤表。</summary>
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers { get; } = [SimulatedPotions.MedicatedModifier];

    /// <summary>暴击/直击率修正。</summary>
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];

    /// <summary>按条件分档的威力表。</summary>
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];

    /// <summary>按量谱字段线性增长的威力表。</summary>
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];

    /// <summary>按条件分档的命中段数表。</summary>
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];

    /// <summary>为每个世界实例新建一份可变的机工量谱模型。</summary>
    public JobGaugeModel CreateGaugeModel() => new MachinistGaugeModel();

    /// <summary>从一份机工载荷里读字段；载荷不是机工量谱时读不到。</summary>
    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        if (gauge.Kind != JobGaugeKind.Machinist)
        {
            value = 0;
            return false;
        }

        return MachinistGaugeModel.TryReadFieldOf(gauge.Machinist, field, out value);
    }

    /// <summary>这个等级下可用的机工动作表（按等级口径配置各行的数值与解锁）。</summary>
    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        MachinistActionSpecs.ForLevel(level);

    /// <summary>按 catalog key 取动作 id；<c>potion</c> 无固定动作 id 返回 null。</summary>
    public bool TryGetActionId(string catalogKey, out uint? actionId)
    {
        if (string.Equals(catalogKey, "potion", StringComparison.OrdinalIgnoreCase))
        {
            actionId = null;
            return true;
        }

        if (ActionIdsByKey.TryGetValue(catalogKey, out var id))
        {
            actionId = id;
            return true;
        }

        actionId = null;
        return false;
    }
}

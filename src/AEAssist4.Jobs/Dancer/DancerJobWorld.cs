using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist4.Jobs.Dancer;

/// <summary>供离线模拟器读取的舞者动作表、量谱、技巧舞步团辅增伤与进攻之探戈发动率修正。</summary>
internal sealed class DancerJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = DancerActions.Catalog.Entries
        .ToFrozenDictionary(entry => entry.Key.Value, entry => entry.CanonicalId, StringComparer.OrdinalIgnoreCase);

    internal static readonly IReadOnlyList<SimulatedDamageModifier> Damage =
    [
        new(StandardFinishStatus, SimulatedDamageSide.Player, StandardFinishDamageMultiplier),
        new(TechnicalFinishStatus, SimulatedDamageSide.Player, TechnicalFinishDamageMultiplier, PartyWide: true),
        SimulatedPotions.MedicatedModifier
    ];

    internal static readonly IReadOnlyList<SimulatedRateModifier> Rates =
    [
        new(SimulatedActionCondition.OwnsStatus(DevilmentStatus),
            CriticalHitRateBonus: DevilmentCritBonus,
            DirectHitRateBonus: DevilmentDirectHitBonus)
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = DancerActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Dexterity;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => Rates;
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new DancerSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => DancerGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new DancerGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : DancerActionTable.ForLevel(level);

    public bool TryGetActionId(string catalogKey, out uint? actionId)
    {
        if (ActionIdsByKey.TryGetValue(catalogKey, out var id))
        {
            actionId = id == 0 ? null : id;
            return true;
        }

        actionId = null;
        return false;
    }
}

using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.DarkKnight;

/// <summary>模拟器使用的暗黑骑士动作表与自定义量谱。</summary>
internal sealed class DarkKnightJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = DarkKnightActions.Catalog.Entries
        .Append(DarkKnightActions.Grit)
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<SimulatedDamageModifier> Damage { get; } =
    [
        new(0, SimulatedDamageSide.Player, 1.1f, Condition: SimulatedActionCondition.GaugeNotEquals(SimulatedGaugeField.DarksideRemainingMs, 0)),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions => ActionsForLevel(DarkKnightJobFacts.MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Strength;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new DarkKnightSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => DarkKnightGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new DarkKnightGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value) =>
        DarkKnightGaugeModel.TryRead(gauge.Kind == JobGaugeKind.DarkKnight ? gauge.DarkKnight : null, field, out value);

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => DarkKnightActionTable.ForLevel(level);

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

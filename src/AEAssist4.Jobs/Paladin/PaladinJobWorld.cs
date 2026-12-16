using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Paladin;

/// <summary>模拟器使用的骑士动作表与战逃反应增伤。</summary>
internal sealed class PaladinJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = PaladinActions.Catalog.Entries
        .Append(PaladinActions.IronWill)
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<SimulatedDamageModifier> Damage { get; } =
    [
        new(PaladinJobFacts.FightOrFlightStatus, SimulatedDamageSide.Player, 1.25f),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions => ActionsForLevel(100);
    public SimulatedActionSpec? Potion => SimulatedPotions.Strength;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new PaladinSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => PaladinGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new PaladinGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => PaladinActionTable.ForLevel(level);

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

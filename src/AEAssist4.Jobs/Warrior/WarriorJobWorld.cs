using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Warrior;

/// <summary>模拟器使用的战士动作表与战场风暴增伤。</summary>
internal sealed class WarriorJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = WarriorActions.Catalog.Entries
        .Append(WarriorActions.Defiance)
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<SimulatedDamageModifier> Damage { get; } =
    [
        new(WarriorJobFacts.TempestStatus, SimulatedDamageSide.Player, 1.1f),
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

    public JobGaugeModel CreateGaugeModel() => new WarriorGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value) =>
        WarriorGaugeModel.TryRead(gauge.Kind == JobGaugeKind.Warrior ? gauge.Warrior : null, field, out value);

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => WarriorActionTable.ForLevel(level);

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

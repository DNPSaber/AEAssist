using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist4.Jobs.Samurai;

/// <summary>离线模拟中的国服 7.58 武士动作表、风月增伤、风花加速与量谱钩子。</summary>
public sealed class SamuraiJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = SamuraiActions.Catalog.Entries
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<SimulatedDamageModifier> Damage { get; } =
    [
        new(FugetsuStatus, SimulatedDamageSide.Player, FugetsuDamageMultiplier),
        SimulatedPotions.MedicatedModifier
    ];

    internal static JobWorldTiming SamuraiTiming { get; } = new()
    {
        HasteStatusId = FukaStatus,
        HasteMultiplier = FukaHasteMultiplier
    };

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = SamuraiActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Strength;
    public JobWorldTiming Timing => SamuraiTiming;
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new SamuraiSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => SamuraiGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new SamuraiGaugeModel();

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : SamuraiActionTable.ForLevel(level);

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value) =>
        SamuraiGaugeModel.TryReadFieldOf(gauge.Kind == JobGaugeKind.Samurai ? gauge.Samurai : null, field, out value);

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

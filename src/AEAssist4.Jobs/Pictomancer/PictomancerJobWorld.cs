using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>离线模拟中的国服绘灵技能、量谱与星空增伤。</summary>
public sealed class PictomancerJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = PictomancerActions.Catalog.Entries
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static readonly IReadOnlyList<SimulatedDamageModifier> Modifiers =
    [
        new(Starry, SimulatedDamageSide.Player, 1.05f, PartyWide: true),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = PictomancerActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Intelligence;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Modifiers;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new PictomancerSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => PictomancerGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new PictomancerGaugeModel();
    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : PictomancerActionTable.ForLevel(level);

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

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

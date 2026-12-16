using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist4.Jobs.Viper;

/// <summary>模拟器使用的蝰蛇剑士动作表、猛袭 10% 增伤与疾速 15% 加速口径。</summary>
internal sealed class ViperJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = ViperActions.Catalog.Entries
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<SimulatedDamageModifier> Damage { get; } =
    [
        new(HuntersInstinctStatus, SimulatedDamageSide.Player, HuntersInstinctMultiplier),
        SimulatedPotions.MedicatedModifier
    ];

    internal static JobWorldTiming SharedTiming { get; } = new()
    {
        HasteStatusId = SwiftscaledStatus,
        HasteMultiplier = SwiftscaledHaste
    };

    public IReadOnlyList<SimulatedActionSpec> Actions => ActionsForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Dexterity;
    public JobWorldTiming Timing => SharedTiming;
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new ViperSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => ViperGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new ViperGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => ViperActionTable.ForLevel(level);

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

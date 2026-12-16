using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist4.Jobs.BlackMage;

/// <summary>离线模拟中的国服 7.58 黑魔法师技能表、量谱模型、黑魔纹加速与模拟钩子。</summary>
public sealed class BlackMageJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = BlackMageActions.Catalog.Entries
        .ToFrozenDictionary(entry => entry.Key.Value, entry => entry.CanonicalId, StringComparer.OrdinalIgnoreCase);

    internal static readonly IReadOnlyList<SimulatedDamageModifier> Damage =
    [
        SimulatedPotions.MedicatedModifier
    ];

    internal static readonly JobWorldTiming SpellTiming = new()
    {
        HasteStatusId = CircleOfPowerStatus,
        HasteMultiplier = LeyLinesHasteMultiplier
    };

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = BlackMageActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Intelligence;
    public JobWorldTiming Timing => SpellTiming;
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new BlackMageSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => BlackMageGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new BlackMageGaugeModel();

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : BlackMageActionTable.ForLevel(level);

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

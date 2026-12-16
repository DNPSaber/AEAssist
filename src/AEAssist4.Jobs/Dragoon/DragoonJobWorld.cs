using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist4.Jobs.Dragoon;

/// <summary>供离线模拟器读取的龙骑士动作表、龙枪/猛枪增伤、战斗连祷暴击团辅与模拟钩子。</summary>
public sealed class DragoonJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = DragoonActions.Catalog.Entries
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static readonly IReadOnlyList<SimulatedDamageModifier> Damage =
    [
        new(PowerSurgeStatus, SimulatedDamageSide.Player, PowerSurgeDamageMultiplier),
        new(LanceChargeStatus, SimulatedDamageSide.Player, LanceChargeDamageMultiplier),
        new(LifeOfTheDragonStatus, SimulatedDamageSide.Player, LifeOfTheDragonDamageMultiplier),
        SimulatedPotions.MedicatedModifier
    ];

    internal static readonly IReadOnlyList<SimulatedRateModifier> Rates =
    [
        new(SimulatedActionCondition.OwnsStatus(BattleLitanyStatus),
            CriticalHitRateBonus: BattleLitanyCritBonus,
            PartyWide: true)
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = DragoonActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Strength;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => Rates;
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new DragoonSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => DragoonGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new DragoonGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : DragoonActionTable.ForLevel(level);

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

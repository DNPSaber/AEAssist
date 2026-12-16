using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist4.Jobs.RedMage;

/// <summary>离线模拟中的国服赤魔法师技能表、量谱、鼓励增伤与模拟钩子。</summary>
public sealed class RedMageJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = RedMageActions.Catalog.Entries
        .ToFrozenDictionary(entry => entry.Key.Value, entry => entry.CanonicalId, StringComparer.OrdinalIgnoreCase);

    internal static readonly JobWorldTiming SpellTiming = new();

    internal static readonly IReadOnlyList<SimulatedDamageModifier> Modifiers =
    [
        // 自身鼓励（1239）+10% 与全队鼓励（1297, +5%, PartyWide）同挂自身时避免双重乘算，拆为 1.10 / 1.05。
        new(EmboldenSelfStatus, SimulatedDamageSide.Player, 1.10f / 1.05f),
        new(EmboldenPartyStatus, SimulatedDamageSide.Player, 1.05f, PartyWide: true),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = RedMageActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Intelligence;
    public JobWorldTiming Timing => SpellTiming;
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Modifiers;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new RedMageSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => RedMageGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new RedMageGaugeModel();

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : RedMageActionTable.ForLevel(level);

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

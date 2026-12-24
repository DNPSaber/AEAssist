using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist4.Jobs.BlueMage;

/// <summary>离线模拟中的国服青魔法师动作、月之笛/破防/惊奇光伤害修正与以太复制双率。</summary>
public sealed class BlueMageJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = BlueMageActions.Catalog.Entries
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = BlueMageActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Intelligence;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];

    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers { get; } =
    [
        new(WaxingNocturneStatus, SimulatedDamageSide.Player, 1.50f),
        new(OffGuardStatus, SimulatedDamageSide.Target, 1.05f, PartyWide: true),
        new(PeculiarLightStatus, SimulatedDamageSide.Target, 1.05f, PartyWide: true),
        new(MightyGuardStatus, SimulatedDamageSide.Player, 0.60f),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedRateModifier> RateModifiers { get; } =
    [
        new(SimulatedActionCondition.OwnsStatus(MimicryDpsStatus), CriticalHitRateBonus: 0.20, DirectHitRateBonus: 0.20)
    ];

    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];

    public IReadOnlyList<SimulatedHitScaling> HitScalings { get; } =
    [
        new(23264, [new(SimulatedActionCondition.InCombat(), 3)]),
        new(23285, [new(SimulatedActionCondition.InCombat(), 8)])
    ];

    public IJobSimulationHooks SimulationHooks { get; } = new BlueMageSimulationHooks();

    public JobGaugeModel CreateGaugeModel() => new BlueMageGaugeModel();

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : BlueMageActionTable.ForLevel(level);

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

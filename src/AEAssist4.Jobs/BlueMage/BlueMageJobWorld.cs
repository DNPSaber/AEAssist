using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist4.Jobs.BlueMage;

/// <summary>离线模拟中的国服青魔法师动作、月之笛/破防/惊奇光伤害修正与以太复制双率。</summary>
public sealed class BlueMageJobWorld : IJobWorld
{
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
        new(23264, [new(SimulatedActionCondition.LacksStatus(uint.MaxValue), 3)]),
        new(23285, [new(SimulatedActionCondition.LacksStatus(uint.MaxValue), 8)])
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
        foreach (var entry in BlueMageActions.Catalog.Entries)
        {
            if (!string.Equals(entry.Key.Value, catalogKey, StringComparison.Ordinal))
                continue;
            actionId = entry.CanonicalId == 0 ? null : entry.CanonicalId;
            return true;
        }

        actionId = null;
        return false;
    }
}

using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist4.Jobs.Ninja;

/// <summary>离线模拟中的国服 7.58 忍者动作表、时间口径、增伤易伤与自定义钩子。</summary>
public sealed class NinjaJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = NinjaActions.Catalog.Entries
        .ToFrozenDictionary(
            entry => entry.Key.Value,
            entry => entry.Kind == ActionKind.Potion ? 0u : entry.CanonicalId,
            StringComparer.OrdinalIgnoreCase);

    internal static readonly JobWorldTiming SpellTiming = new() { GcdRecastMs = HastedGcdRecastMs };

    internal static IReadOnlyList<SimulatedDamageModifier> Damage { get; } =
    [
        new(TrickAttackDebuffStatus, SimulatedDamageSide.Target, 1.10f),
        new(KunaisBaneDebuffStatus, SimulatedDamageSide.Target, 1.10f),
        new(MugDebuffStatus, SimulatedDamageSide.Target, 1.05f, PartyWide: true),
        new(DokumoriDebuffStatus, SimulatedDamageSide.Target, 1.05f, PartyWide: true),
        SimulatedPotions.MedicatedModifier
    ];

    private static readonly IReadOnlyList<SimulatedHitScaling> Hits =
    [
        new(DreamWithinADreamId, [new(SimulatedActionCondition.InCombat(), 3)])
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = NinjaActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Dexterity;
    public JobWorldTiming Timing => SpellTiming;
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => Damage;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => Hits;
    public IJobSimulationHooks SimulationHooks { get; } = new NinjaSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => NinjaGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new NinjaGaugeModel();

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : NinjaActionTable.ForLevel(level);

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

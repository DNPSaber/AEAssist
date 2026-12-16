using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist4.Jobs.Summoner;

/// <summary>供模拟器读取的召唤师动作表、灼热之光团辅增伤与模拟钩子。</summary>
public sealed class SummonerJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = SummonerActions.Catalog.Entries
        .ToFrozenDictionary(entry => entry.Key.Value, entry => entry.CanonicalId, StringComparer.OrdinalIgnoreCase);

    /// <summary>灼热之光（2703）提供全队 +5% 伤害，及「强化药」（49）自身 +10% 伤害。</summary>
    internal static IReadOnlyList<SimulatedDamageModifier> SearingLightModifiers { get; } =
    [
        new(SearingLightStatus, SimulatedDamageSide.Player, 1.05f, PartyWide: true),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions => ActionsForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Intelligence;
    public JobWorldTiming Timing { get; } = new();
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => SearingLightModifiers;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new SummonerSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => SummonerGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new SummonerGaugeModel();

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) => SummonerActionTable.ForLevel(level);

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

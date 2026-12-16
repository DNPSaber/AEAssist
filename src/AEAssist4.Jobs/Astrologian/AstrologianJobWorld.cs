using System.Collections.Frozen;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist4.Jobs.Astrologian;

/// <summary>供离线模拟器读取的占星术士动作表、量谱、占卜团辅增伤与扩展钩子。</summary>
internal sealed class AstrologianJobWorld : IJobWorld
{
    private static readonly FrozenDictionary<string, uint> ActionIdsByKey = AstrologianActions.Catalog.Entries
        .ToFrozenDictionary(entry => entry.Key.Value, entry => entry.CanonicalId, StringComparer.OrdinalIgnoreCase);

    internal static readonly JobWorldTiming SpellTiming = new();

    internal static readonly IReadOnlyList<SimulatedDamageModifier> PartyAndSelfModifiers =
    [
        new(DivinationStatus, SimulatedDamageSide.Player, 1.06f, PartyWide: true),
        new(BalanceStatus, SimulatedDamageSide.Player, 1.03f),
        new(SpearStatus, SimulatedDamageSide.Player, 1.03f),
        SimulatedPotions.MedicatedModifier
    ];

    public IReadOnlyList<SimulatedActionSpec> Actions { get; } = AstrologianActionTable.ForLevel(MaxLevel);
    public SimulatedActionSpec? Potion => SimulatedPotions.Mind;
    public JobWorldTiming Timing => SpellTiming;
    public IReadOnlyList<SimulatedGaugeRule> GaugeRules => [];
    public IReadOnlyList<SimulatedDamageModifier> DamageModifiers => PartyAndSelfModifiers;
    public IReadOnlyList<SimulatedRateModifier> RateModifiers => [];
    public IReadOnlyList<SimulatedPotencyScaling> PotencyScalings => [];
    public IReadOnlyList<SimulatedLinearPotencyScaling> LinearPotencyScalings => [];
    public IReadOnlyList<SimulatedHitScaling> HitScalings => [];
    public IJobSimulationHooks SimulationHooks { get; } = new AstrologianSimulationHooks();
    public IReadOnlyList<CustomGaugeFieldMetadata> CustomGaugeFields => AstrologianGaugeModel.Fields;

    public JobGaugeModel CreateGaugeModel() => new AstrologianGaugeModel();

    public bool TryReadGaugeField(in JobGaugePayload gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        return false;
    }

    public IReadOnlyList<SimulatedActionSpec> ActionsForLevel(byte level) =>
        level == MaxLevel ? Actions : AstrologianActionTable.ForLevel(level);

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

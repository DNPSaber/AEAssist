namespace AEAssist4.Simulation.Melee;

/// <summary>近战副本模拟的综合报告：合并位移贴身率、身位命中、真北效率与世界威力口径。</summary>
public readonly record struct MeleeEncounterReport(
    string ScenarioName,
    double ActiveSeconds,
    double RatedPotencyPerSec,
    double TotalPotency,
    double PositionalPenaltyPotency,
    int PositionalAttempts,
    int PositionalHits,
    int PositionalMisses,
    int PositionalTrueNorthSaves,
    int TrueNorthCasts,
    int TrueNorthWastedCasts,
    double MeleeUptimeRatio,
    double MovingRatio,
    double SupportBuffShare,
    double PartyBuffDamage)
{
    /// <summary>身位命中率（含真北保底；无身位出手时为 1.0）。</summary>
    public double PositionalHitRate => PositionalAttempts > 0 ? (double)PositionalHits / PositionalAttempts : 1.0;
}

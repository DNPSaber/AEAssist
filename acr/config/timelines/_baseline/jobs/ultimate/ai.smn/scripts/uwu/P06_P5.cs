using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Summoner;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 魔导核爆 · 昏乱（魔法）", "[D4] Tank Purge - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 寒风之啸 · 守护之光（AOE自保）", "[D4] Mistral Shriek - Radiant Aegis (AoE only)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

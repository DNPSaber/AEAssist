using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Summoner;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 0, 1212);
        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 魔导核爆 · 昏乱（魔法）", "[D4] Tank Purge - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}

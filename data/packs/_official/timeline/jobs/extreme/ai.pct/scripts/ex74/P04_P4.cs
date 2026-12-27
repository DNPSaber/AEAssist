using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Pictomancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 10088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 重雷 (魔法多段/轻伤) · 昏乱魔法团减", "[D4] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Addle (magic)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}

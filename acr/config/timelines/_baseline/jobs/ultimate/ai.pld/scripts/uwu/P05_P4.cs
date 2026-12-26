using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Paladin;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 究极 · 圣光幕帘", "[MT] Ultima - mit.party.divine_veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 究极 · 武装戍卫", "[MT] Ultima - mit.party.passage_of_arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
    }
}

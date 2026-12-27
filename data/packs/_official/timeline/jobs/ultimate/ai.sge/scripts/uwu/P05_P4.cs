using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);

        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 究极 · 坚角清汁 (Lv78+)", "[H2] Ultima - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 究极 · 整体论 (Lv76+)", "[H2] Ultima - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 究极 · 坚角清汁 (Lv78+)", "[H1] Ultima - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 究极 · 整体论 (Lv76+)", "[H1] Ultima - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
    }
}

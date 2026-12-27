using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25_384, 45_521);

        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 究极 · 策动", "[D3] Ultima - mit.party.tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}

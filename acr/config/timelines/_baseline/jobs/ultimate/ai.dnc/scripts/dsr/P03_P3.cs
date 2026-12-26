using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 核爆灾祸（Magical/MultiHit/High）· 治疗之华尔兹", "[D3] P3 Flare Nova (Magical MultiHit / High) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}

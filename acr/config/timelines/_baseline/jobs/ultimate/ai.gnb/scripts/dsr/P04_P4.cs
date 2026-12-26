using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15_446);
        plan.AllowBurstWindow("p4", 25_371, 33_371);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 光翼闪（Magical/TankBuster/High）· 石之心", "[MT] P4 Brightwing (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 光翼闪（Magical/TankBuster/High）· 石之心", "[ST] P4 Brightwing (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}

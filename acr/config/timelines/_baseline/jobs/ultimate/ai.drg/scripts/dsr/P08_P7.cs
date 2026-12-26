using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dragoon;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 104086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 224086);
        plan.AllowBurstWindow("p7", 263550, 271550);

        plan.OnMechanic("p7_28065_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P7 三剑一体（Physical/TankBuster/Medium）· 牵制 · 错峰牵制(物理)", "[D1] P7 Trinity (Physical TankBuster / Medium) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28065_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P7 三剑一体（Physical/TankBuster/High）· 牵制 · 错峰牵制(物理)", "[D2] P7 Trinity (Physical TankBuster / High) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

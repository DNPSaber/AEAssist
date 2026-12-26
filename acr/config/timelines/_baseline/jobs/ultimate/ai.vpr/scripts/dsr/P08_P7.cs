using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Viper;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29_754, 84_086);
        plan.AllowBurstWindow("p7", 84_086, 104_086);
        plan.AllowBurstWindow("p7", 143_550, 151_550);
        plan.AllowBurstWindow("p7", 204_086, 224_086);
        plan.AllowBurstWindow("p7", 263_550, 271_550);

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

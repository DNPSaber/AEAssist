using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17_047, 25_047);
        plan.AllowBurstWindow("p2", 77_047, 92_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 219_787);
        plan.AllowBurstWindow("p2", 257_047, 265_047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 四剑斩（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P2 Quadruple Slap (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

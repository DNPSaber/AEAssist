using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dragoon;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 天踵（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P5 Heavenly Heel (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 阿斯卡隆之威（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D2] P5 Ascalon's Might (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

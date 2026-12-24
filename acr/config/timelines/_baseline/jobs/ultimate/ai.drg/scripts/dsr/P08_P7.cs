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

        plan.OnMechanic("p7_28065_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 首轮三剑一体（物理顺劈死刑交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28065_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 末段三剑一体（物理顺劈死刑交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

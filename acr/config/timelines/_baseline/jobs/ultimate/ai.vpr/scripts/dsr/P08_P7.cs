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

        plan.OnMechanic("p7_28065_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 天龙·一运三剑一体与死亡轮回剑（物理顺劈前交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28065_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 天龙·二轮三剑一体与十亿核爆剑（物理顺劈前交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

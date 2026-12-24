using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.BlackMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 37605);

        plan.OnMechanic("p5_47892_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 开场双体魔法全屏（群体致命AOE交昏乱）", "P5 _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第二次扑腾腾究极（群体致命魔法AOE交昏乱）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}

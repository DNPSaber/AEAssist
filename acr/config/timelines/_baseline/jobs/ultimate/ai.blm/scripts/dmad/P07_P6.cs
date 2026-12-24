using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.BlackMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 首次魔击（高伤点名开魔罩自保）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 后期高伤死刑（开魔罩自保）", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连续究极前置（群体致命魔法AOE交昏乱）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}

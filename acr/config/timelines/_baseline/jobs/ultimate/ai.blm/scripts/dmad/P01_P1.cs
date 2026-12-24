using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 首次恶狠狠毁荡（致命死刑分摊开魔罩自保）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连续爆炸（群体致命魔法多段伤害交昏乱）", "P1 Explosion (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第二次超驱动（致命点名开魔罩自保）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Manaward (personal shield) [tank swap, 3 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}

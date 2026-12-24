using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Summoner;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 102086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 222086);
        plan.AllowBurstWindow("p7", 263550, 271550);

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（首轮致命全屏AOE交昏乱）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体（高伤死刑交守护之光）", "P7 Trinity (Magical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第二轮高伤全屏AOE交昏乱）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 死亡轮回剑（最终致命连段交守护之光）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [tank swap, 6 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

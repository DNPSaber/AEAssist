using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.RedMage;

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

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 一十亿核爆剑（首轮连环AOE交昏乱）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 二十亿核爆剑（首击致命AOE交抗魔振奋）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 二十亿核爆剑·三段（抗魔振奋结束后补昏乱）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}

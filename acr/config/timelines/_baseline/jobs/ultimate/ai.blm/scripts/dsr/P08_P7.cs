using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.BlackMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 104086);
        plan.AllowBurstWindow("p7", 204086, 224086);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 首次三剑一体（连续剑阵开魔罩自保）", "P7 Trinity (Magical Tankbuster / High) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 首次十亿核爆剑（群体致命魔法AOE交昏乱）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第二次十亿核爆剑（群体高伤魔法AOE交昏乱）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第三次死亡轮回剑（终盘高伤点名开魔罩自保）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Manaward (personal shield) [finale, tank swap, 6 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}

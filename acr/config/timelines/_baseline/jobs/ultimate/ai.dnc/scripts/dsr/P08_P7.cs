using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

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

        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（致命全屏AOE交治疗之华尔兹抬血）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #2（致命连续AOE交防守之桑巴）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P7 十亿核爆剑 #3（三剑一体后致命AOE交治疗之华尔兹抬血）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（三轮死亡轮回交防守之桑巴）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}

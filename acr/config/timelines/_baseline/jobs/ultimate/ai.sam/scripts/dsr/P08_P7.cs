using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29_754, 84_086);
        plan.AllowBurstWindow("p7", 84_086, 99_086);
        plan.AllowBurstWindow("p7", 143_550, 151_550);
        plan.AllowBurstWindow("p7", 204_086, 219_086);
        plan.AllowBurstWindow("p7", 263_550, 271_550);

        plan.OnMechanic("p7_28065_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体1（物理侧死刑交牵制）", "P7 Trinity (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_29453_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑1（高伤全团分摊交天眼通）", "P7 Akh Morn's Edge (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑1（致命全团AOE交天眼通）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑1末段（致命全团AOE交天眼通）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28054_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑2（高伤多段分摊交天眼通）", "P7 Akh Morn's Edge (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [6 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑2（致命全团AOE交天眼通）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑2末段（高伤全团AOE交天眼通）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28065_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体11（物理高伤死刑交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体15（致命死刑交天眼通）", "P7 Trinity (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}

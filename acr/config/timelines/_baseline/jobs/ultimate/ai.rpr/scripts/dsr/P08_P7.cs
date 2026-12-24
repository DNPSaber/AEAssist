using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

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

        plan.OnMechanic("p7", "p7_28065_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #2（物理斩击段交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_29453_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #1（高伤全屏连击交神秘纹）", "P7 Akh Morn's Edge (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28115_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（致命全屏连击交神秘纹）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28058_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #2（致命全屏连击交神秘纹）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28065_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #9（物理斩击段交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28055_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（狂暴前致命连击交神秘纹）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [tank swap, 6 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

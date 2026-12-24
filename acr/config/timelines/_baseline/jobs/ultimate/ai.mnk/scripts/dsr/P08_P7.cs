using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Monk;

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

        plan.OnMechanic("p7_28065_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #2（开场高伤物理死刑交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation) [opener]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28064_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P7 三剑一体 #2（开场高伤死刑开金刚极意自保）", "P7 Trinity (Magical Tankbuster / High) - Riddle of Earth (personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（致命全屏AOE交真言增疗）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28065_14", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #14（后段高伤物理死刑交牵制）", "P7 Trinity (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体 #15（尾段致命死刑开金刚极意自保）", "P7 Trinity (Magical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [finale]")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd();
    }
}

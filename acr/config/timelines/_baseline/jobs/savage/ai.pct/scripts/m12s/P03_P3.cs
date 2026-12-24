using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Pictomancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 654849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰：开场致命魔法全屏，开启守护之涂鸦群盾", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Tempera Grassa (party shield) [opener]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法：高伤害多段魔法伤害，开启昏乱", "P3 Mighty Magic (Magical Multi-Hit / High) - Addle (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击：高伤害魔法全屏，开启守护之涂鸦群盾", "P3 Heavy Slam (Magical Raidwide / High) - Tempera Grassa (party shield) [2 hits]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰：致命魔法全屏，开启昏乱", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦：致命魔法全屏，开启守护之涂鸦群盾", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石：致命魔法全屏，开启昏乱", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆闪耀：高伤害多段魔法伤害，开启守护之涂鸦群盾", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Tempera Grassa (party shield) [4 hits]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦：致命魔法全屏，开启昏乱", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}

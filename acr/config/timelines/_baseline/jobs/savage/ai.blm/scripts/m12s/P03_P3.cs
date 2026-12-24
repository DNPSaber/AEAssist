using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.BlackMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 634849, 654849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰：P3 起手致命魔法全屏 AOE，昏乱未转好时优先开魔罩自保", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Manaward (personal shield) [opener]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法：爆发窗尾段高伤魔法多段判定，昏乱转好即交覆盖团血", "P3 Mighty Magic (Magical Multi-Hit / High) - Addle (party magic mitigation) [finale, 4 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰：二轮致命魔法全屏 AOE，提前挂昏乱减轻团队爆发伤害", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢：P3 中段致命高伤判定，开启魔罩吸收 30% 最大生命伤害", "P3 Double Sobat (Physical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石：致命魔法陨石全屏 AOE，挂昏乱配合团减稳血", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦：终盘致命魔法全屏 AOE，提前交昏乱稳住末段团血", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Addle (party magic mitigation) [finale]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击：狂暴前致命魔法高伤判定，开启最后一次魔罩保命收尾", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Manaward (personal shield) [finale, tank swap, 2 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}

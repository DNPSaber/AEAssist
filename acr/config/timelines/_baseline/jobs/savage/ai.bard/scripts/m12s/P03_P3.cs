using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34_849, 54_849);
        plan.AllowBurstWindow("p3", 154_849, 174_849);
        plan.AllowBurstWindow("p3", 274_849, 294_849);
        plan.AllowBurstWindow("p3", 394_849, 414_849);
        plan.AllowBurstWindow("p3", 514_849, 534_849);
        plan.AllowBurstWindow("p3", 634_849, 654_849);

        plan.OnMechanic("p3", "p3_46376_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3 境中奇焰（后半开场高危全屏AOE交大地神增疗）", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Nature's Minne (party healing boost) [opener]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 强力魔法（连续多段魔法伤害交行吟）", "P3 Mighty Magic (Magical Multi-Hit / High) - Troubadour (party mitigation) [4 hits]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 重猛击（高伤全屏AOE交大地神增疗）", "P3 Heavy Slam (Magical Raidwide / High) - Nature's Minne (party healing boost) [2 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 境中奇焰（中段高危全屏AOE交行吟）", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 境中奇梦（第1次高危全屏AOE交大地神增疗）", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 林德布鲁姆陨石（高危全屏AOE交行吟）", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 林德布鲁姆闪耀（连续多段魔法伤害交大地神增疗）", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Nature's Minne (party healing boost) [4 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 境中奇梦（第2次高危全屏AOE交行吟）", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}

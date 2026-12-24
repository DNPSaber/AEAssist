using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Monk;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 78606);
        plan.AllowBurstWindow("p5", 90776, 110776);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 198606);
        plan.AllowBurstWindow("p5", 210776, 230776);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #1（黄金巴哈开场致命AOE交真言增疗）", "P5 Morn Afah (Magical Raidwide / Lethal) - Mantra (party healing boost) [opener]")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 死亡轮回 #2（连击死刑开金刚极意自保）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [tank swap]")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #4（后段致命AOE交真言增疗）", "P5 Morn Afah (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}

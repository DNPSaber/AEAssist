using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Monk;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 92403, 100403);
        plan.AllowBurstWindow("p7", 152403, 160403);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 212403, 220403);
        plan.AllowBurstWindow("p7", 272403, 280403);
        plan.AllowBurstWindow("p7", 298324, 318324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙记忆（阿尔法欧米茄开场致命AOE交真言增疗）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Mantra (party healing boost) [opener]")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 闪光风 #3（波动炮前后死刑开金刚极意自保）", "P7 Flash Gale (Magical Tankbuster / Medium) - Riddle of Earth (personal mitigation) [2 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 波动炮 #2（致命全屏AOE交真言增疗）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数 #2（分摊致命AOE交真言增疗）", "P7 Magic Number (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Monk;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 66417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕 #1（开场致命物理死刑开金刚极意自保）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [opener]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（致命全屏AOE交真言增疗）", "P2 Forsaken (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（咏唱危机后致命AOE交真言增疗）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击 #5（高伤物理死刑交牵制）", "P2 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕 #2（尾段致命物理死刑开金刚极意自保）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [finale]")
            .UseCommand("mit.self.riddle_of_earth");
    }
}

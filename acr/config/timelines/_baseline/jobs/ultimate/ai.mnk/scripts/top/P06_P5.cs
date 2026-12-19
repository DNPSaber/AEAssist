using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Monk;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 38705);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 太阳射线 #1（德尔塔前致命死刑开金刚极意自保）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [tank swap]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击 #1（德尔塔前高伤物理死刑交牵制）", "P5 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（转场致命AOE交真言增疗）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Mantra (party healing boost) [intermission]")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}

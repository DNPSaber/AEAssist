using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19_301, 34_301);

        plan.OnMechanic("p5", "p5_33196_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线 #1（德尔塔前魔法死刑交极光抬血）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线 #1（德尔塔前魔法死刑叠石之心）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_31489_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P5 太阳射线 #2（双T死刑第二段交星云）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 太阳射线 #2（双T死刑第二段叠铁壁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击 #1（德尔塔前物理平A死刑交伪装）", "P5 Attack (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [tank swap]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（转场前致命AOE交雪仇）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation) [pre-intermission]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 盾连击S（德尔塔连击期交石之心）", "P5 Beyond Defense (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum");

        plan.OnMechanic("p5", "p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 太阳射线 #3（德尔塔后致命魔法死刑交极光抬血）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora");

        plan.OnMechanic("p5", "p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线 #3（德尔塔后致命魔法死刑叠石之心）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum");

        plan.OnMechanic("p5", "p5_31489_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线 #4（德尔塔后二段死刑开超火流星）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Superbolide (invuln) [tank swap]")
            .UseCommand("mit.self.superbolide");
    }
}

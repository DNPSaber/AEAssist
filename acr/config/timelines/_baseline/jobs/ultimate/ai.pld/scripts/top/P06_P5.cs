using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 34301);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前死刑开警戒）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前死刑叠圣盾阵）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前第二发死刑开铁壁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击（德尔塔前物理平A开壁垒）", "P5 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击（德尔塔前物理平A叠圣盾阵）", "P5 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（运动会读条前交雪仇）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 盾连击S（德尔塔物理冲锋交圣盾阵）", "P5 Beyond Defense (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_31625_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 你好，近处世界（德尔塔末尾点名伤害交圣盾阵）", "P5 Hello, Near World (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_33040_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 你好，远处世界（德尔塔末尾支援搭档交干预）", "P5 Hello, Distant World (Magical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔后双T死刑开神圣领域无敌单吃）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Hallowed Ground (invuln) [tank swap]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔后支援搭档交干预）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_31745_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击（西格玛前物理平A交圣盾阵）", "P5 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}

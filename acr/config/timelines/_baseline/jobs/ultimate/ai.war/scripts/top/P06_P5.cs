using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 34301);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前双T致命死刑开铁壁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前双T致命死刑补原初的血气）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线（二段致命死刑开死斗硬吃）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 盾连击S（德尔塔中段死刑开原初的血气）", "P5 Beyond Defense (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p5_31625_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 你好，近处世界（德尔塔收尾开复仇）", "P5 Hello, Near World (Magical Tankbuster / High) - Damnation (major personal mitigation) [finale]")
            .UseCommand("mit.self.vengeance");
        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔后致命死刑开原初的血气）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}

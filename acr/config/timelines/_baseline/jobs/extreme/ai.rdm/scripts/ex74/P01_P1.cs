using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.RedMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1", "p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("[All] P1 超增压抽雾 (物理击退/中伤) · 沉稳咏唱防击退", "[All] P1 Dead Man's Windpipe (Physical Knockback/Medium) - Surecast (anti-knockback)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
    }
}

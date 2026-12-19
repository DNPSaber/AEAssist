using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.BlackMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 50386);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("惊涛骇浪：水浪击退判定（上天窗口自保），开沉稳咏唱防击退并稳住读条", "P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击：致命爆发判定，提前开魔罩保命避免掉天语", "P2 Deep Impact (Physical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward");
    }
}

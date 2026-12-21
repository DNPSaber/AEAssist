using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Dragoon;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        // P2 开场 0..6.1s 为转场不可选中，延后至 15.4s 开启小爆发，75.4s 起手大爆发衔接 P3。
        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);
        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .Note("虚无大冲击 (Knockback/Medium) · 亲疏自行防击退", "P2 Looming Emptiness (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}

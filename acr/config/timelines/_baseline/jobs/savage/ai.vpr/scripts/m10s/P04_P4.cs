using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Viper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 惊涛骇浪（全团击退）· 亲疏自行防击退", "P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Pictomancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2", "p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 虚无大冲击 (魔法击退/中伤) · 沉稳咏唱防击退", "[D4] P2 Looming Emptiness (Magical Knockback/Med) - Surecast (KB immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
    }
}

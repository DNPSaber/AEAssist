using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2", "p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 虚无大冲击 (魔法击退/中伤) · 亲疏自行防击退", "[D3] P2 Looming Emptiness (Magical Knockback/Med) - Arm's Length (KB immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Viper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 6_102);
        plan.AllowBurstWindow("p2", 15_395, 23_395);
        plan.AllowBurstWindow("p2", 75_395, 82_270);

        plan.OnMechanic("p2", "p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 虚无大冲击 (魔法击退/中伤) · 亲疏自行防击退", "[D1/D2] P2 Looming Emptiness (Magical Knockback/Med) - Arm's Length (KB immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}

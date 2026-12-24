using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 25652, 45652);

        plan.OnMechanic("p5_18550_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 正义风暴（合体转场AOE交智慧之爱覆盖正义震荡波）", "P5 J Storm (Magical Raidwide / High) - Philosophia (party healing boost & HoT) [intermission]")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
    }
}

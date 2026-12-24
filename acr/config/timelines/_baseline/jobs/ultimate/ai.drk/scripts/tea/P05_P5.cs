using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 25652, 40652);

        plan.OnMechanic("p5_18550_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 正义风暴（转场AOE交弃明投暗自保）", "P5 J Storm (Magical Raidwide / High) - Dark Mind (personal magic mitigation) [intermission]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}

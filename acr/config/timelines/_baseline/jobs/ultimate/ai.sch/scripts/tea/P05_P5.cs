using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 25652, 40652);

        plan.OnMechanic("p5", "p5_18550_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 正义风暴（合体转场全屏AOE开炽天附体HoT覆盖至正义震荡波）", "P5 J Storm (Magical Raidwide / High) - Seraphism (party instant shields & HoT) [intermission]")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
    }
}

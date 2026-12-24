using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P06_P5EndScript : ITimelineJobScript
{

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5退场 神圣审判（转场致命魔法AOE交暗黑布道）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [intermission]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd();
    }

}

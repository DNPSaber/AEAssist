using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Pictomancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (物理全屏/高伤)：坦培拉草绘全队减伤", "P5 Plummet (Physical Raidwide / High) - Tempera Grassa (party shield) [2 hits]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}

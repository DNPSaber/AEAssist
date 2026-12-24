using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Pictomancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 50386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P2 惊涛骇浪（全团击退）· 沉稳咏唱防击退", "P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限炫技：致命全屏（不可选中期间），开启守护之涂鸦群盾", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}

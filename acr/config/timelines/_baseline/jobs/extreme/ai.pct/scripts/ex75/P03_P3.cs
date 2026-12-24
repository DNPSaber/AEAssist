using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Pictomancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 133125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (魔法全屏/高伤)：坦培拉草绘全队减伤", "P3 Almagest (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (魔法全屏/致死)：昏乱降低魔法伤害", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (魔法全屏/高伤)：坦培拉草绘全队减伤", "P3 Almagest (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}

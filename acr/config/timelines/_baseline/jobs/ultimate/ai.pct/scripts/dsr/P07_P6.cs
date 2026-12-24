using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Pictomancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 双龙 无尽轮回#1（全团致命分摊，交坦培拉扩散团盾）", "P6 Akh Afah (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 双龙 无尽轮回#2（全团致命魔法分摊，交昏乱）", "P6 Akh Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 异史终结（转场不可选中致命AOE，交坦培拉扩散团盾）", "P6 Alternative End (Magical Raidwide / Lethal) - Tempera Grassa (party shield) [intermission]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}

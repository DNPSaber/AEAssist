using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Monk;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回 #2（二运致命分摊AOE交真言增疗）", "P6 Akh Afah (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 神圣之羽 #2（圣龙致命死刑开金刚极意自保）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [2 hits]")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 异史终结（双龙尾段不可选中期间致命AOE交真言增疗）", "P6 Alternative End (Magical Raidwide / Lethal) - Mantra (party healing boost) [finale]")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd();
    }
}

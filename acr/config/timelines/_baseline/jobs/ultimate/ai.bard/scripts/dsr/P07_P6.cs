using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Bard;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 51_927);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回 #1（双龙第一轮全屏分摊交大地神增疗）", "P6 Akh Afah (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回 #2（双龙第二轮全屏分摊交行吟）", "P6 Akh Afah (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_28903_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 空降（俯冲后转场AOE交大地神增疗）", "P6 Touchdown (Physical Raidwide / High) - Nature's Minne (party healing boost) [intermission, 2 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 异史终结（进P7前致命AOE交行吟）", "P6 Alternative End (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd();
    }
}

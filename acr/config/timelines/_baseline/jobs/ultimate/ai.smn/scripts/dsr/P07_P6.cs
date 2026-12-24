using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Summoner;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 49927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 交错吐息（双龙致命死刑交守护之光）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第二轮致命分摊AOE交昏乱）", "P6 Akh Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 圣力俯冲与邪炎俯冲（双龙俯冲致命AOE交守护之光）", "P6 Cauterize (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 异史终结（双龙转场致命AOE及P7开场前交守护之光）", "P6 Alternative End (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [opener]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

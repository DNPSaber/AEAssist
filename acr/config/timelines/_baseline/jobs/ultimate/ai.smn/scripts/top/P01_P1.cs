using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波（全能之主点名连击交守护之光）", "P1 Blaster (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（高伤全屏分摊AOE交昏乱）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Addle (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 扩散波动炮P（狂暴前致命点名交守护之光）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

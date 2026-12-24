using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32805, 40805);
        plan.AllowBurstWindow("p2", 92805, 110805);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光子炮（双体致命分摊连击交昏乱）", "P2 Photon (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18514_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 地雷爆炸（高伤地雷及后续冲击波开守护之光）", "P2 Hidden Mine (Magical Tankbuster / High) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 双重火箭飞拳（转阶段前致命点名交守护之光）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

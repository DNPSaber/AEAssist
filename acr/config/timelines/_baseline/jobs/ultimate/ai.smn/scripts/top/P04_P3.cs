using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Summoner;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 2071);
        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 122071);

        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 巨体欧米茄（你好世界后高伤攻击交守护之光）", "P3 Attack (Physical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap, 4 hits]")
            .UseCommand("mit.self.radiant_aegis");

        plan.OnMechanic("p3_31744_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 严重错误前高伤攻击交守护之光", "P3 Attack (Physical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap, 4 hits]")
            .UseCommand("mit.self.radiant_aegis");

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（小电视转场前致命AOE交昏乱）", "P3 Critical Error (Magical Raidwide / Lethal) - Addle (party magic mitigation) [pre-intermission]")
            .UseCommand("mit.party.addle");
    }
}

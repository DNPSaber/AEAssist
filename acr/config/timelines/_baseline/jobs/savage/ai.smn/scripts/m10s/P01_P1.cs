using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("炽焰冲击 (死刑·物理/致命) - 守护之光", "P1 Hot Impact (Physical Tankbuster / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全场AOE·魔法/高伤) - 昏乱", "P1 Cutback Blaze (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46520_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE·魔法/中伤) - 守护之光", "P1 Divers' Dare (Magical Raidwide / Medium) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

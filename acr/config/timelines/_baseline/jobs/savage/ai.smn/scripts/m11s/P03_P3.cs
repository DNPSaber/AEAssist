using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 37312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 157312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 277312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 396312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("举世无双的霸王 (全场AOE·物理/致命) - 守护之光", "P3 One and Only (Physical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火 (全场AOE·魔法/致命) - 昏乱", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("夺命链/大火连击 (死刑+AOE·魔法/致命) - 守护之光", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("王者陨石震 (多段AOE·魔法/高伤) - 守护之光", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Radiant Aegis (personal shield) [4 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (多段AOE·魔法/致命) - 昏乱", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE·物理/致命) - 守护之光", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("遮天陨石 (全场AOE·魔法/高伤) - 昏乱", "P3 Mammoth Meteor (Magical Raidwide / High) - Addle (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE·物理/致命) - 守护之光", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

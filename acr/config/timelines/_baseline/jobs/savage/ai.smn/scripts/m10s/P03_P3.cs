using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 73497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE·魔法/高伤) - 昏乱", "P3 Divers' Dare (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45953_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火蛇夺浪/水蛇夺浪 (全场AOE·魔法/高伤) - 守护之光", "P3 Firesnaking (Magical Raidwide / High) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P3 惊涛骇浪（全团击退）· 沉稳咏唱防击退", "P3 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火浪回切 (全场AOE·魔法/高伤) - 守护之光", "P3 Cutback Blaze (Magical Raidwide / High) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46520_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE·魔法/中伤) - 昏乱", "P3 Divers' Dare (Magical Raidwide / Medium) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}

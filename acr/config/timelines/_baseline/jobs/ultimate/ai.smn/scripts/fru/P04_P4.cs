using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Summoner;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 29808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（光暗龙诗后致命分摊AOE交昏乱）", "P4 Morn Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 时间结晶（大圈转场致命AOE交守护之光）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [intermission]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神圣之翼（二连致命AOE及后续无尽顿悟开守护之光）", "P4 Hallowed Wings (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

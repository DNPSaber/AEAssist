using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Summoner;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 80442);
        plan.AllowBurstWindow("p4", 182442, 200442);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲与百万核爆（八重奏击退前开沉稳咏唱）", "P4 Twisting Dive (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（双体阶段致命AOE交昏乱）", "P4 Megaflare (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 万亿核爆（转场最终致命AOE交守护之光）", "P4 Teraflare (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [intermission]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.RedMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 昏乱魔法团减", "[D4] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[D4] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 抗死魔法团减+增疗", "[D4] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}

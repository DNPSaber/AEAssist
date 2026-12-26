using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.RedMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 50386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[D4] P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 极限炫技（Magical/Raidwide/Lethal）· 抗死魔法团减+增疗", "[D4] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}

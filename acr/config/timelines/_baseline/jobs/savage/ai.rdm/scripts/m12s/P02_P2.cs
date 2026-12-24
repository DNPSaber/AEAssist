using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.RedMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 54849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 174849);

        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (魔法AOE/致命) · 昏乱", "P2 The Fixer (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极饿伸展 (魔法AOE/致命) · 抗死", "P2 Ravenous Reach (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 (魔法AOE/致命) · 昏乱", "P2 Slaughtershed (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (击退/中伤) · 沉稳咏唱", "P2 Raptor Knuckles (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}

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

        plan.OnMechanic("p4_46521_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (魔法AOE/中伤) · 抗死", "P4 Divers' Dare (Magical Raidwide / Medium) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier");

        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪 (魔法AOE/致命) · 昏乱", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}

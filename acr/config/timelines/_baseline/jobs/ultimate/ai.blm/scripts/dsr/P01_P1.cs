using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 172528);

        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 一运落地古代爆震（群体致命魔法AOE交昏乱）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Addle (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（致死死刑前开魔罩自保）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p1_25577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 圣杖神圣彗星（击退前开沉稳咏唱防击退）", "P1 Holy Comet (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（软狂暴群体致命魔法AOE交昏乱）", "P1 Ultimate End (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}

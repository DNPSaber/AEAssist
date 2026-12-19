using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 首次万变水波（多段高伤魔法AOE交昏乱）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第二次倾泻（群体致命魔法AOE开魔罩自保）", "P1 Cascade (Magical Raidwide / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（连续击退前开沉稳咏唱防击退）", "P1 Alpha Sword (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}

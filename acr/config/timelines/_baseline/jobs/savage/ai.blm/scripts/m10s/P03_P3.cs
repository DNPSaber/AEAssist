using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.BlackMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 55497, 75497);

        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬：双体同场高伤魔法 AOE，挂昏乱覆盖 15s 团减", "P3 Divers' Dare (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击：场地击退判定，交沉稳咏唱防击退保持火阶段读条不断", "P3 Attack (Physical Knockback / Medium) - Surecast (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击：致命爆发伤害，提前开魔罩稳血自保", "P3 Deep Impact (Physical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p3_46520_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬：双体末段魔法 AOE，昏乱转好即补覆盖团队减伤", "P3 Divers' Dare (Magical Raidwide / Medium) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}

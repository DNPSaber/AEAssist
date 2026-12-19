using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 50386);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("惊涛骇浪 (Knockback/Medium) · 沉稳咏唱防击退", "P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("深海冲击死刑 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P2 Deep Impact (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (Raidwide/Medium) · 哲学增疗与全团HOT", "P2 Divers' Dare (Magical Raidwide / Medium) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia");
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深蓝平A (TankBuster/High) · 海马单体多层盾", "P2 Attack (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限炫技大AOE (Raidwide/Lethal) · 坚角清汁强力群减", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
    }
}

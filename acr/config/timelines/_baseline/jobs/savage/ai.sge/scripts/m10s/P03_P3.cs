using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 55497, 75497);

        plan.OnMechanic("p3_46578_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("水浪急转 (MultiHit/Medium) · 坚角清汁覆盖连击AOE", "P3 Plunging Snap (Magical Multi-Hit / Medium) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式水浪 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽红返场 (Raidwide/Medium) · 泛海马全团多层盾", "P3 Re-entry Blast (Magical Raidwide / Medium) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (Raidwide/High) · 整体论群盾+10%群减", "P3 Divers' Dare (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火蛇夺浪与水蛇夺浪齐发 (Raidwide/High) · 坚角清汁覆盖双Boss高伤AOE", "P3 Firesnaking (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_48640_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双体平A (TankBuster/Low) · 白牛清汁稳血", "P3 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("腾火踏浪死刑 (TankBuster/High) · 海马单体多层盾覆盖连击", "P3 Hot Aerial (Magical Tankbuster / High) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("击退攻击 (Knockback/Medium) · 沉稳咏唱防击退", "P3 Attack (Physical Knockback / Medium) - Surecast (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (Raidwide/High) · 坚角清汁全团减伤", "P3 Cutback Blaze (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("深海冲击死刑 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Deep Impact (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
    }
}

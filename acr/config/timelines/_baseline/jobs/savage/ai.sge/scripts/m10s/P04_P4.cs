using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_46546_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波点T (TankBuster/Low) · 混合强化受疗", "P4 Xtreme Wave (Magical Tankbuster / Low) - Krasis (single-target healing boost)")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p4_44487_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("混合爆破第三波 (Raidwide/Medium) · 整体论群盾+10%群减", "P4 Scathing Steam (Magical Raidwide / Medium) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极限浪波 (TankBuster/Medium) · 白牛清汁单体减伤", "P4 Xtreme Wave (Magical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_44487_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("混合爆破第五波 (Raidwide/Medium) · 坚角清汁全团减伤", "P4 Scathing Steam (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (Raidwide/Medium) · 泛海马全团多层盾", "P4 Divers' Dare (Magical Raidwide / Medium) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p4_48639_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双体平A (TankBuster/Low) · 混合强化受疗", "P4 Attack (Physical Tankbuster / Low) - Krasis (single-target healing boost)")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (MultiHit/Medium) · 坚角清汁覆盖多段火伤", "P4 Alley-oop Inferno (Magical Multi-Hit / Medium) - Kerachole (party 10% mitigation & regen) [8 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_48640_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双体平A (TankBuster/Low) · 白牛清汁稳血", "P4 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪 (Raidwide/Lethal) · 坚角清汁强力群减", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_46511_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限水蛇夺浪 (Raidwide/High) · 哲学增疗协同应对双蛇极限大AOE", "P4 Xtreme Watersnaking (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia");
        plan.OnMechanic("p4_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式火浪 (TankBuster/High) · 海马单体多层盾", "P4 Vertical Blast (Magical Tankbuster / High) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式水浪 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘平A (TankBuster/Medium) · 混合强化受疗", "P4 Attack (Physical Tankbuster / Medium) - Krasis (single-target healing boost) [finale]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p4_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽红返场 (Raidwide/Medium) · 坚角清汁收尾减伤", "P4 Re-entry Blast (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.kerachole");
    }
}

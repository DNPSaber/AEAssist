using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 634849, 654849);

        plan.OnMechanic("p3_46367_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("后半开场平A (TankBuster/High) · 白牛清汁单体10%减伤", "P3 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法第一波 (Raidwide/High) · 泛海马全团多层盾", "P3 Mighty Magic (Magical Raidwide / High) - Panhaima (party multi-stack shield) [2 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法连击 (MultiHit/High) · 坚角清汁覆盖多段高伤", "P3 Mighty Magic (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强力魔法后平A (TankBuster/High) · 白牛清汁单体减伤", "P3 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("落火前平A (TankBuster/Medium) · 海马单体多层盾", "P3 Attack (Physical Tankbuster / Medium) - Haima (multi-stack single-target shield) [3 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("落火飞溅死刑 (TankBuster/High) · 白牛清汁单体10%减伤", "P3 Firefall Splash (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (MultiHit/High) · 坚角清汁覆盖连击并兼顾重猛击", "P3 Mana Burst (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴怒波 (Raidwide/High) · 坚角清汁全团减伤", "P3 Timeless Spite (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_48733_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击第一波 (Raidwide/High) · 哲学增疗与全团HOT稳血", "P3 Heavy Slam (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia");
        plan.OnMechanic("p3_48733_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击第二波 (Raidwide/High) · 泛海马全团多层盾", "P3 Heavy Slam (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46367_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("重猛击后平A (TankBuster/High) · 白牛清汁单体减伤", "P3 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力扩散 (Raidwide/High) · 坚角清汁全团减伤", "P3 Bloody Burst (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46381_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴界波 (Raidwide/High) · 整体论群盾+10%群减", "P3 Wailing Wave (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双重飞踢死刑 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Double Sobat (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击死刑 (TankBuster/Lethal) · 海马单体多层盾", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46367_21", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("奇梦后平A (TankBuster/Medium) · 白牛清汁稳血", "P3 Attack (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力爆发点T (TankBuster/High) · 白牛清汁单体10%减伤", "P3 Mana Burst (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击 (Raidwide/High) · 坚角清汁全团减伤", "P3 Heavy Slam (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆闪耀与震雷 (MultiHit/High) · 泛海马全团多层盾", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46367_33", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("后半平A (TankBuster/Medium) · 白牛清汁稳血", "P3 Attack (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二次境中奇梦 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("终盘魔力连击 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [finale, tank swap, 2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘高伤平A (TankBuster/Lethal) · 海马单体多层盾", "P3 Attack (Physical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [finale, 4 hits]")
            .UseCommand("mit.ally.haima");
    }
}

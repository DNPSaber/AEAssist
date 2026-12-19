using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 39312);
        plan.AllowBurstWindow("p3", 139312, 159312);
        plan.AllowBurstWindow("p3", 259312, 279312);
        plan.AllowBurstWindow("p3", 379312, 396312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("举世无双的霸王 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 One and Only (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火焰流死刑 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46138_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第一波 (Raidwide/High) · 泛海马全团多层盾", "P3 Fearsome Fireball (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第二波 (Raidwide/Lethal) · 坚角清汁覆盖第二、三波大火", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("夺命链第一段 (TankBuster/Lethal) · 白牛清汁单体减伤", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链第二段 (TankBuster/Lethal) · 海马单体多层盾", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_46138_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第四波 (Raidwide/High) · 整体论群盾+10%群减", "P3 Fearsome Fireball (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("绝命分断击 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Flatliner (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46085_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("分断击后平A (TankBuster/Low) · 白牛清汁稳血", "P3 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震第一轮 (MultiHit/High) · 坚角清汁覆盖多段冲击", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46148_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("陨石爆炸 (MultiHit/Medium) · 哲学增疗与全团HOT", "P3 Explosion (Magical Multi-Hit / Medium) - Philosophia (party healing boost & HoT) [4 hits]")
            .UseCommand("mit.party.philosophia");
        plan.OnMechanic("p3_46085_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("陨石段平A (TankBuster/Low) · 白牛清汁单体减伤", "P3 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46147_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震第二轮 (MultiHit/High) · 泛海马全团多层盾", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46085_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("陨石震后平A (TankBuster/Low) · 混合强化受疗", "P3 Attack (Physical Tankbuster / Low) - Krasis (single-target healing boost)")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (MultiHit/Lethal) · 坚角清汁强力群减", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Kerachole (party 10% mitigation & regen) [8 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁全团减伤", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火焰流死刑 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46085_17", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流后平A (TankBuster/Low) · 混合强化受疗", "P3 Attack (Physical Tankbuster / Low) - Krasis (single-target healing boost)")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁全团减伤", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("遮天陨石 (Raidwide/High) · 整体论群盾+10%群减", "P3 Mammoth Meteor (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation) [2 hits]")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("融解轰击 (TankBuster/Medium) · 海马单体多层盾", "P3 Atomic Impact (Magical Tankbuster / Medium) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("轰击死刑 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_46169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震第三轮 (MultiHit/High) · 泛海马全团多层盾", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁全团减伤", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_46174_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("碎心踢第一轮 (TankBuster/Low) · 混合强化受疗", "P3 Heartbreak Kick (Magical Tankbuster / Low) - Krasis (single-target healing boost) [5 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("碎心踢终盘 (TankBuster/High) · 白牛清汁收尾单减", "P3 Heartbreak Kick (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [finale]")
            .UseCommand("mit.ally.taurochole");
    }
}

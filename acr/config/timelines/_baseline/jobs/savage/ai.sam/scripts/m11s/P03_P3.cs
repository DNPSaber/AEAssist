using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("转场致命物理AOE · 举世无双的霸王 (Raidwide/Physical/Lethal) - 牵制", "P3 One and Only (Physical Raidwide / Lethal) - Feint (party physical mitigation) [intermission]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("转场致命物理AOE · 举世无双的霸王 (Raidwide/Physical/Lethal) - 天眼通", "P3 One and Only (Physical Raidwide / Lethal) - Tengentsu (personal mitigation) [intermission]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/High) - 天眼通", "P3 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P3 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命火AOE · 大火 (Raidwide/Magical/Lethal) - 天眼通", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火AOE · 大火 (Raidwide/Magical/High) - 天眼通", "P3 Fearsome Fireball (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理AOE · 绝命分断击 (Raidwide/Physical/Lethal) - 牵制", "P3 Flatliner (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命物理AOE · 绝命分断击 (Raidwide/Physical/Lethal) - 天眼通", "P3 Flatliner (Physical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P3 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation) [5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("多段分摊 · 王者陨石震 (MultiHit/Magical/High) - 天眼通", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P3 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命陨石多段 · 重陨石 (MultiHit/Magical/Lethal) - 天眼通", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 牵制", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 天眼通", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_16", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P3 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 天眼通", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 遮天陨石 (Raidwide/Magical/High) - 天眼通", "P3 Mammoth Meteor (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命死刑 · 轰击 (TankBuster/Magical/Lethal) - 天眼通", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 牵制", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 天眼通", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘死刑 · 碎心踢 (TankBuster/Magical/High) - 天眼通", "P3 Heartbreak Kick (Magical Tankbuster / High) - Tengentsu (personal mitigation) [finale]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("举世无双的霸王 (全场AOE/致命物理) - 预铺野战治疗阵", "P3 One and Only (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (死刑/致命魔法) - 生命回生法 (+10%HP上限与受疗)", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑后平A换T (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [tank swap]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46138_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第1波 (全场AOE/高伤魔法) - 召唤炽天准备慰藉双群盾", "P3 Fearsome Fireball (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第2波 (全场AOE/致命魔法) - 预铺野战治疗阵", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链第1击 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46138_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第3波 (全场AOE/高伤魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P3 Fearsome Fireball (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链第2击 (死刑/致命魔法) - 生命回生法 (+10%HP上限与受疗)", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46138_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火第4波 (全场AOE/高伤魔法) - 炽天附体 (20s全队HoT+瞬发盾)", "P3 Fearsome Fireball (Magical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism");
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("绝命分断击 (全场AOE/致命物理) - 预铺野战治疗阵", "P3 Flatliner (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46085_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("分断击后平A (单体物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / Low) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46085_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("陨石震前平A (单体物理) - 生命回生法补单保", "P3 Attack (Physical Tankbuster / Low) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震第1轮 (多段AOE/高伤魔法) - 预铺野战治疗阵", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46148_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 (多段AOE/魔法) - 召唤炽天准备慰藉双群盾", "P3 Explosion (Magical Multi-Hit / Medium) - Summon Seraph (party Consolation shields) [4 hits]")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46085_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("陨石段平A (单体物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / Low) - Excogitation if Aetherflow ready")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46147_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震第2轮 (多段AOE/高伤魔法) - 预铺野战治疗阵", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (多段AOE/致命魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Fey Illumination (party magic mitigation & heal boost) [8 hits]")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3_46085_14", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石后平A (单体物理) - 生命回生法补单保", "P3 Attack (Physical Tankbuster / Low) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/致命物理) - 预铺野战治疗阵", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/致命物理) - 预铺野战治疗阵", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("遮天陨石 (全场AOE/高伤魔法) - 召唤炽天准备慰藉双群盾", "P3 Mammoth Meteor (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [2 hits]")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("融解轰击 (死刑/中等魔法) - 生命回生法 (+10%HP上限与受疗)", "P3 Atomic Impact (Magical Tankbuster / Medium) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("轰击 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震终盘 (多段AOE/高伤魔法) - 疾风怒涛 (-10%减伤20s+移速)", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Expedient (party mitigation & sprint) [finale, 4 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/致命物理) - 预铺野战治疗阵", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("碎心踢 (死刑/高伤魔法) - 豆子就绪时挂深谋远虑之策", "P3 Heartbreak Kick (Magical Tankbuster / High) - Excogitation if Aetherflow ready")
            .Run(TryExcogitationIfAetherflow);
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 634849, 649849);

        plan.OnMechanic("p3_46367_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("后半开场平A (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [opener, tank swap, 3 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (全场AOE/致命魔法) - 预铺野战治疗阵", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46367_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A换T (单体高伤物理) - 生命回生法 (+10%HP上限与受疗)", "P3 Attack (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 4 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法第1轮 (全场AOE/高伤魔法) - 召唤炽天准备慰藉双群盾", "P3 Mighty Magic (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [2 hits]")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法第2轮 (多段AOE/高伤魔法) - 预铺野战治疗阵", "P3 Mighty Magic (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法后平A (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [tank swap, 3 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("落火飞溅 (死刑/高伤魔法) - 豆子就绪时挂深谋远虑之策", "P3 Firefall Splash (Magical Tankbuster / High) - Excogitation if Aetherflow ready")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发前平A (单体物理) - 生命回生法补单保", "P3 Attack (Physical Tankbuster / Medium) - Protraction (max HP & healing boost) [3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (多段AOE/高伤魔法) - 预铺野战治疗阵", "P3 Mana Burst (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击第1轮 (全场AOE/高伤魔法) - 疾风怒涛 (-10%减伤20s+移速)", "P3 Heavy Slam (Magical Raidwide / High) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴怒波 (全场AOE/高伤魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P3 Timeless Spite (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost) [2 hits]")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3_48733_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击第2轮 (全场AOE/高伤魔法) - 预铺野战治疗阵", "P3 Heavy Slam (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_48733_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击第3轮 (全场AOE/高伤魔法) - 召唤炽天准备慰藉双群盾", "P3 Heavy Slam (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46367_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击后平A (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [tank swap, 3 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46367_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力扩散前平A (单体高伤物理) - 生命回生法 (+10%HP上限与受疗)", "P3 Attack (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力扩散 (全场AOE/高伤魔法) - 预铺野战治疗阵", "P3 Bloody Burst (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46381_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴界波 (全场AOE/高伤魔法) - 炽天附体 (20s全队HoT+瞬发盾)", "P3 Wailing Wave (Magical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism");
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰第2轮 (全场AOE/致命魔法) - 预铺野战治疗阵", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢 (死刑/致命物理) - 豆子就绪时挂深谋远虑之策", "P3 Double Sobat (Physical Tankbuster / Lethal) - Excogitation if Aetherflow ready [tank swap]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (死刑/致命魔法) - 生命回生法 (+10%HP上限与受疗)", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦第1轮 (全场AOE/致命魔法) - 预铺野战治疗阵", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46367_21", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("奇梦后平A (单体物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / Medium) - Excogitation if Aetherflow ready [3 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46367_23", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("陨石前平A (单体物理) - 生命回生法补单保", "P3 Attack (Physical Tankbuster / Medium) - Protraction (max HP & healing boost) [5 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石 (全场AOE/致命魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (死刑/高伤魔法) - 豆子就绪时挂深谋远虑之策", "P3 Mana Burst (Magical Tankbuster / High) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46367_29", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘前平A (单体物理) - 生命回生法补单保", "P3 Attack (Physical Tankbuster / Medium) - Protraction (max HP & healing boost) [finale, 3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击 (全场AOE/高伤魔法) - 召唤炽天准备慰藉双群盾", "P3 Heavy Slam (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [2 hits]")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆闪耀 (多段AOE/高伤魔法) - 预铺野战治疗阵", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46330_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆震雷 (多段AOE/高伤魔法) - 疾风怒涛 (-10%减伤20s+移速)", "P3 Lindwurm's Thunder II (Magical Multi-Hit / High) - Expedient (party mitigation & sprint) [4 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p3_46367_33", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘平A (单体物理) - 豆子就绪时挂深谋远虑之策", "P3 Attack (Physical Tankbuster / Medium) - Excogitation if Aetherflow ready [finale]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦第2轮 (全场AOE/致命魔法) - 预铺野战治疗阵", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击第2轮 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [tank swap, 2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂暴前重平A (死刑级物理) - 生命回生法 (+10%HP上限与受疗)", "P3 Attack (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost) [4 hits]")
            .UseCommand("mit.ally.protraction");
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}

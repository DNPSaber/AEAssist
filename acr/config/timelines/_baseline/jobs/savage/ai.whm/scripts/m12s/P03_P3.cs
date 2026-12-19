using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.WhiteMage;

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
            .Note("攻击 (死刑/物理·高伤) · 后半开场水流幕 15% 单体减伤", "P3 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("境中奇焰 #1 (全场AOE/魔法·致命) · 全大赦 10% 减伤并联动群疗", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_46367_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 水流幕 15% 单体减伤", "P3 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46367_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Low) - Divine Benison (single-target shield) [4 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("落火飞溅 (死刑/魔法·高伤) · 神祝祷单体护盾", "P3 Firefall Splash (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力爆发 (多段AOE/魔法·高伤) · 全大赦 10% 减伤并覆盖后续重猛击", "P3 Mana Burst (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [3 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_46367_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [4 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46367_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 水流幕 15% 单体减伤", "P3 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46367_12", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力扩散 (全场AOE/魔法·高伤) · 全大赦 10% 减伤并联动群疗", "P3 Bloody Burst (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 #2 (全场AOE/魔法·致命) · 节制 10% 团减+20% 增疗保命", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双重飞踢 (死刑/物理·致命) · 水流幕 15% 单体减伤", "P3 Double Sobat (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力连击 (死刑/魔法·致命) · 神祝祷单体护盾", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 #1 (全场AOE/魔法·致命) · 若礼仪之铃就绪则离体群抬保命", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_46367_21", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46367_23", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 水流幕 15% 单体减伤", "P3 Attack (Physical Tankbuster / Medium) - Aquaveil (single-target mitigation) [5 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46367_24", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("林德布鲁姆陨石 (全场AOE/魔法·致命) · 全大赦 10% 减伤并联动群疗", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力爆发 (死刑/魔法·高伤) · 水流幕 15% 单体减伤", "P3 Mana Burst (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46367_29", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("林德布鲁姆闪耀/震雷 (多段AOE/魔法·高伤) · 全大赦 10% 减伤并联动群疗", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [4 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_46367_32", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46367_36", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 4 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 #2 (全场AOE/魔法·致命) · 节制 10% 团减+20% 增疗保命", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力连击 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·致命) · 神祝祷单体护盾保命", "P3 Attack (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [4 hits]")
            .UseCommand("mit.ally.benison");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 55497, 70497);

        plan.OnMechanic("p3_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式火浪 (死刑/魔法·高伤) · 神祝祷预铺单体护盾", "P3 Vertical Blast (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式水浪 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("斗志昂扬 (双Boss全场AOE/魔法·高伤) · 全大赦 10% 减伤并联动群疗", "P3 Divers' Dare (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火蛇夺浪/水蛇夺浪 (双Boss全场AOE/魔法·高伤) · 若礼仪之铃就绪则离体群抬覆盖", "P3 Firesnaking (Magical Raidwide / High) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_48640_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 神祝祷单体护盾", "P3 Attack (Physical Tankbuster / Low) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("腾火踏浪 (死刑连击/魔法·高伤) · 神祝祷 15s 护盾覆盖连续判定", "P3 Hot Aerial (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (击退/物理·中伤) · 沉稳咏唱 6s 防击退", "P3 Attack (Physical Knockback / Medium) - Surecast (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全场AOE/魔法·高伤) · 节制 10% 团减+20% 增疗覆盖长窗口", "P3 Cutback Blaze (Magical Raidwide / High) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("深海冲击 (死刑/物理·致命) · 水流幕 15% 单体减伤", "P3 Deep Impact (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_46564_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("腾水踏浪 (死刑/魔法·中伤) · 神祝祷单体护盾", "P3 Deep Aerial (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

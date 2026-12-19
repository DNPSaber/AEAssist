using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷预铺单体护盾", "P1 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("炽焰冲击 (死刑/物理·致命) · 水流幕 15% 单体减伤", "P1 Hot Impact (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_46525_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("浪顶炽火 (死刑/魔法·高伤) · 神祝祷单体护盾", "P1 Flame Floater (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("空中旋火 (多段AOE/魔法·中伤) · 节制 10% 团减+20% 增疗覆盖多段", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Temperance (party mitigation & healing boost) [8 hits]")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全场AOE/魔法·高伤) · 若礼仪之铃就绪则离体群抬兜底", "P1 Cutback Blaze (Magical Raidwide / High) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p1_48639_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 神祝祷补单体护盾", "P1 Attack (Physical Tankbuster / Low) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_48639_7", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("攻击 (死刑/物理·中伤) · 水流幕 15% 单体减伤", "P1 Attack (Physical Tankbuster / Medium) - Aquaveil (single-target mitigation) [3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_46520_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE/魔法·中伤) · 全大赦 10% 减伤并联动群疗", "P1 Divers' Dare (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

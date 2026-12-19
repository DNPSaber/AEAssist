using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (全场AOE/魔法·致命) · 起手节制 10% 团减+20% 增疗保命", "P1 The Fixer (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [opener]")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变 #1 (死刑连击/魔法·高伤) · 神祝祷预铺 15s 单体护盾", "P1 Mortal Slayer (Magical Tankbuster / High) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变 #3 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸 (全场AOE/魔法·致命) · 若礼仪之铃就绪则离体群抬覆盖后续细胞轰炸", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脏腑爆裂 (死刑/魔法·致命) · 神祝祷单体护盾", "P1 Visceral Burst (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("补天之手 (全场AOE/魔法·致命) · 全大赦 10% 减伤并联动群疗", "P1 The Fixer (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_46291_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/魔法·中伤) · 神祝祷单体护盾", "P1 Attack (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("细胞爆炸 #1 (死刑/魔法·高伤) · 水流幕 15% 单体减伤", "P1 Dramatic Lysis (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("细胞爆炸 #2 (死刑/魔法·高伤) · 神祝祷单体护盾", "P1 Dramatic Lysis (Magical Tankbuster / High) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

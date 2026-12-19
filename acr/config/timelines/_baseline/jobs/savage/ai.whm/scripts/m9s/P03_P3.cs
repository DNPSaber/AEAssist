using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (全场AOE/魔法·致命) · 节制 10% 团减+20% 增疗保命", "P3 Finale Fatale (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("以太流失 (死刑/魔法·高伤) · 神祝祷预铺单体护盾", "P3 Aetherletting (Magical Tankbuster / High) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P3 Hardcore (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_45942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("共振波 (多段AOE/魔法·中伤) · 全大赦 10% 减伤并联动群疗", "P3 Blast Beat (Magical Multi-Hit / Medium) - Plenary Indulgence (party AoE heal boost) [8 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_48039_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 神祝祷补单体护盾", "P3 Attack (Physical Tankbuster / Low) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("贪欲无厌 (全场AOE/魔法·高伤) · 若礼仪之铃就绪则离体群抬兜底", "P3 Insatiable Thirst (Magical Raidwide / High) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_48039_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 神祝祷预铺护盾衔接转阶段", "P3 Attack (Physical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

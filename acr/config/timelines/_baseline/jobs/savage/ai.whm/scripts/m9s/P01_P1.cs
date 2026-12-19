using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷预铺单体护盾", "P1 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (全场AOE/魔法·高伤) · 节制 10% 团减+20% 增疗覆盖开场与平砍", "P1 Killer Voice (Magical Raidwide / High) - Temperance (party mitigation & healing boost) [opener]")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P1 Hardcore (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_45942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("共振波 (多段AOE/魔法·中伤) · 全大赦 10% 减伤并联动群疗", "P1 Blast Beat (Magical Multi-Hit / Medium) - Plenary Indulgence (party AoE heal boost) [12 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_48039_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 神祝祷补单体护盾防平砍连击", "P1 Attack (Physical Tankbuster / Low) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (全场AOE/魔法·高伤) · 若礼仪之铃就绪则离体群抬兜底", "P1 Sadistic Screech (Magical Raidwide / High) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

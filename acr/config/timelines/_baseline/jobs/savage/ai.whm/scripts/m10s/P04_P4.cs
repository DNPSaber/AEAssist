using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 142397, 157397);

        plan.OnMechanic("p4_44487_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("混合爆破 (全场AOE/魔法·中伤) · 全大赦 10% 减伤并联动群疗", "P4 Scathing Steam (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46546_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极限浪波 (死刑/魔法·低伤) · 神祝祷单体护盾", "P4 Xtreme Wave (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极限浪波 (死刑/魔法·中伤) · 水流幕 15% 单体减伤", "P4 Xtreme Wave (Magical Tankbuster / Medium) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (多段AOE/魔法·中伤) · 若礼仪之铃就绪则离体群抬兜底", "P4 Alley-oop Inferno (Magical Multi-Hit / Medium) - Liturgy of the Bell fallback if ready [8 hits]")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p4_46521_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE/魔法·中伤) · 全大赦 10% 减伤并联动群疗", "P4 Divers' Dare (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪/极限水蛇夺浪 (双Boss全场AOE/魔法·致命) · 节制 10% 团减+20% 增疗保命", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式火浪 (死刑/魔法·高伤) · 神祝祷单体护盾", "P4 Vertical Blast (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式水浪 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火浪急转 (死刑/魔法·中伤) · 神祝祷单体护盾收尾", "P4 Blasting Snap (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [finale, 4 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 惊涛骇浪（全团击退）· 沉稳咏唱防击退", "P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("惊涛骇浪 (击退/魔法·中伤) · 沉稳咏唱 6s 防击退", "P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("深海冲击 (死刑/物理·致命) · 水流幕 15% 单体减伤", "P2 Deep Impact (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p2_46521_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE/魔法·中伤) · 全大赦 10% 减伤并联动群疗", "P2 Divers' Dare (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷预铺单体护盾", "P2 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("极限炫技 (全场AOE/魔法·致命) · 节制 10% 团减+20% 增疗保命", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
    }
}

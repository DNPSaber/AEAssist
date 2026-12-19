using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 起手水流幕 15% 单体减伤", "P1 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/物理·致命) · 节制 10% 团减+20% 增疗保命", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·高伤) · 神祝祷预铺单体护盾", "P1 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("重打击/重斩波 (全场AOE/物理·高伤) · 全大赦 10% 减伤并联动群疗", "P1 Heavy Weight (Physical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_46085_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/物理·低伤) · 水流幕 15% 单体减伤", "P1 Attack (Physical Tankbuster / Low) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 73845, 88845);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 邪龙一运高跳（死刑交神祝祷）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 暴君之瞳（全屏致命AOE交全大赦）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p2_26416_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 四塔后平砍（死刑交神祝祷）", "P2 attack (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 追魂炮（致命直线分摊死刑交水流幕）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p2_26416_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 狂暴前平砍（坦克保护交神祝祷）", "P2 attack (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
    }
}

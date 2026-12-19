using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.WhiteMage;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 转场神圣审判（致命AOE交全大赦）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [intermission]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p5-end_19083_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 退场平砍（死刑保护交水流幕）", "P5 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.aquaveil");
    }
}

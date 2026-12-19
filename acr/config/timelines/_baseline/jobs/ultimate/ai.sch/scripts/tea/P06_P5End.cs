using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end", "p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5转P6 神圣审判（绝望AOE交野战治疗阵）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5-end", "p5-end_19083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5转P6 完美亚历山大落地平A（死刑交深谋远虑之策）", "P5 Attack (Physical Tankbuster / High) - Excogitation (single-target heal) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.ally.excogitation");
    }
}

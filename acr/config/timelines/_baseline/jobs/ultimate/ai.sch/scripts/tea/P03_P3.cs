using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3", "p3_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时停阿尔法之剑（跑位多段AOE交野战治疗阵）", "P3 Alpha Sword (Physical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3", "p3_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 神罚射线（落地致命死刑交生命回生法）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [post-retarget, tank swap]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3", "p3_18812_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 圣炎后平A（死刑交深谋远虑之策）", "P3 Attack (Physical Tankbuster / High) - Excogitation (single-target heal) [tank swap, 2 hits]")
            .UseCommand("mit.ally.excogitation");
    }
}

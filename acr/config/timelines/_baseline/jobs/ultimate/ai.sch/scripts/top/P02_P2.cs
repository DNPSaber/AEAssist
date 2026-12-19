using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2", "p2_32362_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双体太阳射线 #1（双T死刑交生命回生法）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_31743_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 运动会后平A（死刑交深谋远虑之策）", "P2 Attack (Magical Tankbuster / High) - Excogitation (single-target heal) [tank swap, 5 hits]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p2", "p2_31528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 盾连击S（死刑单保交生命回生法）", "P2 Beyond Defense (Physical Tankbuster / Low) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（致命多段分摊交野战治疗阵）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Sacred Soil (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p2", "p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（双体转场致命AOE交异想的幻光）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost) [intermission]")
            .UseCommand("mit.party.fey_illumination")
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
    }
}

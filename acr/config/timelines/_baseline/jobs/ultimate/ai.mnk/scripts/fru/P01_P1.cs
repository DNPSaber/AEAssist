using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40116_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 攻击 #1（开场高伤物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击 #2（致命物理死刑开金刚极意自保）", "P1 Attack (Physical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光 #1（雾龙后致命AOE交真言增疗）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #6（后段高伤物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

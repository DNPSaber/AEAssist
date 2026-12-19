using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #1（开场高伤物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波 #2（接线阶段致命死刑开金刚极意自保）", "P1 Blaster (Magical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [2 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P #1（全能塔高伤AOE交真言增疗）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Mantra (party healing boost) [2 hits]")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}

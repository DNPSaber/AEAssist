using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Monk;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 攻击 #1（双龙眼开场高伤死刑开金刚极意自保）", "P3 attack (Physical Tankbuster / High) - Riddle of Earth (personal mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场高伤AOE交真言增疗）", "P3 Resentment (Magical Raidwide / High) - Mantra (party healing boost) [opener]")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲 #2（高伤物理死刑交牵制）", "P3 Mirage Dive (Physical Tankbuster / High) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

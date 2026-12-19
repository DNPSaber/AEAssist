using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Monk;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4071);
        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 124071);

        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #1（你好世界开场高伤物理死刑交牵制）", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31744_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击 #3（传毒死刑开金刚极意自保）", "P3 Attack (Physical Tankbuster / Medium) - Riddle of Earth (personal mitigation) [3 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（小电视前致命全屏AOE交真言增疗）", "P3 Critical Error (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31744_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #6（后段物理死刑交牵制）", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

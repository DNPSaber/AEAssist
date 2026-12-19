using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (物理死刑/高伤 · 金刚极意)", "P1 Attack (Physical Tankbuster / High) - Riddle of Earth (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.riddle_of_earth")
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (物理死刑/致命 · 牵制)", "P1 Hot Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全屏AOE/高伤 · 真言)", "P1 Cutback Blaze (Magical Raidwide / High) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}

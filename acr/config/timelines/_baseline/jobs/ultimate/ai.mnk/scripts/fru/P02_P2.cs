using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Monk;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 97047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 224787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 四剑斩 #1（开场致命物理死刑开金刚极意自保）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Riddle of Earth (personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（致命全屏AOE交真言增疗）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击 #3（镜中奇遇物理死刑交牵制）", "P2 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（光爆前致命AOE交真言增疗）", "P2 Light Rampant (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 光流侵蚀（光爆不可选中期间分摊开金刚极意自保）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Riddle of Earth (personal mitigation) [8 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（冰结晶后致命AOE交真言增疗）", "P2 Junction (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}

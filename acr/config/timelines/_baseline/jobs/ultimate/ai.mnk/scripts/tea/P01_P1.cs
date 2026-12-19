using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_18808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #1（开场高伤物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 流体摆动 #1（高伤物理死刑开金刚极意自保）", "P1 Fluid Swing (Physical Tankbuster / High) - Riddle of Earth (personal mitigation)")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波 #1（水基佬致命连击交真言增疗）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Mantra (party healing boost) [3 hits]")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑 #1（麻将击退前开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18811_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（转场前高伤物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [pre-intermission, tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18810_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（转场前高伤死刑开金刚极意自保）", "P1 Attack (Physical Tankbuster / High) - Riddle of Earth (personal mitigation) [pre-intermission, tank swap]")
            .UseCommand("mit.self.riddle_of_earth");
    }
}

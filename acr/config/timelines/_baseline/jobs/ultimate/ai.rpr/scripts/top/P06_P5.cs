using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19_301, 38_705);

        plan.OnMechanic("p5", "p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击 #1（物理死刑交牵制）", "P5 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_31624_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（致命全屏AOE交神秘纹）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线 #2（落地致命死刑前开神秘纹）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [post-retarget, tank swap]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

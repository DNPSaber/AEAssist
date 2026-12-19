using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 40_381, 60_381);
        plan.AllowBurstWindow("p6", 160_381, 178_147);
        plan.AllowBurstWindow("p6", 218_287, 226_287);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6", "p6_32789_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 代码：＊能＊（欧米茄）（致命全屏AOE交神秘纹）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线 #2（二运落地致命死刑前开神秘纹）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [post-retarget, tank swap]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

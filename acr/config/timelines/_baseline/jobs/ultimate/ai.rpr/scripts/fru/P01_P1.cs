using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1", "p1_40149_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 罪雷（高伤多段伤害交神秘纹）", "P1 Sinsmite (Magical Multi-Hit / High) - Arcane Crest (personal shield) [8 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #2（致命物理死刑交牵制）", "P1 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_40170_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 光焰圆光 #1（落地致命全屏AOE交神秘纹）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [post-retarget]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_40170_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 光焰圆光 #2（二运后致命全屏AOE交神秘纹）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_40116_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #6（高伤物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

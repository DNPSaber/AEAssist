using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1", "p1_18808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #1（起手物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18470_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 倾泻 #1（高伤全屏AOE交神秘纹）", "P1 Cascade (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18464_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 复杂性还原 #2（中段全屏AOE交神秘纹）", "P1 Reducible Complexity (Magical Raidwide / Medium) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18470_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 倾泻 #2（致死全屏AOE交神秘纹）", "P1 Cascade (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（龙卷风前击退开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18516_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 正义飞踢（转场前高伤全屏AOE交神秘纹）", "P1 J Kick (Magical Raidwide / High) - Arcane Crest (personal shield) [pre-intermission]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18811_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（双Boss落地前物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

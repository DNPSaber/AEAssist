using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1", "p1_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #1（起手物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_47786_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 爆炸（致命多段伤害交神秘纹）", "P1 Explosion (Magical Multi-Hit / Lethal) - Arcane Crest (personal shield) [4 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_50179_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡 #2（致命分摊死刑开神秘纹）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [tank swap]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_49746_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #10（物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_50722_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 制裁之光 #2（致命全屏AOE交神秘纹）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

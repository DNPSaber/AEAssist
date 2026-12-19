using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1-end", 0, 3_384);
        plan.AllowBurstWindow("p1-end", 3_384, 4_586);

        plan.OnMechanic("p1", "p1_31741_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击 #1（起手物理死刑交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31498_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 冲击波 #1（连线接线致命伤害开神秘纹）", "P1 Blaster (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 大功率波动炮P #1（全屏高伤分摊交神秘纹）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

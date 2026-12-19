using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1", 101_891, 152_528);
        plan.AllowBurstWindow("p1", 152_528, 172_528);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1", "p1_25541_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威 #1（起手高伤死刑开神秘纹）", "P1 Ascalon's Might (Physical Tankbuster / High) - Arcane Crest (personal shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_25542_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 古代爆震（雷枪后致命全屏AOE交神秘纹）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（致命物理死刑交牵制）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_25577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 神圣彗星（圣杖击退开亲疏自行）", "P1 Holy Comet (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1", "p1_25534_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 万物终结（致命全屏AOE交神秘纹）", "P1 Ultimate End (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

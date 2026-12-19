using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Samurai;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11_808, 26_808);
        plan.AllowBurstWindow("p4", 64_068, 72_068);
        plan.HoldBurstWindow("p4", 104_891, 153_733);
        plan.AllowBurstWindow("p4", 153_733, 160_516);
        plan.AllowBurstWindow("p4-end", 0, 8_217);

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 光与暗的龙诗（一运开场致命AOE交天眼通）", "P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 真夜舞蹈（物理双死刑交天眼通）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 时间结晶（二运开场致命全团AOE交天眼通）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神圣之翼（时间结晶击退前开亲疏自行）", "P4 Hallowed Wings (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 神圣之翼2（地火后致命AOE开天眼通自保）", "P4 Hallowed Wings (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu");
    }
}

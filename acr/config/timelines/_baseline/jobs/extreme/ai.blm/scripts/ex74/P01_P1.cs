using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超增压急行 (击退/爆发窗内) · 沉稳咏唱防击退保读条", "P1 Dead Man's Express (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (全屏物理/致命) · 魔罩吸收自保", "P1 Unlimited Express (Physical Raidwide / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward");
    }
}

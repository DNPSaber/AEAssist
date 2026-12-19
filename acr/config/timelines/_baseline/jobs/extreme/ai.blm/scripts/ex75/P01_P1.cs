using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_49937_1", TimelineAnchor.Impact, leadMs: 760, windowMs: 2000)
            .Note("攻击 (开场高伤死刑) · 魔罩自保", "P1 Attack (Magical Tankbuster / High) - Manaward (personal shield) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.manaward");

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (全屏魔法/致命) · 昏乱全队减伤", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结 (全屏魔法/致命) · 昏乱全队减伤", "P1 Deep Freeze (Magical Raidwide / Lethal) - Addle (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.addle")
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("流星雨 (全屏魔法/致命) · 魔罩吸收自保", "P1 Meteorain (Magical Raidwide / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward")
            .Confirm("manaward", timeoutMs: 4000, phaseBound: true);
    }
}

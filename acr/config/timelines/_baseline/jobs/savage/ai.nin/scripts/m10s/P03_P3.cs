using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 70497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (击退 · 物理/中伤) — 亲疏自行防击退", "P3 Attack (Physical Knockback / Medium) - Arm's Length (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 12000, windowMs: 2000)
            .Note("火浪回切 (全场AOE · 魔法/高伤) — 提前残影自保", "P3 Cutback Blaze (Magical Raidwide / High) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_48639_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑 · 物理/低伤) — 牵制", "P3 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

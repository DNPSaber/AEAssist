using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Ninja;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4_45956_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魅亡之音 (全场AOE · 魔法/高伤) — 残影自保", "P4 Killer Voice (Magical Raidwide / High) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_48039_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑 · 物理/低伤) — 牵制", "P4 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_45985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("血锁牢狱 (全场AOE · 魔法/高伤) — 残影自保", "P4 Bloody Bondage (Magical Raidwide / High) - Shade Shift (personal shield) [2 hits]")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("攻击 (死刑 · 物理/高伤) — 残影自保", "P1 Attack (Physical Tankbuster / High) - Shade Shift (personal shield) [tank swap, 2 hits]")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 8500, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE · 物理/致命) — 提前牵制", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

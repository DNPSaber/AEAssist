using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 63497);
        plan.AllowBurstWindow("p2", 108497, 116497);

        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 6500, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE · 物理/致命) — 提前牵制", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("霸王飓风 (多段AOE · 魔法/高伤) — 残影自保", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Shade Shift (personal shield) [4 hits]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}

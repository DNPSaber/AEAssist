using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Samurai;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6_670, 77_913);
        plan.AllowBurstWindow("p5-end", 77_913, 81_430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5-End 神圣审判（转场致命AOE开天眼通自保）", "P5-End Divine Judgment (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [intermission]")
            .UseCommand("mit.self.tengentsu");

        plan.OnMechanic("p5-end_19083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-End 落地物理平A（高伤物理死刑交牵制）", "P5-End Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}

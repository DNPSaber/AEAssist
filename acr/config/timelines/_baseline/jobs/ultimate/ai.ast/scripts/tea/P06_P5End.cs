using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Astrologian;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 退场·神圣审判（转场致命AOE交命运之轮）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [intermission]")
            .UseCommand("mit.party.collective_unconscious");

        plan.OnMechanic("p5-end_19083_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 退场·攻击（转入P6平A死刑交擢升）", "P5 Attack (Physical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}

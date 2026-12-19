using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end", "p5-end_27946_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 退场真龙爪击（双龙登场高伤死刑前开神秘纹）", "P5 Wyrmclaw (Physical Tankbuster / High) - Arcane Crest (personal shield) [tank swap, 2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}

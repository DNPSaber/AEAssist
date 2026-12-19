using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6_670, 77_913);
        plan.AllowBurstWindow("p5-end", 77_913, 81_430);

        plan.OnMechanic("p5-end", "p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5退场 神圣审判（转场致命魔法AOE交光之心）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [intermission]")
            .UseCommand("mit.party.heart_of_light");

        plan.OnMechanic("p5-end", "p5-end_19083_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5退场 攻击（完美亚历山大开场死刑交石之心）", "P5 Attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}

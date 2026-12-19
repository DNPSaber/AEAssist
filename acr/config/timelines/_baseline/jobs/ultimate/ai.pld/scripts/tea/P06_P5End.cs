using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Paladin;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-End 神圣审判（过场致命全屏AOE开神圣幕帘）", "P5-End Divine Judgment (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p5-end_19083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-End 攻击（落地高伤死刑交圣盾阵）", "P5-End Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}

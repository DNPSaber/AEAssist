using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5退场 神圣审判（合体大审判致命AOE交坚角清汁）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p5-end_19083_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5退场 攻击（完美亚历山大落地死刑交白牛清汁）", "P5 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.ally.taurochole");
    }
}

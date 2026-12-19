using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Warrior;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 退场神圣审判（转场致命全团AOE交摆脱护盾）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Shake It Off (party shield) [intermission]")
            .UseCommand("mit.party.shake_it_off");
        plan.OnMechanic("p5-end_19083_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 退场攻击（完美亚历山大落地平A开原初的勇猛）", "P5 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}

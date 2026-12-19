using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Warrior;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);
        plan.AllowBurstWindow("p4", 45521, 58741);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 转场究极（神兵现身致命AOE交摆脱护盾）", "P4 Ultima (Magical Raidwide / Lethal) - Shake It Off (party shield) [intermission]")
            .UseCommand("mit.party.shake_it_off");
    }
}

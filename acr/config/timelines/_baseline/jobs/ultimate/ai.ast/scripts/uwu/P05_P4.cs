using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);
        plan.AllowBurstWindow("p4", 45521, 58741);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 转场·究极（LB3转场致命全屏AOE交命运之轮）", "P4 Ultima (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [intermission]")
            .UseCommand("mit.party.collective_unconscious");
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 91845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 追魂炮（致命分摊死刑交守护之光）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}

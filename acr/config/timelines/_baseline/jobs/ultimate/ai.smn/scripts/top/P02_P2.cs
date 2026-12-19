using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 21384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31743_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 双体欧米茄（二运前高伤点名交守护之光）", "P2 Attack (Magical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap, 5 hits]")
            .UseCommand("mit.self.radiant_aegis");

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（连击及宇宙记忆转场致命AOE交昏乱）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [intermission, 3 hits]")
            .UseCommand("mit.party.addle");
    }
}

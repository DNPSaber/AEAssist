using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 9_355);
        plan.AllowBurstWindow("p2", 109_355, 129_355);

        plan.OnMechanic("p2_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 陨石流（转场连击前交大地神增疗）", "P2 Meteor Stream (Physical Multi-Hit / High) - Nature's Minne (party healing boost) [intermission, 4 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}

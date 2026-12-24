using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 20446);

        plan.OnMechanic("p4_25368_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 冲击波（救援骑士团连续分摊交坚角清汁）", "P4 Shockwave (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [10 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 光翼闪（死刑交白牛清汁）", "P4 Brightwing (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（转场致命AOE交坚角清汁）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}

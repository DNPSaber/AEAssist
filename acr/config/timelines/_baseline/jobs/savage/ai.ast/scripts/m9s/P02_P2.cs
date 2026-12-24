using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60366, 80366);

        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P2爆发期全屏AOE「施虐的尖啸」(Magical/High)：中间学派覆盖全队盾减", "P2 Sadistic Screech (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
    }
}

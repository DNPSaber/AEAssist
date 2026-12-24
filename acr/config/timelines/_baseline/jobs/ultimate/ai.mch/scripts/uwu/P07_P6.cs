using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.OnMechanic("p6", "p6_11143_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P6 魔导核爆（二运尾段提前交武装解除兼顾中高压）", "P6 Tank Purge (Magical Raidwide / High) - Dismantle (party mitigation) [finale]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}

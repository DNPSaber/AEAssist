using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Bard;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8_833, 68_430);
        plan.AllowBurstWindow("p4", 68_430, 88_430);

        plan.OnMechanic("p4_18524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时空潜行·审判结晶（机制连击掉血交大地神增疗）", "P4 Judgment Crystal (Magical Multi-Hit / Medium) - Nature's Minne (party healing boost) [4 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #1（连发致命AOE交行吟）", "P4 Mega Holy (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #2（连发致命AOE交大地神增疗）", "P4 Mega Holy (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}

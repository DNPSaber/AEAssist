using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 125_000, 135_645);

        plan.OnMechanic("p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球 #1（开场致命AOE交行吟）", "P1 Fireball (Magical Raidwide / Lethal) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球 #2（魔力炼成后致命AOE交大地神增疗）", "P1 Fireball (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}

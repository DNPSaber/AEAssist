using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.RedMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 究极 · 抗死（魔法）(Lv86+)", "[D4] Ultima - Magick Barrier (Magical, Lv86+)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}

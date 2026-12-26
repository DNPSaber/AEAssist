using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.RedMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 究极 · 抗死（魔法）(Lv86+)", "[D4] Ultima - Magick Barrier (Magical, Lv86+)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 以太波动 · 沉稳咏唱防击退", "[D4] Aetheric Boom - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }
}

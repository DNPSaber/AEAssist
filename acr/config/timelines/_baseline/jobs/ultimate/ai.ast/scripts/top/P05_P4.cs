using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 蓝屏（Magical/Raidwide/Lethal） · 中间学派", "[H1] P4 Blue Screen (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 蓝屏（Magical/Raidwide/Lethal） · 中间学派", "[H2] P4 Blue Screen (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
    }
}

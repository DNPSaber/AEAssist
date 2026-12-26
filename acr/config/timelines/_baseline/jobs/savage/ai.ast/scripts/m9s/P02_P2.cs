using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60366, 80366);

        plan.OnMechanic("p2", "p2_45926_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 施虐的尖啸 (魔法全屏/高伤) · 中间学派群盾与增疗", "[H1] P2 Sadistic Screech (Magical Raidwide/High) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 命运之轮群减与缓回", "[H2] P2 Sadistic Screech (Magical Raidwide/High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}

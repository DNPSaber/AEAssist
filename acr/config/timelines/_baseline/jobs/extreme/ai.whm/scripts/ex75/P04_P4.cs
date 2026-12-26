using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 聚能波动1 (魔法死刑/中伤) · 神祝祷单盾(MT)", "[H1] P4 Passage of Naught 1 (Magical TB/Med) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 聚能波动1 (魔法死刑/中伤) · 神祝祷单盾(ST)", "[H2] P4 Passage of Naught 1 (Magical TB/Med) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}

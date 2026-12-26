using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 究极 · 坦培拉涂层(群) (Lv88+)", "[D4] Ultima - Tempera Grassa (Lv88+)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}

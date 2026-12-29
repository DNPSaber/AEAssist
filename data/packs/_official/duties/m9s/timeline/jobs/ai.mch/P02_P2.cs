using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60_866, 75_866);

        plan.OnMechanic("p2", "p2_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 施虐的尖啸 (魔法全屏/高伤) · 武装解除团减", "[D3] P2 Sadistic Screech (Magical Raidwide/High) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}

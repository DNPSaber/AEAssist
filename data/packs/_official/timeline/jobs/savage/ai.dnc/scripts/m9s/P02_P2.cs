using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 80866);

        plan.OnMechanic("p2", "p2_45926_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 施虐的尖啸 (魔法全屏/高伤) · 治疗之华尔兹群抬", "[D3] P2 Sadistic Screech (Magical Raidwide/High) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}

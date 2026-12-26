using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 天顶的主宰 · 策动团减", "[D3] P1 Crown of Arcadia - Tactician (party mit)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 天顶的主宰 · 武装解除", "[D3] P1 Crown of Arcadia - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}

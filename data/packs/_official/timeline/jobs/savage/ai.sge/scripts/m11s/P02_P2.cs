using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 68497);

        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 天顶的主宰 · 副位坚角清汁", "[H1] P2 Crown of Arcadia - Alt Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 天顶的主宰 · 坚角清汁", "[H2] P2 Crown of Arcadia - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 天顶的主宰 · 泛海马", "[H2] P2 Crown of Arcadia - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47082_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 统治的战舞 · 整体论", "[H2] P2 Dance of Domination - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 重打击 #2 · 坚角清汁", "[H2] P2 Heavy Weight #2 - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}

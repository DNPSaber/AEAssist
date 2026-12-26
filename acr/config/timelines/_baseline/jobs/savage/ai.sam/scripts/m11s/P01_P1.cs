using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const string CmdTengentsu = "mit.self.tengentsu";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 天顶的主宰 · 牵制（物理团减）", "[D1] P1 Crown of Arcadia - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P1 天顶的主宰 · 天眼通（就绪兜底）", "[D1/D2] P1 Crown of Arcadia - Tengentsu fallback if ready")
            .Run(TryTengentsuFallback);
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 重打击 · 牵制（物理团减）", "[D2] P1 Heavy Weight - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P1 重打击 · 天眼通（就绪兜底）", "[D1/D2] P1 Heavy Weight - Tengentsu fallback if ready")
            .Run(TryTengentsuFallback);
    }

    private static void TryTengentsuFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdTengentsu);
    }
}

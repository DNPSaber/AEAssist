using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    private const string CmdArcaneCrest = "mit.self.arcane_crest";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 68497);
        plan.AllowBurstWindow("p2", 108497, 116497);

        plan.OnMechanic("p2_46107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P2 重打击 #1 · 神秘纹群盾（就绪兜底）", "[D1/D2] P2 Heavy Weight #1 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 天顶的主宰 · 牵制（物理团减）", "[D1] P2 Crown of Arcadia - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47082_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P2 统治的战舞 · 神秘纹群盾（就绪兜底）", "[D1/D2] P2 Dance of Domination - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 重打击 #2 · 牵制（物理团减）", "[D2] P2 Heavy Weight #2 - Feint (physical mit)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] P2 重打击 #2 · 神秘纹群盾（就绪兜底）", "[D1/D2] P2 Heavy Weight #2 - Arcane Crest fallback if ready")
            .Run(TryArcaneCrestFallback);
    }

    private static void TryArcaneCrestFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdArcaneCrest);
    }
}

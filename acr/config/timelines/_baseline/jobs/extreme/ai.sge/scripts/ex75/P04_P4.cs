using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 70030);

        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 聚能波动1 (魔法死刑/中伤) · 混合增疗(MT)", "[H1] P4 Passage of Naught 1 (Magical TB/Med) - Krasis (MT)")
            .Run(InvokeKrasisMtIfReady);
        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 聚能波动1 (魔法死刑/中伤) · 混合增疗(ST)", "[H2] P4 Passage of Naught 1 (Magical TB/Med) - Krasis (ST)")
            .Run(InvokeKrasisStIfReady);
    }

    private static void InvokeKrasisMtIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void InvokeKrasisStIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}

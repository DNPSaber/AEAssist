using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 70030);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("聚能波动（TankBuster/Medium）：对目标坦克施放白牛清汁单减", "P4 Passage of Naught (Magical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
    }

    private static void InvokeKrasisIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis");
    }
}

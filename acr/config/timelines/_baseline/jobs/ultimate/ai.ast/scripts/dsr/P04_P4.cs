using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 20446);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 苍穹骑士团·光翼闪（第一发死刑交擢升）", "P4 Brightwing (Magical Tankbuster / High) - Exaltation (single-target mitigation) [2 hits]")
            .Run(TryExaltation);

        plan.OnMechanic("p4_25369_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 苍穹骑士团·光翼闪（第三发死刑交天星交错）", "P4 Brightwing (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（全屏致命AOE交命运之轮）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }

    private static readonly ActionCatalogKey ExaltationKey = new("exaltation");

    private static void TryExaltation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, ExaltationKey))
            ctx.InvokeCommand("mit.ally.exaltation");
    }
}

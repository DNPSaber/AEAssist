using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end_27938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5退场 真龙爪击（双龙登场死刑开铁壁）", "P5 Wyrmclaw (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5-end_27946_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5退场 真龙爪击（魔力充足时叠加黑盾）", "P5 Wyrmclaw (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 2 hits]")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}

using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 光翼闪（Magical/TankBuster/High）· 至黑之夜", "[MT] P4 Brightwing (Magical TankBuster / High) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 光翼闪（Magical/TankBuster/High）· 至黑之夜", "[ST] P4 Brightwing (Magical TankBuster / High) - The Blackest Night")
            .Run(TryTbnSelf);
    }

    private static void TryTbnSelf(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000 && FrameQuery.ActionReady(in frame, TbnKey))
            ctx.InvokeCommand("mit.self.blackest_night");
    }
}

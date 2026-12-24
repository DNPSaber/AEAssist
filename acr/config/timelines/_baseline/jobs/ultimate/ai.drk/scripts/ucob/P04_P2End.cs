using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2退场 第七灵灾（转场提前交暗黑布道覆盖灵灾之炎与灵灾之焰）", "P2 Seventh Umbral Era (Magical Raidwide / High) - Dark Missionary (party magic mitigation) [intermission]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2退场 核爆吐息（落地致命魔法死刑开奉献）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2退场 核爆吐息（魔力充足时叠加黑盾）", "P2 Flare Breath (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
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

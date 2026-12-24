using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");


        plan.OnMechanic("p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1退场 天崩地裂（上天高伤魔法AOE交暗黑布道）", "P1 Heavensfall (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1-end_9921_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1退场 月华冲（魔力充足时开启黑盾）", "P1 Dalamud Dive (Physical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1-end_9909_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P1退场 巴哈姆特之爪（死刑五连爪提前开铁壁）", "P1 Bahamut's Claw (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd();
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}

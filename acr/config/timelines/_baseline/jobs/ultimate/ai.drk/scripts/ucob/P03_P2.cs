using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P03_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 124355);

        plan.OnMechanic("p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（死刑五连爪魔力充足时开启黑盾）", "P2 Bahamut's Claw (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 5 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_9927_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P2 雷光链（点名分散开奉献）", "P2 Chain Lightning (Magical Tankbuster / Low) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9925_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 烈火球（魔法分摊开弃明投暗）", "P2 Fireball (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（高伤魔法分摊交雪仇）", "P2 Thermionic Beam (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9927_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 雷光链（魔力充足时开启黑盾）", "P2 Chain Lightning (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_9918_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 凶鸟冲（魔力充足时开启黑盾）", "P2 Raven Dive (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（死刑魔力充足时开启黑盾）", "P2 Ravensbeak (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_9920_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P2 陨石流（连发AOE交雪仇覆盖后续光束）", "P2 Meteor Stream (Physical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9921_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 月华冲（死刑魔力充足时开启黑盾）", "P2 Dalamud Dive (Physical Tankbuster / High) - The Blackest Night (poll until MP ready)")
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

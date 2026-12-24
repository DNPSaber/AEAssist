using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P05_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3_9941_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开铁壁）", "P3 Flatten (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（进军后魔法死刑开弃明投暗）", "P3 Flare Breath (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开暗影墙）", "P3 Flatten (Physical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地（魔力充足时叠加黑盾）", "P3 Flatten (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9919_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 超新星（魔力充足时开启黑盾）", "P3 Hypernova (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready) [4 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（进军结束致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息（魔力充足时开启黑盾）", "P3 Flare Breath (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9943_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 风暴之翼（黑炎前魔法死刑魔力充足时开启黑盾）", "P3 Tempest Wing (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（黑炎结束致命AOE交暗黑布道）", "P3 Gigaflare (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（魔法死刑开弃明投暗）", "P3 Flare Breath (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开奉献）", "P3 Flatten (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地（魔力充足时叠加黑盾）", "P3 Flatten (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9940_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（灾厄前死刑开铁壁）", "P3 Flare Breath (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（灾厄结束致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息（魔力充足时开启黑盾）", "P3 Flare Breath (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆（天地结束致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开奉献）", "P3 Flatten (Physical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地（魔力充足时叠加黑盾）", "P3 Flatten (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_9940_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（魔法死刑开弃明投暗）", "P3 Flare Breath (Magical Tankbuster / Medium) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}

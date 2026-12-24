using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P07_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 85606);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 205606);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第1次无尽顿悟（致命AOE交暗黑布道）", "P5 Morn Afah (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第1次死亡轮回（五连死刑开奉献）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 第1次死亡轮回（魔力充足时叠加黑盾）", "P5 Akh Morn (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第2次死亡轮回（魔法死刑开弃明投暗）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 第2次死亡轮回（魔力充足时叠加黑盾）", "P5 Akh Morn (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_9963_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P5 第2次死亡轮回·后段（提前开铁壁）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9963_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第2次死亡轮回·后段（叠加暗影墙）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第2次无尽顿悟（致命AOE交雪仇）", "P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 第3次死亡轮回（魔力充足时开启黑盾）", "P5 Akh Morn (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_9963_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第3次死亡轮回·后段（开奉献）", "P5 Akh Morn (Magical Tankbuster / High) - Oblation (10% mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第4次无尽顿悟（致命AOE交雪仇）", "P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第4次死亡轮回（魔法死刑开弃明投暗）", "P5 Akh Morn (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9963_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 第4次死亡轮回·后段（魔力充足时开启黑盾）", "P5 Akh Morn (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [3 hits]")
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

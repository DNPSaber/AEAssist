using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 垂直下落（魔力充足时开启黑盾）", "P1 Plummet (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球（致命AOE交雪仇）", "P1 Fireball (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 死刑（魔力充足时开启黑盾）", "P1 Death Sentence (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_9901_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 液体地狱（引导期间开奉献）", "P1 Liquid Hell (Magical Tankbuster / Low) - Oblation (10% mitigation) [5 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9903_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1 魔力爆散（魔法分摊/自保开弃明投暗）", "P1 Hatch (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9901_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P1 液体地狱（提前开铁壁覆盖后续死刑）", "P1 Liquid Hell (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [5 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9897_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 死刑（换T前魔力充足时开启黑盾）", "P1 Death Sentence (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_9901_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 液体地狱（魔力充足时开黑盾）", "P1 Liquid Hell (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready) [5 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_9901_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 液体地狱（开暗影墙覆盖后续火球与死刑）", "P1 Liquid Hell (Magical Tankbuster / Low) - Shadowed Vigil (major personal mitigation) [5 hits]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球（致命AOE交雪仇）", "P1 Fireball (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 死刑（致命死刑交奉献）", "P1 Death Sentence (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9897_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 死刑（致命死刑叠加黑盾）", "P1 Death Sentence (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_9896_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 垂直下落（魔力充足时开启黑盾）", "P1 Plummet (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_9897_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 死刑（拖延击杀时魔力充足开启黑盾）", "P1 Death Sentence (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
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

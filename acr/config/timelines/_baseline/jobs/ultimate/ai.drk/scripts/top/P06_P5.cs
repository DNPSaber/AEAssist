using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 34301);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（开场死刑开奉献）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [opener, tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（魔力充足时叠加黑盾）", "P5 Solar Ray (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（二段死刑提前开铁壁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（魔法死刑叠加弃明投暗）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31745_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 德尔塔 攻击（高压平A交行尸走肉）", "P5 Attack (Physical Tankbuster / High) - Living Dead (invuln) [tank swap]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（致命AOE交雪仇）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 德尔塔 盾连击S（上天期魔力充足时开启黑盾）", "P5 Beyond Defense (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_31625_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 德尔塔 你好近处世界（魔力充足时开启黑盾）", "P5 Hello, Near World (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（后半死刑开奉献）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（魔力充足时叠加黑盾）", "P5 Solar Ray (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（后半二段提前开暗影墙）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔 太阳射线（魔法死刑叠加弃明投暗）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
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

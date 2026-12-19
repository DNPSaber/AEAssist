using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 40381, 55381);
        plan.AllowBurstWindow("p6", 160381, 175381);
        plan.AllowBurstWindow("p6", 218287, 226287);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（西格玛）（致命AOE交雪仇）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 西格玛 超能脉冲（魔力充足时开启黑盾）", "P5 Hyper Pulse (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_31493_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛 清除记忆污染S（上天AOE交暗黑布道）", "P5 Storage Violation (Magical Raidwide / Medium) - Dark Missionary (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.dark_missionary");
        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 西格玛 太阳射线（死刑开奉献）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 西格玛 太阳射线（魔力充足时叠加黑盾）", "P5 Solar Ray (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P5 西格玛 太阳射线（二段提前开铁壁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 西格玛 太阳射线（魔法死刑叠加弃明投暗）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（欧米茄）（致命AOE交雪仇）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_31746_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 欧米茄 攻击（魔力充足时开启黑盾）", "P5 Attack (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [6 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 欧米茄 你好远处世界（魔力充足时开启黑盾）", "P5 Hello, Distant World (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_32373_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 欧米茄 冲击波（魔力充足时开启黑盾）", "P5 Blaster (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 欧米茄 太阳射线（死刑开奉献）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 欧米茄 太阳射线（魔力充足时叠加黑盾）", "P5 Solar Ray (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P5 欧米茄 太阳射线（二段提前开暗影墙）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 欧米茄 太阳射线（魔法死刑叠加弃明投暗）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 盲信（转P6不可选中期全屏魔法AOE交暗黑布道）", "P5 Blind Faith (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary");
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}

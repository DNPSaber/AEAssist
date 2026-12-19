using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_18808_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（开场平A魔力充足时开启黑盾）", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [opener, tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 流体摆动（顺劈死刑开奉献）", "P1 Fluid Swing (Physical Tankbuster / High) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 倾泻（高伤魔法AOE开弃明投暗自保）", "P1 Cascade (Magical Raidwide / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18808_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（高伤平A魔力充足时开启黑盾）", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_18809_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（手怪期平A开铁壁）", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18809_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（手怪期平A开暗影墙）", "P1 Attack (Physical Tankbuster / High) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P1 万变水波（致命连击提前交雪仇）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 流体摆动（魔力充足时开启黑盾）", "P1 Fluid Swing (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_18809_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1 攻击（高压平A交行尸走肉）", "P1 Attack (Physical Tankbuster / High) - Living Dead (invuln) [tank swap]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p1_18864_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 流体摆动（魔力充足时开启黑盾）", "P1 Fluid Swing (Physical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_18809_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（魔力充足时开启黑盾）", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P1 排水（传毒前开奉献）", "P1 Drainage (Magical Tankbuster / High) - Oblation (10% mitigation) [3 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 倾泻（二次致命AOE交暗黑布道）", "P1 Cascade (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（麻将期开亲疏自行防击退）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_19279_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 超级摧毁者冲击（麻将期魔力充足时开启黑盾）", "P1 Super Blassty Charge (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_19279_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 超级摧毁者冲击（提前开铁壁覆盖双体落地）", "P1 Super Blassty Charge (Physical Tankbuster / Low) - Rampart (20% personal mitigation) [post-retarget]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（双体落地平A开奉献）", "P1 Attack (Physical Tankbuster / High) - Oblation (10% mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18811_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（双体落地平A魔力充足时开启黑盾）", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [post-retarget, tank swap, 2 hits]")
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

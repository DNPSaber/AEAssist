using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（开场平A魔力充足时开启黑盾）", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [opener, tank swap, 3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波（连线死刑第1组开奉献）", "P1 Blaster (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 冲击波（连线死刑第1组魔力充足时叠加黑盾）", "P1 Blaster (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P1 冲击波（连线死刑第2组提前开铁壁）", "P1 Blaster (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波（连线死刑第2组叠加弃明投暗）", "P1 Blaster (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31492_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 清除记忆污染S（麻将期魔力充足时开启黑盾）", "P1 Storage Violation (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（全屏分摊连发交雪仇）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31502_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 跟踪导弹P（魔力充足时开启黑盾）", "P1 Guided Missile Kyrios (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P1 扩散波动炮P（尾段死刑开奉献）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [finale, 2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1 扩散波动炮P（魔力充足时叠加黑盾）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_31505_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 波动炮P（尾段AoE交暗黑布道）", "P1 Wave Cannon Kyrios (Magical Multi-Hit / Medium) - Dark Missionary (party magic mitigation) [finale, 3 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}

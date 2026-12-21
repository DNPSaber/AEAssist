using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 167528);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_25531_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（开场平A魔力充足时开启黑盾）", "P1 attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [opener, tank swap, 2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（开奉献覆盖顺劈死刑）", "P1 Ascalon's Might (Physical Tankbuster / High) - Oblation (10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 穿天（雷枪连击与邪龙魔炎交暗黑布道）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Dark Missionary (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.dark_missionary");
        plan.OnMechanic("p1_25297_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 圣盾猛击（雷枪阶段开暗影墙）", "P1 Holy Shield Bash (Physical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall");
        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 圣光剑舞（连击期间魔力充足时开启黑盾）", "P1 Holy Bladedance (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 5 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 古代爆震（全屏致命AOE交雪仇）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 天踵（死刑开奉献）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 天踵（死刑魔力充足时叠加黑盾）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（死刑开铁壁）", "P1 Ascalon's Might (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25553_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 龙眼之邪（圣杖期间魔力充足时开启黑盾）", "P1 the Dragon's Gaze (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);
        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（二运落地致命AOE交雪仇）", "P1 Ultimate End (Magical Raidwide / Lethal) - Reprisal (party mitigation) [post-retarget]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 灭绝之诗（尼德霍格登场致命AOE交暗黑布道）", "P1 Final Chorus (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_26416_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（魔力充足时开启黑盾）", "P1 attack (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 3 hits]")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 1500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}

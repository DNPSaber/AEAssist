using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);
        plan.AllowBurstWindow("p4-end", 0, 8217);

        plan.OnMechanic("p4_40177_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻撃（双体开场平A魔力充足时开启黑盾）", "P4 Attack (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [opener, tank swap, 3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 真夜舞蹈（第1段死刑开奉献）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 真夜舞蹈（魔力充足时叠加黑盾）", "P4 Somber Dance (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（第2段物理死刑开铁壁）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（第1次全屏分摊致命AOE交雪仇）", "P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时间结晶（大AoE交暗黑布道）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣龙气息（时间结晶期死刑开暗影墙）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall");
        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 圣龙气息（魔力充足时叠加黑盾）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神圣之翼（击退前开亲疏自行）", "P4 Hallowed Wings (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_40289_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 碎灵一击（魔力充足时开启黑盾）", "P4 Spirit Taker (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（第2次全屏分摊交雪仇并覆盖P5起手光尘之剑）", "P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
